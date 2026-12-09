using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Net.Sockets;
using System.Net;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using EssPcsService;

namespace EssPcsServer
{
    public partial class clsUdpClient
    {
        public bool m_bRun = false;
        public UdpClient m_udpClient = null;

        private byte[] m_byteSend = new byte[1024];

        private byte[] m_byteReceive = new byte[1024];

        public string m_strIp;
        public int m_nPort;
        public int m_nLocalPort = 50001;

        public string[] m_strRtuIp = { "192.168.1.101", "192.168.1.103", "192.168.1.103" };
        public int[] m_nPcsId = { 1, 1, 2 };
        public float[] m_nPcsOut = { 0, 0, 0 };

        //  주기를 기다리지 않고 다음 루프에서 한 번 보낸다(시나리오 제한값 변경·해제용).
        public volatile bool[] m_bPcsSendNow = { false, false, false };

        //  보낸 뒤 주기 전송을 멈춘다(제한 해제값을 한 번만 보낼 때).
        public volatile bool[] m_bPcsSendOnce = { false, false, false };

        //  [출력제어] 탭·PV 출력제한 시나리오의 주기 전송이면 true. 이때 주기 전송은 인버터 보고 출력이 설정값의 125% 를 넘을 때만 한다.
        //  (EMS 시나리오의 주기 전송은 false 로 두어 예전처럼 매 주기 보낸다.)
        public volatile bool[] m_bPcsSendIfOver = { false, false, false };
        public int[] m_nPcsPeriod = { 60, 60, 60 };

        public Stopwatch[] m_swPcs = { new Stopwatch(), new Stopwatch(), new Stopwatch() };

        /// <summary>같은 인버터에 출력 제어 명령을 보내는 최소 간격(ms). 어떤 경로(즉시·주기·해제)든 이 안에는 다시 보내지 않는다.</summary>
        public const int PV_MIN_SEND_INTERVAL_MS = 5000;

        /// <summary>
        /// 출력이 0(또는 보고 끊김)일 때 보낸 명령 뒤 인버터가 출력을 회복하기를 기다리는 최대 시간(ms).
        /// RTU 는 출력 0 에서 상한을 받으면 인버터를 정지·운전으로 재기동하고 약 11초 멈추며, 재기동 중에 명령을 또 받으면
        /// 다시 재기동해 출력이 계속 0 에 머문다. 그래서 그 뒤 보고 출력이 0 보다 커질 때까지(최대 이 시간) 다시 보내지 않는다.
        /// </summary>
        public const int PV_RECOVER_MAX_MS = 120000;

        /// <summary>인버터별 마지막 출력 제어 명령 전송 뒤 지난 시간</summary>
        public Stopwatch[] m_swLastSend = { new Stopwatch(), new Stopwatch(), new Stopwatch() };

        /// <summary>마지막 명령을 출력 0(또는 보고 끊김) 상태에서 보내 회복을 기다리는 중인지</summary>
        public volatile bool[] m_bWaitRecover = { false, false, false };

        /// <summary>대기 중이라 전송을 미뤘다는 로그를 이번 대기에서 남겼는지(같은 로그 반복 방지)</summary>
        private readonly bool[] m_bHoldLogged = { false, false, false };

        /// <summary>
        /// 지금 PV 하나(0~2)에 명령을 보내면 안 되는지.
        /// 마지막 전송 뒤 5초가 안 됐거나, 출력 0 에서 보낸 명령 뒤 아직 보고 출력이 0 보다 커지지 않았으면(최대 2분) true.
        /// </summary>
        public bool isPcsSendHold(int n)
        {
            if (!m_swLastSend[n].IsRunning)
            {
                return false;
            }

            long ms = m_swLastSend[n].ElapsedMilliseconds;

            if (ms < PV_MIN_SEND_INTERVAL_MS)
            {
                return true;
            }

            if (!m_bWaitRecover[n])
            {
                return false;
            }

            float? fOut = getInvOut(n + 1);

            if ((fOut.HasValue && fOut.Value > 0) || ms >= PV_RECOVER_MAX_MS)
            {
                m_bWaitRecover[n] = false;
                return false;
            }

            return true;
        }

        /// <summary>명령을 보냈을 때 대기 상태를 기록한다. 보낼 때 출력이 0 이거나 보고가 끊겼으면 회복을 기다린다.</summary>
        internal void markPcsSent(int n)
        {
            float? fOut = getInvOut(n + 1);

            m_swLastSend[n].Restart();
            m_bWaitRecover[n] = !fOut.HasValue || fOut.Value <= 0;
            m_bHoldLogged[n] = false;
        }

        System.Threading.Thread _ClientThread = null;
        public int m_nComErrorCount = 0;

        String m_strDeviceName = "";
        String m_strLogError = "";
        IPEndPoint m_RecvPoint = null;

        public clsUdpClient()
        {
            int i;

            for (i = 0; i < 256; i++)
            {
                clsGenInfo clsInfo = new clsGenInfo();

                m_GenInfoList.Add(clsInfo);
            }
        }

        public byte CalcCRCByte(byte[] buf, int nStart, int nLen)
        {
            byte u8CRC = 0xFF;
            int i, j;

            for (i = 0; i < nLen; i++)
            {
                u8CRC = (byte)(u8CRC ^ buf[nStart++]);

                for (j = 0; j < 8; j++)
                {
                    if ((u8CRC & 0x01) != 0)
                    {
                        u8CRC = (byte)((u8CRC >> 1) ^ 0xD5);
                    }
                    else
                    {
                        u8CRC >>= 1;
                    }
                }
            }

            return u8CRC;
        }

        public void runPcsTimer(int nId)
        {
            if ((nId >= 1) && (nId <= 3))
            {
                m_swPcs[nId - 1].Restart();
            }
        }

        public void stopPcsTimer(int nId)
        {
            if ((nId >= 1) && (nId <= 3))
            {
                m_swPcs[nId - 1].Stop();
            }
        }

        /// <summary>주기 전송을 "인버터 출력 &gt; 설정값일 때만"으로 할지 정한다. [출력제어] 탭은 true, EMS 시나리오는 false.</summary>
        public void setPcsSendIfOver(int nId, bool bIfOver)
        {
            if ((nId >= 1) && (nId <= 3))
            {
                m_bPcsSendIfOver[nId - 1] = bIfOver;
            }
        }

        /// <summary>
        /// 태양광 출력이 설정값의 이 배수를 넘을 때만 제어 명령을 보낸다.
        /// 인버터 출력 오차를 고려해, 설정값의 125% 이내면 이미 제한된 것으로 보고 보내지 않는다.
        /// </summary>
        public const float PCS_SEND_OVER_RATIO = 1.25f;

        /// <summary>태양광 출력이 설정값의 이 배수 미만(또는 0)이면 PCS_SEND_UNDER_PERIOD_SEC 마다 보낸다.</summary>
        public const float PCS_SEND_UNDER_RATIO = 0.7f;

        /// <summary>태양광 출력이 설정값의 70% 미만일 때의 전송 주기(초).</summary>
        public const int PCS_SEND_UNDER_PERIOD_SEC = 60;

        /// <summary>m_bPcsSendIfOver 이고 인버터 보고 출력이 0 이하이거나 설정값의 70% 미만인지.</summary>
        private bool isPcsOutUnder(int i)
        {
            if (!m_bPcsSendIfOver[i] || i >= m_GenInfoList.Count)
            {
                return false;
            }

            clsGenInfo gen = m_GenInfoList[i];

            if (!gen.m_bUpdated)
            {
                return false;
            }

            return (gen.m_fInvOut <= 0) || (gen.m_fInvOut < m_nPcsOut[i] * PCS_SEND_UNDER_RATIO);
        }

        /// <summary>출력 제어 주기 전송의 최소 간격(초). 설정 주기가 이보다 짧아도 이 간격으로 보낸다.</summary>
        public const int PCS_SEND_MIN_PERIOD_SEC = 60;

        /// <summary>설정 주기를 최소 1분으로 맞춘다(0 이하는 전송 안 함 그대로).</summary>
        public static int clampPcsPeriod(int nSec)
        {
            return (nSec <= 0) ? nSec : Math.Max(nSec, PCS_SEND_MIN_PERIOD_SEC);
        }

        /// <summary>주기 전송 간격(초). 태양광 출력이 설정값의 70% 미만이면 1분, 아니면 설정 주기(최소 1분).</summary>
        private int pcsSendPeriodSec(int i)
        {
            return isPcsOutUnder(i) ? PCS_SEND_UNDER_PERIOD_SEC : clampPcsPeriod(m_nPcsPeriod[i]);
        }

        /// <summary>
        /// 주기 전송 차례에 실제로 보낼지 판단한다.
        /// m_bPcsSendIfOver 이면 인버터(발전기 i+1) 보고 출력이 설정값의 125% 를 넘거나 70% 미만(0 포함)일 때만 보낸다.
        /// 보고가 끊겨(3초 넘게 없음) 출력을 모르면 보낸다.
        /// </summary>
        private bool needPeriodicSend(int i)
        {
            if (!m_bPcsSendIfOver[i])
            {
                return true;
            }

            if (i >= m_GenInfoList.Count)
            {
                return true;
            }

            clsGenInfo gen = m_GenInfoList[i];

            if (!gen.m_bUpdated)
            {
                return true;
            }

            //  태양광 출력이 0 이거나 설정값의 70% 미만이면 보낸다(주기 1분)
            if (isPcsOutUnder(i))
            {
                return true;
            }

            return gen.m_fInvOut > m_nPcsOut[i] * PCS_SEND_OVER_RATIO;
        }

        /// <summary>
        /// 인버터 보고 출력이 설정값(m_nPcsOut)의 125% 를 넘으면(또는 보고가 끊겨 모르면) 즉시 보내고 주기 전송을 이어 간다.
        /// 125% 이내면 지금은 보내지 않고 주기 전송만 시작한다(주기마다 다시 비교).
        /// 즉시 보냈으면 true. 주기 전송은 "초과일 때만" 규칙으로 바뀐다.
        /// </summary>
        public bool sendPcsOutNowIfOver(int nId)
        {
            if ((nId < 1) || (nId > 3))
            {
                return false;
            }

            m_bPcsSendIfOver[nId - 1] = true;

            if (needPeriodicSend(nId - 1))
            {
                sendPcsOutNow(nId, false);
                return true;
            }

            runPcsTimer(nId);
            return false;
        }

        /// <summary>인버터(발전기 nId) 보고 출력. 보고가 끊겼으면 null.</summary>
        public float? getInvOut(int nId)
        {
            if ((nId < 1) || (nId > m_GenInfoList.Count) || !m_GenInfoList[nId - 1].m_bUpdated)
            {
                return null;
            }

            return m_GenInfoList[nId - 1].m_fInvOut;
        }

        /// <summary>출력 제한값을 즉시 보내고, bOnce 가 false 면 그 뒤로 주기 전송을 이어 간다.</summary>
        public void sendPcsOutNow(int nId, bool bOnce)
        {
            if ((nId >= 1) && (nId <= 3))
            {
                m_bPcsSendOnce[nId - 1] = bOnce;
                m_bPcsSendNow[nId - 1] = true;
            }
        }

        public bool IsPcsTimerRunning(int nId)
        {
            if ((nId >= 1) && (nId <= 3))
            {
                return m_swPcs[nId - 1].IsRunning;
            }

            return false;
        }

        public void UdpConnect(String strLocalIp,int nLocalPort, int nPort = -1, string strIp = "")
        {
            if (m_udpClient != null)
            {
                //m_udpClient.Client.Shutdown(SocketShutdown.Both);
                //m_udpClient.Client.Close();
                //m_udpClient = null;
                return;
            }

            try
            {
                m_strIp = strIp;
                m_nPort = nPort;
                m_nLocalPort = nLocalPort;

                m_udpClient = new UdpClient();
                IPEndPoint localEP = new IPEndPoint(IPAddress.Parse(strLocalIp), nLocalPort);
                m_udpClient.Client.Bind(localEP); 
                m_udpClient.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                if (nPort > 0)
                {
                    m_udpClient.Connect(IPAddress.Parse(m_strIp), m_nPort);
                }
                m_RecvPoint = new IPEndPoint(IPAddress.Any, 0);

                m_strIp = strIp;
                m_nPort = nPort;

                startThread();
            }
            catch (Exception e)
            {
            }
        }

        public void cancelConnect()
        {
            if (m_udpClient != null)
            {
                m_udpClient.Client.Shutdown(SocketShutdown.Both);
                m_udpClient.Client.Close();
                m_udpClient = null;
            }
        }

        void processSocketException()
        {
            if (m_udpClient != null)
            {
                m_udpClient.Client.Shutdown(SocketShutdown.Both);
                m_udpClient.Client.Close();
                m_udpClient = null;
            }

            if (m_bRun)
            {
                m_nComErrorCount++;
            }
            else
            {
            }
        }

        void startThread()
        {
            try
            {
                _ClientThread = new System.Threading.Thread(new System.Threading.ThreadStart(_ClientThreadFunc));
                _ClientThread.Start();
            }
            catch (SocketException ex)
            {
                processSocketException();
            }
        }

        public void Receive()
        {
            try
            {
                if (m_udpClient != null)
                {
                }
            }
            catch (SocketException e)
            {
            }
        }

        private int BcdToInt(byte b)
        {
            int i, n;

            i = (int)((b >> 4) & 0x0F);
            if (i > 9) i = 0;
            n = i * 10;

            i = (int)((b >> 0) & 0x0F);
            if (i > 9) i = 0;
            n += i;

            return n;
        }

        private byte IntToBcd(int i)
        {
            byte b1, b2;

            i %= 100;

            b1 = (byte)(i / 10);
            b1 <<= 4;
            b1 &= 0xF0;

            b2 = (byte)(i % 10);
            b2 &= 0x0F;

            return (byte)(b1 + b2);
        }

        UInt32 BytesToUInt32(byte[] buf, int offset)
        {
            UInt32 i;

            i = (UInt32)(buf[offset + 3] * 0x1000000 + buf[offset + 2] * 0x10000 + buf[offset + 1] * 0x100 + buf[offset + 0]);

            return i;
        }

        UInt16 BytesToUInt16(byte[] buf, int offset)
        {
            UInt16 i;

            i = (UInt16)(buf[offset + 1] * 0x100 + buf[offset + 0]);

            return i;
        }

        private void stopSocket()
        {
            if (m_udpClient != null)
            {
                stopThread();
                m_udpClient.Client.Shutdown(SocketShutdown.Both);
                m_udpClient.Client.Close();
                m_udpClient = null;
            }
        
            m_bRun = false;
        }

        public Byte[] m_bTxBuf;

        public void Send(byte[] byteSend, int nSend)
        {
            try
            {
                if (m_udpClient != null)
                {
                    /*
                    m_bTxBuf = new byte[nSend + 2];

                    m_nUdpTxCount++;
                    m_nSendLength = nSend;
                    m_bTxBuf[0] = (Byte)((m_nUdpTxCount >> 8) & 0xFF);
                    m_bTxBuf[1] = (Byte)((m_nUdpTxCount >> 0) & 0xFF);
                    Array.Copy(byteSend, 0, m_bTxBuf, 2, m_nSendLength);

                    m_udpClient.BeginSend(m_bTxBuf, m_nSendLength + 2, new AsyncCallback(SendCallback), m_udpClient);
                    */
                }
            }
            catch (Exception ex)
            {
                UdpDisconnect();
            }
            finally
            {
                //...m_bReqSend = false;
            }
        }

        void receiveCallback(IAsyncResult ar)
        {
            if (m_udpClient != null)
            {
                try
                {
                    Byte[] rxBytes = m_udpClient.EndReceive(ar, ref m_RecvPoint);
                    int nRxLen = rxBytes.Length;

                    //...clsLog.addTcpSocketLog("receiveCallback > " + nRxLen.ToString());

                    if (nRxLen == 6)
                    {
                        int nGen = rxBytes[0];
                        int nInv = rxBytes[1];
                        float fP = BitConverter.ToSingle(rxBytes, 2);

                        updateGenInfo(nGen, nInv, fP);
                        /*
                        if (m_bReqSend)
                        {
                            if (m_bTxBuf != null)
                            {
                                if (nRxLen == m_bTxBuf.Length)
                                {
                                    for (i = 0; i < nRxLen; i++)
                                    {
                                        if (m_bTxBuf[i] != rxBytes[i])
                                        {
                                            break;
                                        }
                                    }

                                    if (i == nRxLen)
                                    {
                                        m_bReqSend = false;
                                    }

                                    bChkSend = true;
                                }
                            }
                        }

                        if (!bChkSend)
                        {
                            if (rxBytes.Length > 3)
                            {
                                UInt32 nUdpRxCount = (UInt32)(rxBytes[0] + rxBytes[1] * 0x100 + rxBytes[2] * 0x10000 + rxBytes[3] * 0x1000000);

                                if (nUdpRxCount != m_nUdpRxCount)
                                {
                                    m_nUdpRxCount = nUdpRxCount;

                                    parsePacket(rxBytes);
                                }
                            }
                        }
                        */
                    }
                }
                catch (Exception ex)
                {

                }
                finally
                {
                    //  종료·연결 해제로 소켓이 닫힌 뒤에 콜백이 오면 BeginReceive 가 ObjectDisposedException 을 던진다.
                    //  예전에는 이 예외가 처리되지 않아 프로그램이 그대로 종료됐다(정상 종료 때 설정 저장 전에 꺼짐).
                    //  다시 받을 수 없으면 수신 시작 표시를 내려 송수신 스레드가 필요할 때 다시 시작하게 한다.
                    UdpClient udp = m_udpClient;

                    try
                    {
                        if (udp != null)
                        {
                            udp.BeginReceive(new AsyncCallback(receiveCallback), null);
                        }
                        else
                        {
                            m_bUdpStartReceive = false;
                        }
                    }
                    catch (Exception)
                    {
                        m_bUdpStartReceive = false;
                    }
                }
            }
            else
            {
                m_bUdpStartReceive = false;
            }
        }

        void SendCallback(IAsyncResult ar)
        {
            try
            {
                UdpClient u = (UdpClient)ar.AsyncState;

                if (u != null)
                {
                    int bytesSent = u.EndSend(ar);
                }
            }
            catch (Exception e)
            {
                UdpDisconnect();
            }
        }

        private void DisconnectCallback(IAsyncResult ar)
        {
            //  Complete the disconnect request.
            if (m_udpClient != null)
            {
                try
                {
                    Socket client = (Socket)ar.AsyncState;

                    if (client != null)
                    {
                        client.EndDisconnect(ar);
                    }
                }
                catch (Exception ex)
                {
                }
                finally
                {
                    
                }
            }
        }

        public void stopThread()
        {
            try
            {
                m_bRun = false;

                if (_ClientThread != null)
                {
                    _ClientThread.Interrupt();
                    _ClientThread.Join();
                    _ClientThread = null;
                }
            }
            catch (Exception ex)
            { 
            }
        }

        public void UdpDisconnect()
        {
            stopSocket();
        }
    }
}
