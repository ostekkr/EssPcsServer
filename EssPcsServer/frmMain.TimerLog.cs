using System;
using System.Collections.Generic;

namespace EssPcsServer
{
    public partial class frmMain
    {
        //  타이머 함수별 마지막 예외 문구. 같은 예외가 100 ms·1 s 마다 반복되면 처음 한 번만 남긴다.
        private readonly Dictionary<string, string> m_lastTimerException = new Dictionary<string, string>();

        //  runEms 를 건너뛴 마지막 이유(같은 이유를 매초 로그에 남기지 않기 위함)
        private string m_strEmsSkipReason;

        /// <summary>타이머 경로의 예외를 예외 로그에 남긴다(같은 위치·같은 문구는 한 번만). 메시지 상자는 띄우지 않는다.</summary>
        private void logTimerException(string strWhere, Exception ex)
        {
            try
            {
                string strMsg = ex.GetType().Name + ": " + ex.Message;

                lock (m_lastTimerException)
                {
                    string strPrev;

                    if (m_lastTimerException.TryGetValue(strWhere, out strPrev) && strPrev == strMsg)
                    {
                        return;
                    }

                    m_lastTimerException[strWhere] = strMsg;
                }

                clsLog.addExceptionLog(strWhere + " : " + strMsg);
            }
            catch
            {
                //  로그 기록 자체가 실패해도 타이머는 계속 돈다
            }
        }
    }
}
