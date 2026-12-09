using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Net.Sockets;
using System.Diagnostics;
using System.ServiceModel;
using System.Runtime.Serialization;
using EssPcsService;

namespace EssPcsServer
{
    public partial class clsUdpClient
    {
        UInt16 m_nUdpTxCount = 0;
        public UInt32 m_nUdpRxCount = 0;
        bool m_bUdpStartReceive = false;
        Int32 i;

        private void _ClientThreadFunc()
        {
            m_bUdpStartReceive = false;
            m_bRun = true;

            while (m_bRun)
            {
                try
                {
                    System.Threading.Thread.Sleep(1);
                    
                    if (m_udpClient != null)
                    {
                        if (!m_bUdpStartReceive)
                        {
                            //...clsLog.addTcpSocketLog("m_bUdpStartReceive");
                            m_bUdpStartReceive = true;

                            m_udpClient.BeginReceive(new AsyncCallback(receiveCallback), null);
                        }
                    }

                    //  PV 마다 따로 처리한다. 지역 변수로 돌고(클래스 필드 i 는 다른 함수와 겹칠 수 있다),
                    //  한 PV 전송이 실패해도 다른 PV 는 보낸다(전에는 PV-001 예외 하나가 PV-002·003 전송을 막았다).
                    for (int n = 0; n < 3; n++)
                    {
                        sendPcsOutIfDue(n);
                    }
                }
                catch (Exception ex)
                {

                }
                finally
                {

                }
            }

            try
            {
                if (m_udpClient != null)
                {
                }
                else
                {
                    processSocketException();
                }
            }
            catch (Exception ex)
            {

            }
        }

        void parsePacket(Byte[] rxBytes)
        {
        }

        //  PV 별 마지막 전송 오류 문구(같은 오류를 1 ms 마다 로그에 남기지 않기 위함)
        private readonly string[] m_strLastSendError = { null, null, null };

        /// <summary>PV 하나(0~2)의 즉시·주기 전송 차례이면 출력 제한값(cmd 2)을 보낸다. 실패하면 로그를 남기고 다음 주기에 다시 보낸다.</summary>
        private void sendPcsOutIfDue(int n)
        {
            if (m_nPcsPeriod[n] <= 0)
            {
                return;
            }

            //  최소 간격(5초)·재기동 회복 대기 중이면 보내지 않는다. 즉시 전송 요청은 지우지 않고 대기가 끝나면 마지막 값으로 보낸다.
            if (isPcsSendHold(n))
            {
                if ((m_bPcsSendNow[n] || (m_swPcs[n].IsRunning && m_swPcs[n].ElapsedMilliseconds >= ((long)pcsSendPeriodSec(n) * 1000))) && !m_bHoldLogged[n] && m_bWaitRecover[n])
                {
                    m_bHoldLogged[n] = true;
                    clsLog.addSystemLog(clsSimClock.LogTag() + string.Format("PV-00{0} 출력 제한 전송 대기 : 인버터 재기동 회복 대기 중(출력 0)", n + 1));
                }

                return;
            }

            bool bSendNow = m_bPcsSendNow[n];
            //  주기: 태양광 출력이 설정값의 70% 미만이면 1분, 아니면 설정 주기
            bool bPeriodDue = !bSendNow && m_swPcs[n].IsRunning && (m_swPcs[n].ElapsedMilliseconds >= ((long)pcsSendPeriodSec(n) * 1000));

            if (bPeriodDue && !needPeriodicSend(n))
            {
                //  주기 전송: 인버터 출력이 설정값의 70% 이상 125% 이내면 이번 주기는 보내지 않고 다음 주기에 다시 본다.
                m_swPcs[n].Restart();
                return;
            }

            if (!bSendNow && !bPeriodDue)
            {
                return;
            }

            try
            {
                String strIp = m_strRtuIp[n];
                Byte[] bFloat = BitConverter.GetBytes((float)m_nPcsOut[n]);
                Byte[] bTx = new Byte[6] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };

                bTx[0] = (Byte)m_nPcsId[n];
                bTx[1] = 2;
                bTx[2] = bFloat[0];
                bTx[3] = bFloat[1];
                bTx[4] = bFloat[2];
                bTx[5] = bFloat[3];

                m_udpClient.Send(bTx, bTx.Length, strIp, 50001);
                markPcsSent(n);
                m_strLastSendError[n] = null;
            }
            catch (Exception ex)
            {
                //  실패해도 즉시 전송 표시는 지우고 다음 주기에 다시 보낸다(매 1 ms 재시도로 다른 PV 를 막지 않게)
                string strMsg = string.Format("PV-00{0} 출력 제한 전송 실패({1}:50001) : {2}", n + 1, m_strRtuIp[n], ex.Message);

                if (strMsg != m_strLastSendError[n])
                {
                    m_strLastSendError[n] = strMsg;
                    clsLog.addExceptionLog(strMsg);
                }
            }

            m_bPcsSendNow[n] = false;

            if (bSendNow && m_bPcsSendOnce[n])
            {
                m_bPcsSendOnce[n] = false;
                m_swPcs[n].Reset();
            }
            else
            {
                m_swPcs[n].Restart();
            }
        }
    }
}
