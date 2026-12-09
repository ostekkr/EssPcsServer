using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.ServiceModel;
using System.Runtime.Serialization;
using EssPcsService;
using System.Diagnostics;
using System.IO;

namespace EssPcsServer
{
    public partial class frmMain
    {
        private bool Setting_Write(int nIndex)
        {
            bool bResult = false;

            try
            {
                clsEssPcsSettingInfo settingInfo = g_clsSqlServer.m_clsSettingInfo[nIndex];
                String strFile;

                strFile = String.Format(clsConstant.APP_PATH + "setup\\setup_{0}.txt", nIndex + 1);

                using (StreamWriter sw = File.CreateText(strFile))
                {
                    sw.WriteLine(String.Format("DEVICE={0}", settingInfo.strDevice));
                    sw.WriteLine(String.Format("LOC={0}", settingInfo.strLOC));
                    sw.WriteLine(String.Format("USED={0}", settingInfo.bUSED ? 1 : 0));
                    sw.WriteLine(String.Format("COMMENT={0}", settingInfo.strCOMMENT));
                    sw.WriteLine(String.Format("SITE={0}", settingInfo.nTagSite));
                    sw.WriteLine(String.Format("SPOT={0}", settingInfo.nTagSpot));
                    sw.WriteLine(String.Format("TYPE={0}", settingInfo.nTagDeviceType));
                    sw.WriteLine(String.Format("ID={0}", settingInfo.nTagDeviceId));
                }

                strFile = String.Format(clsConstant.APP_PATH + "setup\\setup_{0}.dat", nIndex + 1);

                using (FileStream writeStream = new FileStream(strFile, FileMode.Create))
                {
                    BinaryWriter writeBinay = new BinaryWriter(writeStream);
                    writeBinay.Write(settingInfo.bSetupData);
                    writeBinay.Close();
                }

                bResult = true;
            }
            catch (Exception e)
            {
                logTimerException("Setting_Write", e);
            }
            finally
            {
            }

            return bResult;
        }

        private void checkGatewayClient()
        {
            Int32 nIndex;
            Int32 i;

            for (nIndex = 0; nIndex < 32; nIndex++ )
            {
                for (i = 0; i < m_clsGateway[nIndex].m_ConnectedClients.Count; i++)
                {
                    if (!m_clsGateway[nIndex].m_ConnectedClients[i].Socket.Connected)
                    {
                        m_clsGateway[nIndex].m_ConnectedClients[i] = null;
                        m_clsGateway[nIndex].m_ConnectedClients.RemoveAt(i);
                        break;
                    }
                }
            }
        }

        private void runDeviceLog()
        {
            try
            {
                if (m_strDisplayLog != "")
                {
                    toolStripStatusDisplayLog.Text = m_strDisplayLog;
                    m_strDisplayLog = "";
                }

                if (clsLog.m_RtuLogList.Count > 0)
                {
                    clsLog.writeRtuLog();
                    clsLog.m_RtuLogList.Clear();
                }

                if (clsLog.m_SqlLogList.Count > 0)
                {
                    clsLog.writeSqlLog();
                    clsLog.m_SqlLogList.Clear();
                }

                if (clsLog.m_ExceptionLogList.Count > 0)
                {
                    clsLog.writeExceptionLog();
                    clsLog.m_ExceptionLogList.Clear();
                }

                if (clsLog.m_SystemLogList.Count > 0)
                {
                    clsLog.writeSystemLog();
                    clsLog.m_SystemLogList.Clear();
                }
            }
            catch (Exception ex)
            {
                logTimerException("runDeviceLog", ex);
            }
        }

        private void checkDeviceSetting(Int32 nIndex)
        {
            Int32 i;
            Int32 nLen;

            try
            {
                if (g_clsSqlServer.m_clsSettingInfo[nIndex].bUSED)
                {
                    if (m_rtuClient[nIndex] != null)
                    {
                        if (m_rtuClient[nIndex].m_bUpdateSetting)
                        {
                            m_rtuClient[nIndex].m_bUpdateSetting = false;

                            Debug.WriteLine(String.Format("Device Name Changed to " + g_clsSqlServer.m_clsSettingInfo[nIndex].strDevice + "\r\n"));

                            for (i = 0; i < 3; i++)
                            {
                                if (Setting_Write(nIndex))
                                {
                                    break;
                                }
                            }
                        }

                        {
                            clsEssPcsMsg firstMsg = m_rtuClient[nIndex].CommandQueue.PeekFirst();
                            if (firstMsg != null && firstMsg.msgFinish == 1)
                            {
                                processTcpClientEssPcsMsg(firstMsg);
                                firstMsg.msgFinish = 2;
                            }
                        }

                        m_rtuClient[nIndex].CommandQueue.RemoveAll(m => m.msgFinish == 2);

                        //  접속 상태·수집 플래그도 클라이언트가 있을 때만 다룬다(없으면 매 틱 예외가 났다)
                        if (m_rtuClient[nIndex].m_nConnectionStatus == clsConstant.PCS_RTU_CONNECTED)
                        {
                            m_rtuClient[nIndex].m_bDaqRun = m_bDaqRun;
                        }
                        else
                        {
                            m_rtuClient[nIndex].m_bDaqRun = false;
                        }
                    }
                }
                else if (m_rtuClient[nIndex] != null)
                {
                    m_rtuClient[nIndex].m_bDaqRun = false;
                }
            }
            catch (Exception ex)
            {
                logTimerException("checkDeviceSetting", ex);
            }
        }

        private void runDeviceNetwork(Int32 nIndex)
        {
            try
            {
                if (m_rtuClient[nIndex] != null)
                {
                    if (m_rtuClient[nIndex].m_nDisConnectStep > 0)
                    {
                        if (m_rtuClient[nIndex].m_nDisConnectStep == 1)
                        {
                            m_rtuClient[nIndex].RtuDisconnect();
                        }
                        else if (m_rtuClient[nIndex].m_nDisConnectStep == 2)
                        {
                            TimeSpan ts = DateTime.Now - m_rtuClient[nIndex].m_dtDisConnectStep;

                            if (Math.Abs(ts.TotalSeconds) > 5)
                            {
                                m_rtuClient[nIndex].m_nDisConnectStep = 0;
                            }
                        }
                        else if (m_rtuClient[nIndex].m_nDisConnectStep == 3)
                        {
                            if (m_rtuClient[nIndex].m_bDestroyClient)
                            {
                                m_rtuClient[nIndex].stopThread();
                                m_rtuClient[nIndex].m_nDisConnectStep = 4;
                                m_rtuClient[nIndex].m_dtDisConnectStep = DateTime.Now;
                            }
                            else
                            {
                                m_rtuClient[nIndex].m_nDisConnectStep = 0;
                            }
                        }
                        else if (m_rtuClient[nIndex].m_nDisConnectStep == 4)
                        {
                            if (m_rtuClient[nIndex].m_bThreadRun)
                            {
                                TimeSpan ts = DateTime.Now - m_rtuClient[nIndex].m_dtDisConnectStep;

                                if (Math.Abs(ts.TotalSeconds) > 5)
                                {
                                    //  칸을 비우기 전에 단계를 지운다(전에는 null 로 만든 뒤 접근해 매번 예외가 났다)
                                    m_rtuClient[nIndex].m_nDisConnectStep = 0;
                                    m_rtuClient[nIndex] = null;
                                }
                            }
                            else
                            {
                                m_rtuClient[nIndex].m_nDisConnectStep = 0;
                                m_rtuClient[nIndex] = null;
                            }
                        }
                        else if (m_rtuClient[nIndex].m_nDisConnectStep == -1)
                        {
                            //                                m_tcpClient[nIndex].processSocketException();
                            m_rtuClient[nIndex].m_nConnectStep = 3;
                        }
                    }
                    else
                    {
                        if (m_rtuClient[nIndex].m_nConnectStep == 0)
                        {
                            if (m_bServerRun && !m_rtuClient[nIndex].m_bConnectionStatus && m_rtuClient[nIndex].m_bPauseThread)
                            {
                                if (g_clsSqlServer.m_clsSettingInfo[nIndex].bUSED)
                                {
                                    //  m_tcpClient[nIndex].setPause(false);

                                    m_rtuClient[nIndex].RtuConnect();
                                }
                            }
                        }
                        else if (m_rtuClient[nIndex].m_nConnectStep == 1)
                        {
                            m_rtuClient[nIndex].RtuConnect();
                        }
                        else if (m_rtuClient[nIndex].m_nConnectStep == 2)
                        {
                            TimeSpan ts = DateTime.Now - m_rtuClient[nIndex].m_dtConnectStep;

                            if (Math.Abs(ts.TotalSeconds) > 30)
                            {
                                m_rtuClient[nIndex].processRtuException();
                                m_rtuClient[nIndex].m_nConnectStep = 1;
                            }
                        }
                        else if (m_rtuClient[nIndex].m_nConnectStep == 3)
                        {
                            m_rtuClient[nIndex].runFirstStep();
                            m_rtuClient[nIndex].m_nConnectStep = 0;
                        }
                        else if (m_rtuClient[nIndex].m_nConnectStep == -1)
                        {
                            m_rtuClient[nIndex].processRtuException();
                            m_rtuClient[nIndex].m_nConnectStep = 1;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                logTimerException("runDeviceNetwork", ex);
            }
        }

        private void runGatewayStatus()
        {
            try
            {
                Int32 i;

                for (i = 0; i < 32; i++ )
                {
                    m_clsGateway[i].checkConnections();
                }
            }
            catch (Exception ex)
            {
                logTimerException("runGatewayStatus", ex);
            }
        }

        private void timerMainLog()
        {
            Int32 nIndex;

            if (m_bDaqRun)
            {
                if (m_JsonList.Count > 0)
                {
                    runSQLite();
                }
            }

            runDeviceLog();

            if (m_rtuClient.Count > 0)
            {
                for (nIndex = 0; nIndex < m_nDeviceNum; nIndex++)
                {
                    checkDeviceSetting(nIndex);
                    runDeviceNetwork(nIndex);
                }
            }

            runGatewayStatus();

            bool bServerRun = m_bServerRun;
            EnqueueWcf(() =>
            {
                try
                {
                    if (m_EssPcsServiceProxy == null) return;

                    m_EssPcsServiceProxy.SetServerStatus(bServerRun);

                    clsProgramInfo clsInfo = m_EssPcsServiceProxy.GetProgramInfo();

                    if (clsInfo.bReqShow)
                    {
                        clsInfo.bReqShow = false;
                        this.BeginInvoke(new Action(runShow));
                    }

                    if (clsInfo.bReqHide)
                    {
                        clsInfo.bReqHide = false;
                        this.BeginInvoke(new Action(runHide));
                    }

                    m_EssPcsServiceProxy.SetProgramInfo(clsInfo);
                }
                catch { }
            });
        }

        private void runShow()
        {
            if (!this.Visible)
            {
                this.Visible = true;
                Tray.Visible = false;
                this.WindowState = FormWindowState.Maximized;
                this.ShowInTaskbar = true;
            }
        }

        private void runHide()
        {
            if (this.Visible)
            {
                this.Visible = false;
                Tray.Visible = true;
                this.ShowInTaskbar = false;
            }
        }

        /// <summary>
        /// EMS 1초 주기 실행.
        /// - S1~S6 은 서로 상관없이 각자 자기 시간에 실행한다. ESS 시나리오(S2·S3·S5·S6)가 실행 중이 아니면 ESS 는 일반운영이다(S1·S4 는 PV 만 다룬다).
        ///   버전 2(구간 지령) 시나리오는 runEms_EssSegments, 버전 1 은 기존 함수를 그대로 쓴다.
        /// </summary>
        private void runEms()
        {
            //  PCS 클라이언트(0번)나 PV UDP 가 아직 없으면 이번 주기는 지령 없이 넘어간다.
            //  아래 EMS 함수들은 m_rtuClient[0]·m_UdpClient 를 null 검사 전에 읽으므로 입구에서 막는다.
            string strSkip = null;

            if (m_rtuClient == null || m_rtuClient.Count == 0 || m_rtuClient[0] == null)
            {
                strSkip = "PCS 장치 없음";
            }
            else if (m_UdpClient == null)
            {
                strSkip = "PV UDP 없음";
            }

            if (strSkip != null)
            {
                if (strSkip != m_strEmsSkipReason)
                {
                    m_strEmsSkipReason = strSkip;
                    clsLog.addSystemLog(clsSimClock.LogTag() + "EMS 건너뜀 : " + strSkip);
                }

                return;
            }

            m_strEmsSkipReason = null;

            DateTime dtNow = clsClock.NowMinute();

            clsScenarioCommandSet set = m_scenarioCommandSet;
            enEmsMode mode = enEmsMode.General;
            bool bEssScenario = false;     //  ESS 를 다루는 시나리오(S2·S3·S5·S6)가 실행 중인지

            //  S1~S6 은 각자 자기 시간에 실행한다
            //  S1
            applyPvLimits(clsEmsPlanner.PvLimits(set.PvCurtailment, dtNow), m_bPvLimitedS1, m_fPvSentS1, set.PvCurtailment);
            if (clsEmsPlanner.InWindow(set.PvCurtailment, dtNow)) mode = enEmsMode.S1;

            //  S2
            if (clsEmsPlanner.InWindow(set.PvEssControl, dtNow))
            {
                if (set.PvEssControl.IsVersion2) runEms_EssSegments(set.PvEssControl, dtNow);
                else runEms_PvEssControl(set.PvEssControl);
                mode = enEmsMode.S2;
                bEssScenario = true;
            }

            //  S3
            if (clsEmsPlanner.InWindow(set.EssFrequencySupport, dtNow))
            {
                if (set.EssFrequencySupport.IsVersion2) runEms_EssSegments(set.EssFrequencySupport, dtNow);
                else runEms_FrequencySupport(set.EssFrequencySupport);
                mode = enEmsMode.S3;
                bEssScenario = true;
            }

            //  S4
            applyPvLimits(clsEmsPlanner.PvLimits(set.S4PvCurtailment, dtNow), m_bPvLimitedS4, m_fPvSentS4, set.S4PvCurtailment);
            if (clsEmsPlanner.InWindow(set.S4PvCurtailment, dtNow)) mode = enEmsMode.S4;

            //  S5
            if (clsEmsPlanner.InWindow(set.S5PvEssControl, dtNow))
            {
                runEms_EssSegments(set.S5PvEssControl, dtNow);
                mode = enEmsMode.S5;
                bEssScenario = true;
            }

            //  S6
            if (clsEmsPlanner.InWindow(set.S6FrequencySupport, dtNow))
            {
                runEms_EssSegments(set.S6FrequencySupport, dtNow);
                mode = enEmsMode.S6;
                bEssScenario = true;
            }

            //  ESS 시나리오가 실행 중이 아니면 ESS 는 일반운영(S1·S4 시간에도).
            //  EMS RUN 은 시나리오 운영에도 쓰이므로, 일반운영은 [일반운영 동작] 이 선택됐을 때만 한다.
            if (bEssScenario)
            {
                m_bEssIdleStopDone = false;
            }
            else if (chkEssGeneralRun.Checked)
            {
                m_bEssIdleStopDone = false;
                runEms_General();
            }
            else
            {
                stopEssWhenNoControl();
            }

            //  운영모드 콤보 표시: 실행 중인 시나리오
            int nIndex = (int)mode;

            if (nIndex < comboBoxOperationMode.Items.Count && comboBoxOperationMode.SelectedIndex != nIndex)
            {
                comboBoxOperationMode.SelectedIndex = nIndex;
            }
        }
    }
}

