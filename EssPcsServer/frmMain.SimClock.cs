using System;
using System.Drawing;
using System.Globalization;

namespace EssPcsServer
{
    public partial class frmMain
    {
        private frmSimClock m_frmSimClock = null;
        private string m_strTitleBeforeSimClock = null;

        /// <summary>리본 [기본] 탭에 "시뮬레이션" 그룹을 붙이고, 명령줄로 받은 시뮬레이션 시계를 시작 후 연다.</summary>
        private void initSimClock()
        {
            C1.Win.Ribbon.RibbonGroup grp = new C1.Win.Ribbon.RibbonGroup();
            grp.Name = "ribbonGroupSimClock";
            grp.Text = "시뮬레이션";

            C1.Win.Ribbon.RibbonButton btn = new C1.Win.Ribbon.RibbonButton();
            btn.Name = "menuStripMainSimClock";
            btn.Text = "시뮬레이션 시계";
            Icon ico = frmSimClock.LoadClockIcon(16);
            btn.IconSet.Add(new C1.Framework.C1BitmapIcon(null, new Size(16, 16), Color.Transparent,
                (ico != null) ? (Image)ico.ToBitmap() : global::EssPcsServer.Properties.Resources.application_event_16));
            btn.Click += (s, e) => openSimClock(DateTime.Now, 60);

            grp.Items.Add(btn);

            //  [도움말] 그룹 앞에 둔다
            int nHelp = tabBasic.Groups.IndexOf(ribbonGroupHelp);

            if (nHelp >= 0)
            {
                tabBasic.Groups.Insert(nHelp, grp);
            }
            else
            {
                tabBasic.Groups.Add(grp);
            }

            //  자동 시험용: EssPcsServer.exe --simclock 2026-11-29T08:55 --simspeed 60
            DateTime dtStart;
            double dSpeed;

            if (getSimClockArgs(out dtStart, out dSpeed))
            {
                this.Load += (s, e) => this.BeginInvoke(new Action(() => openSimClock(dtStart, dSpeed)));
            }
        }

        private static bool getSimClockArgs(out DateTime dtStart, out double dSpeed)
        {
            dtStart = DateTime.Now;
            dSpeed = 60;
            bool bFound = false;
            string[] args = Environment.GetCommandLineArgs();

            for (int i = 1; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--simclock", StringComparison.OrdinalIgnoreCase))
                {
                    DateTime dt;
                    string[] formats = { "yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss", "HH:mm" };

                    if (DateTime.TryParseExact(args[i + 1], formats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out dt))
                    {
                        dtStart = dt;   //  "HH:mm" 만 주면 오늘 날짜
                        bFound = true;
                    }
                }
                else if (string.Equals(args[i], "--simspeed", StringComparison.OrdinalIgnoreCase))
                {
                    double d;

                    if (double.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d > 0)
                    {
                        dSpeed = d;
                    }
                }
            }

            return bFound;
        }

        /// <summary>시뮬레이션 시계 화면을 연다. 이미 열려 있으면 앞으로 가져온다.</summary>
        private void openSimClock(DateTime dtStart, double dSpeed)
        {
            if (m_frmSimClock != null && !m_frmSimClock.IsDisposed)
            {
                m_frmSimClock.WindowState = System.Windows.Forms.FormWindowState.Normal;
                m_frmSimClock.Activate();
                return;
            }

            m_frmSimClock = new frmSimClock(dtStart, dSpeed, onSimClockActiveChanged);
            m_frmSimClock.FormClosed += (s, e) => { m_frmSimClock = null; };
            m_frmSimClock.Show();
        }

        private void onSimClockActiveChanged(bool bActive)
        {
            if (m_strTitleBeforeSimClock == null)
            {
                m_strTitleBeforeSimClock = this.Text;
            }

            this.Text = bActive ? m_strTitleBeforeSimClock + " [시뮬레이션 시계]" : m_strTitleBeforeSimClock;

            //  모의 시각이 바뀌면 이전 판단 문자열과 같아도 다시 기록되도록 한다.
            m_strLastEssDecision = "";
        }
    }
}
