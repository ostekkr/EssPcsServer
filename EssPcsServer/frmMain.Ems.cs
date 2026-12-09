using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EssPcsServer
{
    public partial class frmMain
    {
        private void runEms_FrequencySupport(clsEssFrequencySupportCommand freqSupport)
        {
            DateTime dtNow = clsClock.Now();
            Int32 nControlPeriod = Int32.Parse(numEssControlPeriod.Text) * 1000;
            Int32 nEssPcsPower = Int32.Parse(numEssPcsPower.Text);
            Int32 nStatus = 0;
            float fSoc = 0;
            float fOutputP = 0;
            float fOutputQ = 0;
            bool bReqStop = false;
            bool bReqSet = false;

            if (freqSupport.OperationMode == "CHARGE")
            {
                nStatus = -1;
            }
            else if (freqSupport.OperationMode == "DISCHARGE")
            {
                nStatus = 1;
            }
            else
            {
                nStatus = 0;
            }

            //  BMS SoC 가 갱신되지 않으면 충·방전하지 않는다(멈춘 SoC 로 기준을 넘어 방전·충전하지 않게)
            if (nStatus != 0 && !checkSocValidForEss())
            {
                nStatus = 0;
            }

            //  충전
            if (nStatus == -1)
            {
                fSoc = Single.Parse(numEssChargeSocLimit.Text);

                //  SOC가 설정치 미만
                if (m_rtuClient[0].m_TrendInfo.fBatSoc < fSoc)
                {
                    //  인버터 정지 상태
                    if (m_rtuClient[0].m_TrendInfo.nInvStatus != 1)
                    {
                        if ((m_rtuClient[0] != null) && m_bServerRun)
                        {
                            requestInvRunStop(true);
                        }
                    }
                    //  인버터 동작 상태
                    else
                    {
                        float fOutGenPower = nEssPcsPower;
                        float fOutGenPercent = freqSupport.TargetPowerPercent;

                        if (fOutGenPower > 0)
                        {
                            fOutputP = fOutGenPower * fOutGenPercent * 0.01f;

                            if (fOutputP > nEssPcsPower)
                            {
                                fOutputP = nEssPcsPower;
                            }

                            fOutputP *= (-1);
                            bReqSet = true;
                        }
                        else
                        {
                            fOutputP = 0;
                            bReqSet = true;
                        }
                    }
                }
                //  soc가 설정치 이상
                else
                {
                    bReqStop = true;
                }
            }
            //  방전
            else if (nStatus == 1)
            {
                fSoc = Single.Parse(numEssDischargeSocLimit.Text);

                //  soc가 설정치 초과
                if (m_rtuClient[0].m_TrendInfo.fBatSoc > fSoc)
                {
                    //  인버터 정지
                    if (m_rtuClient[0].m_TrendInfo.nInvStatus != 1)
                    {
                        if ((m_rtuClient[0] != null) && m_bServerRun)
                        {
                            requestInvRunStop(true);
                        }
                    }
                    //  인버터 동작
                    else
                    {
                        float fOutGenPower = nEssPcsPower;
                        float fOutGenPercent = freqSupport.TargetPowerPercent;

                        if (fOutGenPower > 0)
                        {
                            fOutputP = fOutGenPower * fOutGenPercent * 0.01f;

                            if (fOutputP > nEssPcsPower)
                            {
                                fOutputP = nEssPcsPower;
                            }

                            bReqSet = true;
                        }
                        else
                        {
                            fOutputP = 0;
                            bReqSet = true;
                        }
                    }
                }
                //  soc가 기준치 이하
                else
                {
                    bReqStop = true;
                }
            }
            //  일반 상태
            else
            {
                bReqStop = true;
            }

            if (m_rtuClient[0].m_TrendInfo.nInvStatus != 1)
            {
                if ((m_rtuClient[0].m_TrendInfo.fReferenceP != 0) || (m_rtuClient[0].m_TrendInfo.fReferenceQ != 0))
                {
                    bReqSet = true;
                    fOutputP = 0;
                }
            }

            if (bReqSet)
            {
                //  PCS 지령은 0.1 kW 단위라 그 단위로 비교한다(정확 비교면 같은 명령을 제어 주기마다 다시 보낸다)
                if (!clsEmsPlanner.SameKw(m_rtuClient[0].m_TrendInfo.fReferenceP, fOutputP) || !clsEmsPlanner.SameKw(m_rtuClient[0].m_TrendInfo.fReferenceQ, fOutputQ))
                {
                    if (m_swEms.ElapsedMilliseconds >= nControlPeriod)
                    {
                        m_swEms.Restart();
                        float p = fOutputP, q = fOutputQ;
                        EnqueueWcf(() => { if (m_EssPcsServiceProxy != null) m_EssPcsServiceProxy.setInvSet(0, true, p, q); });
                    }
                }
            }

            if (bReqStop)
            {
                requestEssStop();
            }
            else
            {
                m_dtEssStopRequested = DateTime.MinValue;
            }

            setEssControlInfo();
        }

        //  S1·S4 가 각각 출력 제한을 걸어 둔 PV 와 마지막으로 보낸 상한 (PV-001 ~ PV-003)
        private readonly bool[] m_bPvLimitedS1 = { false, false, false };
        private readonly float[] m_fPvSentS1 = { 0, 0, 0 };
        private readonly bool[] m_bPvLimitedS4 = { false, false, false };
        private readonly float[] m_fPvSentS4 = { 0, 0, 0 };

        /// <summary>시나리오 PV 상한 해제 때 보내는 값(kW).</summary>
        private const float PV_RELEASE_KW = 3f;

        //  BMS SoC 를 마지막으로 받은 시각(Ticks). EnqueueWcf 스레드에서 쓰므로 Interlocked 로 다룬다.
        private long m_lBmsSocTicks = 0;

        //  SoC 가 이 시간(초) 넘게 갱신되지 않으면 버전 2 ESS 시나리오는 정지한다.
        private const int BMS_SOC_TIMEOUT_SEC = 10;

        /// <summary>마지막으로 받은 BMS 정보의 시각. 값이 바뀔 때만 SoC 를 새 값으로 본다.</summary>
        private DateTime m_dtLastBmsInfoTime = DateTime.MinValue;

        /// <summary>EMS 가 같은 운전·정지 요청을 다시 보내기까지 기다리는 시간(초). PCS 상태가 다음 폴링에 반영되기 전 중복 전송을 막는다.</summary>
        private const int RUN_STOP_RETRY_SEC = 5;

        private int m_nLastRunStopReq = 0;
        private DateTime m_dtLastRunStopReq = DateTime.MinValue;

        /// <summary>EMS 의 PCS 운전(true)·정지(false) 요청. 같은 요청은 RUN_STOP_RETRY_SEC 안에 다시 보내지 않는다.</summary>
        private void requestInvRunStop(bool bRun)
        {
            int nReq = bRun ? 1 : 2;
            DateTime dtNow = DateTime.Now;   //  통신 재시도 간격은 실제 시간

            if ((nReq == m_nLastRunStopReq) && ((dtNow - m_dtLastRunStopReq).TotalSeconds < RUN_STOP_RETRY_SEC))
            {
                return;
            }

            m_nLastRunStopReq = nReq;
            m_dtLastRunStopReq = dtNow;

            if (bRun)
            {
                EnqueueWcf(() => { if (m_EssPcsServiceProxy != null) m_EssPcsServiceProxy.setInvRun(0, true); });
            }
            else
            {
                EnqueueWcf(() => { if (m_EssPcsServiceProxy != null) m_EssPcsServiceProxy.setInvStop(0, true); });
            }
        }

        //  ESS 정지 요청을 처음 보낸 시각(정지가 늦어지면 경고). 정지를 요청하지 않는 주기에는 MinValue.
        private DateTime m_dtEssStopRequested = DateTime.MinValue;
        private bool m_bEssStopWarned = false;
        private readonly System.Diagnostics.Stopwatch m_swEssZero = new System.Diagnostics.Stopwatch();

        /// <summary>정지 요청 뒤 이 시간(초)이 지나도 PCS 가 운전 중이면 경고를 남긴다.</summary>
        private const int ESS_STOP_WARN_SEC = 30;

        /// <summary>
        /// ESS 정지(SoC 기준 도달·운전 시간 밖·SoC 갱신 없음 등).
        /// 정지 명령만으로는 PCS 가 명령을 받지 못하거나 따르지 않으면 마지막 출력 지령으로 계속 충·방전하므로,
        /// 먼저 출력 지령을 0 으로 내리고 정지를 요청한다. 정지 요청 뒤에도 운전 중이면 계속 다시 요청하고 경고를 남긴다.
        /// </summary>
        private void requestEssStop()
        {
            if (m_rtuClient.Count == 0 || m_rtuClient[0] == null)
            {
                return;
            }

            EssPcsService.clsEssPcsTrendInfo t = m_rtuClient[0].m_TrendInfo;

            //  출력 지령이 남아 있으면 0 으로(1초에 한 번까지)
            if (!clsEmsPlanner.SameKw(t.fReferenceP, 0) || !clsEmsPlanner.SameKw(t.fReferenceQ, 0))
            {
                if (!m_swEssZero.IsRunning || m_swEssZero.ElapsedMilliseconds >= 1000)
                {
                    m_swEssZero.Restart();
                    EnqueueWcf(() => { if (m_EssPcsServiceProxy != null) m_EssPcsServiceProxy.setInvSet(0, true, 0, 0); });
                }
            }

            if (t.nInvStatus == 1)
            {
                requestInvRunStop(false);

                if (m_dtEssStopRequested == DateTime.MinValue)
                {
                    m_dtEssStopRequested = DateTime.Now;
                    m_bEssStopWarned = false;
                }
                else if (!m_bEssStopWarned && (DateTime.Now - m_dtEssStopRequested).TotalSeconds >= ESS_STOP_WARN_SEC)
                {
                    m_bEssStopWarned = true;
                    clsLog.addSystemLog(clsSimClock.LogTag() + string.Format("경고 : PCS 정지 요청 후 {0}초가 지나도 운전 중 (출력 {1:0.0} kW, 지령 {2:0.0} kW, SoC {3:0.0}%)",
                        ESS_STOP_WARN_SEC, t.fGRID_Power, t.fReferenceP, t.fBatSoc));
                }
            }
            else
            {
                m_dtEssStopRequested = DateTime.MinValue;
            }
        }

        //  ESS 시나리오도 일반운영도 없는 동안: 처음 한 번 ESS 를 정지시켰는지(정지 확인 뒤에는 PCS 를 건드리지 않는다)
        private bool m_bEssIdleStopDone = false;
        private bool m_bEssIdleStopLogged = false;
        private bool m_bLoadingGeneralRun = false;

        /// <summary>
        /// [일반운영 동작] 이 꺼져 있고 ESS 시나리오도 없을 때.
        /// 시나리오·일반운영이 끝난 뒤 마지막 지령으로 계속 충·방전하지 않도록 PCS 가 멈출 때까지(출력 0·정지) 정지를 요청하고,
        /// 멈춘 것을 확인하면 그 뒤로는 아무 명령도 보내지 않는다(수동 운전을 방해하지 않음).
        /// </summary>
        private void stopEssWhenNoControl()
        {
            if (m_bEssIdleStopDone || m_rtuClient.Count == 0 || m_rtuClient[0] == null)
            {
                return;
            }

            if (!m_bEssIdleStopLogged)
            {
                m_bEssIdleStopLogged = true;
                clsLog.addSystemLog(clsSimClock.LogTag() + "일반운영 동작 꺼짐 · ESS 시나리오 없음 : ESS 정지");
            }

            EssPcsService.clsEssPcsTrendInfo t = m_rtuClient[0].m_TrendInfo;
            bool bStopped = t.nInvStatus != 1 && clsEmsPlanner.SameKw(t.fReferenceP, 0) && clsEmsPlanner.SameKw(t.fReferenceQ, 0);

            //  DC LINK OFF 로 출력 명령이 막혀 지령을 0 으로 못 내리는 경우에도 정지만 됐으면 끝낸다
            if (bStopped || (t.nInvStatus != 1 && m_rtuClient[0].m_bBlockOutput))
            {
                m_bEssIdleStopDone = true;
                m_bEssIdleStopLogged = false;
                m_dtEssStopRequested = DateTime.MinValue;
                return;
            }

            requestEssStop();
        }

        private void chkEssGeneralRun_CheckedChanged(object sender, EventArgs e)
        {
            if (m_bLoadingGeneralRun)
            {
                return;
            }

            Properties.Settings.Default.essGeneralRun = chkEssGeneralRun.Checked;
            Properties.Settings.Default.Save();
            clsLog.addSystemLog(clsSimClock.LogTag() + (chkEssGeneralRun.Checked ? "일반운영 동작 켬" : "일반운영 동작 끔"));
        }

        //  BMS SoC 갱신 없음 로그를 남겼는지(상태가 바뀔 때만 남긴다)
        private bool m_bSocInvalidLogged = false;

        /// <summary>일반운영·버전 1 시나리오의 SoC 확인. BMS SoC 가 BMS_SOC_TIMEOUT_SEC 넘게 갱신되지 않으면 false.</summary>
        private bool checkSocValidForEss()
        {
            bool bValid = isBmsSocValid();

            if (!bValid && !m_bSocInvalidLogged)
            {
                m_bSocInvalidLogged = true;
                clsLog.addSystemLog(clsSimClock.LogTag() + "BMS SoC 갱신 없음 : ESS 충·방전 정지");
            }
            else if (bValid && m_bSocInvalidLogged)
            {
                m_bSocInvalidLogged = false;
                clsLog.addSystemLog(clsSimClock.LogTag() + "BMS SoC 갱신 재개");
            }

            return bValid;
        }

        //  마지막으로 기록한 ESS 판단 문구(같은 판단을 매초 로그에 남기지 않기 위함)
        private string m_strLastEssDecision = "";

        private void markBmsSocUpdated()
        {
            //  SoC 유효 시간은 실제 경과 시간으로 본다(시뮬레이션 시계 배속과 무관).
            System.Threading.Interlocked.Exchange(ref m_lBmsSocTicks, DateTime.Now.Ticks);
        }

        private bool isBmsSocValid()
        {
            long lTicks = System.Threading.Interlocked.Read(ref m_lBmsSocTicks);

            return (lTicks > 0) && ((DateTime.Now - new DateTime(lTicks)).TotalSeconds <= BMS_SOC_TIMEOUT_SEC);
        }

        /// <summary>
        /// PV 출력제한 시나리오의 PV 별 상한을 적용한다(버전 1·2 공통, ESS 운영 선택과 무관).
        /// 상한이 없어진 PV 는 제한을 해제한다: 3kW(PV_RELEASE_KW)를 한 번 보낸다.
        /// 제한 중 주기 전송 간격은 시나리오의 sendPeriodSec(생략 60초, 최소 60초)이고, 해제하면 [출력제어] 탭의 제어 주기로 되돌린다.
        /// </summary>
        private void applyPvLimits(float?[] limits, bool[] bLimited, float[] fSent, clsPvCurtailmentCommand cmd)
        {
            int nScenarioPeriod = (cmd != null) ? cmd.EffectiveSendPeriodSec : clsUdpClient.PCS_SEND_MIN_PERIOD_SEC;

            if (m_UdpClient == null)
            {
                return;
            }

            for (int i = 0; i < bLimited.Length; i++)
            {
                int nId = i + 1;

                if (limits[i].HasValue)
                {
                    float fLimit = limits[i].Value;

                    if (m_UdpClient.m_nPcsPeriod[i] != nScenarioPeriod)
                    {
                        m_UdpClient.m_nPcsPeriod[i] = nScenarioPeriod;
                        clsLog.addSystemLog(clsSimClock.LogTag() + string.Format("시나리오 PV 출력 제한 전송 주기 : {0} {1}초", clsEmsPlanner.PvResourceIds[i], nScenarioPeriod));
                    }

                    if (!bLimited[i] || !clsEmsPlanner.SameKw(fSent[i], fLimit))
                    {
                        //  상한을 올릴 때는 출력이 이전 상한에 눌려 있어 125% 조건으로는 영영 보내지 않으므로 바로 보낸다([출력값 전송]과 같음)
                        bool bRaise = bLimited[i] && (fLimit > fSent[i]);

                        fSent[i] = fLimit;
                        m_UdpClient.m_nPcsOut[i] = fLimit;

                        //  태양광 출력이 제한값의 70% 이상 125% 이내면(인버터 출력 오차) 지금은 보내지 않고, 주기마다 비교한다(125% 초과는 설정 주기, 70% 미만·0 은 1분마다 보낸다).
                        //  (보고가 끊겨 출력을 모르면 보낸다)
                        float? fInvOut = m_UdpClient.getInvOut(nId);

                        if (bRaise)
                        {
                            m_UdpClient.setPcsSendIfOver(nId, true);
                            m_UdpClient.sendPcsOutNow(nId, false);
                            clsLog.addSystemLog(clsSimClock.LogTag() + string.Format("시나리오 PV 출력 제한 : {0} {1:0.0}kW (상한 올림, 바로 전송)", clsEmsPlanner.PvResourceIds[i], fLimit));
                        }
                        else if (m_UdpClient.sendPcsOutNowIfOver(nId))
                        {
                            clsLog.addSystemLog(clsSimClock.LogTag() + string.Format("시나리오 PV 출력 제한 : {0} {1:0.0}kW", clsEmsPlanner.PvResourceIds[i], fLimit));
                        }
                        else
                        {
                            clsLog.addSystemLog(clsSimClock.LogTag() + string.Format("시나리오 PV 출력 제한 : {0} {1:0.0}kW (현재 출력 {2:0.0}kW, 상한의 70~125%라 전송 보류)", clsEmsPlanner.PvResourceIds[i], fLimit, fInvOut.HasValue ? fInvOut.Value : 0));
                        }
                    }

                    bLimited[i] = true;
                }
                else if (bLimited[i])
                {
                    bLimited[i] = false;

                    //  상한 해제는 PV_RELEASE_KW(3kW)를 한 번 보낸다
                    float fRelease = PV_RELEASE_KW;

                    fSent[i] = fRelease;
                    m_UdpClient.m_nPcsOut[i] = fRelease;
                    m_UdpClient.setPcsSendIfOver(nId, false);
                    m_UdpClient.sendPcsOutNow(nId, true);
                    m_UdpClient.m_nPcsPeriod[i] = tabPcsPeriod(i);
                    clsLog.addSystemLog(clsSimClock.LogTag() + string.Format("시나리오 PV 출력 제한 해제 : {0} ({1:0.0}kW 전송)", clsEmsPlanner.PvResourceIds[i], fRelease));
                }
            }
        }

        /// <summary>[출력제어] 탭의 PV 별 제어 주기(초, 최소 60).</summary>
        private int tabPcsPeriod(int i)
        {
            decimal d = (i == 0) ? numPcsPeriod1.Value : (i == 1) ? numPcsPeriod2.Value : numPcsPeriod3.Value;
            return clsUdpClient.clampPcsPeriod((int)d);
        }

        /// <summary>버전 2 ESS 시나리오(구간 지령) 실행.</summary>
        private void runEms_EssSegments(clsScenarioCommandBase cmd, DateTime dtNow)
        {
            string strPvId = null;

            if (cmd is clsPvEssControlCommand) strPvId = ((clsPvEssControlCommand)cmd).PvResourceId;
            if (cmd is clsEssFrequencySupportCommand) strPvId = ((clsEssFrequencySupportCommand)cmd).PvResourceId;

            float fPvGen = 0;
            int nPv = clsEmsPlanner.PvIndex(strPvId);

            if (nPv >= 0 && m_UdpClient != null)
            {
                fPvGen = m_UdpClient.m_GenInfoList[nPv].m_fInvOut;
            }

            clsEssDecision d = clsEmsPlanner.DecideEss(
                clsEmsPlanner.ActiveSegment(cmd, dtNow),
                m_rtuClient[0].m_TrendInfo.fBatSoc,
                isBmsSocValid(),
                cmd.ChargeSocLimit ?? Single.Parse(numEssChargeSocLimit.Text),         //  시나리오 SoC 기준이 있으면 우선
                cmd.DischargeSocLimit ?? Single.Parse(numEssDischargeSocLimit.Text),
                Single.Parse(numEssPcsPower.Text),
                fPvGen);

            string strDecision = cmd.ScenarioName + " " + d.ToString();

            if (strDecision != m_strLastEssDecision)
            {
                m_strLastEssDecision = strDecision;
                clsLog.addSystemLog(clsSimClock.LogTag() + "EMS 판단 : " + strDecision);
            }

            applyEssDecision(d);
        }

        /// <summary>ESS 판단을 PCS 명령으로 옮긴다(운전·정지 요청, 제어 주기에 맞춘 출력 설정).</summary>
        private void applyEssDecision(clsEssDecision d)
        {
            int nControlPeriod = Int32.Parse(numEssControlPeriod.Text) * 1000;
            float fOutputP = d.OutputP;
            float fOutputQ = 0;
            bool bReqSet = false;
            bool bReqStop = false;

            if (d.Status != 0)
            {
                if (m_rtuClient[0].m_TrendInfo.nInvStatus != 1)
                {
                    if ((m_rtuClient[0] != null) && m_bServerRun)
                    {
                        requestInvRunStop(true);
                    }
                }
                else
                {
                    bReqSet = true;
                }
            }
            else
            {
                bReqStop = true;
            }

            if (m_rtuClient[0].m_TrendInfo.nInvStatus != 1)
            {
                if (!clsEmsPlanner.SameKw(m_rtuClient[0].m_TrendInfo.fReferenceP, 0) || !clsEmsPlanner.SameKw(m_rtuClient[0].m_TrendInfo.fReferenceQ, 0))
                {
                    bReqSet = true;
                    fOutputP = 0;
                }
            }

            if (bReqSet)
            {
                if (!clsEmsPlanner.SameKw(m_rtuClient[0].m_TrendInfo.fReferenceP, fOutputP) || !clsEmsPlanner.SameKw(m_rtuClient[0].m_TrendInfo.fReferenceQ, fOutputQ))
                {
                    if (m_swEms.ElapsedMilliseconds >= nControlPeriod)
                    {
                        m_swEms.Restart();
                        float p = fOutputP, q = fOutputQ;
                        EnqueueWcf(() => { if (m_EssPcsServiceProxy != null) m_EssPcsServiceProxy.setInvSet(0, true, p, q); });
                    }
                }
            }

            if (bReqStop)
            {
                requestEssStop();
            }
            else
            {
                m_dtEssStopRequested = DateTime.MinValue;
            }

            setEssControlInfo();
        }

        private void runEms_PvEssControl(clsPvEssControlCommand pvEssControl)
        {
            DateTime dtNow = clsClock.Now();
            int nControlPeriod = Int32.Parse(numEssControlPeriod.Text) * 1000;
            Int32 nEssPcsPower = Int32.Parse(numEssPcsPower.Text);
            Int32 nStatus = 0;
            float fSoc = 0;
            float fOutputP = 0;
            float fOutputQ = 0;
            bool bReqStop = false;
            bool bReqSet = false;

            float fOutGenPower = 0;

            if (pvEssControl.PvResourceId == "PV-001")
            {
                fOutGenPower += m_UdpClient.m_GenInfoList[0].m_fInvOut;
            }
            
            if (pvEssControl.PvResourceId == "PV-002")
            {
                fOutGenPower += m_UdpClient.m_GenInfoList[1].m_fInvOut;
            }

            if (pvEssControl.PvResourceId == "PV-003")
            {
                fOutGenPower += m_UdpClient.m_GenInfoList[2].m_fInvOut;
            }

            if (chkPvGenZero.Checked)
            {
                nStatus = 1;
            }
            else
            {
                if (fOutGenPower > 0)
                {
                    nStatus = -1;
                }
                else if (fOutGenPower == 0)
                {
                    nStatus = 1;
                }
                else
                {
                    nStatus = 0;
                }
            }

            //  BMS SoC 가 갱신되지 않으면 충·방전하지 않는다(멈춘 SoC 로 기준을 넘어 방전·충전하지 않게)
            if (nStatus != 0 && !checkSocValidForEss())
            {
                nStatus = 0;
            }

            //  충전
            if (nStatus == -1)
            {
                fSoc = Single.Parse(numEssChargeSocLimit.Text);

                //  SOC가 설정치 미만
                if (m_rtuClient[0].m_TrendInfo.fBatSoc < fSoc)
                {
                    //  인버터 정지 상태
                    if (m_rtuClient[0].m_TrendInfo.nInvStatus != 1)
                    {
                        if ((m_rtuClient[0] != null) && m_bServerRun)
                        {
                            requestInvRunStop(true);
                        }
                    }
                    //  인버터 동작 상태
                    else
                    {
                        float fOutGenPercent = pvEssControl.ChargeRule.ChargeRatio;

                        fOutputP = fOutGenPower * fOutGenPercent * 0.01f;

                        if (fOutputP > nEssPcsPower)
                        {
                            fOutputP = nEssPcsPower;
                        }

                        fOutputP *= (-1);
                        bReqSet = true;
                    }
                }
                //  soc가 설정치 이상
                else
                {
                    bReqStop = true;
                }
            }
            //  방전
            else if (nStatus == 1)
            {
                fSoc = Single.Parse(numEssDischargeSocLimit.Text);

                //  soc가 설정치 초과
                if (m_rtuClient[0].m_TrendInfo.fBatSoc > fSoc)
                {
                    //  인버터 정지
                    if (m_rtuClient[0].m_TrendInfo.nInvStatus != 1)
                    {
                        if ((m_rtuClient[0] != null) && m_bServerRun)
                        {
                            requestInvRunStop(true);
                        }
                    }
                    //  인버터 동작
                    else
                    {
                        float fOutGenPercent = pvEssControl.DischargeRule.DischargePowerPercent;
                        fOutGenPower = nEssPcsPower;

                        if (fOutGenPower > 0)
                        {
                            fOutputP = fOutGenPower * fOutGenPercent * 0.01f;

                            if (fOutputP > nEssPcsPower)
                            {
                                fOutputP = nEssPcsPower;
                            }

                            bReqSet = true;
                        }
                        else
                        {
                            fOutputP = 0;
                            bReqSet = true;
                        }
                    }
                }
                //  soc가 기준치 이하
                else
                {
                    bReqStop = true;
                }
            }
            //  일반 상태
            else
            {
                bReqStop = true;
            }

            if (m_rtuClient[0].m_TrendInfo.nInvStatus != 1)
            {
                if ((m_rtuClient[0].m_TrendInfo.fReferenceP != 0) || (m_rtuClient[0].m_TrendInfo.fReferenceQ != 0))
                {
                    bReqSet = true;
                    fOutputP = 0;
                }
            }

            if (bReqSet)
            {
                //  PCS 지령은 0.1 kW 단위라 그 단위로 비교한다(정확 비교면 같은 명령을 제어 주기마다 다시 보낸다)
                if (!clsEmsPlanner.SameKw(m_rtuClient[0].m_TrendInfo.fReferenceP, fOutputP) || !clsEmsPlanner.SameKw(m_rtuClient[0].m_TrendInfo.fReferenceQ, fOutputQ))
                {
                    if (m_swEms.ElapsedMilliseconds >= nControlPeriod)
                    {
                        m_swEms.Restart();
                        float p = fOutputP, q = fOutputQ;
                        EnqueueWcf(() => { if (m_EssPcsServiceProxy != null) m_EssPcsServiceProxy.setInvSet(0, true, p, q); });
                    }
                }
            }

            if (bReqStop)
            {
                requestEssStop();
            }
            else
            {
                m_dtEssStopRequested = DateTime.MinValue;
            }

            setEssControlInfo();
        }

        private void runEms_General()
        {
            DateTime dtNow = clsClock.Now();
            Int32 nChargeStart = Int32.Parse(numEssChargeStartTimeHour.Text) * 60 + Int32.Parse(numEssChargeStartTimeMin.Text);
            Int32 nChargeEnd = Int32.Parse(numEssChargeEndTimeHour.Text) * 60 + Int32.Parse(numEssChargeEndTimeMin.Text);
            Int32 nDischargeStart = Int32.Parse(numEssDischargeStartTimeHour.Text) * 60 + Int32.Parse(numEssDischargeStartTimeMin.Text);
            Int32 nDischargeEnd = Int32.Parse(numEssDischargeEndTimeHour.Text) * 60 + Int32.Parse(numEssDischargeEndTimeMin.Text);
            Int32 nNow = dtNow.Minute + dtNow.Hour * 60;
            Int32 nStatus = 0;
            float fSoc = 0;
            float fOutputP = 0;
            float fOutputQ = 0;
            bool bReqStop = false;
            bool bReqSet = false;
            int nControlPeriod = Int32.Parse(numEssControlPeriod.Text) * 1000;

            if (nChargeStart <= nChargeEnd)
            {
                if ((nNow >= nChargeStart) && (nNow <= nChargeEnd))
                {
                    nStatus = -1;
                }
            }
            else
            {
                if ((nNow >= nChargeStart) || (nNow <= nChargeEnd))
                {
                    nStatus = -1;
                }
            }

            if (nDischargeStart <= nDischargeEnd)
            {
                if ((nNow >= nDischargeStart) && (nNow <= nDischargeEnd))
                {
                    nStatus = 1;
                }
            }
            else
            {
                if ((nNow >= nDischargeStart) || (nNow <= nDischargeEnd))
                {
                    nStatus = 1;
                }
            }

            //  BMS SoC 가 갱신되지 않으면 충·방전하지 않는다(멈춘 SoC 로 기준을 넘어 방전·충전하지 않게)
            if (nStatus != 0 && !checkSocValidForEss())
            {
                nStatus = 0;
            }

            //  충전
            if (nStatus == -1)
            {
                fSoc = Single.Parse(numEssChargeSocLimit.Text);

                //  SOC가 설정치 미만
                if (m_rtuClient[0].m_TrendInfo.fBatSoc < fSoc)
                {
                    //  인버터 정지 상태
                    if (m_rtuClient[0].m_TrendInfo.nInvStatus != 1)
                    {
                        if ((m_rtuClient[0] != null) && m_bServerRun)
                        {
                            requestInvRunStop(true);
                        }
                    }
                    //  인버터 동작 상태
                    else
                    {
                        //  발전량 연계
                        if (chkEssGen.Checked)
                        {
                            float fOutGenPower = Single.Parse(numEssGenOutPower.Text);
                            float fOutGenPercent = Single.Parse(numEssGenOutPercent.Text);

                            if (fOutGenPower > 0)
                            {
                                fOutputP = fOutGenPower * fOutGenPercent * 0.01f;

                                if (fOutputP > Single.Parse(numEssChargeOutputLimit.Text))
                                {
                                    fOutputP = Single.Parse(numEssChargeOutputLimit.Text);
                                }

                                fOutputP *= (-1);
                                bReqSet = true;
                            }
                            else
                            {
                                fOutputP = 0;
                                bReqSet = true;
                            }
                        }
                        //  단독운전
                        else
                        {
                            fOutputP = Single.Parse(numEssChargeOutputLimit.Text) * (-1);
                            bReqSet = true;
                        }
                    }
                }
                //  soc가 설정치 이상
                else
                {
                    bReqStop = true;
                }
            }
            //  방전
            else if (nStatus == 1)
            {
                fSoc = Single.Parse(numEssDischargeSocLimit.Text);

                //  soc가 설정치 초과
                if (m_rtuClient[0].m_TrendInfo.fBatSoc > fSoc)
                {
                    fOutputP = Single.Parse(numEssDischargeOutputLimit.Text);

                    //  인버터 정지
                    if (m_rtuClient[0].m_TrendInfo.nInvStatus != 1)
                    {
                        if ((m_rtuClient[0] != null) && m_bServerRun)
                        {
                            requestInvRunStop(true);
                        }
                    }
                    //  인버터 동작
                    else
                    {
                        //  발전량 연계
                        if (chkEssGen.Checked)
                        {
                            float fOutGenPower = Single.Parse(numEssGenOutPower.Text);

                            fOutputP = Single.Parse(numEssDischargeOutputLimit.Text);

                            if (fOutGenPower < fOutputP)
                            {
                                fOutputP -= fOutGenPower;
                                bReqSet = true;
                            }
                            else
                            {
                                fOutputP = 0;
                                bReqSet = true;
                            }
                        }
                        //  단독 운전
                        else
                        {
                            bReqSet = true;
                        }
                    }
                }
                //  soc가 기준치 이하
                else
                {
                    bReqStop = true;
                }
            }
            //  일반 상태
            else
            {
                bReqStop = true;
            }

            if (m_rtuClient[0].m_TrendInfo.nInvStatus != 1)
            {
                if ((m_rtuClient[0].m_TrendInfo.fReferenceP != 0) || (m_rtuClient[0].m_TrendInfo.fReferenceQ != 0))
                {
                    bReqSet = true;
                    fOutputP = 0;
                }
            }

            if (bReqSet)
            {
                //  PCS 지령은 0.1 kW 단위라 그 단위로 비교한다(정확 비교면 같은 명령을 제어 주기마다 다시 보낸다)
                if (!clsEmsPlanner.SameKw(m_rtuClient[0].m_TrendInfo.fReferenceP, fOutputP) || !clsEmsPlanner.SameKw(m_rtuClient[0].m_TrendInfo.fReferenceQ, fOutputQ))
                {
                    if (m_swEms.ElapsedMilliseconds >= nControlPeriod)
                    {
                        m_swEms.Restart();
                        float p = fOutputP, q = fOutputQ;
                        EnqueueWcf(() => { if (m_EssPcsServiceProxy != null) m_EssPcsServiceProxy.setInvSet(0, true, p, q); });
                    }
                }
            }

            if (bReqStop)
            {
                requestEssStop();
            }
            else
            {
                m_dtEssStopRequested = DateTime.MinValue;
            }

            setEssControlInfo();
        }
    }
}
