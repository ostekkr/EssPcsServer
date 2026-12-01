using System;
using System.Windows.Forms;

namespace EssPcsServer
{
    public partial class frmMain
    {
        //  작업 표시줄은 실행 파일 경로로 캐시해 둔 예전 아이콘(서버+DB)을 계속 보여 줬다.
        //  메인 창에 앱 ID 와 아이콘 파일(창 아이콘 ess-pcs 를 꺼낸 것)을 직접 지정해 새 아이콘이 보이게 한다.
        //  (시뮬레이션 시계 창과 같은 방식. 시계 창은 따로 AMITEK.EssPcsServer.SimClock 으로 묶인다.)
        private const string MAIN_APP_ID = Program.APP_ID;   //  프로세스와 같은 묶음 ID(시뮬레이션 시계 창만 따로)

        private void initTaskbarIcon()
        {
            this.HandleCreated += (s, e) => applyTaskbarIcon();

            if (IsHandleCreated)
            {
                applyTaskbarIcon();
            }
        }

        private void applyTaskbarIcon()
        {
            string strIconFile = saveMainIconFile();
            string strRelaunch = "\"" + Application.ExecutablePath + "\"";

            clsTaskbarAppId.Set(Handle, MAIN_APP_ID, strRelaunch, Text,
                (strIconFile != null) ? strIconFile + ",0" : null);
        }

        /// <summary>
        /// 창 아이콘을 %LOCALAPPDATA%\AMITEK\EssPcsServer\ess-pcs.ico 로 저장한다(내용이 같으면 그대로 둔다).
        /// 작업 표시줄 아이콘은 디스크의 파일 경로로만 지정할 수 있어서다. 실패하면 null.
        /// </summary>
        private string saveMainIconFile()
        {
            try
            {
                if (Icon == null)
                {
                    return null;
                }

                byte[] data;

                using (System.IO.MemoryStream ms = new System.IO.MemoryStream())
                {
                    Icon.Save(ms);
                    data = ms.ToArray();
                }

                string strDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"AMITEK\EssPcsServer");
                string strFile = System.IO.Path.Combine(strDir, "ess-pcs.ico");

                System.IO.Directory.CreateDirectory(strDir);

                if (!System.IO.File.Exists(strFile) || !sameBytes(System.IO.File.ReadAllBytes(strFile), data))
                {
                    System.IO.File.WriteAllBytes(strFile, data);
                }

                return strFile;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static bool sameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
            {
                return false;
            }

            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }

            return true;
        }
    }
}
