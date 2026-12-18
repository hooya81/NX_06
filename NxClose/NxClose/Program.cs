using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace NxClose
{
    /// <summary>
    /// 실행 중인 NX(ugraf.exe)를 종료하는 프로그램
    ///   NxClose.exe 0 : 열린 문서를 확인(목록 출력)한 뒤 저장하지 않고 강제 종료
    ///   NxClose.exe 1 : 열린 문서가 있으면 건너뜀(skip), 없으면 종료
    /// 열린 문서는 NX 안의 NxPartWatch.dll 이 기록한 %TEMP%\NxPartWatch\&lt;PID&gt;.txt 로 확인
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

        // NxPartWatch.dll 기록 폴더
        static readonly string gs_watch_dir = Path.Combine(Path.GetTempPath(), "NxPartWatch");

        static int Main(string[] args)
        {
            string ls_mode = args.Length > 0 ? args[0].Trim() : "";   // 첫 번째 인자

            // 0, 1 외의 값은 오류
            if (ls_mode != "0" && ls_mode != "1")
            {
                Console.WriteLine("사용법: NxClose.exe 0|1");
                Console.WriteLine("  0 : 열린 문서를 저장하지 않고 NX 종료");
                Console.WriteLine("  1 : 열린 문서가 있으면 건너뜀, 없으면 NX 종료");
                return gi_EXIT_BAD_ARG;
            }

            return set_nx_close(int.Parse(ls_mode));
        }

        /// <summary>
        /// 모드에 따라 실행 중인 모든 NX를 종료
        /// </summary>
        static int set_nx_close(int li_mode)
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
                List<string> ll_docs = get_open_docs(lo_proc.Id);   // null 이면 확인 불가
                print_docs(lo_proc, ll_docs);

                if (li_mode == 0)
                {
                    // 모드 0 : 저장 여부를 묻지 않도록 프로세스를 바로 종료
                    set_kill(lo_proc);
                }
                else if (ll_docs == null || ll_docs.Count > 0)
                {
                    // 모드 1 : 열린 문서가 있거나 확인이 안 되면 안전하게 건너뜀
                    Console.WriteLine($"  -> 건너뜀 (PID {lo_proc.Id})");
                    li_result = gi_EXIT_SKIP;
                }
                else
                {
                    // 모드 1 : 열린 문서가 없으면 정상 종료
                    set_close(lo_proc);
                }
            }

            del_old_files();   // 종료된 NX 의 기록 파일 정리
            return li_result;
        }

        /// <summary>
        /// NxPartWatch 기록 파일에서 열린 문서 목록 읽기 (파일이 없으면 null)
        /// </summary>
        static List<string> get_open_docs(int li_pid)
        {
            string ls_file = Path.Combine(gs_watch_dir, li_pid + ".txt");
            if (!File.Exists(ls_file)) return null;   // NxPartWatch 가 로드되지 않음

            try
            {
                return File.ReadAllLines(ls_file).Where(ls => ls.Trim() != "").ToList();   // 빈 줄 제외
            }
            catch (IOException)
            {
                return null;   // NX 가 쓰는 중이면 확인 불가로 처리
            }
        }

        /// <summary>
        /// 열린 문서 상태를 화면에 출력
        /// </summary>
        static void print_docs(Process lo_proc, List<string> ll_docs)
        {
            Console.WriteLine($"[NX PID {lo_proc.Id}]");

            if (ll_docs == null) Console.WriteLine("  열린 문서: 확인 불가 (NxPartWatch.dll 이 NX 에 로드되지 않음)");
            else if (ll_docs.Count == 0) Console.WriteLine("  열린 문서: 없음");
            else foreach (string ls_doc in ll_docs) Console.WriteLine($"  열린 문서: {ls_doc}");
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

        /// <summary>
        /// 이미 종료된 NX 의 기록 파일 삭제 (강제 종료 시 남는 파일 정리)
        /// </summary>
        static void del_old_files()
        {
            if (!Directory.Exists(gs_watch_dir)) return;

            HashSet<string> ll_alive = new HashSet<string>(Process.GetProcessesByName(gs_NX_PROC).Select(lo => lo.Id.ToString()));

            foreach (string ls_file in Directory.GetFiles(gs_watch_dir, "*.txt"))
            {
                if (ll_alive.Contains(Path.GetFileNameWithoutExtension(ls_file))) continue;   // 실행 중인 NX 파일은 유지
                try { File.Delete(ls_file); } catch (Exception) { }
            }
        }
    }
}
