using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NXOpen;
using NXOpen.Assemblies;

namespace NxAsmBuild
{
    /// <summary>
    /// txt 의 [경로 / 행렬] 정보를 읽어 NX 어셈블리를 만드는 프로그램 (sepython2.py 의 NX 버전)
    /// 실행 : NxAsmBuild.exe &lt;ITEM_ID&gt; &lt;REV&gt; &lt;PATH&gt; &lt;NAME&gt;
    ///   읽는 파일 : &lt;PATH&gt;\&lt;ITEM_ID&gt;.txt
    ///   저장 파일 : &lt;PATH&gt;\&lt;ITEM_ID&gt;.prt
    /// txt 한 줄 형식 : 경로 [TAB] (사용 안 함) [TAB] 행렬 16개(공백 구분)
    /// </summary>
    public static class AsmBuilder
    {
        // ---------------- 설정값 ----------------
        const double gd_UNIT_SCALE = 1000.0;          // Solid Edge(m) -> NX(mm) 위치 배율
        const string gs_REF_SET = "Entire Part";      // 부품 삽입 시 참조 세트
        const string gs_ATTR_ID = "DB_PART_NO";       // 속성 : 품번 (SE: Document Number)
        const string gs_ATTR_REV = "DB_PART_REV";     // 속성 : 리비전 (SE: Revision)
        const string gs_ATTR_NAME = "DB_PART_NAME";   // 속성 : 이름 (SE: Project Name)

        static Session go_session;

        /// <summary>
        /// 본 작업 (Launcher 에서 호출). 반환값 : 0 = 성공, 1 = 실패, 9 = 인자 오류
        /// </summary>
        public static int run(string[] args)
        {
            // 인자 4개 확인
            if (args.Length < 4)
            {
                Console.WriteLine("사용법: NxAsmBuild.exe <ITEM_ID> <REV> <PATH> <NAME>");
                return 9;
            }

            string ls_id = args[0];
            string ls_rev = args[1];
            string ls_dir = args[2];
            string ls_name = args[3];
            string ls_open_file = Path.Combine(ls_dir, ls_id + ".txt");
            string ls_save_file = Path.Combine(ls_dir, ls_id + ".prt");

            go_session = Session.GetSession();

            // 1) txt 읽기 (빈 줄 제외)
            if (!File.Exists(ls_open_file))
            {
                Console.WriteLine($"{ls_open_file} 파일이 존재하지 않습니다.");
                return 1;
            }
            List<string> ll_lines = load_lines(ls_open_file);

            // 2) 이전 결과 파일 삭제
            if (File.Exists(ls_save_file))
            {
                File.Delete(ls_save_file);
                Console.WriteLine($"{ls_save_file} 이전 파일 삭제됨");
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
                Console.WriteLine($"저장 완료 {ls_save_file}");
            }
            catch (Exception lo_ex)
            {
                Console.WriteLine("에러: " + lo_ex.Message);
                Console.WriteLine(lo_ex.StackTrace);
                li_result = 1;
            }
            finally
            {
                // 6) 열린 파트 모두 닫기
                try
                {
                    go_session.Parts.CloseAll(BasePart.CloseModified.CloseModified, null);
                    Console.WriteLine("Assembly 닫힘");
                }
                catch (Exception)
                {
                    Console.WriteLine("Assembly 닫기 실패");
                }
            }

            return li_result;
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

            ls_path = get_nx_path(ll_parts[0].Trim());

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
        /// Solid Edge 확장자(.par/.psm/.asm)를 NX 확장자(.prt)로 변경
        /// </summary>
        static string get_nx_path(string ls_path)
        {
            string ls_ext = Path.GetExtension(ls_path).ToLower();
            if (ls_ext == ".par" || ls_ext == ".psm" || ls_ext == ".asm")
                return Path.ChangeExtension(ls_path, ".prt");

            return ls_path;
        }

        /// <summary>
        /// 부품을 행렬 위치로 삽입. 파일이 없으면 빈 파트(placeholder)를 만들어 삽입
        /// </summary>
        static Component add_component(Part lo_asm, string ls_path, double[] ll_m)
        {
            if (!File.Exists(ls_path))
            {
                if (Path.GetExtension(ls_path).ToLower() != ".prt")
                    throw new FileNotFoundException($"지원되지 않는 확장자: {ls_path}");

                // 같은 경로에 빈 파트 생성 (저장은 어셈블리 저장 시 함께)
                Directory.CreateDirectory(Path.GetDirectoryName(ls_path));
                make_new_part(ls_path);
                Console.WriteLine($"[missing] {ls_path} 파일없음 -> placeholder로 삽입");
            }
            else
            {
                Console.WriteLine($"[ok] {ls_path} 삽입");
            }

            get_nx_matrix(ll_m, out Point3d lo_pt, out Matrix3x3 lo_mx);

            Component lo_comp = lo_asm.ComponentAssembly.AddComponent(
                ls_path, gs_REF_SET, get_comp_name(ls_path), lo_pt, lo_mx, -1, out PartLoadStatus lo_load);
            lo_load.Dispose();

            return lo_comp;
        }

        /// <summary>
        /// Solid Edge 4x4 행렬(16개) -> NX 위치점 + 방향행렬
        /// SE 는 이동값이 12,13,14번(마지막 행), 단위 m
        /// 이동값이 3,7,11번(마지막 열)에 있는 형식이면 자동으로 전치해서 읽음
        /// </summary>
        static void get_nx_matrix(double[] ll_m, out Point3d lo_pt, out Matrix3x3 lo_mx)
        {
            double ld_row_t = Math.Abs(ll_m[12]) + Math.Abs(ll_m[13]) + Math.Abs(ll_m[14]);
            double ld_col_t = Math.Abs(ll_m[3]) + Math.Abs(ll_m[7]) + Math.Abs(ll_m[11]);
            bool lo_col = ld_row_t < 1e-12 && ld_col_t > 1e-12;   // 이동값이 마지막 열에 있는 형식

            // 위치점 (m -> mm)
            lo_pt = lo_col
                ? new Point3d(ll_m[3] * gd_UNIT_SCALE, ll_m[7] * gd_UNIT_SCALE, ll_m[11] * gd_UNIT_SCALE)
                : new Point3d(ll_m[12] * gd_UNIT_SCALE, ll_m[13] * gd_UNIT_SCALE, ll_m[14] * gd_UNIT_SCALE);

            // NX 방향행렬 : 각 행 = 부품의 X, Y, Z 축 방향
            lo_mx = new Matrix3x3();
            if (lo_col)
            {
                lo_mx.Xx = ll_m[0]; lo_mx.Xy = ll_m[4]; lo_mx.Xz = ll_m[8];
                lo_mx.Yx = ll_m[1]; lo_mx.Yy = ll_m[5]; lo_mx.Yz = ll_m[9];
                lo_mx.Zx = ll_m[2]; lo_mx.Zy = ll_m[6]; lo_mx.Zz = ll_m[10];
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
        /// 삽입된 컴포넌트의 실제 위치/방향을 4x4 형태로 출력 (SE 형식, 위치는 mm)
        /// </summary>
        static void print_position(string ls_label, Component lo_comp)
        {
            lo_comp.GetPosition(out Point3d lo_pt, out Matrix3x3 lo_mx);

            Console.WriteLine(ls_label);
            Console.WriteLine($"  {lo_mx.Xx,12:F6} {lo_mx.Xy,12:F6} {lo_mx.Xz,12:F6} {0,12:F6}");
            Console.WriteLine($"  {lo_mx.Yx,12:F6} {lo_mx.Yy,12:F6} {lo_mx.Yz,12:F6} {0,12:F6}");
            Console.WriteLine($"  {lo_mx.Zx,12:F6} {lo_mx.Zy,12:F6} {lo_mx.Zz,12:F6} {0,12:F6}");
            Console.WriteLine($"  {lo_pt.X,12:F6} {lo_pt.Y,12:F6} {lo_pt.Z,12:F6} {1,12:F6}");
        }
    }
}
