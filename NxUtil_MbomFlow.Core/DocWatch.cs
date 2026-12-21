using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using NXOpen;

namespace NxUtil_MbomFlow.Core
{
    /// <summary>
    /// [NX 안에서 실행 - 열린 문서 기록] NX 시작 시 자동으로 로드되어, 열린 파트 목록을 파일로 기록
    /// 기록 위치 : %TEMP%\NxUtil_MbomFlow\&lt;NX PID&gt;.txt  (한 줄에 파트 경로 하나, 없으면 빈 파일)
    /// 파트를 열기/새로 만들기/닫기 할 때마다 파일을 다시 씀 → 외부에서는 DocCount.get_doc_count() 로 조회
    /// 설치 : 이 dll 을 NX 의 startup 폴더에 복사 (예: %UGII_USER_DIR%\startup)
    /// </summary>
    public static class DocWatch
    {
        static Session go_session;
        static string gs_file;   // 기록 파일 경로

        /// <summary>
        /// NX 시작 시 자동 호출
        /// </summary>
        public static int Startup()
        {
            try
            {
                go_session = Session.GetSession();

                Directory.CreateDirectory(DocCount.gs_watch_dir);
                gs_file = DocCount.get_record_file(Process.GetCurrentProcess().Id);

                // 파트 열기/생성/닫기 이벤트 등록
                go_session.Parts.AddPartOpenedHandler(new PartCollection.OpenedHandler(on_part_opened));
                go_session.Parts.AddPartCreatedHandler(new PartCollection.CreatedHandler(on_part_created));
                go_session.Parts.AddPartClosedHandler(new PartCollection.ClosedHandler(on_part_closed));

                save_parts(null);   // 시작 시점 상태 기록 (보통 빈 파일)
            }
            catch (Exception lo_ex)
            {
                Console.WriteLine("NxDocWatch 시작 실패: " + lo_ex.Message);
            }
            return 0;
        }

        static void on_part_opened(BasePart lo_part) => save_parts(null);
        static void on_part_created(BasePart lo_part) => save_parts(null);
        static void on_part_closed(BasePart lo_part) => save_parts(lo_part);   // 닫히는 파트는 목록에서 제외

        /// <summary>
        /// 현재 열린 파트 목록을 파일로 저장 (lo_skip : 제외할 파트)
        /// </summary>
        static void save_parts(BasePart lo_skip)
        {
            try
            {
                List<string> ll_paths = new List<string>();

                foreach (BasePart lo_part in go_session.Parts)
                {
                    if (lo_skip != null && lo_part.Tag == lo_skip.Tag) continue;   // 닫히는 중인 파트 제외
                    ll_paths.Add(lo_part.FullPath);
                }

                File.WriteAllLines(gs_file, ll_paths);
            }
            catch (Exception)
            {
                // 기록 실패는 무시 (NX 작업에 영향 주지 않도록)
            }
        }

        // NX 종료 때까지 dll 유지
        public static int GetUnloadOption(string ls_dummy) => (int)Session.LibraryUnloadOption.AtTermination;

        // NX 종료 시 기록 파일 삭제
        public static void UnloadLibrary(string ls_dummy)
        {
            try { if (File.Exists(gs_file)) File.Delete(gs_file); } catch (Exception) { }
        }
    }
}
