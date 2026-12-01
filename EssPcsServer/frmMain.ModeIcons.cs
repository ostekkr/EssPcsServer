using System;
using System.Drawing;

namespace EssPcsServer
{
    public partial class frmMain
    {
        //  운영모드 콤보 순서 = enEmsMode 값(0 일반운영, 1~6 = S1~S6)

        /// <summary>
        /// [실행] 탭 운영모드 콤보를 일반운영 + S1~S6 으로 구성하고 항목별 아이콘을 붙인다.
        /// 그림은 실행 파일에 포함된 16x16 PNG(mode_*.png)이다.
        /// </summary>
        private void initOperationModeIcons()
        {
            ribbonButton1.Text = "일반운영";
            ribbonButton2.Text = "S1. PV 출력제한";
            ribbonButton3.Text = "S2. PV-ESS 연계 제어";
            ribbonButton4.Text = "S3. ESS 주파수 지원";

            setModeIcon(ribbonButton1, "mode_general.png");          //  일반운영: 시계
            setModeIcon(ribbonButton2, "mode_pv_curtail.png");       //  S1 PV 출력제한
            setModeIcon(ribbonButton3, "mode_pv_ess.png");           //  S2 PV-ESS 연계
            setModeIcon(ribbonButton4, "mode_freq.png");             //  S3 주파수 지원

            //  부하감축(ESSLoadReduction)은 S1~S6 에 없는 종류라 콤보에서 뺀다
            comboBoxOperationMode.Items.Remove(ribbonButton5);

            comboBoxOperationMode.Items.Add(newModeItem("S4. 태양광 발전량 감축", "mode_pv_curtail.png"));
            comboBoxOperationMode.Items.Add(newModeItem("S5. 자가소비 PV-ESS 연동", "mode_pv_ess.png"));
            comboBoxOperationMode.Items.Add(newModeItem("S6. 계통 주파수 지원 ESS", "mode_freq.png"));

            comboBoxOperationMode.TextAreaWidth = 180;
        }

        private static C1.Win.Ribbon.RibbonButton newModeItem(string strText, string strIcon)
        {
            C1.Win.Ribbon.RibbonButton btn = new C1.Win.Ribbon.RibbonButton();
            btn.Text = strText;
            setModeIcon(btn, strIcon);
            return btn;
        }

        private static void setModeIcon(C1.Win.Ribbon.RibbonButton btn, string strFile)
        {
            try
            {
                using (System.IO.Stream s = typeof(frmMain).Assembly.GetManifestResourceStream("EssPcsServer." + strFile))
                {
                    if (s == null)
                    {
                        return;
                    }

                    Bitmap bmp = new Bitmap(new Bitmap(s));

                    btn.IconSet.Clear();
                    btn.IconSet.Add(new C1.Framework.C1BitmapIcon(null, new Size(16, 16), Color.Transparent, bmp));
                }
            }
            catch (Exception)
            {
                //  그림을 못 읽으면 기존 아이콘을 그대로 둔다.
            }
        }
    }
}
