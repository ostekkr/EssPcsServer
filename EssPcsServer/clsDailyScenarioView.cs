using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.Drawing.Design;
using System.Globalization;
using System.Windows.Forms;

namespace EssPcsServer
{
    /// <summary>
    /// 시간대 목록 편집 대화상자(Setting 의 clsTitledCollectionEditor 와 같다).
    /// 기본 편집기는 제목에 클래스 이름("clsS4SlotView 컬렉션 편집기")을 쓰므로 항목 화면 이름을 제목으로 쓴다.
    /// </summary>
    public class clsViewCollectionEditor : CollectionEditor
    {
        public clsViewCollectionEditor(Type type) : base(type)
        {
        }

        /// <summary>
        /// 목록 편집기는 같은 목록 객체 안의 항목만 바꾸고 그 객체를 그대로 돌려주므로, 그리드가 값이 바뀌지 않은 것으로 보고
        /// 목록 속성의 setter 를 부르지 않는다. 그래서 대화상자를 닫은 뒤 여기서 실행 중인 시나리오에 반영한다.
        /// </summary>
        public override object EditValue(ITypeDescriptorContext context, IServiceProvider provider, object value)
        {
            object result = base.EditValue(context, provider, value);

            try
            {
                object owner = (context != null) ? context.Instance : null;

                if (owner is IScenarioEditTarget)
                {
                    //  S4~S6: 시간대 목록을 구간으로 바꿔 명령에 넣는다(검사 실패 시 되돌림)
                    ((IScenarioEditTarget)owner).ApplyEdited();
                }
                else if (owner is clsScenarioCommandBase)
                {
                    //  S1~S3: 목록은 명령 객체 그대로라 이미 바뀌었다. 규격을 검사해 알린다
                    clsDailyView.CheckEdited((clsScenarioCommandBase)owner);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("시나리오 수정을 적용하지 못했습니다.\n" + ex.Message, "시나리오 수정");
            }

            return result;
        }

        protected override CollectionForm CreateCollectionForm()
        {
            CollectionForm form = base.CreateCollectionForm();

            //  폼은 다시 쓰일 수 있으므로 열릴 때마다 지금 편집 중인 항목 이름으로 제목을 바꾼다
            form.VisibleChanged += (s, e) =>
            {
                if (form.Visible && Context != null && Context.PropertyDescriptor != null)
                {
                    form.Text = Context.PropertyDescriptor.DisplayName;
                }
            };

            return form;
        }
    }

    /// <summary>편집 대화상자를 닫은 뒤 편집 내용을 실행 중인 시나리오에 반영할 표시 객체(S4~S6).</summary>
    public interface IScenarioEditTarget
    {
        void ApplyEdited();
    }

    /// <summary>운전 모드 선택 목록(CHARGE 충전, DISCHARGE 방전)</summary>
    public class clsModeListConverter : StringConverter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext context) { return true; }
        public override bool GetStandardValuesExclusive(ITypeDescriptorContext context) { return true; }
        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext context)
        {
            return new StandardValuesCollection(new[] { "CHARGE", "DISCHARGE" });
        }
    }

    /// <summary>출력 기준 선택 목록(FIXED 출력 kW 고정, PV 태양광 발전량 기준)</summary>
    public class clsPowerBasisListConverter : StringConverter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext context) { return true; }
        public override bool GetStandardValuesExclusive(ITypeDescriptorContext context) { return true; }
        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext context)
        {
            return new StandardValuesCollection(new[] { "FIXED", "PV" });
        }
    }

    /// <summary>
    /// S4·S5·S6(매일 반복) 시나리오를 Setting 의 전용 편집 화면과 같은 항목·번호로 보여 주고 편집하는 객체.
    /// 편집하면 실행 중인 원래 명령(clsPvCurtailmentCommand 등)의 시간 구간에 바로 반영한다.
    /// </summary>
    public static class clsDailyView
    {
        /// <summary>기준일 시각을 "HH:mm" 으로. 다음 날 00:00 은 "24:00".</summary>
        public static string Hm(DateTime dt)
        {
            if (dt == clsScenarioCommandBase.DAILY_REF.AddDays(1))
            {
                return "24:00";
            }

            return dt.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        public static string Issued(DateTime dt)
        {
            return (dt == DateTime.MinValue) ? "" : dt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        /// <summary>"HH:mm"(끝은 "24:00" 까지)을 기준일 시각으로. 형식이 틀리면 null.</summary>
        public static DateTime? ToRef(string strHm)
        {
            string s = clsScenarioCommandParser.DailyTimeToDateTime(strHm ?? "");

            if (s == null)
            {
                return null;
            }

            return DateTime.ParseExact(s, "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// 새 시간 구간을 명령에 넣고 서버 규격 검사를 한다. 틀리면 원래 구간으로 되돌리고 이유를 보여 준다.
        /// 성공하면 true.
        /// </summary>
        public static bool ApplySegments(clsScenarioCommandBase cmd, List<clsScenarioSegment> segs, string strError)
        {
            if (strError == null)
            {
                List<clsScenarioSegment> old = cmd.Segments;

                segs.Sort((a, b) => a.Start.CompareTo(b.Start));
                cmd.Segments = segs;
                strError = clsScenarioCommandParser.Validate(cmd);

                if (strError == null)
                {
                    clsLog.addSystemLog(string.Format("시나리오 수정 : {0}({1}) 시간대 {2}개", cmd.ScenarioName, cmd.CommandId, segs.Count));
                    return true;
                }

                cmd.Segments = old;
            }

            MessageBox.Show("시간대를 적용하지 못했습니다.\n" + strError, "시나리오 수정");
            return false;
        }

        /// <summary>S1~S3 를 그리드에서 바로 고친 뒤 규격을 검사한다. 이미 바뀐 값이라 되돌리지는 않고, 틀리면 알린다.</summary>
        public static void CheckEdited(clsScenarioCommandBase cmd)
        {
            if (cmd.Segments != null)
            {
                cmd.Segments.Sort((a, b) => (a == null || b == null) ? 0 : a.Start.CompareTo(b.Start));
            }

            string strError = clsScenarioCommandParser.Validate(cmd);

            if (strError == null)
            {
                clsLog.addSystemLog(string.Format("시나리오 수정 : {0}({1})", cmd.ScenarioName, cmd.CommandId));
                return;
            }

            clsLog.addSystemLog(string.Format("시나리오 수정 경고 : {0}({1}) {2}", cmd.ScenarioName, cmd.CommandId, strError));
            MessageBox.Show("고친 시나리오가 규격에 맞지 않습니다. 이 상태로 실행됩니다.\n" + strError, "시나리오 수정");
        }
    }

    /// <summary>S4 시간대 하나(Setting clsS4TimeSlot 과 같은 항목·순서).</summary>
    [TypeConverter(typeof(ExpandableObjectConverter))]
    public class clsS4SlotView
    {
        [DisplayName("01. 대상 PV")]
        [Description("PV-001, PV-002, PV-003")]
        public string ResourceId { get; set; }

        [DisplayName("02. 출력 상한(kW)")]
        public float MaxOutputPower { get; set; }

        [DisplayName("03. 시작")]
        [Description("HH:mm")]
        public string Start { get; set; }

        [DisplayName("04. 끝")]
        [Description("HH:mm (24:00 까지)")]
        public string End { get; set; }

        public clsS4SlotView()
        {
            ResourceId = "PV-001";
            MaxOutputPower = 3;
            Start = "10:00";
            End = "11:00";
        }

        public override string ToString()
        {
            return string.Format("{0} {1}kW {2}~{3}", ResourceId, MaxOutputPower, Start, End);
        }
    }

    /// <summary>S5·S6 시간대 하나(Setting clsEssTimeSlot 과 같은 항목·순서).</summary>
    [TypeConverter(typeof(ExpandableObjectConverter))]
    public class clsEssSlotView
    {
        [DisplayName("01. 운전 모드")]
        [TypeConverter(typeof(clsModeListConverter))]
        [Description("CHARGE(충전) 또는 DISCHARGE(방전)")]
        public string Mode { get; set; }

        [DisplayName("02. 출력 기준")]
        [TypeConverter(typeof(clsPowerBasisListConverter))]
        [Description("FIXED(출력 kW 고정) 또는 PV")]
        public string PowerBasis { get; set; }

        [DisplayName("03. 출력(kW)")]
        public float PowerKw { get; set; }

        [DisplayName("04. 충전 비율(%)")]
        public float? ChargeRatio { get; set; }

        [DisplayName("05. 목표 SoC(%)")]
        public float? TargetSoc { get; set; }

        [DisplayName("06. 전력 offset(kW)")]
        [Description("출력 기준으로 구한 충·방전 전력에 더하는 값(kW, 음수 가능). 예) PV 기준 충전 + 3 = PV 발전량 + 3 kW 충전. 충전은 태양광 발전량이 0 보다 클 때만 더한다")]
        public float? PowerOffsetKw { get; set; }

        [DisplayName("07. 시작")]
        [Description("HH:mm")]
        public string Start { get; set; }

        [DisplayName("08. 끝")]
        [Description("HH:mm (24:00 까지)")]
        public string End { get; set; }

        public clsEssSlotView()
        {
            Mode = "CHARGE";
            PowerBasis = "FIXED";
            PowerKw = 3;
            Start = "11:00";
            End = "15:00";
        }

        public override string ToString()
        {
            return string.Format("{0} {1}kW{2} {3}~{4}", Mode == "DISCHARGE" ? "방전" : "충전", PowerKw,
                TargetSoc.HasValue ? string.Format(" SoC {0}%", TargetSoc.Value) : "", Start, End);
        }
    }

    /// <summary>S4 태양광 발전량 감축(Setting clsS4PVGenerationCurtailment 와 같은 항목).</summary>
    [TypeConverter(typeof(ExpandableObjectConverter))]
    public class clsS4View : IScenarioEditTarget
    {
        /// <summary>편집 대화상자를 닫은 뒤 지금 시간대 목록을 명령 구간에 반영한다. 실패하면 명령 쪽 값으로 목록을 되돌린다.</summary>
        public void ApplyEdited()
        {
            if (!Apply(m_slots))
            {
                m_slots = Read(m_cmd);
            }
        }

        private readonly clsPvCurtailmentCommand m_cmd;
        private List<clsS4SlotView> m_slots;

        public clsS4View(clsPvCurtailmentCommand cmd)
        {
            m_cmd = cmd;
            m_slots = Read(cmd);
        }

        [Browsable(false)]
        public clsPvCurtailmentCommand Command { get { return m_cmd; } }

        [DisplayName("01. 시나리오명")]
        [ReadOnly(true)]
        public string ScenarioName { get { return m_cmd.ScenarioName; } }

        [DisplayName("02. 명령 ID")]
        [ReadOnly(true)]
        public string CommandId { get { return m_cmd.CommandId; } }

        [DisplayName("03. 발행 시각")]
        [ReadOnly(true)]
        public string IssuedTime { get { return clsDailyView.Issued(m_cmd.IssuedTime); } }

        [DisplayName("04. 시간대별 출력 상한")]
        [Editor(typeof(clsViewCollectionEditor), typeof(UITypeEditor))]
        public List<clsS4SlotView> TimeSlots
        {
            get { return m_slots; }
            set
            {
                if (Apply(value))
                {
                    m_slots = value;
                }
                else
                {
                    m_slots = Read(m_cmd);
                }
            }
        }

        private static List<clsS4SlotView> Read(clsPvCurtailmentCommand cmd)
        {
            List<clsS4SlotView> list = new List<clsS4SlotView>();

            if (cmd.Segments == null)
            {
                return list;
            }

            foreach (clsScenarioSegment seg in cmd.Segments)
            {
                if (seg == null || seg.Resources == null) continue;

                foreach (clsPvResourceLimit res in seg.Resources)
                {
                    list.Add(new clsS4SlotView
                    {
                        ResourceId = res.ResourceId,
                        MaxOutputPower = res.MaxOutputPower,
                        Start = clsDailyView.Hm(seg.Start),
                        End = clsDailyView.Hm(seg.End)
                    });
                }
            }

            //  구간은 경계 시각마다 나뉘어 있으므로, 같은 PV·같은 상한이 이어지는 시간대를 하나로 합쳐 보인다(Setting 화면과 같게)
            list.Sort((x, y) =>
            {
                int c = string.CompareOrdinal(x.ResourceId, y.ResourceId);
                return (c != 0) ? c : string.CompareOrdinal(x.Start, y.Start);
            });

            for (int i = list.Count - 1; i > 0; i--)
            {
                clsS4SlotView a = list[i - 1], b = list[i];

                if (a.ResourceId == b.ResourceId && a.MaxOutputPower == b.MaxOutputPower && a.End == b.Start)
                {
                    a.End = b.End;
                    list.RemoveAt(i);
                }
            }

            return list;
        }

        /// <summary>
        /// 시간대 목록을 명령 구간으로 바꾼다. 모든 시작·끝 시각을 경계로 구간을 나누고, 구간마다 그 시간을 덮는 PV 의 상한을 넣는다.
        /// PV 마다 시간대가 달라도 구간끼리 겹치지 않는다. 같은 PV 의 시간대가 겹치면 거부한다.
        /// </summary>
        private bool Apply(List<clsS4SlotView> slots)
        {
            List<clsScenarioSegment> segs = new List<clsScenarioSegment>();
            List<KeyValuePair<DateTime, DateTime>> ranges = new List<KeyValuePair<DateTime, DateTime>>();
            string strError = null;

            for (int i = 0; slots != null && i < slots.Count; i++)
            {
                clsS4SlotView t = slots[i];
                DateTime? a = clsDailyView.ToRef(t.Start);
                DateTime? b = clsDailyView.ToRef(t.End);

                if (!a.HasValue || !b.HasValue)
                {
                    strError = string.Format("시간대 {0}: 시각은 HH:mm(끝은 24:00 까지)", i + 1);
                    break;
                }

                if (b.Value <= a.Value)
                {
                    strError = string.Format("시간대 {0}: 끝이 시작보다 늦어야 함", i + 1);
                    break;
                }

                for (int j = 0; j < i; j++)
                {
                    if (slots[j].ResourceId == t.ResourceId && ranges[j].Key < b.Value && a.Value < ranges[j].Value)
                    {
                        strError = string.Format("{0} 의 시간대 {1} 과 {2} 이 겹침", t.ResourceId, j + 1, i + 1);
                        break;
                    }
                }

                if (strError != null)
                {
                    break;
                }

                ranges.Add(new KeyValuePair<DateTime, DateTime>(a.Value, b.Value));
            }

            if (strError == null)
            {
                SortedSet<DateTime> bounds = new SortedSet<DateTime>();

                foreach (KeyValuePair<DateTime, DateTime> r in ranges)
                {
                    bounds.Add(r.Key);
                    bounds.Add(r.Value);
                }

                List<DateTime> bl = new List<DateTime>(bounds);

                for (int k = 0; k + 1 < bl.Count; k++)
                {
                    clsScenarioSegment seg = new clsScenarioSegment { Start = bl[k], End = bl[k + 1], Resources = new List<clsPvResourceLimit>() };

                    for (int i = 0; i < ranges.Count; i++)
                    {
                        if (ranges[i].Key <= bl[k] && ranges[i].Value >= bl[k + 1])
                        {
                            seg.Resources.Add(new clsPvResourceLimit { ResourceId = slots[i].ResourceId, MaxOutputPower = slots[i].MaxOutputPower });
                        }
                    }

                    if (seg.Resources.Count > 0)
                    {
                        seg.Resources.Sort((x, y) => string.CompareOrdinal(x.ResourceId, y.ResourceId));
                        segs.Add(seg);
                    }
                }
            }

            return clsDailyView.ApplySegments(m_cmd, segs, strError);
        }

        public override string ToString()
        {
            return string.IsNullOrEmpty(CommandId) ? ScenarioName : CommandId;
        }
    }

    /// <summary>S5·S6 ESS 충방전(Setting clsDailyEssScenario 와 같은 항목).</summary>
    [TypeConverter(typeof(ExpandableObjectConverter))]
    public class clsDailyEssView : IScenarioEditTarget
    {
        /// <summary>편집 대화상자를 닫은 뒤 지금 시간대 목록을 명령 구간에 반영한다. 실패하면 명령 쪽 값으로 목록을 되돌린다.</summary>
        public void ApplyEdited()
        {
            if (!Apply(m_slots))
            {
                m_slots = Read(m_cmd);
            }
        }

        private readonly clsScenarioCommandBase m_cmd;
        private readonly Func<string> m_getEss, m_getPv;
        private readonly Action<string> m_setEss, m_setPv;
        private List<clsEssSlotView> m_slots;

        public clsDailyEssView(clsScenarioCommandBase cmd, Func<string> getEss, Action<string> setEss, Func<string> getPv, Action<string> setPv)
        {
            m_cmd = cmd;
            m_getEss = getEss;
            m_setEss = setEss;
            m_getPv = getPv;
            m_setPv = setPv;
            m_slots = Read(cmd);
        }

        [Browsable(false)]
        public clsScenarioCommandBase Command { get { return m_cmd; } }

        [DisplayName("01. 시나리오명")]
        [ReadOnly(true)]
        public string ScenarioName { get { return m_cmd.ScenarioName; } }

        [DisplayName("02. 명령 ID")]
        [ReadOnly(true)]
        public string CommandId { get { return m_cmd.CommandId; } }

        [DisplayName("03. 발행 시각")]
        [ReadOnly(true)]
        public string IssuedTime { get { return clsDailyView.Issued(m_cmd.IssuedTime); } }

        [DisplayName("04. 충전 SoC 기준(%)")]
        public float? ChargeSocLimit
        {
            get { return m_cmd.ChargeSocLimit; }
            set { m_cmd.ChargeSocLimit = value; }
        }

        [DisplayName("05. 방전 SoC 기준(%)")]
        public float? DischargeSocLimit
        {
            get { return m_cmd.DischargeSocLimit; }
            set { m_cmd.DischargeSocLimit = value; }
        }

        [DisplayName("06. ESS 자원 ID")]
        public string EssResourceId
        {
            get { return m_getEss(); }
            set { m_setEss(value); }
        }

        [DisplayName("07. PV 자원 ID")]
        public string PvResourceId
        {
            get { return m_getPv(); }
            set { m_setPv(value); }
        }

        [DisplayName("08. 시간대별 충방전")]
        [Editor(typeof(clsViewCollectionEditor), typeof(UITypeEditor))]
        public List<clsEssSlotView> TimeSlots
        {
            get { return m_slots; }
            set
            {
                if (Apply(value))
                {
                    m_slots = value;
                }
                else
                {
                    m_slots = Read(m_cmd);
                }
            }
        }

        private static List<clsEssSlotView> Read(clsScenarioCommandBase cmd)
        {
            List<clsEssSlotView> list = new List<clsEssSlotView>();

            if (cmd.Segments == null)
            {
                return list;
            }

            foreach (clsScenarioSegment seg in cmd.Segments)
            {
                if (seg == null) continue;

                list.Add(new clsEssSlotView
                {
                    Mode = seg.Mode,
                    PowerBasis = string.IsNullOrEmpty(seg.PowerBasis) ? "FIXED" : seg.PowerBasis,
                    PowerKw = seg.PowerKw.HasValue ? seg.PowerKw.Value : 0,
                    ChargeRatio = seg.ChargeRatio,
                    TargetSoc = seg.TargetSoc,
                    PowerOffsetKw = seg.PowerOffsetKw,
                    Start = clsDailyView.Hm(seg.Start),
                    End = clsDailyView.Hm(seg.End)
                });
            }

            return list;
        }

        private bool Apply(List<clsEssSlotView> slots)
        {
            List<clsScenarioSegment> segs = new List<clsScenarioSegment>();
            string strError = null;

            for (int i = 0; slots != null && i < slots.Count; i++)
            {
                clsEssSlotView t = slots[i];
                DateTime? a = clsDailyView.ToRef(t.Start);
                DateTime? b = clsDailyView.ToRef(t.End);

                if (!a.HasValue || !b.HasValue)
                {
                    strError = string.Format("시간대 {0}: 시각은 HH:mm(끝은 24:00 까지)", i + 1);
                    break;
                }

                segs.Add(new clsScenarioSegment
                {
                    Start = a.Value,
                    End = b.Value,
                    Mode = t.Mode,
                    PowerBasis = t.PowerBasis,
                    PowerKw = t.PowerKw,
                    ChargeRatio = t.ChargeRatio,
                    TargetSoc = t.TargetSoc,
                    PowerOffsetKw = t.PowerOffsetKw
                });
            }

            return clsDailyView.ApplySegments(m_cmd, segs, strError);
        }

        public override string ToString()
        {
            return string.IsNullOrEmpty(CommandId) ? ScenarioName : CommandId;
        }
    }
}
