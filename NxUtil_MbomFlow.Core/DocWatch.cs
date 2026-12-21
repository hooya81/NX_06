﻿using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using NXOpen;

namespace NxUtil_MbomFlow.Core
{
    /// <summary>
    /// [NX 안에서 실행] NX 시작 시 자동으로 로드되어 열린 파트 목록을 메모리에 들고 있다가,
    /// 외부 프로그램이 파이프로 물어보면 바로 답해 줌 (파일 기록 없음)
    ///   파이프 이름 : NxUtil_MbomFlow_&lt;NX PID&gt;
    ///   응답 형식 : 한 줄에 파트 경로 하나 (열린 파트가 없으면 빈 응답)
    /// 외부에서는 DocCount.get_doc_count(pid) 로 조회
    /// 설치 : 이 dll 을 NX 의 startup 폴더에 복사 (예: %UGII_USER_DIR%\startup)
    /// </summary>
    public static class DocWatch
    {
        static Session go_session;
        static volatile List<string> gl_docs = new List<string>();   // 현재 열린 파트 경로 목록
        static volatile bool go_stop;                                 // 파이프 대기 종료 신호
        static NamedPipeServerStream go_server;                       // 현재 대기 중인 파이프

        /// <summary>
        /// NX 시작 시 자동 호출
        /// </summary>
        public static int Startup()
        {
            try
            {
                go_session = Session.GetSession();

                // 파트 열기/생성/닫기 이벤트 등록 (NX 메인 스레드에서 호출됨)
                go_session.Parts.AddPartOpenedHandler(new PartCollection.OpenedHandler(on_part_opened));
                go_session.Parts.AddPartCreatedHandler(new PartCollection.CreatedHandler(on_part_created));
                go_session.Parts.AddPartClosedHandler(new PartCollection.ClosedHandler(on_part_closed));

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

        static void on_part_opened(BasePart lo_part) => set_docs(null);
        static void on_part_created(BasePart lo_part) => set_docs(null);
        static void on_part_closed(BasePart lo_part) => set_docs(lo_part);   // 닫히는 파트는 목록에서 제외

        /// <summary>
        /// 현재 열린 파트 목록을 메모리에 갱신 (lo_skip : 제외할 파트)
        /// NXOpen 은 이벤트(메인 스레드)에서만 호출하고, 파이프 스레드는 이 목록만 읽음
        /// </summary>
        static void set_docs(BasePart lo_skip)
        {
            try
            {
                List<string> ll_paths = new List<string>();

                foreach (BasePart lo_part in go_session.Parts)
                {
                    if (lo_skip != null && lo_part.Tag == lo_skip.Tag) continue;   // 닫히는 중인 파트 제외
                    ll_paths.Add(lo_part.FullPath);
                }

                gl_docs = ll_paths;   // 목록을 통째로 교체 (읽는 쪽과 충돌 없음)
            }
            catch (Exception)
            {
                // 갱신 실패는 무시 (NX 작업에 영향 주지 않도록)
            }
        }

        /// <summary>
        /// 파이프 서버 : 외부에서 연결하면 열린 파트 목록을 보내고 끊음 (NX 종료 때까지 반복)
        /// </summary>
        static void run_pipe_server()
        {
            string ls_name = DocCount.get_pipe_name(Process.GetCurrentProcess().Id);

            while (!go_stop)
            {
                try
                {
                    using (NamedPipeServerStream lo_server = new NamedPipeServerStream(ls_name, PipeDirection.Out, 1))
                    {
                        go_server = lo_server;
                        lo_server.WaitForConnection();   // 외부 연결 대기

                        // 목록 전송 후 연결 종료
                        StreamWriter lo_writer = new StreamWriter(lo_server, new UTF8Encoding(false));
                        foreach (string ls_doc in gl_docs) lo_writer.WriteLine(ls_doc);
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

        // NX 종료 때까지 dll 유지
        public static int GetUnloadOption(string ls_dummy) => (int)Session.LibraryUnloadOption.AtTermination;

        // NX 종료 시 파이프 대기 중단
        public static void UnloadLibrary(string ls_dummy)
        {
            go_stop = true;
            try { go_server?.Dispose(); } catch (Exception) { }
        }
    }
}
