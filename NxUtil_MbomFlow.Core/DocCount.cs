using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace NxUtil_MbomFlow.Core
{
    /// <summary>
    /// 외부 프로그램(NxUtil_MbomFlow.Close 등)에서 호출하는 열린 문서 조회 함수
    /// NX 안에 로드된 DocWatch 가 기록한 파일을 읽어서 돌려줌
    /// ※ 이 클래스는 NXOpen 을 쓰지 않으므로 NX 밖에서 호출해도 NX 세션이 생기지 않음
    /// </summary>
    public static class DocCount
    {
        // 기록 폴더 : %TEMP%\NxUtil_MbomFlow
        public static readonly string gs_watch_dir = Path.Combine(Path.GetTempPath(), "NxUtil_MbomFlow");

        // NX 프로세스(PID)별 기록 파일 경로
        public static string get_record_file(int li_pid) => Path.Combine(gs_watch_dir, li_pid + ".txt");

        /// <summary>
        /// 열린 문서 개수 (확인 불가 시 -1 : DocWatch 미로드 또는 파일 읽기 실패)
        /// </summary>
        public static int get_doc_count(int li_pid)
        {
            List<string> ll_docs = get_doc_list(li_pid);
            return ll_docs == null ? -1 : ll_docs.Count;
        }

        /// <summary>
        /// 열린 문서 경로 목록 (확인 불가 시 null)
        /// </summary>
        public static List<string> get_doc_list(int li_pid)
        {
            string ls_file = get_record_file(li_pid);
            if (!File.Exists(ls_file)) return null;   // DocWatch 가 로드되지 않음

            try
            {
                return File.ReadAllLines(ls_file).Where(ls => ls.Trim() != "").ToList();   // 빈 줄 제외
            }
            catch (IOException)
            {
                return null;   // NX 가 쓰는 중이면 확인 불가
            }
        }
    }
}
