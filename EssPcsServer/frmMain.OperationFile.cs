using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Newtonsoft.Json;

namespace EssPcsServer
{
    /// <summary>[일반운영] 탭 설정값을 JSON 파일로 저장·불러오기 위한 형식.</summary>
    public class clsOperationSettingFile
    {
        [JsonProperty("chargeStartHour")] public int ChargeStartHour { get; set; }
        [JsonProperty("chargeStartMin")] public int ChargeStartMin { get; set; }
        [JsonProperty("chargeEndHour")] public int ChargeEndHour { get; set; }
        [JsonProperty("chargeEndMin")] public int ChargeEndMin { get; set; }
        [JsonProperty("chargeSocLimit")] public float ChargeSocLimit { get; set; }
        [JsonProperty("chargeOutputLimit")] public float ChargeOutputLimit { get; set; }

        [JsonProperty("dischargeStartHour")] public int DischargeStartHour { get; set; }
        [JsonProperty("dischargeStartMin")] public int DischargeStartMin { get; set; }
        [JsonProperty("dischargeEndHour")] public int DischargeEndHour { get; set; }
        [JsonProperty("dischargeEndMin")] public int DischargeEndMin { get; set; }
        [JsonProperty("dischargeSocLimit")] public float DischargeSocLimit { get; set; }
        [JsonProperty("dischargeOutputLimit")] public float DischargeOutputLimit { get; set; }

        [JsonProperty("genUse")] public bool GenUse { get; set; }
        [JsonProperty("pvGenZero")] public bool PvGenZero { get; set; }
        [JsonProperty("genOutPower")] public float GenOutPower { get; set; }
        [JsonProperty("genOutPercent")] public float GenOutPercent { get; set; }

        [JsonProperty("controlPeriod")] public int ControlPeriod { get; set; }
        [JsonProperty("pcsPower")] public int PcsPower { get; set; }
    }

    public partial class frmMain
    {
        private const string OPERATION_FILE_FILTER = "운영 설정 파일 (*.json)|*.json|모든 파일 (*.*)|*.*";

        /// <summary>[일반운영] 탭에 "운영 설정 파일" 그룹([저장]·[불러오기])을 붙인다.</summary>
        private void initOperationFileButtons()
        {
            C1.Win.Ribbon.RibbonGroup group = new C1.Win.Ribbon.RibbonGroup();
            group.Name = "groupOperationFile";
            group.Text = "운영 설정 파일";

            C1.Win.Ribbon.RibbonButton btnSave = new C1.Win.Ribbon.RibbonButton();
            btnSave.Name = "btnOperationFileSave";
            btnSave.Text = "저장";
            btnSave.IconSet.Add(new C1.Framework.C1BitmapIcon(null, new Size(16, 16), Color.Transparent, global::EssPcsServer.Properties.Resources.save_16));
            btnSave.Click += (s, e) => saveOperationFile();

            C1.Win.Ribbon.RibbonButton btnLoad = new C1.Win.Ribbon.RibbonButton();
            btnLoad.Name = "btnOperationFileLoad";
            btnLoad.Text = "불러오기";
            btnLoad.IconSet.Add(new C1.Framework.C1BitmapIcon(null, new Size(16, 16), Color.Transparent, global::EssPcsServer.Properties.Resources.open_16));
            btnLoad.Click += (s, e) => loadOperationFile();

            group.Items.Add(btnLoad);
            group.Items.Add(btnSave);
            tabGeneralControl.Groups.Add(group);
        }

        private clsOperationSettingFile getOperationSetting()
        {
            return new clsOperationSettingFile
            {
                ChargeStartHour = (int)numEssChargeStartTimeHour.Value,
                ChargeStartMin = (int)numEssChargeStartTimeMin.Value,
                ChargeEndHour = (int)numEssChargeEndTimeHour.Value,
                ChargeEndMin = (int)numEssChargeEndTimeMin.Value,
                ChargeSocLimit = Single.Parse(numEssChargeSocLimit.Text),
                ChargeOutputLimit = Single.Parse(numEssChargeOutputLimit.Text),

                DischargeStartHour = (int)numEssDischargeStartTimeHour.Value,
                DischargeStartMin = (int)numEssDischargeStartTimeMin.Value,
                DischargeEndHour = (int)numEssDischargeEndTimeHour.Value,
                DischargeEndMin = (int)numEssDischargeEndTimeMin.Value,
                DischargeSocLimit = Single.Parse(numEssDischargeSocLimit.Text),
                DischargeOutputLimit = Single.Parse(numEssDischargeOutputLimit.Text),

                GenUse = chkEssGen.Checked,
                PvGenZero = chkPvGenZero.Checked,
                GenOutPower = Single.Parse(numEssGenOutPower.Text),
                GenOutPercent = Single.Parse(numEssGenOutPercent.Text),

                ControlPeriod = Int32.Parse(numEssControlPeriod.Text),
                PcsPower = Int32.Parse(numEssPcsPower.Text),
            };
        }

        /// <summary>값 범위를 확인한다. 문제가 없으면 null.</summary>
        private static string checkOperationSetting(clsOperationSettingFile f)
        {
            if (f.ChargeStartHour < 0 || f.ChargeStartHour > 23 || f.ChargeEndHour < 0 || f.ChargeEndHour > 23 ||
                f.DischargeStartHour < 0 || f.DischargeStartHour > 23 || f.DischargeEndHour < 0 || f.DischargeEndHour > 23)
            {
                return "시(hour)는 0~23 이어야 합니다.";
            }

            if (f.ChargeStartMin < 0 || f.ChargeStartMin > 59 || f.ChargeEndMin < 0 || f.ChargeEndMin > 59 ||
                f.DischargeStartMin < 0 || f.DischargeStartMin > 59 || f.DischargeEndMin < 0 || f.DischargeEndMin > 59)
            {
                return "분(minute)은 0~59 이어야 합니다.";
            }

            if (f.ChargeSocLimit < 0 || f.ChargeSocLimit > 100 || f.DischargeSocLimit < 0 || f.DischargeSocLimit > 100)
            {
                return "SOC 는 0~100 이어야 합니다.";
            }

            if (f.ControlPeriod < 1)
            {
                return "제어 주기는 1초 이상이어야 합니다.";
            }

            if (f.PcsPower < 1)
            {
                return "PCS 정격은 1kW 이상이어야 합니다.";
            }

            return null;
        }

        private void applyOperationSetting(clsOperationSettingFile f)
        {
            numEssChargeStartTimeHour.Value = f.ChargeStartHour;
            numEssChargeStartTimeMin.Value = f.ChargeStartMin;
            numEssChargeEndTimeHour.Value = f.ChargeEndHour;
            numEssChargeEndTimeMin.Value = f.ChargeEndMin;
            numEssChargeSocLimit.Text = String.Format("{0:F1}", f.ChargeSocLimit);
            numEssChargeOutputLimit.Text = String.Format("{0:F1}", f.ChargeOutputLimit);

            numEssDischargeStartTimeHour.Value = f.DischargeStartHour;
            numEssDischargeStartTimeMin.Value = f.DischargeStartMin;
            numEssDischargeEndTimeHour.Value = f.DischargeEndHour;
            numEssDischargeEndTimeMin.Value = f.DischargeEndMin;
            numEssDischargeSocLimit.Text = String.Format("{0:F1}", f.DischargeSocLimit);
            numEssDischargeOutputLimit.Text = String.Format("{0:F1}", f.DischargeOutputLimit);

            chkEssGen.Checked = f.GenUse;
            chkPvGenZero.Checked = f.PvGenZero;
            numEssGenOutPower.Text = String.Format("{0:F1}", f.GenOutPower);
            numEssGenOutPercent.Text = String.Format("{0:F1}", f.GenOutPercent);

            numEssControlPeriod.Text = f.ControlPeriod.ToString();
            numEssPcsPower.Text = f.PcsPower.ToString();

            //  종료 때와 같은 설정 저장(다음 실행에도 남게)
            Properties.Settings.Default.essChargeStartHour = f.ChargeStartHour;
            Properties.Settings.Default.essChargeStartMin = f.ChargeStartMin;
            Properties.Settings.Default.essChargeEndHour = f.ChargeEndHour;
            Properties.Settings.Default.essChargeEndMin = f.ChargeEndMin;
            Properties.Settings.Default.essChargeSocLimit = f.ChargeSocLimit;
            Properties.Settings.Default.essChargeOutputLimit = f.ChargeOutputLimit;
            Properties.Settings.Default.essDischargeStartHour = f.DischargeStartHour;
            Properties.Settings.Default.essDischargeStartMin = f.DischargeStartMin;
            Properties.Settings.Default.essDischargeEndHour = f.DischargeEndHour;
            Properties.Settings.Default.essDischargeEndMin = f.DischargeEndMin;
            Properties.Settings.Default.essDischargeSocLimit = f.DischargeSocLimit;
            Properties.Settings.Default.essDischargeOutputLimit = f.DischargeOutputLimit;
            Properties.Settings.Default.essGenUse = f.GenUse;
            Properties.Settings.Default.essGenOutPower = f.GenOutPower;
            Properties.Settings.Default.essGenOutPercent = f.GenOutPercent;
            Properties.Settings.Default.essControlPeriod = f.ControlPeriod;
            Properties.Settings.Default.essPcsPower = f.PcsPower;
            Properties.Settings.Default.Save();

            //  클라이언트 화면과 맞춘다
            setEssControlInfo();
        }

        private void saveOperationFile()
        {
            clsOperationSettingFile f;

            try
            {
                f = getOperationSetting();
            }
            catch (Exception ex)
            {
                MessageBox.Show("현재 화면 값을 읽지 못했습니다.\n" + ex.Message, "운영 설정 저장");
                return;
            }

            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "운영 설정 저장";
                dlg.Filter = OPERATION_FILE_FILTER;
                dlg.InitialDirectory = Application.StartupPath;
                dlg.FileName = "운영설정_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".json";

                if (dlg.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                try
                {
                    File.WriteAllText(dlg.FileName, JsonConvert.SerializeObject(f, Formatting.Indented), new UTF8Encoding(false));
                    clsLog.addSystemLog("운영 설정 저장 : " + dlg.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("파일을 저장하지 못했습니다.\n" + ex.Message, "운영 설정 저장");
                }
            }
        }

        private void loadOperationFile()
        {
            if (m_bIsEmsRun)
            {
                MessageBox.Show("EMS 운전 중에는 불러올 수 없습니다.\nEMS 를 정지한 뒤 불러오세요.", "운영 설정 불러오기");
                return;
            }

            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "운영 설정 불러오기";
                dlg.Filter = OPERATION_FILE_FILTER;
                dlg.InitialDirectory = Application.StartupPath;

                if (dlg.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                clsOperationSettingFile f;

                try
                {
                    f = JsonConvert.DeserializeObject<clsOperationSettingFile>(File.ReadAllText(dlg.FileName, Encoding.UTF8));
                }
                catch (Exception ex)
                {
                    MessageBox.Show("파일 형식이 올바르지 않습니다.\n" + ex.Message, "운영 설정 불러오기");
                    return;
                }

                string strError = (f == null) ? "파일이 비어 있습니다." : checkOperationSetting(f);

                if (strError != null)
                {
                    MessageBox.Show(strError, "운영 설정 불러오기");
                    return;
                }

                applyOperationSetting(f);
                clsLog.addSystemLog("운영 설정 불러오기 : " + dlg.FileName);
            }
        }
    }
}
