using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using NxUtil_Pdf3dFlow.Core;

namespace NxUtil_Pdf3dFlow.Build
{
    /// <summary>
    /// 실행 진입점
    /// 인자 확인 → NX 설치 폴더(UGII_BASE_DIR)의 NXOpen dll 을 찾도록 설정 → Pdf3dBuilder.make_pdf3d 실행 (화면 없는 별도 NX 세션)
    /// 실행 : NxUtil_Pdf3dFlow.Build.exe &lt;ITEM_ID&gt; &lt;REV&gt; &lt;PATH&gt; &lt;MAINNAME&gt; &lt;WBSCODE&gt; &lt;STATUS&gt;
    /// </summary>
    internal static class Launcher
    {
        static string gs_managed_dir;   // %UGII_BASE_DIR%\NXBIN\managed

        static int Main(string[] args)
        {
            // 인자 6개 확인
            if (args.Length < 6)
            {
                Console.WriteLine("사용법: NxUtil_Pdf3dFlow.Build.exe <ITEM_ID> <REV> <PATH> <MAINNAME> <WBSCODE> <STATUS>");
                Console.WriteLine("  STATUS : rfq 또는 po");
                return 9;
            }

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
        static int run_build(string[] args) => Pdf3dBuilder.make_pdf3d(args[0], args[1], args[2], args[3], args[4], args[5]);

        // 못 찾은 dll 을 NXBIN\managed 에서 찾아 로드
        static Assembly on_assembly_resolve(object lo_sender, ResolveEventArgs lo_e)
        {
            string ls_file = Path.Combine(gs_managed_dir, new AssemblyName(lo_e.Name).Name + ".dll");
            return File.Exists(ls_file) ? Assembly.LoadFrom(ls_file) : null;
        }
    }
}
