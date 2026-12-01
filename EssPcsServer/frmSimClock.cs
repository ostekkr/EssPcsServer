using System;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace EssPcsServer
{
    /// <summary>
    /// 시뮬레이션 시계 화면.
    /// 이 창이 열려 있는 동안 EMS 는 모의 시각으로 동작하고, 닫으면 PC 시각으로 돌아간다.
    /// </summary>
    public class frmSimClock : Form
    {
        private static readonly double[] SPEEDS = { 1, 10, 30, 60, 120, 300 };

        private readonly DateTime m_dtInitial;
        private readonly double m_dInitialSpeed;
        private readonly Action<bool> m_onActiveChanged;

        private Label lblSimTime;
        private Label lblSimDate;
        private Label lblPcTime;
        private Label lblState;
        private Label lblSpeedInfo;
        private Label lblWarn;
        private DateTimePicker dtpStart;
        private Button btnApplyTime;
        private Button btnRunPause;
        private Button btnAdd10m;
        private Button btnAdd1h;
        private Button btnNowPc;
        private Button[] btnSpeeds;
        private Timer timerUpdate;

        //  화면 색(시안): 상태 카드·안내 상자 바탕, 진행·일시정지 표시, 선택된 배속 단추
        private static readonly Color COLOR_CARD = Color.FromArgb(246, 247, 249);
        private static readonly Color COLOR_INFO = Color.FromArgb(242, 242, 242);
        private static readonly Color COLOR_BORDER = Color.FromArgb(205, 205, 205);
        private static readonly Color COLOR_RUN_BACK = Color.FromArgb(232, 245, 233);
        private static readonly Color COLOR_RUN_TEXT = Color.FromArgb(46, 125, 50);
        private static readonly Color COLOR_PAUSE_BACK = Color.FromArgb(255, 243, 224);
        private static readonly Color COLOR_PAUSE_TEXT = Color.FromArgb(230, 81, 0);
        private static readonly Color COLOR_SEL_BACK = Color.FromArgb(227, 242, 253);
        private static readonly Color COLOR_SEL_TEXT = Color.FromArgb(21, 101, 192);
        private static readonly Color COLOR_SEL_BORDER = Color.FromArgb(100, 160, 230);

        /// <param name="dtStart">처음 모의 시각</param>
        /// <param name="dSpeed">처음 배속</param>
        /// <param name="onActiveChanged">활성(true)·해제(false) 때 부른다(메인 창 제목 표시 등)</param>
        public frmSimClock(DateTime dtStart, double dSpeed, Action<bool> onActiveChanged)
        {
            m_dtInitial = dtStart;
            m_dInitialSpeed = clsSimClock.ClampSpeed(dSpeed);
            m_onActiveChanged = onActiveChanged;

            BuildLayout();

            //  여러 크기가 든 아이콘을 그대로 지정한다(제목줄 16, 작업 표시줄 32/48 을 Windows 가 고른다).
            Icon ico = LoadClockIcon(0);

            if (ico != null)
            {
                Icon = ico;
            }
        }

        /// <summary>시뮬레이션 시계 아이콘(simclock.ico, 포함 리소스). nSize 가 0 이하면 모든 크기를 담은 아이콘. 없으면 null.</summary>
        public static Icon LoadClockIcon(int nSize)
        {
            try
            {
                using (System.IO.Stream s = typeof(frmSimClock).Assembly.GetManifestResourceStream("EssPcsServer.simclock.ico"))
                {
                    if (s == null) return null;
                    return (nSize > 0) ? new Icon(s, nSize, nSize) : new Icon(s);
                }
            }
            catch
            {
                return null;
            }
        }

        private static Button FlatButton(string strText, int x, int y, int w, int h)
        {
            Button b = new Button { Text = strText, Location = new Point(x, y), Size = new Size(w, h), FlatStyle = FlatStyle.Flat, BackColor = Color.White, UseVisualStyleBackColor = false };
            b.FlatAppearance.BorderColor = COLOR_BORDER;
            return b;
        }

        private void BuildLayout()
        {
            Text = "시뮬레이션 시계";
            Font = new Font("맑은 고딕", 10F);
            BackColor = Color.White;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(540, 420);
            ShowInTaskbar = true;

            //  상태 카드: 날짜 · 큰 모의 시각 · PC 시각(왼쪽), 진행 상태 · 배속 뜻(오른쪽)
            Panel pnlCard = new Panel { Location = new Point(16, 14), Size = new Size(508, 116), BackColor = COLOR_CARD, BorderStyle = BorderStyle.FixedSingle };
            lblSimDate = new Label { Location = new Point(12, 8), Size = new Size(300, 22), ForeColor = Color.FromArgb(90, 90, 90) };
            lblSimTime = new Label { Location = new Point(6, 28), Size = new Size(330, 58), Font = new Font("Consolas", 36F, FontStyle.Bold), ForeColor = Color.FromArgb(33, 33, 33) };
            lblPcTime = new Label { Location = new Point(12, 88), Size = new Size(300, 20), ForeColor = Color.Gray, Font = new Font("맑은 고딕", 9F) };
            lblState = new Label { Location = new Point(356, 22), Size = new Size(132, 30), TextAlign = ContentAlignment.MiddleCenter };
            lblSpeedInfo = new Label { Location = new Point(300, 58), Size = new Size(188, 22), TextAlign = ContentAlignment.MiddleRight, ForeColor = Color.FromArgb(90, 90, 90) };
            pnlCard.Controls.AddRange(new Control[] { lblSimDate, lblSimTime, lblPcTime, lblState, lblSpeedInfo });

            //  모의 시각: 날짜·시각 입력, [적용], [PC 시각으로]
            Label lblStart = new Label { Text = "모의 시각", Location = new Point(16, 146), Size = new Size(72, 26), TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.FromArgb(90, 90, 90) };
            dtpStart = new DateTimePicker { Location = new Point(90, 145), Size = new Size(200, 28), Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd HH:mm:ss", ShowUpDown = true };
            btnApplyTime = FlatButton("적용", 298, 143, 70, 32);
            btnNowPc = FlatButton("PC 시각으로", 376, 143, 112, 32);

            //  배속: 단추를 누르면 바로 적용
            Label lblSpeed = new Label { Text = "배속", Location = new Point(16, 190), Size = new Size(72, 26), TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.FromArgb(90, 90, 90) };
            btnSpeeds = new Button[SPEEDS.Length];

            for (int i = 0; i < SPEEDS.Length; i++)
            {
                double dSpeed = SPEEDS[i];
                Button b = FlatButton(dSpeed.ToString(CultureInfo.InvariantCulture) + "×", 90 + i * 68, 187, 62, 32);
                b.Tag = dSpeed;
                b.Click += (s, e) => ApplySpeed(dSpeed);
                btnSpeeds[i] = b;
            }

            //  진행: [일시정지]/[진행], [+10분], [+1시간]
            Label lblRun = new Label { Text = "진행", Location = new Point(16, 234), Size = new Size(72, 26), TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.FromArgb(90, 90, 90) };
            btnRunPause = FlatButton("일시정지", 90, 230, 120, 34);
            btnAdd10m = FlatButton("+10분", 216, 230, 84, 34);
            btnAdd1h = FlatButton("+1시간", 306, 230, 84, 34);

            //  배속이 클 때만 보이는 주의
            lblWarn = new Label { Location = new Point(90, 270), Size = new Size(434, 36), ForeColor = COLOR_PAUSE_TEXT, Font = new Font("맑은 고딕", 9F), Visible = false };

            //  안내 상자
            Panel pnlInfo = new Panel { Location = new Point(16, 312), Size = new Size(508, 92), BackColor = COLOR_INFO };
            Label lblInfo = new Label
            {
                Location = new Point(10, 8),
                Size = new Size(488, 78),
                ForeColor = Color.FromArgb(90, 90, 90),
                Font = new Font("맑은 고딕", 9F),
                Text = "이 창이 열려 있는 동안 EMS(시나리오 구간, 일반운영 충·방전 시간대)는 모의 시각으로 동작합니다. " +
                       "창을 닫으면 PC 시각으로 돌아갑니다.\r\n" +
                       "통신 시간 초과와 BMS SoC 유효 시간은 실제 시간 기준입니다."
            };
            pnlInfo.Controls.Add(lblInfo);

            Controls.AddRange(new Control[] { pnlCard, lblStart, dtpStart, btnApplyTime, btnNowPc, lblSpeed, lblRun, btnRunPause, btnAdd10m, btnAdd1h, lblWarn, pnlInfo });
            Controls.AddRange(btnSpeeds);

            btnApplyTime.Click += (s, e) => { clsSimClock.SetTime(dtpStart.Value); Log(string.Format("모의 시각 변경 : {0:yyyy-MM-dd HH:mm:ss}", dtpStart.Value)); };
            btnNowPc.Click += (s, e) => { DateTime dt = DateTime.Now; dtpStart.Value = dt; clsSimClock.SetTime(dt); Log("모의 시각을 PC 시각으로 맞춤"); };
            btnRunPause.Click += (s, e) =>
            {
                if (clsSimClock.Running) { clsSimClock.Pause(); Log("모의 시각 일시정지"); }
                else { clsSimClock.Resume(); Log("모의 시각 진행"); }
                UpdateDisplay();
            };
            btnAdd10m.Click += (s, e) => { clsSimClock.AddTime(TimeSpan.FromMinutes(10)); Log("모의 시각 +10분"); };
            btnAdd1h.Click += (s, e) => { clsSimClock.AddTime(TimeSpan.FromHours(1)); Log("모의 시각 +1시간"); };

            timerUpdate = new Timer { Interval = 200 };
            timerUpdate.Tick += (s, e) => UpdateDisplay();
        }

        private void ApplySpeed(double d)
        {
            d = clsSimClock.ClampSpeed(d);
            clsSimClock.SetSpeed(d);
            Log(string.Format("배속 변경 : {0}배", d));
            UpdateDisplay();
        }

        private static void Log(string strMsg)
        {
            clsLog.addSystemLog(clsSimClock.LogTag() + "시뮬레이션 시계 : " + strMsg);
        }

        private void UpdateDisplay()
        {
            DateTime dt = clsSimClock.Now();
            bool bRun = clsSimClock.Running;
            double dSpeed = clsSimClock.Speed;

            lblSimDate.Text = dt.ToString("yyyy-MM-dd (ddd)", CultureInfo.GetCultureInfo("ko-KR"));
            lblSimTime.Text = dt.ToString("HH:mm:ss");
            lblPcTime.Text = "PC 시각 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

            lblState.Text = bRun ? "진행 중" : "일시정지";
            lblState.BackColor = bRun ? COLOR_RUN_BACK : COLOR_PAUSE_BACK;
            lblState.ForeColor = bRun ? COLOR_RUN_TEXT : COLOR_PAUSE_TEXT;
            btnRunPause.Text = bRun ? "일시정지" : "진행";

            //  배속의 뜻: 실제 1초에 모의 시각이 얼마나 가는지
            string strPerSec = (dSpeed >= 60) ? string.Format("{0:0.#}분", dSpeed / 60) : string.Format("{0:0.#}초", dSpeed);
            lblSpeedInfo.Text = string.Format("{0}배속 · 1초 = {1}", dSpeed, strPerSec);

            //  EMS 는 1초마다 판단하므로 300배속 이상이면 짧은 구간을 건너뛸 수 있다
            lblWarn.Visible = dSpeed >= 300;
            lblWarn.Text = string.Format("배속이 커서 EMS 판단(1초)마다 {0}이 지나갑니다. 짧은 구간은 건너뛸 수 있습니다.", strPerSec);

            foreach (Button b in btnSpeeds)
            {
                bool bSel = Math.Abs((double)b.Tag - dSpeed) < 0.001;
                b.BackColor = bSel ? COLOR_SEL_BACK : Color.White;
                b.ForeColor = bSel ? COLOR_SEL_TEXT : SystemColors.ControlText;
                b.FlatAppearance.BorderColor = bSel ? COLOR_SEL_BORDER : COLOR_BORDER;
            }
        }

        //  작업 표시줄은 같은 프로그램의 창을 한 묶음으로 보고, 묶음 아이콘을 창 아이콘이 아니라 exe 에서 가져온다.
        //  시계 창에 별도 AppUserModelID 를 주어 따로 묶고, 그 묶음의 아이콘을 시계 아이콘 파일로 지정한다
        //  (RelaunchIconResource 는 RelaunchCommand·RelaunchDisplayNameResource 와 함께 있어야 쓰인다).
        private const string SIM_CLOCK_APP_ID = "AMITEK.EssPcsServer.SimClock";
        private const string SIM_CLOCK_DISPLAY_NAME = "시뮬레이션 시계";

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);

            string strIconFile = ExtractClockIconFile();
            string strRelaunch = "\"" + Application.ExecutablePath + "\"";

            clsTaskbarAppId.Set(Handle, SIM_CLOCK_APP_ID, strRelaunch, SIM_CLOCK_DISPLAY_NAME,
                (strIconFile != null) ? strIconFile + ",0" : null);
        }

        /// <summary>
        /// 포함 리소스 simclock.ico 를 %LOCALAPPDATA%\AMITEK\EssPcsServer\simclock.ico 로 꺼낸다(내용이 같으면 그대로 둔다).
        /// 작업 표시줄 아이콘은 디스크의 파일 경로로만 지정할 수 있어서다. 실패하면 null.
        /// </summary>
        private static string ExtractClockIconFile()
        {
            try
            {
                using (System.IO.Stream s = typeof(frmSimClock).Assembly.GetManifestResourceStream("EssPcsServer.simclock.ico"))
                {
                    if (s == null)
                    {
                        return null;
                    }

                    byte[] data = new byte[s.Length];
                    int nRead = 0;

                    while (nRead < data.Length)
                    {
                        int n = s.Read(data, nRead, data.Length - nRead);
                        if (n <= 0) break;
                        nRead += n;
                    }

                    string strDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"AMITEK\EssPcsServer");
                    string strFile = System.IO.Path.Combine(strDir, "simclock.ico");

                    System.IO.Directory.CreateDirectory(strDir);

                    if (!System.IO.File.Exists(strFile) || !IsSameFile(strFile, data))
                    {
                        System.IO.File.WriteAllBytes(strFile, data);
                    }

                    return strFile;
                }
            }
            catch
            {
                return null;
            }
        }

        private static bool IsSameFile(string strFile, byte[] data)
        {
            byte[] old = System.IO.File.ReadAllBytes(strFile);

            if (old.Length != data.Length)
            {
                return false;
            }

            for (int i = 0; i < old.Length; i++)
            {
                if (old[i] != data[i]) return false;
            }

            return true;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            dtpStart.Value = m_dtInitial;

            clsSimClock.Activate(m_dtInitial, m_dInitialSpeed);
            Log(string.Format("사용 시작 : 모의 시각 {0:yyyy-MM-dd HH:mm:ss}, {1}배속", m_dtInitial, m_dInitialSpeed));

            if (m_onActiveChanged != null) m_onActiveChanged(true);

            UpdateDisplay();
            timerUpdate.Start();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timerUpdate.Stop();

            string strLast = string.Format("{0:yyyy-MM-dd HH:mm:ss}", clsSimClock.Now());
            clsSimClock.Deactivate();
            clsLog.addSystemLog("시뮬레이션 시계 : 사용 끝 (마지막 모의 시각 " + strLast + "), EMS 는 PC 시각으로 동작");

            if (m_onActiveChanged != null) m_onActiveChanged(false);

            base.OnFormClosed(e);
        }
    }

    /// <summary>
    /// 창 하나의 작업 표시줄 속성(묶음 ID, 다시 실행 명령·표시 이름·아이콘)을 바꾼다.
    /// 실패해도 무시한다(그때는 exe 묶음·exe 아이콘으로 보인다).
    /// </summary>
    internal static class clsTaskbarAppId
    {
        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct PROPERTYKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        [StructLayout(LayoutKind.Explicit, Size = 16)]   //  PROPVARIANT 는 32·64비트 모두 16바이트
        private struct PROPVARIANT
        {
            [FieldOffset(0)] public ushort vt;
            [FieldOffset(8)] public IntPtr p;
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint cProps);
            [PreserveSig] int GetAt(uint iProp, out PROPERTYKEY pkey);
            [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
            [PreserveSig] int SetValue(ref PROPERTYKEY key, ref PROPVARIANT pv);
            [PreserveSig] int Commit();
        }

        [DllImport("shell32.dll")]
        private static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore ppv);

        private const ushort VT_LPWSTR = 31;

        //  PKEY_AppUserModel_* 의 fmtid 와 pid
        private static readonly Guid FMTID_APPUSERMODEL = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");
        private const uint PID_RELAUNCH_COMMAND = 2;
        private const uint PID_RELAUNCH_ICON_RESOURCE = 3;
        private const uint PID_RELAUNCH_DISPLAY_NAME = 4;
        private const uint PID_APP_ID = 5;

        /// <param name="strAppId">작업 표시줄 묶음 ID</param>
        /// <param name="strRelaunchCommand">다시 실행 명령(아이콘 지정에 필요)</param>
        /// <param name="strDisplayName">작업 표시줄에 보일 이름</param>
        /// <param name="strIconResource">"아이콘 파일 경로,인덱스". null 이면 아이콘은 지정하지 않는다</param>
        public static void Set(IntPtr hWnd, string strAppId, string strRelaunchCommand, string strDisplayName, string strIconResource)
        {
            IPropertyStore store = null;

            try
            {
                Guid iid = typeof(IPropertyStore).GUID;

                if (SHGetPropertyStoreForWindow(hWnd, ref iid, out store) != 0 || store == null)
                {
                    return;
                }

                if (strIconResource != null && strRelaunchCommand != null && strDisplayName != null)
                {
                    SetString(store, PID_RELAUNCH_COMMAND, strRelaunchCommand);
                    SetString(store, PID_RELAUNCH_DISPLAY_NAME, strDisplayName);
                    SetString(store, PID_RELAUNCH_ICON_RESOURCE, strIconResource);
                }

                SetString(store, PID_APP_ID, strAppId);
                store.Commit();
            }
            catch
            {
            }
            finally
            {
                if (store != null) Marshal.ReleaseComObject(store);
            }
        }

        private static void SetString(IPropertyStore store, uint pid, string strValue)
        {
            IntPtr pStr = Marshal.StringToCoTaskMemUni(strValue);

            try
            {
                PROPERTYKEY key = new PROPERTYKEY { fmtid = FMTID_APPUSERMODEL, pid = pid };
                PROPVARIANT pv = new PROPVARIANT { vt = VT_LPWSTR, p = pStr };

                store.SetValue(ref key, ref pv);
            }
            finally
            {
                Marshal.FreeCoTaskMem(pStr);
            }
        }
    }
}
