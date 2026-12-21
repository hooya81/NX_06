using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NXOpen;
using NXOpen.Assemblies;

namespace NxUtil_MbomFlow.Core
{
    /// <summary>
    /// txt 의 [경로 / 행렬] 정보를 읽어 NX 어셈블리(MBOM)를 만드는 함수
    /// 호출 : MbomBuilder.make_mbom(ITEM_ID, REV, PATH, NAME)  ← NxUtil_MbomFlow.Build.exe 등에서 호출
    ///   호출한 프로세스의 NX 세션에서 동작 (exe 에서 부르면 화면 없는 별도 세션, NX 안에서 부르면 현재 세션)
    ///   읽는 파일 : &lt;PATH&gt;\&lt;ITEM_ID&gt;.txt
    ///   저장 파일 : &lt;PATH&gt;\&lt;ITEM_ID&gt;.prt
    /// txt 한 줄 형식 : prt 경로 [TAB] (사용 안 함) [TAB] NX 행렬 16개(공백 구분, mm)
    /// </summary>
    public static class MbomBuilder
    {
        // ---------------- 설정값 ----------------
        const string gs_REF_SET = "Entire Part";      // 부품 삽입 시 참조 세트
        const string gs_ATTR_ID = "DB_PART_NO";       // 속성 : 품번
        const string gs_ATTR_REV = "DB_PART_REV";     // 속성 : 리비전
        const string gs_ATTR_NAME = "DB_PART_NAME";   // 속성 : 이름

        static Session go_session;
        static TextWriter go_out = Console.Out;   // 로그 출력 대상 (exe : 콘솔, NX 안 : 파이프 응답)

        /// <summary>
        /// 어셈블리 생성 (별도 세션용 : 콘솔 출력, 끝나면 모두 닫음). 반환값 : 0 = 성공, 1 = 실패
        /// </summary>
        public static int make_mbom(string ls_id, string ls_rev, string ls_dir, string ls_name)
            => make_mbom(ls_id, ls_rev, ls_dir, ls_name, Console.Out, true);

        /// <summary>
        /// 어셈블리 생성. 반환값 : 0 = 성공, 1 = 실패
        ///   lo_out   : 로그 출력 대상
        ///   lo_close : true = 끝나면 모든 파트 닫기 (별도 세션), false = 결과를 화면에 표시하고 다른 파트는 그대로 (실행 중인 NX)
        /// </summary>
        public static int make_mbom(string ls_id, string ls_rev, string ls_dir, string ls_name, TextWriter lo_out, bool lo_close)
        {
            go_out = lo_out;
            string ls_open_file = Path.Combine(ls_dir, ls_id + ".txt");
            string ls_save_file = Path.Combine(ls_dir, ls_id + ".prt");

            go_session = Session.GetSession();

            // 1) txt 읽기 (빈 줄 제외)
            if (!File.Exists(ls_open_file))
            {
                go_out.WriteLine($"{ls_open_file} 파일이 존재하지 않습니다.");
                return 1;
            }
            List<string> ll_lines = load_lines(ls_open_file);

            // 2) 이전 결과 파일 삭제 (실행 중인 NX 에 열려 있으면 먼저 닫음)
            close_loaded_part(ls_save_file);
            if (File.Exists(ls_save_file))
            {
                File.Delete(ls_save_file);
                go_out.WriteLine($"{ls_save_file} 이전 파일 삭제됨");
            }

            Part lo_asm = null;
            int li_result = 0;
            try
            {
                // 3) 새 어셈블리 파트 생성 + 속성 입력
                lo_asm = make_new_part(ls_save_file);
                set_attr(lo_asm, gs_ATTR_ID, ls_id);
                set_attr(lo_asm, gs_ATTR_REV, ls_rev);
                set_attr(lo_asm, gs_ATTR_NAME, ls_name);

                // 4) 줄마다 부품 삽입
                foreach (string ls_line in ll_lines)
                {
                    get_path_matrix(ls_line, out string ls_path, out double[] ll_m);
                    Component lo_comp = add_component(lo_asm, ls_path, ll_m);

                    // 확인용 : 실제 들어간 위치 출력
                    print_position(Path.GetFileName(ls_path), lo_comp);
                }

                // 5) 저장 (새로 만든 placeholder 부품도 함께 저장)
                PartSaveStatus lo_save = lo_asm.Save(BasePart.SaveComponents.True, BasePart.CloseAfterSave.False);
                lo_save.Dispose();
                go_out.WriteLine($"저장 완료 {ls_save_file}");
            }
            catch (Exception lo_ex)
            {
                go_out.WriteLine("에러: " + lo_ex.Message);
                go_out.WriteLine(lo_ex.StackTrace);
                li_result = 1;
            }
            finally
            {
                // 6) 마무리 : 별도 세션이면 모두 닫고, 실행 중인 NX 면 결과를 화면에 표시
                if (lo_close) set_close_all();
                else if (li_result == 0) set_display(lo_asm);
                else set_close_part(lo_asm);   // 실패한 어셈블리만 닫음 (사용자 파트는 그대로)
            }

            return li_result;
        }

        // 열린 파트 모두 닫기 (별도 세션 전용)
        static void set_close_all()
        {
            try
            {
                go_session.Parts.CloseAll(BasePart.CloseModified.CloseModified, null);
                go_out.WriteLine("Assembly 닫힘");
            }
            catch (Exception)
            {
                go_out.WriteLine("Assembly 닫기 실패");
            }
        }

        // 만든 어셈블리를 화면에 표시 (실행 중인 NX)
        static void set_display(Part lo_asm)
        {
            try
            {
                go_session.Parts.SetActiveDisplay(lo_asm, DisplayPartOption.AllowAdditional, PartDisplayPartWorkPartOption.UseLast, out PartLoadStatus lo_load);
                lo_load.Dispose();
                go_out.WriteLine("Assembly 화면 표시");
            }
            catch (Exception lo_ex)
            {
                go_out.WriteLine("Assembly 화면 표시 실패: " + lo_ex.Message);
            }
        }

        // 파트 하나만 닫기 (저장 안 함)
        static void set_close_part(Part lo_part)
        {
            try { lo_part?.Close(BasePart.CloseWholeTree.False, BasePart.CloseModified.CloseModified, null); }
            catch (Exception) { }
        }

        // 같은 경로의 파트가 이미 열려 있으면 닫기 (이전 결과 파일을 지우기 전에)
        static void close_loaded_part(string ls_file)
        {
            foreach (BasePart lo_part in go_session.Parts)
            {
                if (!string.Equals(lo_part.FullPath, ls_file, StringComparison.OrdinalIgnoreCase)) continue;
                set_close_part(lo_part as Part);
                go_out.WriteLine($"{ls_file} 열려 있던 파트 닫음");
                return;
            }
        }

        /// <summary>
        /// txt 에서 빈 줄을 뺀 줄 목록 읽기
        /// </summary>
        static List<string> load_lines(string ls_file)
        {
            List<string> ll_lines = new List<string>();
            foreach (string ls_line in File.ReadAllLines(ls_file, Encoding.UTF8))
                if (ls_line.Trim() != "") ll_lines.Add(ls_line);   // 빈 줄 제외
            return ll_lines;
        }

        /// <summary>
        /// 한 줄을 [경로, 행렬 16개] 로 분리
        /// </summary>
        static void get_path_matrix(string ls_line, out string ls_path, out double[] ll_m)
        {
            string[] ll_parts = ls_line.Trim().Split('\t');   // 탭 기준 분리
            if (ll_parts.Length < 3) throw new FormatException($"값이 3개여야 함: {ls_line}");

            ls_path = ll_parts[0].Trim();
            if (Path.GetExtension(ls_path).ToLower() != ".prt") throw new FormatException($"prt 파일만 사용 가능: {ls_line}");

            string[] ll_nums = ll_parts[2].Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (ll_nums.Length != 16) throw new FormatException($"행렬 요소가 정확히 16개여야 함: {ls_line}");

            ll_m = new double[16];
            for (int li_i = 0; li_i < 16; li_i++)
            {
                if (!double.TryParse(ll_nums[li_i], NumberStyles.Float, CultureInfo.InvariantCulture, out ll_m[li_i]))
                    throw new FormatException($"행렬 숫자 파싱 실패: {ls_line}");
            }
        }

        /// <summary>
        /// 부품을 행렬 위치로 삽입. 파일이 없으면 빈 파트(placeholder)를 만들어 삽입
        /// </summary>
        static Component add_component(Part lo_asm, string ls_path, double[] ll_m)
        {
            if (!File.Exists(ls_path))
            {
                // 같은 경로에 빈 파트 생성 (저장은 어셈블리 저장 시 함께)
                Directory.CreateDirectory(Path.GetDirectoryName(ls_path));
                make_new_part(ls_path);
                go_out.WriteLine($"[missing] {ls_path} 파일없음 -> placeholder로 삽입");
            }
            else
            {
                go_out.WriteLine($"[ok] {ls_path} 삽입");
            }

            get_nx_matrix(ll_m, out Point3d lo_pt, out Matrix3x3 lo_mx);

            Component lo_comp = lo_asm.ComponentAssembly.AddComponent(
                ls_path, gs_REF_SET, get_comp_name(ls_path), lo_pt, lo_mx, -1, out PartLoadStatus lo_load);
            lo_load.Dispose();

            return lo_comp;
        }

        /// <summary>
        /// NX 4x4 행렬(16개, mm) -> NX 위치점 + 방향행렬 (변환 없이 그대로 사용)
        ///   0~2 : X축 (Xx Xy Xz),  4~6 : Y축 (Yx Yy Yz),  8~10 : Z축 (Zx Zy Zz)
        ///   위치 : 12,13,14번 (마지막 행)  또는  3,7,11번 (마지막 열) — 값이 있는 쪽을 자동 선택
        /// </summary>
        static void get_nx_matrix(double[] ll_m, out Point3d lo_pt, out Matrix3x3 lo_mx)
        {
            double ld_row_t = Math.Abs(ll_m[12]) + Math.Abs(ll_m[13]) + Math.Abs(ll_m[14]);
            double ld_col_t = Math.Abs(ll_m[3]) + Math.Abs(ll_m[7]) + Math.Abs(ll_m[11]);

            // 위치점 : 마지막 행에 값이 없고 마지막 열에 있으면 마지막 열 사용
            lo_pt = (ld_row_t < 1e-12 && ld_col_t > 1e-12)
                ? new Point3d(ll_m[3], ll_m[7], ll_m[11])
                : new Point3d(ll_m[12], ll_m[13], ll_m[14]);

            // 방향행렬 : 각 행 = 부품의 X, Y, Z 축 방향
            lo_mx = new Matrix3x3
            {
                Xx = ll_m[0], Xy = ll_m[1], Xz = ll_m[2],
                Yx = ll_m[4], Yy = ll_m[5], Yz = ll_m[6],
                Zx = ll_m[8], Zy = ll_m[9], Zz = ll_m[10]
            };
        }
            else
            {
                lo_mx.Xx = ll_m[0]; lo_mx.Xy = ll_m[1]; lo_mx.Xz = ll_m[2];
                lo_mx.Yx = ll_m[4]; lo_mx.Yy = ll_m[5]; lo_mx.Yz = ll_m[6];
                lo_mx.Zx = ll_m[8]; lo_mx.Zy = ll_m[9]; lo_mx.Zz = ll_m[10];
            }
        }

        // 컴포넌트 이름 : 파일 이름(확장자 제외)
        static string get_comp_name(string ls_path) => Path.GetFileNameWithoutExtension(ls_path).ToUpper();

        /// <summary>
        /// 빈 mm 파트 생성 (Blank 템플릿 사용, 템플릿 파일 필요 없음)
        /// </summary>
        static Part make_new_part(string ls_file)
        {
            FileNew lo_new = go_session.Parts.FileNew();
            lo_new.TemplateFileName = "Blank";
            lo_new.UseBlankTemplate = true;
            lo_new.ApplicationName = "GatewayTemplate";
            lo_new.Units = Part.Units.Millimeters;
            lo_new.TemplateType = FileNewTemplateType.Item;
            lo_new.NewFileName = ls_file;
            lo_new.MakeDisplayedPart = false;

            Part lo_part = (Part)lo_new.Commit();
            lo_new.Destroy();
            return lo_part;
        }

        // 파트 문자열 속성 입력
        static void set_attr(Part lo_part, string ls_title, string ls_value)
            => lo_part.SetUserAttribute(ls_title, -1, ls_value, Update.Option.Now);

        /// <summary>
        /// 삽입된 컴포넌트의 실제 위치/방향을 4x4 형태로 출력 (입력과 같은 형식, 위치는 mm)
        /// </summary>
        static void print_position(string ls_label, Component lo_comp)
        {
            lo_comp.GetPosition(out Point3d lo_pt, out Matrix3x3 lo_mx);

            go_out.WriteLine(ls_label);
            go_out.WriteLine($"  {lo_mx.Xx,12:F6} {lo_mx.Xy,12:F6} {lo_mx.Xz,12:F6} {0,12:F6}");
            go_out.WriteLine($"  {lo_mx.Yx,12:F6} {lo_mx.Yy,12:F6} {lo_mx.Yz,12:F6} {0,12:F6}");
            go_out.WriteLine($"  {lo_mx.Zx,12:F6} {lo_mx.Zy,12:F6} {lo_mx.Zz,12:F6} {0,12:F6}");
            go_out.WriteLine($"  {lo_pt.X,12:F6} {lo_pt.Y,12:F6} {lo_pt.Z,12:F6} {1,12:F6}");
        }
    }
}
