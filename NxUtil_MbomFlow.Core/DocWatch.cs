using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using NXOpen;

namespace NxUtil_MbomFlow.Core
{
    /// <summary>
    /// [NX 안에서 실행] NX 시작 시 자동으로 로드되어 외부 요청을 파이프로 받아 처리
    ///   파이프 이름 : NxUtil_MbomFlow_&lt;NX PID&gt;
    ///   요청 이름은 NxPipe.gs_REQ_ 상수 (처리하는 클래스.함수 이름)
    ///   gs_REQ_DOC_COUNT  : 열린 파트 경로 목록 응답 (메모리에 들고 있던 목록)
    ///   gs_REQ_MAKE_MBOM  : 현재 NX 세션에서 MbomBuilder.make_mbom 실행 → 첫 줄 결과 코드 + 로그 응답
    ///   gs_REQ_MAKE_PDF3D : 현재 NX 세션에서 Pdf3dBuilder.make_pdf3d 실행 → 첫 줄 결과 코드 + 로그 응답
    /// 외부에서는 DocCount.get_doc_count(pid), NxPipe.run_mbom(pid, ...), NxPipe.run_pdf3d(pid, ...) 로 호출
    /// 설치 : 이 dll 을 NX 의 startup 폴더에 복사 (예: %UGII_USER_DIR%\startup)
    /// </summary>
    public static class DocWatch
    {
        static Session go_session;
        static Control go_ui;                                         // NX 메인 스레드로 작업을 넘기는 용도
        static volatile List<string> gl_docs = new List<string>();   // 현재 열린 파트 경로 목록
        static volatile bool go_stop;                                 // 파이프 대기 종료 신호
        static NamedPipeServerStream go_server;                       // 현재 대기 중인 파이프

        /// <summary>
        /// NX 시작 시 자동 호출 (NX 메인 스레드)
        /// </summary>
        public static int Startup()
        {
            try
            {
                go_session = Session.GetSession();

                // 메인 스레드에 보이지 않는 컨트롤 생성 → 파이프 스레드에서 Invoke 로 NXOpen 작업 전달
                go_ui = new Control();
                IntPtr lo_handle = go_ui.Handle;   // 핸들을 지금(메인 스레드) 만들어 둠

                // 파트 열기/생성/닫기 이벤트 등록 (NX 메인 스레드에서 호출됨)
                go_session.Parts.AddPartOpenedHandler(on_prt_opened);
                go_session.Parts.AddPartCreatedHandler(on_prt_created);
                go_session.Parts.AddPartClosedHandler(on_prt_closed);

                set_docs(null);   // 시작 시점 목록

                // 파이프 응답은 별도 스레드에서 (NX 작업을 막지 않도록)
                Thread lo_thread = new Thread(run_pipe_server) { IsBackground = true, Name = "NxUtil_MbomFlow pipe" };
                lo_thread.Start();
            }
            catch (Exception lo_ex)
            {
                Console.WriteLine("DocWatch 시작 실패: " + lo_ex.Message);
            }
            return 0;
        }

        static void on_prt_opened(BasePart ao_prt) => set_docs(null);
        static void on_prt_created(BasePart ao_prt) => set_docs(null);
        static void on_prt_closed(BasePart ao_prt) => set_docs(ao_prt);   // 닫히는 파트는 목록에서 제외

        /// <summary>
        /// 현재 열린 파트 목록을 메모리에 갱신 (ao_skip : 제외할 파트)
        /// </summary>
        static void set_docs(BasePart ao_skip)
        {
            try
            {
                List<string> ll_paths = new List<string>();

                foreach (BasePart lo_prt in go_session.Parts)
                {
                    if (ao_skip != null && lo_prt.Tag == ao_skip.Tag) continue;   // 닫히는 중인 파트 제외
                    ll_paths.Add(lo_prt.FullPath);
                }

                gl_docs = ll_paths;   // 목록을 통째로 교체 (읽는 쪽과 충돌 없음)
            }
            catch (Exception)
            {
                // 갱신 실패는 무시 (NX 작업에 영향 주지 않도록)
            }
        }

        /// <summary>
        /// 파이프 서버 : 요청 한 줄을 받아 처리하고 응답을 보낸 뒤 끊음 (NX 종료 때까지 반복)
        /// </summary>
        static void run_pipe_server()
        {
            string ls_name = NxPipe.get_pipe_name(Process.GetCurrentProcess().Id);

            while (!go_stop)
            {
                try
                {
                    using (NamedPipeServerStream lo_server = new NamedPipeServerStream(ls_name, PipeDirection.InOut, 1))
                    {
                        go_server = lo_server;
                        lo_server.WaitForConnection();   // 외부 연결 대기

                        StreamReader lo_reader = new StreamReader(lo_server, Encoding.UTF8);
                        StreamWriter lo_writer = new StreamWriter(lo_server, new UTF8Encoding(false));

                        string ls_request = lo_reader.ReadLine() ?? "";
                        foreach (string ls_line in get_response(ls_request)) lo_writer.WriteLine(ls_line);

                        lo_writer.Flush();
                        lo_server.WaitForPipeDrain();
                    }
                }
                catch (Exception)
                {
                    if (go_stop) break;   // 종료 중이면 빠져나감
                    Thread.Sleep(500);    // 그 외 오류는 잠시 후 다시 대기
                }
            }
        }

        /// <summary>
        /// 요청별 응답 만들기
        /// </summary>
        static List<string> get_response(string as_request)
        {
            string[] ll_args = as_request.Split('\t');

            switch (ll_args[0].Trim())   // 요청 이름은 대소문자까지 정확히 일치해야 함
            {
                case NxPipe.gs_REQ_DOC_COUNT:
                    return gl_docs;

                case NxPipe.gs_REQ_MAKE_MBOM:
                    // NXOpen 작업은 반드시 NX 메인 스레드에서 실행
                    return (List<string>)go_ui.Invoke(new Func<List<string>>(() => run_mbom(ll_args)));

                case NxPipe.gs_REQ_MAKE_PDF3D:
                    return (List<string>)go_ui.Invoke(new Func<List<string>>(() => run_pdf3d(ll_args)));

                default:
                    return new List<string> { "9", "알 수 없는 요청: " + as_request };
            }
        }

        /// <summary>
        /// [NX 메인 스레드] 현재 세션에서 MBOM 생성 → 첫 줄 결과 코드 + 로그
        /// </summary>
        static List<string> run_mbom(string[] al_args)
        {
            if (al_args.Length < 5) return new List<string> { "9", "make_mbom 인자 오류 (ITEM_ID, REV, PATH, NAME 필요)" };

            StringWriter lo_log = new StringWriter();
            int li_rc = MbomBuilder.make_mbom(al_args[1], al_args[2], al_args[3], al_args[4], lo_log, false);

            List<string> ll_res = new List<string> { li_rc.ToString() };
            ll_res.AddRange(lo_log.ToString().Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries));
            return ll_res;
        }

        /// <summary>
        /// [NX 메인 스레드] 현재 세션에서 업체코드별 3D PDF 생성 → 첫 줄 결과 코드 + 로그
        /// </summary>
        static List<string> run_pdf3d(string[] al_args)
        {
            if (al_args.Length < 8) return new List<string> { "9", "make_pdf3d 인자 오류 (ITEM_ID, REV, PATH, MAINNAME, WBSCODE, STATUS, TEMPLATE 필요)" };

            StringWriter lo_log = new StringWriter();
            int li_rc = Pdf3dBuilder.make_pdf3d(al_args[1], al_args[2], al_args[3], al_args[4], al_args[5], al_args[6], al_args[7], lo_log, false);

            List<string> ll_res = new List<string> { li_rc.ToString() };
            ll_res.AddRange(lo_log.ToString().Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries));
            return ll_res;
        }

        // NX 종료 때까지 dll 유지
        public static int GetUnloadOption(string as_dummy) => (int)Session.LibraryUnloadOption.AtTermination;

        // NX 종료 시 파이프 대기 중단
        public static void UnloadLibrary(string as_dummy)
        {
            go_stop = true;
            try { go_server?.Dispose(); } catch (Exception) { }
        }
    }
}
