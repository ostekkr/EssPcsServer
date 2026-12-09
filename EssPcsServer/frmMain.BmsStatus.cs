using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using EssBmsService;

namespace EssPcsServer
{
    public partial class frmMain
    {
        //  Device Log 아래에 붙이는 BMS 상태 표시와 PCS DC Link 전압 0 오류 표시

        /// <summary>BMS 서버에서 마지막으로 받은 정보(WCF 큐 스레드가 넣고 화면 타이머가 읽는다)</summary>
        private volatile clsEssBmsInfo m_lastBmsInfo = null;

        /// <summary>BMS 서버가 응답하는지(GetServerStatus)</summary>
        private volatile bool m_bBmsServerOk = false;

        private Panel m_pnlBmsStatus;
        private Label m_lblDcLinkError;
        private ListView m_lvBmsStatus;

        /// <summary>DC Link 전압이 이 값(V) 이하이면 0 으로 본다</summary>
        private const float DC_LINK_ZERO_V = 1.0f;

        /// <summary>DC Link 0 V 가 이 시간(초) 이어지면 오류로 표시한다(기동 직후·순간 값 제외)</summary>
        private const int DC_LINK_ZERO_SEC = 3;

        private DateTime m_dtDcLinkZeroSince = DateTime.MinValue;
        private bool m_bDcLinkZeroError = false;

        /// <summary>Device Log(장치 로그) 아래에 BMS 상태 패널을 만든다.</summary>
        private void initBmsStatusPanel()
        {
            m_pnlBmsStatus = new Panel();
            m_pnlBmsStatus.Dock = DockStyle.Bottom;
            m_pnlBmsStatus.Height = 196;
            m_pnlBmsStatus.Padding = new Padding(4, 2, 4, 4);

            Label lblTitle = new Label();
            lblTitle.Text = "> BMS 상태";
            lblTitle.Dock = DockStyle.Top;
            lblTitle.Height = 20;
            lblTitle.TextAlign = ContentAlignment.MiddleLeft;

            m_lblDcLinkError = new Label();
            m_lblDcLinkError.Dock = DockStyle.Top;
            m_lblDcLinkError.Height = 22;
            m_lblDcLinkError.TextAlign = ContentAlignment.MiddleLeft;
            m_lblDcLinkError.ForeColor = Color.White;
            m_lblDcLinkError.BackColor = Color.Firebrick;
            m_lblDcLinkError.Font = new Font(this.Font, FontStyle.Bold);
            m_lblDcLinkError.Visible = false;

            m_lvBmsStatus = new ListView();
            m_lvBmsStatus.Dock = DockStyle.Fill;
            m_lvBmsStatus.View = View.Details;
            m_lvBmsStatus.FullRowSelect = true;
            m_lvBmsStatus.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            m_lvBmsStatus.Columns.Add("항목", 150);
            m_lvBmsStatus.Columns.Add("값", 260);
            m_lvBmsStatus.Columns.Add("항목", 150);
            m_lvBmsStatus.Columns.Add("값", 300);

            string[,] rows =
            {
                { "BMS 통신", "갱신 시각" },
                { "SOC", "SOH" },
                { "랙 전압", "랙 전류 (+충전 / -방전)" },
                { "모듈 온도 최고/최저/평균", "셀 전압 최고/최저/평균" },
                { "운전 SOC 범위", "운전 전압 범위" },
                { "PCS DC Link 전압", "BMS 경고·고장" },
            };

            for (int i = 0; i < rows.GetLength(0); i++)
            {
                ListViewItem item = new ListViewItem(rows[i, 0]);
                item.SubItems.Add("-");
                item.SubItems.Add(rows[i, 1]);
                item.SubItems.Add("-");
                m_lvBmsStatus.Items.Add(item);
            }

            //  도킹 순서: 제목·오류 줄(위) → 표(나머지)
            m_pnlBmsStatus.Controls.Add(m_lvBmsStatus);
            m_pnlBmsStatus.Controls.Add(m_lblDcLinkError);
            m_pnlBmsStatus.Controls.Add(lblTitle);

            //  Device Log 영역: 제목(위) → BMS 패널(아래) → 장치 로그(나머지)
            splitContainerControl1.Panel2.Controls.Add(m_pnlBmsStatus);
            m_pnlBmsStatus.BringToFront();
            c1TopicBarDevice.BringToFront();
        }

        private void setBmsCell(int nRow, int nCol, string strText)
        {
            if (m_lvBmsStatus == null || nRow >= m_lvBmsStatus.Items.Count)
            {
                return;
            }

            ListViewItem.ListViewSubItem sub = m_lvBmsStatus.Items[nRow].SubItems[nCol];

            if (sub.Text != strText)
            {
                sub.Text = strText;
            }
        }

        /// <summary>참인 경고·고장 비트 이름(앞의 bitNN_ 은 뗀다). 없으면 "없음".</summary>
        private static string rackAlarmText(clsRackStatus rs)
        {
            if (rs == null)
            {
                return "-";
            }

            string[] names = rs.GetType().GetFields()
                .Where(f => f.FieldType == typeof(bool) && (bool)f.GetValue(rs))
                .Select(f => System.Text.RegularExpressions.Regex.Replace(f.Name, @"^bit\d+_", ""))
                .Where(n => !n.Equals("Standby", StringComparison.OrdinalIgnoreCase)
                         && !n.Equals("Charging", StringComparison.OrdinalIgnoreCase)
                         && !n.Equals("Discharging", StringComparison.OrdinalIgnoreCase)
                         && !n.Equals("Idle", StringComparison.OrdinalIgnoreCase))
                .ToArray();

            return names.Length == 0 ? "없음" : string.Join(", ", names);
        }

        /// <summary>BMS 상태 패널과 DC Link 0 V 오류 표시를 갱신한다(화면 타이머에서 호출).</summary>
        private void updateBmsStatusPanel()
        {
            if (m_lvBmsStatus == null)
            {
                return;
            }

            clsEssBmsInfo b = m_lastBmsInfo;
            bool bValid = isBmsSocValid();

            if (b == null)
            {
                setBmsCell(0, 1, m_bBmsServerOk ? "BMS 정보 없음" : "BMS 서버 연결 안 됨");
            }
            else
            {
                setBmsCell(0, 1, !m_bBmsServerOk ? "BMS 서버 연결 안 됨" : (bValid ? "정상" : "갱신 없음 (SoC 사용 안 함)"));
                setBmsCell(0, 3, b.dtTime.ToString("yyyy-MM-dd HH:mm:ss"));
                setBmsCell(1, 1, string.Format("{0:0.0} %", b.fSoc));
                setBmsCell(1, 3, string.Format("{0:0.0} %", b.fSoh));
                setBmsCell(2, 1, string.Format("{0:0.0} V", b.fBmsVoltage));
                setBmsCell(2, 3, string.Format("{0:0.0} A", b.fBmsCurrent));
                setBmsCell(3, 1, string.Format("{0:0.0} / {1:0.0} / {2:0.0} ℃", b.fBmsTempMax, b.fBmsTempMin, b.fBmsTempAvg));
                setBmsCell(3, 3, string.Format("{0:0.000} / {1:0.000} / {2:0.000} V", b.fCellVoltMax, b.fCellVoltMin, b.fCellVoltAvg));
                setBmsCell(4, 1, string.Format("{0:0.0} ~ {1:0.0} %", b.fOperatingSocMin, b.fOperatingSocMax));
                setBmsCell(4, 3, string.Format("{0:0.0} ~ {1:0.0} V", b.fOperatingVoltageMin, b.fOperatingVoltageMax));
                setBmsCell(5, 3, rackAlarmText(b.rackStatus));
            }

            checkDcLinkVoltage();
            updateOutputBlock(b, bValid);
        }

        /// <summary>
        /// BMS 가 알려 주는 DC LINK 상태. BMS 에는 DC LINK 전용 레지스터가 없어 BMS 서버와 같은 규칙을 쓴다:
        /// 레지스터 50(운전 모드)의 b1 충전·b2 방전·b3 Idle(RELAY ON)이 모두 0 이면 OFF.
        /// BMS 정보가 없거나 갱신이 끊겼으면 모름(false)으로 본다.
        /// </summary>
        private static bool isBmsDcLinkOff(clsEssBmsInfo b, bool bValid)
        {
            if (b == null || !bValid || b.rackStatus == null)
            {
                return false;
            }

            return !(b.rackStatus.bit01_Charging || b.rackStatus.bit02_Discharging || b.rackStatus.bit03_Idle);
        }

        /// <summary>
        /// DC LINK OFF(BMS 운전 모드 또는 PCS DC Link 0 V)이면 PCS 출력 제어 명령 송신을 막는다.
        /// 정지 명령은 막지 않는다. 막힘·풀림이 바뀔 때 Device Log·시스템 로그에 한 번 남긴다.
        /// </summary>
        private void updateOutputBlock(clsEssBmsInfo b, bool bValid)
        {
            if (m_rtuClient.Count == 0 || m_rtuClient[0] == null)
            {
                return;
            }

            bool bBmsOff = isBmsDcLinkOff(b, bValid);
            bool bBlock = bBmsOff || m_bDcLinkZeroError;
            string strReason = bBmsOff ? "BMS 운전 모드 충전·방전·Idle 모두 0" : (m_bDcLinkZeroError ? "PCS DC Link 0 V" : "");

            clsRtuClient c = m_rtuClient[0];
            bool bPrev = c.m_bBlockOutput;
            c.m_strBlockOutputReason = strReason;

            if (bBlock && !bPrev)
            {
                c.m_bBlockOutputLogged = false;
                c.m_bBlockOutput = true;
                c.addStatusMessage("DC LINK OFF : PCS 출력 제어 명령 송신 금지 (" + strReason + ")");
            }
            else if (!bBlock && bPrev)
            {
                c.m_bBlockOutput = false;
                c.m_bBlockOutputLogged = false;
                c.addStatusMessage("DC LINK ON : PCS 출력 제어 명령 송신 허용");
            }

            //  빨간 줄: DC Link 0 V 오류 문구가 우선, BMS 가 OFF 라고 할 때도 표시
            if (m_bDcLinkZeroError)
            {
                m_lblDcLinkError.Text = "  오류 : PCS DC Link 전압 0 V - BMS DC 접촉기(DC Link ON)와 배터리 연결을 확인하세요 / 출력 제어 명령 송신 금지";
                m_lblDcLinkError.Visible = true;
            }
            else if (bBmsOff)
            {
                m_lblDcLinkError.Text = "  DC LINK OFF (BMS 운전 모드) - 출력 제어 명령 송신 금지, DC LINK ON 필요";
                m_lblDcLinkError.Visible = true;
            }
            else
            {
                m_lblDcLinkError.Visible = false;
            }
        }

        /// <summary>
        /// PCS DC Link 전압(입력 레지스터 7)이 0 이면 오류를 표시한다.
        /// PCS 와 통신 중이고 최근(10초 안) 받은 값일 때만 판단하며, 3초 넘게 이어질 때 오류로 본다.
        /// 오류가 생기거나 풀릴 때 Device Log·시스템 로그에 한 번 남긴다.
        /// </summary>
        private void checkDcLinkVoltage()
        {
            if (m_rtuClient.Count == 0 || m_rtuClient[0] == null)
            {
                return;
            }

            EssPcsService.clsEssPcsTrendInfo t = m_rtuClient[0].m_TrendInfo;
            //  실제로 받은 값만 판단한다(접속 전·통신 끊김이면 0 V 로 보지 않음)
            bool bFresh = m_rtuClient[0].m_dtTrendReceived != DateTime.MinValue
                       && (DateTime.Now - m_rtuClient[0].m_dtTrendReceived).TotalSeconds <= 10;

            setBmsCell(5, 1, bFresh ? string.Format("{0:0.0} V", t.fBatteryVoltage) : "-");

            bool bZero = bFresh && t.fBatteryVoltage <= DC_LINK_ZERO_V;

            if (bZero)
            {
                if (m_dtDcLinkZeroSince == DateTime.MinValue)
                {
                    m_dtDcLinkZeroSince = DateTime.Now;
                }

                if (!m_bDcLinkZeroError && (DateTime.Now - m_dtDcLinkZeroSince).TotalSeconds >= DC_LINK_ZERO_SEC)
                {
                    m_bDcLinkZeroError = true;
                    string strMsg = "오류 : PCS DC Link 전압 0 V - BMS DC 접촉기(DC Link ON)와 배터리 연결을 확인하세요";
                    m_lblDcLinkError.Text = "  " + strMsg;
                    m_lblDcLinkError.Visible = true;
                    m_rtuClient[0].addStatusMessage(strMsg);
                }
            }
            else
            {
                m_dtDcLinkZeroSince = DateTime.MinValue;

                if (m_bDcLinkZeroError && bFresh)
                {
                    m_bDcLinkZeroError = false;
                    m_lblDcLinkError.Visible = false;
                    m_rtuClient[0].addStatusMessage(string.Format("PCS DC Link 전압 정상 ({0:0.0} V)", t.fBatteryVoltage));
                }
            }
        }
    }
}
