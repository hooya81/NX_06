using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NXOpen;
using NXOpen.Assemblies;

namespace NxUtil_Pdf3dFlow.Core
{
    /// <summary>
    /// 업체코드별로 어셈블리를 나눠 3D PDF 를 만드는 함수
    ///   읽는 파일     : &lt;PATH&gt;\&lt;ITEM_ID&gt;@@&lt;WBSCODE&gt;.txt  (한 줄 = 품번 [공백] 업체코드)
    ///   원본 어셈블리 : &lt;PATH&gt;\&lt;ITEM_ID&gt;.prt
    ///   업체별 어셈블리 : &lt;PATH&gt;\&lt;업체코드&gt;-&lt;WBSCODE&gt;.prt  (원본을 복사한 뒤 그 업체 품번만 남김)
    ///   결과 PDF      : &lt;PATH&gt;\&lt;MAINNAME&gt;-&lt;STATUS&gt;-&lt;WBSCODE&gt;&lt;업체코드&gt;.pdf
    /// txt 에 유닛 품번(ITEM_ID) 한 줄만 있으면 부품을 지우지 않고 그대로 3D PDF 생성
    /// </summary>
    public static class Pdf3dBuilder
    {
        // ---------------- 설정값 ----------------
        const string gs_TEMPLATE = @"D:\NX_TDP\Master_3DPDF_A0.prt";   // TDP 3D PDF 템플릿 경로 (환경에 맞게 변경)

        static Session go_session;
        static TextWriter go_out = Console.Out;   // 로그 출력 대상

        /// <summary>
        /// 3D PDF 생성 (콘솔 출력). 반환값 : 0 = 모두 성공, 1 = 하나 이상 실패
        /// </summary>
        public static int make_pdf3d(string ls_id, string ls_rev, string ls_dir, string ls_main, string ls_wbs, string ls_status)
            => make_pdf3d(ls_id, ls_rev, ls_dir, ls_main, ls_wbs, ls_status, Console.Out);

        /// <summary>
        /// 3D PDF 생성. 반환값 : 0 = 모두 성공, 1 = 하나 이상 실패
        /// </summary>
        public static int make_pdf3d(string ls_id, string ls_rev, string ls_dir, string ls_main, string ls_wbs, string ls_status, TextWriter lo_out)
        {
            go_out = lo_out;
            go_session = Session.GetSession();

            string ls_txt_file = Path.Combine(ls_dir, $"{ls_id}@@{ls_wbs}.txt");
            string ls_src_file = Path.Combine(ls_dir, ls_id + ".prt");

            if (!File.Exists(ls_txt_file)) { go_out.WriteLine($"{ls_txt_file} 파일이 존재하지 않습니다."); return 1; }
            if (!File.Exists(ls_src_file)) { go_out.WriteLine($"{ls_src_file} 파일이 존재하지 않습니다."); return 1; }

            // 1) 업체코드별 품번 묶기
            Dictionary<string, List<string>> ll_groups = load_groups(ls_txt_file, out int li_cnt, out string ls_last_id);

            // 2) 유닛 하나만 있으면 업체 분류(부품 삭제) 없이 PDF 생성
            bool lo_skip_del = li_cnt == 1 && ls_last_id == ls_id;

            // 3) 업체마다 어셈블리 복사 → 다른 업체 부품 삭제 → 3D PDF
            int li_result = 0;
            foreach (KeyValuePair<string, List<string>> lo_grp in ll_groups)
            {
                if (make_company_pdf(ls_src_file, ls_dir, ls_main, ls_wbs, ls_status, lo_grp.Key, lo_grp.Value, lo_skip_del) != 0)
                    li_result = 1;
            }

            return li_result;
        }

        /// <summary>
        /// txt 를 읽어 업체코드별 품번 목록으로 묶음 (li_cnt : 전체 줄 수, ls_last_id : 마지막 품번)
        /// </summary>
        static Dictionary<string, List<string>> load_groups(string ls_file, out int li_cnt, out string ls_last_id)
        {
            Dictionary<string, List<string>> ll_groups = new Dictionary<string, List<string>>();
            li_cnt = 0;
            ls_last_id = "";

            foreach (string ls_line in File.ReadAllLines(ls_file, Encoding.UTF8))
            {
                string[] ll_prts = ls_line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);   // 공백 기준 분리
                if (ll_prts.Length < 2) continue;   // 빈 줄 등 제외

                string ls_item = ll_prts[0], ls_company = ll_prts[1];
                if (!ll_groups.ContainsKey(ls_company)) ll_groups[ls_company] = new List<string>();
                ll_groups[ls_company].Add(ls_item);

                li_cnt++;
                ls_last_id = ls_item;
                go_out.WriteLine($"{ls_item} {ls_company}");
            }

            return ll_groups;
        }

        /// <summary>
        /// 업체 하나 처리 : 원본 복사 → (필요 시) 다른 업체 부품 삭제 후 저장 → 3D PDF 생성. 반환값 : 0 = 성공, 1 = 실패
        /// </summary>
        static int make_company_pdf(string ls_src_file, string ls_dir, string ls_main, string ls_wbs, string ls_status,
                                    string ls_company, List<string> ll_keep_ids, bool lo_skip_del)
        {
            string ls_asy_file = Path.Combine(ls_dir, $"{ls_company}-{ls_wbs}.prt");
            string ls_pdf_file = Path.Combine(ls_dir, $"{ls_main}-{ls_status}-{ls_wbs}{ls_company}.pdf");

            go_out.WriteLine($"[{ls_company}] 품번 {ll_keep_ids.Count}개 처리 시작");

            try
            {
                File.Copy(ls_src_file, ls_asy_file, true);   // 원본 어셈블리를 업체별 파일로 복사
                Part lo_asy = open_prt(ls_asy_file);

                if (!lo_skip_del) del_other_comps(lo_asy, ll_keep_ids);   // 이 업체 품번이 아닌 부품 삭제

                // 이전 PDF 삭제
                if (File.Exists(ls_pdf_file))
                {
                    File.Delete(ls_pdf_file);
                    go_out.WriteLine($"이전 파일 {ls_pdf_file} 삭제됨");
                }

                go_out.WriteLine($"3D PDF 생성 중 {ls_pdf_file}");
                save_pdf3d(lo_asy, ls_pdf_file);
                go_out.WriteLine("3D PDF 생성 완료");
                return 0;
            }
            catch (Exception lo_ex)
            {
                go_out.WriteLine($"[{ls_company}] 오류: {lo_ex.Message}");
                return 1;
            }
            finally
            {
                set_close_all();   // 다음 업체를 위해 열린 파트 모두 닫기
            }
        }

        // 파트 열기 (화면 표시 파트로 열기)
        static Part open_prt(string ls_file)
        {
            BasePart lo_base = go_session.Parts.OpenBaseDisplay(ls_file, out PartLoadStatus lo_load);
            lo_load.Dispose();
            return (Part)lo_base;
        }

        /// <summary>
        /// 어셈블리 바로 아래 부품 중 남길 품번이 이름에 들어 있지 않은 부품을 삭제하고 저장
        /// </summary>
        static void del_other_comps(Part lo_asy, List<string> ll_keep_ids)
        {
            Component lo_root = lo_asy.ComponentAssembly.RootComponent;
            List<Component> ll_dels = new List<Component>();

            if (lo_root != null)
            {
                foreach (Component lo_comp in lo_root.GetChildren())
                {
                    string ls_prt_id = get_comp_id(lo_comp);
                    bool lo_keep = ll_keep_ids.Any(ls_keep => ls_prt_id.IndexOf(ls_keep, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (!lo_keep) ll_dels.Add(lo_comp);
                }
            }

            if (ll_dels.Count == 0)
            {
                go_out.WriteLine("삭제할 부품이 없습니다");
            }
            else
            {
                go_out.WriteLine($"총 {ll_dels.Count}개의 부품을 삭제합니다");
                foreach (Component lo_comp in ll_dels) go_out.WriteLine($"  부품 {lo_comp.DisplayName} 삭제");

                // 한 번에 삭제 (NX 삭제 목록에 넣고 업데이트)
                Session.UndoMarkId lo_mark = go_session.SetUndoMark(Session.MarkVisibility.Invisible, "NxUtil_Pdf3dFlow delete");
                go_session.UpdateManager.ClearErrorList();
                go_session.UpdateManager.AddObjectsToDeleteList(ll_dels.ToArray());
                go_session.UpdateManager.DoUpdate(lo_mark);
            }

            // 변경사항 저장
            PartSaveStatus lo_save = lo_asy.Save(BasePart.SaveComponents.False, BasePart.CloseAfterSave.False);
            lo_save.Dispose();
            go_out.WriteLine("변경사항이 저장되었습니다");
        }

        // 부품의 품번 : 파트 파일 이름(확장자 제외), 로드 안 된 부품은 표시 이름
        static string get_comp_id(Component lo_comp)
        {
            Part lo_prt = lo_comp.Prototype as Part;
            return lo_prt != null ? Path.GetFileNameWithoutExtension(lo_prt.FullPath) : lo_comp.DisplayName;
        }

        /// <summary>
        /// 3D PDF 내보내기 (NX 기술 데이터 패키지(TDP) 게시, 템플릿 : gs_TEMPLATE)
        /// ※ NX 2606 의 TDP 게시 API(NXOpen.TDP.PublisherBuilder) 사용법을 확인하지 못해 비워 둠
        ///   NX 에서 저널 기록을 켜고 [기술 데이터 패키지 게시 → 3D PDF] 를 한 번 실행한 뒤,
        ///   기록된 PublisherBuilder 코드를 여기로 옮기면 됨 (출력 파일 = ls_pdf_file, 템플릿 = gs_TEMPLATE)
        /// </summary>
        static void save_pdf3d(Part lo_asy, string ls_pdf_file)
        {
            throw new NotImplementedException($"3D PDF 내보내기 코드가 아직 없습니다 (템플릿 {gs_TEMPLATE}). NX 에서 TDP 게시를 저널로 기록해 save_pdf3d 에 넣어야 합니다.");
        }

        // 열린 파트 모두 닫기
        static void set_close_all()
        {
            try { go_session.Parts.CloseAll(BasePart.CloseModified.CloseModified, null); }
            catch (Exception) { go_out.WriteLine("파트 닫기 실패"); }
        }
    }
}
