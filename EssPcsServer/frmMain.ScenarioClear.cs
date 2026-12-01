using System;
using System.Drawing;
using System.Windows.Forms;

namespace EssPcsServer
{
    public partial class frmMain
    {
        /// <summary>[기본] 탭 "파일" 그룹의 [새로 고침] 바로 아래에 [시나리오 초기화] 버튼을 붙인다.</summary>
        private void initScenarioClearButton()
        {
            C1.Win.Ribbon.RibbonButton btn = new C1.Win.Ribbon.RibbonButton();
            btn.Name = "btnScenarioClear";
            btn.Text = "시나리오 초기화";
            btn.IconSet.Add(new C1.Framework.C1BitmapIcon(null, new Size(16, 16), Color.Transparent, global::EssPcsServer.Properties.Resources.event_delete2));
            btn.Click += (s, e) => clearScenarios();

            int nRefresh = ribbonGroupFile.Items.IndexOf(menuStripMainFileRefresh);

            if (nRefresh >= 0)
            {
                ribbonGroupFile.Items.Insert(nRefresh + 1, btn);
            }
            else
            {
                ribbonGroupFile.Items.Add(btn);
            }

            initScenarioRowMenu();
        }

        /// <summary>
        /// 시나리오 운영 정보에서 S1~S6 항목(또는 그 아래 항목)을 오른쪽 버튼으로 누르면
        /// [시나리오 초기화] 메뉴를 띄워 그 시나리오 하나만 지운다.
        /// </summary>
        private void initScenarioRowMenu()
        {
            //  속성 그리드는 오른쪽 버튼에 자체 메뉴(Reset)를 띄우므로, 그 메뉴를 [시나리오 초기화] 하나로 바꾼다
            commandPropertyGridControl.PopupMenuShowing += (s, e) =>
            {
                e.Menu.Items.Clear();

                if (e.Row == null || e.Row.Properties == null || string.IsNullOrEmpty(e.Row.Properties.FieldName))
                {
                    e.Allow = false;
                    return;
                }

                //  아래 항목을 눌러도 맨 위 시나리오 칸(예: "S4View.TimeSlots" → "S4View")으로 본다
                string strSlot = e.Row.Properties.FieldName.Split('.')[0];

                if (!m_scenarioCommandSet.HasSlot(strSlot))
                {
                    e.Allow = false;
                    return;
                }

                DevExpress.Utils.Menu.DXMenuItem item = new DevExpress.Utils.Menu.DXMenuItem("시나리오 초기화", (o, a) => clearScenarioSlot(strSlot));
                item.Image = global::EssPcsServer.Properties.Resources.event_delete2;
                e.Menu.Items.Add(item);
                commandPropertyGridControl.FocusedRow = e.Row;
            };
        }

        /// <summary>시나리오 목록의 한 칸만 지운다. 다음 EMS 판단에서 그 시나리오의 제어는 해제된다.</summary>
        private void clearScenarioSlot(string strSlot)
        {
            if (strSlot == null || !m_scenarioCommandSet.HasSlot(strSlot))
            {
                return;
            }

            if (MessageBox.Show("선택한 시나리오를 지웁니다.\n계속하시겠습니까?", "시나리오 초기화", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            string strName = m_scenarioCommandSet.ClearSlot(strSlot);

            m_strLastEssDecision = "";

            commandPropertyGridControl.SelectedObject = m_scenarioCommandSet;
            commandPropertyGridControl.Refresh();

            clsLog.addSystemLog(clsSimClock.LogTag() + "시나리오 초기화 : 사용자가 " + strName + " 시나리오를 지움");
        }

        /// <summary>
        /// 서버가 들고 있는 시나리오(S1~S6)를 모두 지운다.
        /// - 다음 EMS 판단에서 PV 상한은 해제 절차(해제값 전송 또는 주기 전송 중지)를 밟고, ESS 는 일반운영으로 돌아간다.
        /// - 마지막으로 받은 JSON(m_strLastScenarioJson)은 그대로 둔다. Setting 이 같은 내용을 다시 보내도 다시 채우지 않고,
        ///   내용이 바뀐 JSON 이 와야 다시 들어온다.
        /// </summary>
        private void clearScenarios()
        {
            if (MessageBox.Show("서버가 가지고 있는 시나리오를 모두 지웁니다.\n계속하시겠습니까?", "시나리오 초기화", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            m_scenarioCommandSet.Clear();

            m_strLastEssDecision = "";

            commandPropertyGridControl.SelectedObject = m_scenarioCommandSet;
            commandPropertyGridControl.Refresh();

            clsLog.addSystemLog(clsSimClock.LogTag() + "시나리오 초기화 : 사용자가 서버의 시나리오를 모두 지움");
        }
    }
}
