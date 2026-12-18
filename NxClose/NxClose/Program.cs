using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace NxClose
{
    /// <summary>
    /// 실행 중인 NX(ugraf.exe)를 종료하는 프로그램
    ///   NxClose.exe 0 : 열린 문서를 확인(목록 출력)한 뒤 저장하지 않고 강제 종료
    ///   NxClose.exe 1 : 열린 문서가 있으면 건너뜀(skip), 없으면 종료
    ///   두 번째 인자 -d : NX 창 제목을 모두 출력 (확인용, 종료는 하지 않음)
    /// 종료 코드 : 0 = 종료함, 1 = 열린 문서가 있어 건너뜀, 2 = 실행 중인 NX 없음, 9 = 인자 오류
    /// </summary>
    internal static class Program
    {
        const int gi_EXIT_CLOSED = 0;   // NX 종료함
        const int gi_EXIT_SKIP = 1;     // 열린 문서가 있어 건너뜀
        const int gi_EXIT_NO_NX = 2;    // 실행 중인 NX 없음
        const int gi_EXIT_BAD_ARG = 9;  // 인자 오류

        const string gs_NX_PROC = "ugraf";  // NX 실행 파일 이름 (ugraf.exe)
        const int gi_WAIT_MS = 10000;       // 정상 종료 대기 시간(ms)

        // 창 제목에서 파트 파일 이름 찾기 (예: model1.prt)
        static readonly Regex go_prt_regex = new Regex(@"[\w\-.]+\.prt\b", RegexOptions.IgnoreCase);

        static int Main(string[] args)
        {
            string ls_mode = args.Length > 0 ? args[0].Trim() : "";   // 첫 번째 인자
            string ls_opt = args.Length > 1 ? args[1].Trim().ToLower() : "";   // 두 번째 인자

            // 0, 1 외의 값은 오류
            if (ls_mode != "0" && ls_mode != "1")
            {
                Console.WriteLine("사용법: NxClose.exe 0|1 [-d]");
                Console.WriteLine("  0  : 열린 문서를 저장하지 않고 NX 종료");
                Console.WriteLine("  1  : 열린 문서가 있으면 건너뜀, 없으면 NX 종료");
                Console.WriteLine("  -d : NX 창 제목 모두 출력 (확인용, 종료 안 함)");
                return gi_EXIT_BAD_ARG;
            }

            return set_nx_close(int.Parse(ls_mode), ls_opt == "-d");
        }

        /// <summary>
        /// 모드에 따라 실행 중인 모든 NX를 종료
        /// </summary>
        static int set_nx_close(int li_mode, bool lo_debug)
        {
            Process[] ll_procs = Process.GetProcessesByName(gs_NX_PROC);

            if (ll_procs.Length == 0)
            {
                Console.WriteLine("실행 중인 NX가 없습니다.");
                return gi_EXIT_NO_NX;
            }

            int li_result = gi_EXIT_CLOSED;

            foreach (Process lo_proc in ll_procs)
            {
                List<string> ll_titles = get_window_titles(lo_proc.Id);
                List<string> ll_docs = get_open_docs(ll_titles);

                if (lo_debug) print_titles(lo_proc, ll_titles);
                print_docs(lo_proc, ll_titles, ll_docs);

                if (lo_debug) continue;   // 확인용 실행이면 종료하지 않음

                if (li_mode == 0)
                {
                    // 모드 0 : 저장 여부를 묻지 않도록 프로세스를 바로 종료
                    set_kill(lo_proc);
                }
                else if (ll_titles.Count == 0 || ll_docs.Count > 0)
                {
                    // 모드 1 : 열린 문서가 있거나 창을 못 찾으면 안전하게 건너뜀
                    Console.WriteLine($"  -> 건너뜀 (PID {lo_proc.Id})");
                    li_result = gi_EXIT_SKIP;
                }
                else
                {
                    // 모드 1 : 열린 문서가 없으면 정상 종료
                    set_close(lo_proc);
                }
            }

            return li_result;
        }

        /// <summary>
        /// NX 프로세스의 모든 창 제목 (최상위 창 + 하위 창/탭)
        /// </summary>
        static List<string> get_window_titles(int li_pid)
        {
            List<string> ll_titles = new List<string>();

            EnumWindows((lo_hwnd, lo_param) =>
            {
                GetWindowThreadProcessId(lo_hwnd, out int li_win_pid);
                if (li_win_pid != li_pid) return true;   // 다른 프로그램 창은 건너뜀

                add_title(ll_titles, lo_hwnd);

                // 하위 창(탭, 패널 등) 제목도 수집
                EnumChildWindows(lo_hwnd, (lo_child, lo_p) => { add_title(ll_titles, lo_child); return true; }, IntPtr.Zero);
                return true;
            }, IntPtr.Zero);

            return ll_titles;
        }

        // 창 제목을 읽어 비어있지 않고 중복이 아니면 목록에 추가
        static void add_title(List<string> ll_titles, IntPtr lo_hwnd)
        {
            StringBuilder lo_sb = new StringBuilder(512);
            GetWindowText(lo_hwnd, lo_sb, lo_sb.Capacity);
            string ls_title = lo_sb.ToString().Trim();
            if (ls_title != "" && !ll_titles.Contains(ls_title)) ll_titles.Add(ls_title);
        }

        /// <summary>
        /// 창 제목들에서 .prt 파일 이름만 뽑아 열린 문서 목록으로 반환
        /// </summary>
        static List<string> get_open_docs(List<string> ll_titles)
        {
            List<string> ll_docs = new List<string>();

            foreach (string ls_title in ll_titles)
            {
                foreach (Match lo_match in go_prt_regex.Matches(ls_title))
                {
                    string ls_doc = lo_match.Value.Trim();
                    if (!ll_docs.Contains(ls_doc)) ll_docs.Add(ls_doc);   // 중복 제외
                }
            }

            return ll_docs;
        }

        /// <summary>
        /// 열린 문서 상태를 화면에 출력
        /// </summary>
        static void print_docs(Process lo_proc, List<string> ll_titles, List<string> ll_docs)
        {
            Console.WriteLine($"[NX PID {lo_proc.Id}] {lo_proc.MainWindowTitle}");

            if (ll_titles.Count == 0) Console.WriteLine("  열린 문서: 확인 불가 (NX 창을 찾지 못함)");
            else if (ll_docs.Count == 0) Console.WriteLine("  열린 문서: 없음");
            else foreach (string ls_doc in ll_docs) Console.WriteLine($"  열린 문서: {ls_doc}");
        }

        // 확인용 : 수집한 창 제목 모두 출력
        static void print_titles(Process lo_proc, List<string> ll_titles)
        {
            Console.WriteLine($"--- NX PID {lo_proc.Id} 창 제목 {ll_titles.Count}개 ---");
            foreach (string ls_title in ll_titles) Console.WriteLine("  " + ls_title);
        }

        /// <summary>
        /// 저장하지 않고 강제 종료
        /// </summary>
        static void set_kill(Process lo_proc)
        {
            try
            {
                lo_proc.Kill();
                lo_proc.WaitForExit(5000);
                Console.WriteLine($"  -> 저장하지 않고 종료했습니다. (PID {lo_proc.Id})");
            }
            catch (Exception lo_ex)
            {
                Console.WriteLine($"  -> 종료 실패: {lo_ex.Message}");
            }
        }

        /// <summary>
        /// 창 닫기로 정상 종료 시도 후, 대기 시간 안에 안 닫히면 강제 종료
        /// (열린 문서가 없을 때만 호출되므로 강제 종료해도 잃을 데이터가 없음)
        /// </summary>
        static void set_close(Process lo_proc)
        {
            try
            {
                lo_proc.CloseMainWindow();   // X 버튼 누른 것과 같음

                if (lo_proc.WaitForExit(gi_WAIT_MS))
                {
                    Console.WriteLine($"  -> 정상 종료했습니다. (PID {lo_proc.Id})");
                    return;
                }

                // 종료 확인 창 등으로 멈춰 있으면 강제 종료
                set_kill(lo_proc);
            }
            catch (Exception lo_ex)
            {
                Console.WriteLine($"  -> 종료 실패: {lo_ex.Message}");
            }
        }

        // ---------------- Windows API ----------------
        delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out int lpdwProcessId);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
    }
}
