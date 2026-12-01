using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using System.Threading;

namespace EssPcsServer
{
    static class Program
    {
        //  작업 표시줄 묶음 ID. 프로세스 전체(메인 창, 대화 상자, 편집기 창)를 이 ID 한 묶음으로 두고,
        //  묶음 아이콘은 메인 창에 지정한 아이콘 파일(frmMain.TaskbarIcon.cs)을 쓴다.
        //  창마다 ID 가 다르면 대화 상자가 실행 파일 기준 묶음으로 떨어져 기본 아이콘이 따로 보인다.
        public const string APP_ID = "AMITEK.EssPcsServer.Main";

        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int SetCurrentProcessExplicitAppUserModelID(string strAppId);

        /// <summary>
        /// 해당 응용 프로그램의 주 진입점입니다.
        /// </summary>
        [STAThread]
        static void Main()
        {
            try
            {
                SetCurrentProcessExplicitAppUserModelID(APP_ID);
            }
            catch (Exception)
            {
            }

            String mtxName = "EssPcsServer";
            Mutex mtx = new Mutex(true, mtxName);

            TimeSpan tsWait = new TimeSpan(0, 0, 1);
            bool success = mtx.WaitOne(tsWait);

            if (!success)
            {
                MessageBox.Show("이미 실행 중입니다.", "ESS-PCS Data Server");
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            frmMain frmM = new frmMain();

            Application.Run(frmM);
        }
    }
}
