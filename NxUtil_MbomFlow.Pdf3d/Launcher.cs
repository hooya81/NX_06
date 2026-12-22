using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using NxUtil_MbomFlow.Core;

namespace NxUtil_MbomFlow.Pdf3d
{
    /// <summary>
    /// 실행 진입점
    /// 인자 확인 → 실행 중인 NX 가 있으면 그 NX 에서 3D PDF 생성 (NxPipe.run_pdf3d)
    ///          → 없으면 NXOpen dll 경로를 잡고 이 exe 안의 별도 NX 세션에서 Pdf3dBuilder.make_pdf3d 실행
    /// 실행 : NxUtil_MbomFlow.Pdf3d.exe &lt;ITEM_ID&gt; &lt;REV&gt; &lt;PATH&gt; &lt;MAINNAME&gt; &lt;WBSCODE&gt; &lt;STATUS&gt; [TEMPLATE]
    ///   TEMPLATE 생략 시 exe 폴더의 Master_3DPDF_A0.prt
    /// </summary>
    internal static class Launcher
    {
        static string gs_managed_dir;   // %UGII_BASE_DIR%\NXBIN\managed
        const string gs_TEMPLATE_NAME = "Master_3DPDF_A0.prt";   // 템플릿 인자가 없을 때 exe 폴더에서 찾을 파일 이름
        static string gs_template;      // 3D PDF 템플릿 전체 경로

        static int Main(string[] al_args)
        {
            // 인자 6개 확인
            if (al_args.Length < 6)
            {
                Console.WriteLine("사용법: NxUtil_MbomFlow.Pdf3d.exe <ITEM_ID> <REV> <PATH> <MAINNAME> <WBSCODE> <STATUS>");
                Console.WriteLine("  STATUS : rfq 또는 po");
                return 9;
            }

            // 템플릿 : 7번째 인자, 없으면 exe(=bat) 폴더의 기본 템플릿
            gs_template = al_args.Length > 6 ? al_args[6] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, gs_TEMPLATE_NAME);
            Console.WriteLine($"3D PDF 템플릿 : {gs_template}");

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
        /// 실행 중인 NX 들에 차례로 3D PDF 생성을 요청. 반환값 : 결과 코드, 응답한 NX 가 없으면 -1
        /// </summary>
        static int run_in_running_nx(string[] al_args)
        {
            foreach (Process lo_proc in Process.GetProcessesByName("ugraf"))
            {
                int li_rc = NxPipe.run_pdf3d(lo_proc.Id, al_args[0], al_args[1], al_args[2], al_args[3], al_args[4], al_args[5], gs_template, out List<string> ll_log);
                if (li_rc < 0) continue;   // DocWatch 가 없는 NX 는 건너뜀

                Console.WriteLine($"실행 중인 NX (PID {lo_proc.Id}) 에서 3D PDF 생성");
                foreach (string ls_line in ll_log) Console.WriteLine("  " + ls_line);
                return li_rc;
            }
            return -1;
        }

        // NXOpen 을 쓰는 코드는 별도 메서드로 분리 (위 등록 전에 NXOpen dll 이 로드되는 것 방지)
        [MethodImpl(MethodImplOptions.NoInlining)]
        static int run_build(string[] al_args) => Pdf3dBuilder.make_pdf3d(al_args[0], al_args[1], al_args[2], al_args[3], al_args[4], al_args[5], gs_template);

        // 못 찾은 dll 을 NXBIN\managed 에서 찾아 로드
        static Assembly on_assembly_resolve(object ao_sender, ResolveEventArgs ao_e)
        {
            string ls_file = Path.Combine(gs_managed_dir, new AssemblyName(ao_e.Name).Name + ".dll");
            return File.Exists(ls_file) ? Assembly.LoadFrom(ls_file) : null;
        }
    }
}
