using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using NxUtil_MbomFlow.Core;

namespace NxUtil_MbomFlow.Build
{
    /// <summary>
    /// 실행 진입점
    /// 인자 확인 → 실행 중인 NX 가 있으면 그 NX 에서 MBOM 생성 (NxPipe.run_mbom)
    ///          → 없으면 NXOpen dll 경로를 잡고 이 exe 안의 별도 NX 세션에서 MbomBuilder.make_mbom 실행
    /// 실행 : NxUtil_MbomFlow.Build.exe &lt;ITEM_ID&gt; &lt;REV&gt; &lt;PATH&gt; &lt;NAME&gt;
    /// </summary>
    internal static class Launcher
    {
        static string gs_managed_dir;   // %UGII_BASE_DIR%\NXBIN\managed

        static int Main(string[] al_args)
        {
            // 인자 4개 확인
            if (al_args.Length < 4)
            {
                Console.WriteLine("사용법: NxUtil_MbomFlow.Build.exe <ITEM_ID> <REV> <PATH> <NAME>");
                return 9;
            }

            // 1) 실행 중인 NX 가 있으면 그 NX 에서 실행
            int li_rc = run_in_running_nx(al_args);
            if (li_rc >= 0) return li_rc;

            // 2) 없으면 이 exe 안의 별도 NX 세션에서 실행
            Console.WriteLine("실행 중인 NX 응답 없음 -> 별도 NX 세션(화면 없음)으로 실행합니다.");

            string ls_base = Environment.GetEnvironmentVariable("UGII_BASE_DIR");
            if (string.IsNullOrEmpty(ls_base))
            {
                Console.WriteLine("UGII_BASE_DIR 환경변수가 없습니다. NX 설치 경로를 확인하세요.");
                return 8;
            }

            string ls_bin = Path.Combine(ls_base, "NXBIN");
            gs_managed_dir = Path.Combine(ls_bin, "managed");

            // NX 네이티브 dll 을 찾을 수 있게 PATH 맨 앞에 NXBIN 추가
            Environment.SetEnvironmentVariable("PATH", ls_bin + ";" + Environment.GetEnvironmentVariable("PATH"));

            // NXOpen*.dll 은 NXBIN\managed 에서 찾도록 등록
            AppDomain.CurrentDomain.AssemblyResolve += on_assembly_resolve;

            return run_build(al_args);
        }

        /// <summary>
        /// 실행 중인 NX 들에 차례로 MBOM 생성을 요청. 반환값 : 결과 코드, 응답한 NX 가 없으면 -1
        /// </summary>
        static int run_in_running_nx(string[] al_args)
        {
            foreach (Process lo_proc in Process.GetProcessesByName("ugraf"))
            {
                int li_rc = NxPipe.run_mbom(lo_proc.Id, al_args[0], al_args[1], al_args[2], al_args[3], out List<string> ll_log);
                if (li_rc < 0) continue;   // DocWatch 가 없는 NX 는 건너뜀

                Console.WriteLine($"실행 중인 NX (PID {lo_proc.Id}) 에서 MBOM 생성");
                foreach (string ls_line in ll_log) Console.WriteLine("  " + ls_line);
                return li_rc;
            }
            return -1;
        }

        // NXOpen 을 쓰는 코드는 별도 메서드로 분리 (위 등록 전에 NXOpen dll 이 로드되는 것 방지)
        [MethodImpl(MethodImplOptions.NoInlining)]
        static int run_build(string[] al_args) => MbomBuilder.make_mbom(al_args[0], al_args[1], al_args[2], al_args[3]);

        // 못 찾은 dll 을 NXBIN\managed 에서 찾아 로드
        static Assembly on_assembly_resolve(object ao_sender, ResolveEventArgs ao_e)
        {
            string ls_file = Path.Combine(gs_managed_dir, new AssemblyName(ao_e.Name).Name + ".dll");
            return File.Exists(ls_file) ? Assembly.LoadFrom(ls_file) : null;
        }
    }
}
