﻿using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;

namespace NxUtil_MbomFlow.Core
{
    /// <summary>
    /// 외부 프로그램(NxUtil_MbomFlow.Close 등)에서 호출하는 열린 문서 조회 함수
    /// 실행 중인 NX 안의 DocWatch 에 파이프로 바로 물어봄 (파일 사용 안 함)
    /// ※ 이 클래스는 NXOpen 을 쓰지 않으므로 NX 밖에서 호출해도 NX 세션이 생기지 않음
    /// </summary>
    public static class DocCount
    {
        const int gi_TIMEOUT_MS = 2000;   // NX 응답 대기 시간(ms)

        // NX 프로세스(PID)별 파이프 이름
        public static string get_pipe_name(int li_pid) => "NxUtil_MbomFlow_" + li_pid;

        /// <summary>
        /// 열린 문서 개수 (확인 불가 시 -1 : DocWatch 미설치 또는 NX 응답 없음)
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
            try
            {
                using (NamedPipeClientStream lo_client = new NamedPipeClientStream(".", get_pipe_name(li_pid), PipeDirection.In))
                {
                    lo_client.Connect(gi_TIMEOUT_MS);   // NX 의 DocWatch 에 연결

                    List<string> ll_docs = new List<string>();
                    StreamReader lo_reader = new StreamReader(lo_client, Encoding.UTF8);
                    string ls_line;

                    while ((ls_line = lo_reader.ReadLine()) != null)
                        if (ls_line.Trim() != "") ll_docs.Add(ls_line);   // 빈 줄 제외

                    return ll_docs;
                }
            }
            catch (Exception)
            {
                return null;   // 시간 초과(DocWatch 미설치 등) 또는 통신 오류
            }
        }
    }
}
