using System.Collections.Generic;
using System.Linq;

namespace NxUtil_MbomFlow.Core
{
    /// <summary>
    /// 외부 프로그램(NxUtil_MbomFlow.Close 등)에서 호출하는 열린 문서 조회 함수
    /// 실행 중인 NX 안의 DocWatch 에 파이프로 바로 물어봄 (파일 사용 안 함)
    /// ※ 이 클래스는 NXOpen 을 쓰지 않으므로 NX 밖에서 호출해도 NX 세션이 생기지 않음
    /// </summary>
    public static class DocCount
    {
        /// <summary>
        /// 열린 문서 개수 (확인 불가 시 -1 : DocWatch 미설치 또는 NX 응답 없음)
        /// </summary>
        public static int get_doc_count(int ai_pid)
        {
            List<string> ll_docs = get_doc_list(ai_pid);
            return ll_docs == null ? -1 : ll_docs.Count;
        }

        /// <summary>
        /// 열린 문서 경로 목록 (확인 불가 시 null)
        /// </summary>
        public static List<string> get_doc_list(int ai_pid)
        {
            List<string> ll_res = NxPipe.send_request(ai_pid, NxPipe.gs_REQ_DOC_COUNT);
            return ll_res?.Where(as_v => as_v.Trim() != "").ToList();   // 빈 줄 제외
        }
    }
}
