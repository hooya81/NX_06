using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NxAsmBuild
{
    /// <summary>
    /// 실행 진입점
    /// NX 설치 폴더(UGII_BASE_DIR)의 NXOpen dll 을 찾도록 설정한 뒤 AsmBuilder 실행
    /// → run_managed.exe 없이 exe 단독으로 실행 가능
    /// </summary>
    internal static class Launcher
    {
        static string gs_managed_dir;   // %UGII_BASE_DIR%\NXBIN\managed

        static int Main(string[] args)
        {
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

            return run_build(args);
        }

        // NXOpen 을 쓰는 코드는 별도 메서드로 분리 (위 등록 전에 NXOpen dll 이 로드되는 것 방지)
        [MethodImpl(MethodImplOptions.NoInlining)]
        static int run_build(string[] args) => AsmBuilder.run(args);

        // 못 찾은 dll 을 NXBIN\managed 에서 찾아 로드
        static Assembly on_assembly_resolve(object lo_sender, ResolveEventArgs lo_e)
        {
            string ls_file = Path.Combine(gs_managed_dir, new AssemblyName(lo_e.Name).Name + ".dll");
            return File.Exists(ls_file) ? Assembly.LoadFrom(ls_file) : null;
        }
    }
}
