using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;

namespace NxUtil_MbomFlow.Core
{
    /// <summary>
    /// [NX 밖에서 호출] 실행 중인 NX 안의 DocWatch 에 파이프로 요청을 보내고 응답을 받음
    ///   요청 : 한 줄 (명령 [TAB] 인자 ...)   예) "COUNT",  "MBOM\tA1234\tA\tD:\WORK\tSTOCKER",  "PDF3D\t..."
    ///   응답 : 여러 줄 (DocWatch 가 다 보내고 연결을 끊으면 끝)
    /// ※ NXOpen 을 쓰지 않으므로 NX 세션/라이선스를 잡지 않음
    /// </summary>
    public static class NxPipe
    {
        const int gi_TIMEOUT_MS = 2000;   // NX 연결 대기 시간(ms)

        // NX 프로세스(PID)별 파이프 이름
        public static string get_pipe_name(int li_pid) => "NxUtil_MbomFlow_" + li_pid;

        /// <summary>
        /// 요청 한 줄을 보내고 응답 줄 목록을 받음 (연결 실패 시 null)
        /// </summary>
        public static List<string> send_request(int li_pid, string ls_request)
        {
            try
            {
                using (NamedPipeClientStream lo_client = new NamedPipeClientStream(".", get_pipe_name(li_pid), PipeDirection.InOut))
                {
                    lo_client.Connect(gi_TIMEOUT_MS);   // NX 의 DocWatch 에 연결

                    // 요청 보내기
                    StreamWriter lo_writer = new StreamWriter(lo_client, new UTF8Encoding(false));
                    lo_writer.WriteLine(ls_request);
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
        /// ll_log : NX 쪽 실행 로그
        /// </summary>
        public static int run_mbom(int li_pid, string ls_id, string ls_rev, string ls_dir, string ls_name, out List<string> ll_log)
        {
            ll_log = new List<string>();

            List<string> ll_res = send_request(li_pid, string.Join("\t", "MBOM", ls_id, ls_rev, ls_dir, ls_name));
            if (ll_res == null || ll_res.Count == 0) return -1;   // 연결 실패

            // 첫 줄 = 결과 코드, 나머지 = 로그
            ll_log.AddRange(ll_res.GetRange(1, ll_res.Count - 1));
            return int.TryParse(ll_res[0], out int li_rc) ? li_rc : 1;
        }

        /// <summary>
        /// 실행 중인 NX 에서 업체코드별 3D PDF 생성 실행. 반환값 : 0 = 성공, 1 = 실패, -1 = NX 응답 없음
        /// ll_log : NX 쪽 실행 로그
        /// </summary>
        public static int run_pdf3d(int li_pid, string ls_id, string ls_rev, string ls_dir, string ls_main, string ls_wbs, string ls_status, string ls_template, out List<string> ll_log)
        {
            ll_log = new List<string>();

            List<string> ll_res = send_request(li_pid, string.Join("\t", "PDF3D", ls_id, ls_rev, ls_dir, ls_main, ls_wbs, ls_status, ls_template));
            if (ll_res == null || ll_res.Count == 0) return -1;   // 연결 실패

            // 첫 줄 = 결과 코드, 나머지 = 로그
            ll_log.AddRange(ll_res.GetRange(1, ll_res.Count - 1));
            return int.TryParse(ll_res[0], out int li_rc) ? li_rc : 1;
        }
    }
}
