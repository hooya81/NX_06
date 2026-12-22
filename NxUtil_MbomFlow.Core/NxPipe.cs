using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;

namespace NxUtil_MbomFlow.Core
{
    /// <summary>
    /// [NX 밖에서 호출] 실행 중인 NX 안의 DocWatch 에 파이프로 요청을 보내고 응답을 받음
    ///   요청 : 한 줄 (요청 이름 [TAB] 인자 ...)   요청 이름은 아래 gs_REQ_ 상수 (처리하는 클래스.함수 이름)
    ///   응답 : 여러 줄 (DocWatch 가 다 보내고 연결을 끊으면 끝)
    /// ※ NXOpen 을 쓰지 않으므로 NX 세션/라이선스를 잡지 않음
    /// </summary>
    public static class NxPipe
    {
        const int gi_TIMEOUT_MS = 2000;   // NX 연결 대기 시간(ms)

        // 요청 이름 : 처리하는 클래스.함수 이름으로 유니크하게 (보내는 쪽 NxPipe/DocCount, 받는 쪽 DocWatch 가 같이 사용)
        public const string gs_REQ_DOC_COUNT = "NxUtil_MbomFlow.DocCount.get_doc_count";   // 열린 문서 목록
        public const string gs_REQ_MAKE_MBOM = "NxUtil_MbomFlow.MbomBuilder.make_mbom";    // MBOM 생성
        public const string gs_REQ_MAKE_PDF3D = "NxUtil_MbomFlow.Pdf3dBuilder.make_pdf3d"; // 3D PDF 생성

        // NX 프로세스(PID)별 파이프 이름
        public static string get_pipe_name(int ai_pid) => "NxUtil_MbomFlow_" + ai_pid;

        /// <summary>
        /// 요청 한 줄을 보내고 응답 줄 목록을 받음 (연결 실패 시 null)
        /// </summary>
        public static List<string> send_request(int ai_pid, string as_request)
        {
            try
            {
                using (NamedPipeClientStream lo_client = new NamedPipeClientStream(".", get_pipe_name(ai_pid), PipeDirection.InOut))
                {
                    lo_client.Connect(gi_TIMEOUT_MS);   // NX 의 DocWatch 에 연결

                    // 요청 보내기
                    StreamWriter lo_writer = new StreamWriter(lo_client, new UTF8Encoding(false));
                    lo_writer.WriteLine(as_request);
                    lo_writer.Flush();

                    // 응답 받기 (NX 가 연결을 끊을 때까지)
                    List<string> ll_lines = new List<string>();
                    StreamReader lo_reader = new StreamReader(lo_client, Encoding.UTF8);
                    string ls_line;
                    while ((ls_line = lo_reader.ReadLine()) != null) ll_lines.Add(ls_line);

                    return ll_lines;
                }
            }
            catch (Exception)
            {
                return null;   // 시간 초과(DocWatch 미설치 등) 또는 통신 오류
            }
        }

        /// <summary>
        /// 실행 중인 NX 에서 MBOM 생성 실행. 반환값 : 0 = 성공, 1 = 실패, -1 = NX 응답 없음
        /// al_log : NX 쪽 실행 로그
        /// </summary>
        public static int run_mbom(int ai_pid, string as_id, string as_rev, string as_dir, string as_name, out List<string> al_log)
        {
            al_log = new List<string>();

            List<string> ll_res = send_request(ai_pid, string.Join("\t", gs_REQ_MAKE_MBOM, as_id, as_rev, as_dir, as_name));
            if (ll_res == null || ll_res.Count == 0) return -1;   // 연결 실패

            // 첫 줄 = 결과 코드, 나머지 = 로그
            al_log.AddRange(ll_res.GetRange(1, ll_res.Count - 1));
            return int.TryParse(ll_res[0], out int li_rc) ? li_rc : 1;
        }

        /// <summary>
        /// 실행 중인 NX 에서 업체코드별 3D PDF 생성 실행. 반환값 : 0 = 성공, 1 = 실패, -1 = NX 응답 없음
        /// al_log : NX 쪽 실행 로그
        /// </summary>
        public static int run_pdf3d(int ai_pid, string as_id, string as_rev, string as_dir, string as_main, string as_wbs, string as_status, string as_template, out List<string> al_log)
        {
            al_log = new List<string>();

            List<string> ll_res = send_request(ai_pid, string.Join("\t", gs_REQ_MAKE_PDF3D, as_id, as_rev, as_dir, as_main, as_wbs, as_status, as_template));
            if (ll_res == null || ll_res.Count == 0) return -1;   // 연결 실패

            // 첫 줄 = 결과 코드, 나머지 = 로그
            al_log.AddRange(ll_res.GetRange(1, ll_res.Count - 1));
            return int.TryParse(ll_res[0], out int li_rc) ? li_rc : 1;
        }
    }
}
