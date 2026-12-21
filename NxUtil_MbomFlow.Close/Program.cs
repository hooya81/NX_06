using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NxUtil_MbomFlow.Core;

namespace NxUtil_MbomFlow.Close
{
    /// <summary>
    /// 실행 중인 NX(ugraf.exe)를 종료하는 프로그램
    ///   NxUtil_MbomFlow.Close.exe 0 : 열린 문서를 확인(목록 출력)한 뒤 저장하지 않고 강제 종료
    ///   NxUtil_MbomFlow.Close.exe 1 : 열린 문서가 있으면 건너뜀(skip), 없으면 종료
    /// 열린 문서는 NxUtil_MbomFlow.Core.dll 의 DocCount.get_doc_count() 로 확인 (NX 에도 같은 dll 이 로드되어 있어야 함)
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

        static int Main(string[] args)
        {
            string ls_mode = args.Length > 0 ? args[0].Trim() : "";   // 첫 번째 인자

            // 0, 1 외의 값은 오류
            if (ls_mode != "0" && ls_mode != "1")
            {
                Console.WriteLine("사용법: NxUtil_MbomFlow.Close.exe 0|1");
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
                int li_count = DocCount.get_doc_count(lo_proc.Id);   // 열린 문서 수 (-1 : 확인 불가)
                print_docs(lo_proc, li_count);

                if (li_mode == 0)
                {
                    // 모드 0 : 저장 여부를 묻지 않도록 프로세스를 바로 종료
                    set_kill(lo_proc);
                }
                else if (li_count != 0)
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
        /// 열린 문서 상태를 화면에 출력
        /// </summary>
        static void print_docs(Process lo_proc, int li_count)
        {
            Console.WriteLine($"[NX PID {lo_proc.Id}] 열린 문서 수: {(li_count < 0 ? "확인 불가 (NxUtil_MbomFlow.Core.dll 이 NX 에 로드되지 않음)" : li_count.ToString())}");
            if (li_count <= 0) return;

            foreach (string ls_doc in DocCount.get_doc_list(lo_proc.Id) ?? new List<string>()) Console.WriteLine($"  {ls_doc}");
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
            if (!Directory.Exists(DocCount.gs_watch_dir)) return;

            HashSet<string> ll_alive = new HashSet<string>(Process.GetProcessesByName(gs_NX_PROC).Select(lo => lo.Id.ToString()));

            foreach (string ls_file in Directory.GetFiles(DocCount.gs_watch_dir, "*.txt"))
            {
                if (ll_alive.Contains(Path.GetFileNameWithoutExtension(ls_file))) continue;   // 실행 중인 NX 파일은 유지
                try { File.Delete(ls_file); } catch (Exception) { }
            }
        }
    }
}
