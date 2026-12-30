using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NXOpen;
using NXOpen.Assemblies;
using NXOpen.UF;
using SD = System.Drawing;   // NXOpen 이름과 겹치지 않도록 별칭 사용
using PdfSharp.Drawing;      // PNG -> PDF (NuGet : PdfSharp)
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;          // 만들어진 3D PDF 수정 (배경색)
using PdfSharp.Pdf.Advanced;

namespace NxUtil_MbomFlow.Core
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
        const string gs_VIEWPORT_LABEL = "Viewport1";            // 템플릿 안의 뷰포트 이름
        const string gs_VIEWPORT_VIEW = "Back";                  // 그 뷰포트에 보여 줄 모델 뷰
        const int gi_PDF_WAIT_MS = 10000;                         // PDF 파일 생성 최대 대기 시간(ms)
        const string gs_TDP_LICENSE = "nx_tdp";                   // TDP(3D PDF 게시) 라이선스 기능 이름
        const int gi_A0_DPI = 150;                                // A0 PNG 해상도(dpi) : 150 dpi = 7022 x 4967 px
        const double gd_A0_LONG_MM = 1189.0, gd_A0_SHORT_MM = 841.0;  // A0 용지 크기(mm)
        const double gd_A0_MARGIN = 0.05;                         // A0 안쪽 여백 (용지 긴 변의 5%)

        static Session go_session;
        static TextWriter go_out = Console.Out;   // 로그 출력 대상 (exe : 콘솔, NX 안 : 파이프 응답)
        static bool gb_close_all = true;          // true = 별도 세션 (모두 닫기), false = 실행 중인 NX (연 파트만 닫기)
        static string gs_template = "";           // TDP 3D PDF 템플릿 경로 (호출하는 쪽에서 넘김, 보통 bat 폴더)

        /// <summary>
        /// 3D PDF 생성 (별도 세션용 : 콘솔 출력, 업체마다 모두 닫음). 반환값 : 0 = 모두 성공, 1 = 하나 이상 실패
        /// </summary>
        public static int make_pdf3d(string as_id, string as_rev, string as_dir, string as_main, string as_wbs, string as_status, string as_template)
            => make_pdf3d(as_id, as_rev, as_dir, as_main, as_wbs, as_status, as_template, Console.Out, true);

        /// <summary>
        /// 3D PDF 생성. 반환값 : 0 = 모두 성공, 1 = 하나 이상 실패
        ///   as_template : TDP 3D PDF 템플릿(.prt) 경로
        ///   ao_out   : 로그 출력 대상
        ///   ab_close : true = 업체마다 모든 파트 닫기 (별도 세션), false = 자기가 연 업체별 어셈블리만 닫고 원래 화면 복원 (실행 중인 NX)
        /// </summary>
        public static int make_pdf3d(string as_id, string as_rev, string as_dir, string as_main, string as_wbs, string as_status, string as_template, TextWriter ao_out, bool ab_close)
        {
            go_out = ao_out;
            gb_close_all = ab_close;
            gs_template = as_template;

            if (!File.Exists(gs_template)) { go_out.WriteLine($"3D PDF 템플릿이 없습니다 : {gs_template}"); return 1; }

            go_session = Session.GetSession();

            // TDP 라이선스를 먼저 잡아 봄 (없으면 복사·삭제 전에 바로 종료)
            if (!chk_tdp_license()) return 1;

            try
            {
                return make_all_company_pdf(as_id, as_dir, as_main, as_wbs, as_status);
            }
            finally
            {
                set_release_tdp_license();   // 작업이 끝나면 라이선스 반납
            }
        }

        /// <summary>
        /// 업체코드별로 3D PDF 생성 (라이선스 확인 후 호출). 반환값 : 0 = 모두 성공, 1 = 하나 이상 실패
        /// </summary>
        static int make_all_company_pdf(string as_id, string as_dir, string as_main, string as_wbs, string as_status)
        {
            BasePart lo_org_display = go_session.Parts.Display;   // 실행 중인 NX 에서 원래 보던 파트 (끝나면 복원)

            string ls_txt_file = Path.Combine(as_dir, $"{as_id}@@{as_wbs}.txt");
            string ls_src_file = Path.Combine(as_dir, as_id + ".prt");

            if (!File.Exists(ls_txt_file)) { go_out.WriteLine($"{ls_txt_file} 파일이 존재하지 않습니다."); return 1; }
            if (!File.Exists(ls_src_file)) { go_out.WriteLine($"{ls_src_file} 파일이 존재하지 않습니다."); return 1; }

            // 1) 업체코드별 품번 묶기
            Dictionary<string, List<string>> ll_groups = load_groups(ls_txt_file, out int li_cnt, out string ls_last_id);

            // 2) 유닛 하나만 있으면 업체 분류(부품 삭제) 없이 PDF 생성
            bool lb_skip_del = li_cnt == 1 && ls_last_id == as_id;

            // 3) 업체마다 어셈블리 복사 → 다른 업체 부품 삭제 → 3D PDF
            int li_result = 0;
            foreach (KeyValuePair<string, List<string>> lo_grp in ll_groups)
            {
                if (make_company_pdf(ls_src_file, as_dir, as_main, as_wbs, as_status, lo_grp.Key, lo_grp.Value, lb_skip_del) != 0)
                    li_result = 1;
            }

            if (!gb_close_all) set_display(lo_org_display);   // 사용자가 보던 화면으로 되돌림
            return li_result;
        }

        /// <summary>
        /// txt 를 읽어 업체코드별 품번 목록으로 묶음 (ai_cnt : 전체 줄 수, as_last_id : 마지막 품번)
        /// </summary>
        static Dictionary<string, List<string>> load_groups(string as_file, out int ai_cnt, out string as_last_id)
        {
            Dictionary<string, List<string>> ll_groups = new Dictionary<string, List<string>>();
            ai_cnt = 0;
            as_last_id = "";

            foreach (string ls_line in File.ReadAllLines(as_file, Encoding.UTF8))
            {
                string[] ll_prts = ls_line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);   // 공백 기준 분리
                if (ll_prts.Length < 2) continue;   // 빈 줄 등 제외

                string ls_item = ll_prts[0], ls_company = ll_prts[1];
                if (!ll_groups.ContainsKey(ls_company)) ll_groups[ls_company] = new List<string>();
                ll_groups[ls_company].Add(ls_item);

                ai_cnt++;
                as_last_id = ls_item;
                go_out.WriteLine($"{ls_item} {ls_company}");
            }

            return ll_groups;
        }

        /// <summary>
        /// 업체 하나 처리 : 원본 복사 → (필요 시) 다른 업체 부품 삭제 후 저장 → 3D PDF 생성. 반환값 : 0 = 성공, 1 = 실패
        /// </summary>
        static int make_company_pdf(string as_src_file, string as_dir, string as_main, string as_wbs, string as_status,
                                    string as_company, List<string> al_keep_ids, bool ab_skip_del)
        {
            string ls_asy_file = Path.Combine(as_dir, $"{as_company}-{as_wbs}.prt");
            string ls_pdf_file = Path.Combine(as_dir, $"{as_main}-{as_status}-{as_wbs}{as_company}.pdf");

            go_out.WriteLine($"[{as_company}] 품번 {al_keep_ids.Count}개 처리 시작");

            Part lo_asy = null;
            try
            {
                close_loaded_prt(ls_asy_file);                 // 같은 파일이 이미 열려 있으면 먼저 닫음
                File.Copy(as_src_file, ls_asy_file, true);   // 원본 어셈블리를 업체별 파일로 복사
                lo_asy = open_prt(ls_asy_file);

                if (!ab_skip_del) del_other_comps(lo_asy, al_keep_ids);   // 이 업체 품번이 아닌 부품 삭제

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
                go_out.WriteLine($"[{as_company}] 오류: {lo_ex.Message}");
                return 1;
            }
            finally
            {
                // 다음 업체를 위해 닫기 : 별도 세션이면 모두, 실행 중인 NX 면 이 어셈블리만
                if (gb_close_all) set_close_all();
                else set_close_prt(lo_asy);
            }
        }

        // 파트 열기 (화면 표시 파트로 열기)
        static Part open_prt(string as_file)
        {
            BasePart lo_base = go_session.Parts.OpenBaseDisplay(as_file, out PartLoadStatus lo_load);
            lo_load.Dispose();
            return (Part)lo_base;
        }

        /// <summary>
        /// 어셈블리 바로 아래 부품 중 남길 품번이 이름에 들어 있지 않은 부품을 삭제하고 저장
        /// </summary>
        static void del_other_comps(Part ao_asy, List<string> al_keep_ids)
        {
            Component lo_root = ao_asy.ComponentAssembly.RootComponent;
            List<Component> ll_dels = new List<Component>();

            if (lo_root != null)
            {
                foreach (Component lo_comp in lo_root.GetChildren())
                {
                    string ls_prt_id = get_comp_id(lo_comp);
                    bool lb_keep = al_keep_ids.Any(as_keep => ls_prt_id.IndexOf(as_keep, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (!lb_keep) ll_dels.Add(lo_comp);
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
                Session.UndoMarkId lo_mark = go_session.SetUndoMark(Session.MarkVisibility.Invisible, "NxUtil_MbomFlow delete");
                go_session.UpdateManager.ClearErrorList();
                go_session.UpdateManager.AddObjectsToDeleteList(ll_dels.ToArray());
                go_session.UpdateManager.DoUpdate(lo_mark);
            }

            // 변경사항 저장
            PartSaveStatus lo_save = ao_asy.Save(BasePart.SaveComponents.False, BasePart.CloseAfterSave.False);
            lo_save.Dispose();
            go_out.WriteLine("변경사항이 저장되었습니다");
        }

        // 부품의 품번 : 파트 파일 이름(확장자 제외), 로드 안 된 부품은 표시 이름
        static string get_comp_id(Component ao_comp)
        {
            Part lo_prt = ao_comp.Prototype as Part;
            return lo_prt != null ? Path.GetFileNameWithoutExtension(lo_prt.FullPath) : ao_comp.DisplayName;
        }

        /// <summary>
        /// 3D PDF 내보내기 (NX 기술 데이터 패키지(TDP) 게시, 저널 기록 코드 기준)
        ///   템플릿 : gs_template,  뷰포트 : gs_VIEWPORT_LABEL 에 gs_VIEWPORT_VIEW 뷰 표시,  모든 모델 뷰 포함
        /// </summary>
        static void save_pdf3d(Part ao_asy, string as_pdf_file)
        {
            NXOpen.TDP.Manager lo_tdp = NXOpen.TDP.Manager.GetManager(go_session);
            NXOpen.TDP.PublisherBuilder lo_pub = lo_tdp.CreateTdpPublisherBuilder(ao_asy);

            try
            {
                lo_pub.ViewSelection = NXOpen.TDP.PublisherBuilder.ViewSelectionType.AllViews;   // 모든 모델 뷰 포함
                lo_pub.AttachSvg = true;
                lo_pub.OutputFilename = as_pdf_file;   // 결과 PDF 경로
                lo_pub.SetWorkTemplateFile(gs_template);   // 3D PDF 템플릿
                // lo_pub.BackgroundColor = ao_asy.Colors.Find("White");   // 3D 뷰 배경에는 적용 안 됨 -> 게시 후 set_pdf3d_bg_white 로 처리

                // 템플릿 뷰포트에 보여 줄 뷰 지정 (뷰포트 이름이 템플릿에 없으면 false)
                if (!lo_pub.SetViewportViewValueOfViewportLabel(gs_VIEWPORT_LABEL, gs_VIEWPORT_VIEW))
                    go_out.WriteLine($"템플릿에 뷰포트 {gs_VIEWPORT_LABEL} 가 없습니다 (기본 뷰로 생성)");

                NXOpen.TDP.PublisherBuilder.PublishResult lo_result = lo_pub.Publish();
                go_out.WriteLine($"TDP 게시 결과 : {lo_result}");
            }
            finally
            {
                lo_pub.Destroy();
            }

            // 게시 후 PDF 파일이 다 써질 때까지 대기
            if (!chk_file_ready(as_pdf_file, gi_PDF_WAIT_MS)) throw new Exception($"3D PDF 파일이 만들어지지 않았습니다 : {as_pdf_file}");

            set_pdf3d_bg_white(as_pdf_file);   // 3D 뷰 배경을 흰색으로
        }

        /// <summary>
        /// 파일이 생기고 크기 변화가 멈출 때까지 0.5초 간격으로 확인 (최대 ai_wait_ms). 준비되면 true
        /// </summary>
        static bool chk_file_ready(string as_file, int ai_wait_ms)
        {
            long li_last_size = -1;

            for (int li_ms = 0; li_ms <= ai_wait_ms; li_ms += 500)
            {
                if (File.Exists(as_file))
                {
                    long li_size = new FileInfo(as_file).Length;
                    if (li_size > 0 && li_size == li_last_size) return true;   // 0.5초 동안 크기 변화 없음 = 쓰기 완료
                    li_last_size = li_size;
                }
                Thread.Sleep(500);
            }

            return false;
        }

        // 파트 하나만 닫기 (저장 안 함, 하위 부품은 그대로)
        static void set_close_prt(Part ao_prt)
        {
            try { ao_prt?.Close(BasePart.CloseWholeTree.False, BasePart.CloseModified.CloseModified, null); }
            catch (Exception) { go_out.WriteLine("파트 닫기 실패"); }
        }

        // 같은 경로의 파트가 이미 열려 있으면 닫기
        static void close_loaded_prt(string as_file)
        {
            foreach (BasePart lo_prt in go_session.Parts)
            {
                if (!string.Equals(lo_prt.FullPath, as_file, StringComparison.OrdinalIgnoreCase)) continue;
                set_close_prt(lo_prt as Part);
                go_out.WriteLine($"{as_file} 열려 있던 파트 닫음");
                return;
            }
        }

        // 원래 보던 파트를 다시 화면에 표시 (실행 중인 NX)
        static void set_display(BasePart ao_prt)
        {
            if (ao_prt == null) return;
            try
            {
                go_session.Parts.SetActiveDisplay(ao_prt, DisplayPartOption.AllowAdditional, PartDisplayPartWorkPartOption.UseLast, out PartLoadStatus lo_load);
                lo_load.Dispose();
            }
            catch (Exception) { go_out.WriteLine("원래 화면 복원 실패"); }
        }

        /// <summary>
        /// TDP 라이선스 확인 : 라이선스를 예약해 보고, 잡히면 true (작업 끝까지 잡아 둠)
        /// ※ NXOpen LicenseManager.Reserve 사용 — NX 2606 API 이름은 문서로 확인 못 함, 빌드 오류 시 알려주세요
        /// </summary>
        static bool chk_tdp_license()
        {
            try
            {
                go_session.LicenseManager.Reserve(gs_TDP_LICENSE, null);
                go_out.WriteLine($"TDP 라이선스({gs_TDP_LICENSE}) 확인됨");
                return true;
            }
            catch (Exception lo_ex)
            {
                go_out.WriteLine($"TDP 라이선스({gs_TDP_LICENSE})가 없거나 모두 사용 중입니다 : {lo_ex.Message}");
                return false;
            }
        }

        // TDP 라이선스 반납
        static void set_release_tdp_license()
        {
            try { go_session.LicenseManager.Release(gs_TDP_LICENSE, null); }
            catch (Exception) { }
        }

        /// <summary>
        /// 파트를 화면에 맞춤(Fit) → 현재 화면을 PNG 로 내보냄 → A0 크기(가로) PNG 로 만들어 as_png_file 에 저장. 성공하면 true
        ///   ※ 화면 캡처라 NX 화면이 있어야 함 (실행 중인 NX 에서 호출). 별도 세션(배치)에서는 false
        /// </summary>
        public static bool save_fit_png_a0(Part ao_prt, string as_png_file)
        {
            if (go_session == null) go_session = Session.GetSession();

            if (go_session.IsBatch)
            {
                go_out.WriteLine("화면이 없는 배치 모드라 PNG 를 만들 수 없습니다 (실행 중인 NX 에서 호출하세요)");
                return false;
            }

            string ls_tmp_file = Path.ChangeExtension(as_png_file, ".screen.png");   // 화면 캡처 임시 파일

            try
            {
                // 1) 파트를 화면에 띄우고 Fit
                if (go_session.Parts.Display != ao_prt) set_display(ao_prt);
                ao_prt.ModelingViews.WorkView.Fit();

                // 2) 현재 화면을 PNG 로 내보내기 (흰 배경)
                if (File.Exists(ls_tmp_file)) File.Delete(ls_tmp_file);
                UFSession.GetUFSession().Disp.CreateImage(ls_tmp_file, UFDisp.ImageFormat.Png, UFDisp.BackgroundColor.White);

                // 3) A0 크기 PNG 로 만들기
                make_a0_png(ls_tmp_file, as_png_file);
                go_out.WriteLine($"A0 PNG 생성 완료 {as_png_file}");
                return true;
            }
            catch (Exception lo_ex)
            {
                go_out.WriteLine($"A0 PNG 생성 실패: {lo_ex.Message}");
                return false;
            }
            finally
            {
                try { if (File.Exists(ls_tmp_file)) File.Delete(ls_tmp_file); } catch (Exception) { }   // 임시 파일 삭제
            }
        }

        /// <summary>
        /// 이미지를 A0 가로 크기(gi_A0_DPI 기준) 흰 바탕 가운데에, 비율을 유지한 채 여백 안에 꽉 차게 배치해서 PNG 로 저장
        /// </summary>
        static void make_a0_png(string as_src_file, string as_dst_file)
        {
            int li_w = (int)Math.Round(gd_A0_LONG_MM / 25.4 * gi_A0_DPI);    // 가로(px)
            int li_h = (int)Math.Round(gd_A0_SHORT_MM / 25.4 * gi_A0_DPI);   // 세로(px)
            int li_margin = (int)Math.Round(li_w * gd_A0_MARGIN);

            using (SD.Image lo_src = SD.Image.FromFile(as_src_file))
            using (SD.Bitmap lo_dst = new SD.Bitmap(li_w, li_h))
            using (SD.Graphics lo_g = SD.Graphics.FromImage(lo_dst))
            {
                lo_dst.SetResolution(gi_A0_DPI, gi_A0_DPI);   // 인쇄 시 A0 로 나오도록 dpi 정보 기록
                lo_g.Clear(SD.Color.White);
                lo_g.InterpolationMode = SD.Drawing2D.InterpolationMode.HighQualityBicubic;
                lo_g.SmoothingMode = SD.Drawing2D.SmoothingMode.HighQuality;

                // 여백 안에 비율 유지해서 최대 크기로
                double ld_scale = Math.Min((double)(li_w - 2 * li_margin) / lo_src.Width, (double)(li_h - 2 * li_margin) / lo_src.Height);
                int li_draw_w = (int)(lo_src.Width * ld_scale), li_draw_h = (int)(lo_src.Height * ld_scale);
                lo_g.DrawImage(lo_src, (li_w - li_draw_w) / 2, (li_h - li_draw_h) / 2, li_draw_w, li_draw_h);

                if (File.Exists(as_dst_file)) File.Delete(as_dst_file);
                lo_dst.Save(as_dst_file, SD.Imaging.ImageFormat.Png);
            }
        }

        /// <summary>
        /// PNG 를 A0 가로(1189 x 841 mm) 한 장짜리 PDF 로 저장. 성공하면 true
        ///   이미지는 비율을 유지한 채 페이지에 꽉 차게, 가운데 배치 (save_fit_png_a0 로 만든 PNG 는 이미 A0 비율이라 꽉 참)
        /// </summary>
        public static bool save_png_pdf_a0(string as_png_file, string as_pdf_file)
        {
            try
            {
                using (PdfDocument lo_doc = new PdfDocument())
                {
                    // A0 가로 페이지
                    PdfPage lo_page = lo_doc.AddPage();
                    lo_page.Width = XUnit.FromMillimeter(gd_A0_LONG_MM);
                    lo_page.Height = XUnit.FromMillimeter(gd_A0_SHORT_MM);

                    using (XGraphics lo_g = XGraphics.FromPdfPage(lo_page))
                    using (XImage lo_img = XImage.FromFile(as_png_file))
                    {
                        // 비율 유지해서 페이지에 꽉 차게
                        double ld_scale = Math.Min(lo_page.Width.Point / lo_img.PointWidth, lo_page.Height.Point / lo_img.PointHeight);
                        double ld_w = lo_img.PointWidth * ld_scale, ld_h = lo_img.PointHeight * ld_scale;
                        lo_g.DrawImage(lo_img, (lo_page.Width.Point - ld_w) / 2, (lo_page.Height.Point - ld_h) / 2, ld_w, ld_h);
                    }

                    if (File.Exists(as_pdf_file)) File.Delete(as_pdf_file);
                    lo_doc.Save(as_pdf_file);
                }

                go_out.WriteLine($"A0 PDF 생성 완료 {as_pdf_file}");
                return true;
            }
            catch (Exception lo_ex)
            {
                go_out.WriteLine($"A0 PDF 생성 실패: {lo_ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 3D PDF 의 3D 뷰 배경을 흰색으로 변경. 성공하면 true
        ///   PDF 안 3D 영역(Subtype /3D)의 처음 뷰(/3DV)와 뷰 목록(/3DD 의 /VA)마다 배경(/BG)을 흰색으로 넣음
        /// </summary>
        public static bool set_pdf3d_bg_white(string as_pdf_file)
        {
            try
            {
                int li_cnt = 0;   // 배경을 바꾼 뷰 개수

                using (PdfDocument lo_doc = PdfReader.Open(as_pdf_file, PdfDocumentOpenMode.Modify))
                {
                    foreach (PdfPage lo_page in lo_doc.Pages)
                    {
                        PdfArray lo_annots = get_pdf_obj(lo_page.Elements["/Annots"]) as PdfArray;
                        if (lo_annots == null) continue;

                        foreach (PdfItem lo_item in lo_annots.Elements)
                        {
                            PdfDictionary lo_annot = get_pdf_obj(lo_item) as PdfDictionary;
                            if (lo_annot == null || lo_annot.Elements.GetName("/Subtype") != "/3D") continue;   // 3D 영역만

                            li_cnt += set_view_bg(lo_doc, get_pdf_obj(lo_annot.Elements["/3DV"]) as PdfDictionary);   // 처음 보이는 뷰

                            // 3D 데이터에 들어 있는 뷰 목록 (NX 모델 뷰들)
                            PdfDictionary lo_3dd = get_pdf_obj(lo_annot.Elements["/3DD"]) as PdfDictionary;
                            PdfArray lo_views = lo_3dd == null ? null : get_pdf_obj(lo_3dd.Elements["/VA"]) as PdfArray;
                            if (lo_views == null) continue;

                            foreach (PdfItem lo_view in lo_views.Elements)
                                li_cnt += set_view_bg(lo_doc, get_pdf_obj(lo_view) as PdfDictionary);
                        }
                    }

                    if (li_cnt > 0) lo_doc.Save(as_pdf_file);
                }

                go_out.WriteLine(li_cnt > 0 ? $"3D 뷰 배경 흰색 변경 : {li_cnt}개 뷰" : "3D 뷰를 찾지 못해 배경을 바꾸지 않았습니다");
                return li_cnt > 0;
            }
            catch (Exception lo_ex)
            {
                go_out.WriteLine($"3D 뷰 배경 변경 실패: {lo_ex.Message}");
                return false;
            }
        }

        // 3D 뷰 하나에 흰색 배경(/BG) 넣기. 넣었으면 1
        static int set_view_bg(PdfDocument ao_doc, PdfDictionary ao_view)
        {
            if (ao_view == null) return 0;

            PdfDictionary lo_bg = new PdfDictionary(ao_doc);
            lo_bg.Elements.SetName("/Type", "/3DBG");
            lo_bg.Elements.SetName("/CS", "/DeviceRGB");
            lo_bg.Elements["/C"] = new PdfArray(ao_doc, new PdfReal(1), new PdfReal(1), new PdfReal(1));   // RGB 흰색
            ao_view.Elements["/BG"] = lo_bg;
            return 1;
        }

        // PDF 참조(n 0 R)면 실제 객체로 바꿔서 돌려줌
        static PdfItem get_pdf_obj(PdfItem ao_item)
        {
            PdfReference lo_ref = ao_item as PdfReference;
            return lo_ref != null ? lo_ref.Value : ao_item;
        }

        // 열린 파트 모두 닫기 (별도 세션 전용)
        static void set_close_all()
        {
            try { go_session.Parts.CloseAll(BasePart.CloseModified.CloseModified, null); }
            catch (Exception) { go_out.WriteLine("파트 닫기 실패"); }
        }
    }
}
