using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using System.Text.RegularExpressions;

namespace EssPcsServer
{
    /// <summary>날짜/시각을 "yyyy-MM-dd HH:mm" 형식(초·오프셋 없이)으로 그리드에 표시한다.</summary>
    internal class clsDateTimeMinuteConverter : DateTimeConverter
    {
        private const string Format = "yyyy-MM-dd HH:mm";

        public override object ConvertTo(ITypeDescriptorContext context, CultureInfo culture, object value, Type destinationType)
        {
            if (destinationType == typeof(string) && value is DateTime dt)
            {
                //  생략된 시각(매일 반복 시나리오의 시작·종료)은 비워 둔다
                if (dt == DateTime.MinValue)
                {
                    return "";
                }

                //  매일 반복 구간은 기준일(2000-01-01) 시각으로 들고 있으므로 날짜 없이 시각만 보인다
                if (dt.Date == clsScenarioCommandBase.DAILY_REF)
                {
                    return dt.ToString("HH:mm", CultureInfo.InvariantCulture);
                }

                if (dt == clsScenarioCommandBase.DAILY_REF.AddDays(1))
                {
                    return "24:00";
                }

                return dt.ToString(Format, CultureInfo.InvariantCulture);
            }

            return base.ConvertTo(context, culture, value, destinationType);
        }

        public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value)
        {
            string s = value as string;

            if (s != null && s.Trim().Length == 0)
            {
                return DateTime.MinValue;
            }

            if (s != null && DateTime.TryParse(s, culture, DateTimeStyles.None, out DateTime result))
            {
                return result;
            }

            return base.ConvertFrom(context, culture, value);
        }
    }

    /// <summary>
    /// PropertyGridControl 표시용으로 붙인 [TypeConverter(ExpandableObjectConverter)]를
    /// Newtonsoft.Json이 "문자열로 변환 가능한 타입"으로 오인해 JSON 객체 역직렬화에
    /// 실패하는 문제(Cannot deserialize the current JSON object... requires a JSON string
    /// value)를 막기 위해, TypeConverter가 붙은 타입도 항상 일반 객체 컨트랙트로 취급한다.
    /// </summary>
    internal class clsIgnoreTypeConverterContractResolver : DefaultContractResolver
    {
        public static readonly clsIgnoreTypeConverterContractResolver Instance = new clsIgnoreTypeConverterContractResolver();

        protected override JsonContract CreateContract(Type objectType)
        {
            if (objectType.IsDefined(typeof(TypeConverterAttribute), true))
            {
                return CreateObjectContract(objectType);
            }

            return base.CreateContract(objectType);
        }
    }

    /// <summary>
    /// 세 시나리오(PVCurtailment / PVESSControl / ESSFrequencySupport) 공통 헤더.
    /// PropertyGridControl.SelectedObject로 바인딩하면 "공통" 카테고리로 묶여 표시된다.
    /// </summary>
    public abstract class clsScenarioCommandBase
    {
        [Category("공통")]
        [DisplayName("시나리오명")]
        [JsonProperty("scenarioName")]
        public string ScenarioName { get; set; }

        [Category("공통")]
        [DisplayName("명령 ID")]
        [JsonProperty("commandId")]
        public string CommandId { get; set; }

        [Category("공통")]
        [DisplayName("발행 시각")]
        [JsonProperty("issuedTime")]
        [TypeConverter(typeof(clsDateTimeMinuteConverter))]
        public DateTime IssuedTime { get; set; }

        [Category("공통")]
        [DisplayName("시작 시각")]
        [JsonProperty("startTime")]
        [TypeConverter(typeof(clsDateTimeMinuteConverter))]
        public DateTime StartTime { get; set; }

        [Category("공통")]
        [DisplayName("종료 시각")]
        [JsonProperty("endTime")]
        [TypeConverter(typeof(clsDateTimeMinuteConverter))]
        public DateTime EndTime { get; set; }

        /// <summary>규격 버전. 없으면 1(구간 없이 시작~종료 전체에 한 지령).</summary>
        [Category("공통")]
        [DisplayName("규격 버전")]
        [JsonProperty("version")]
        public int Version { get; set; } = 1;

        /// <summary>버전 2 시간 구간 목록. 버전 1 에서는 비어 있다.</summary>
        [Category("공통")]
        [DisplayName("시간 구간")]
        [Editor(typeof(clsViewCollectionEditor), typeof(System.Drawing.Design.UITypeEditor))]
        [JsonProperty("segments")]
        public List<clsScenarioSegment> Segments { get; set; } = new List<clsScenarioSegment>();

        /// <summary>true 이면 같은 종류·같은 commandId 의 시나리오를 취소하는 행이다.</summary>
        [Browsable(false)]
        [JsonProperty("cancel")]
        public bool Cancel { get; set; }

        [Browsable(false)]
        [JsonIgnore]
        public bool IsVersion2 { get { return Version >= 2; } }
        /// <summary>
        /// "daily" 이면 startTime~endTime 기간 동안 매일 같은 시각 구간을 반복한다(버전 2 전용).
        /// 이때 segments 의 start/end 는 "HH:mm"(끝은 "24:00" 까지)으로 적고, 내부에서는 기준일 DAILY_REF 의 시각으로 바꿔 둔다.
        /// </summary>
        [Category("공통")]
        [DisplayName("반복")]
        [JsonProperty("repeat")]
        public string Repeat { get; set; }

        /// <summary>
        /// 시나리오별 SoC 기준(선택). 충전은 이 값에 닿으면, 방전은 이 값까지 내려가면 멈춘다.
        /// 시간대의 targetSoc 보다 먼저 닿는 쪽에서 멈추며, 생략하면 [일반운영] 충전·방전 SOC 한계를 쓴다.
        /// </summary>
        [Category("공통")]
        [DisplayName("충전 SoC 기준(%)")]
        [JsonProperty("chargeSocLimit")]
        public virtual float? ChargeSocLimit { get; set; }

        [Category("공통")]
        [DisplayName("방전 SoC 기준(%)")]
        [JsonProperty("dischargeSocLimit")]
        public virtual float? DischargeSocLimit { get; set; }

        [Browsable(false)]
        [JsonIgnore]
        public bool IsDaily { get { return IsVersion2 && string.Equals(Repeat, "daily", StringComparison.OrdinalIgnoreCase); } }

        /// <summary>매일 반복 구간의 기준일. "11:00" 은 2000-01-01 11:00, "24:00" 은 2000-01-02 00:00 으로 바꿔 둔다.</summary>
        public static readonly DateTime DAILY_REF = new DateTime(2000, 1, 1);

        /// <summary>
        /// 매일 반복 시나리오의 적용 기간 안인지. startTime·endTime 은 생략할 수 있다(날짜 없이 시각만으로 매일 동작).
        /// 생략한 쪽은 제한이 없다(startTime 없음 = 처음부터, endTime 없음 = 끝 없음).
        /// </summary>
        public bool InPeriod(DateTime now)
        {
            DateTime dtStart = (StartTime == DateTime.MinValue) ? DateTime.MinValue : StartTime;
            DateTime dtEnd = (EndTime == DateTime.MinValue) ? DateTime.MaxValue : EndTime;

            return (now >= dtStart) && (now < dtEnd);
        }

        public override string ToString()
        {
            return string.IsNullOrEmpty(CommandId) ? ScenarioName : CommandId;
        }
    }

    /// <summary>PVCurtailment의 resources[] 배열 원소. ExpandableObjectConverter로 그리드에서 펼쳐 보인다.</summary>
    [TypeConverter(typeof(ExpandableObjectConverter))]
    public class clsPvResourceLimit
    {
        [DisplayName("자원 ID")]
        [JsonProperty("resourceId")]
        public string ResourceId { get; set; }

        [DisplayName("최대 출력(kW)")]
        [JsonProperty("maxOutputPower")]
        public float MaxOutputPower { get; set; }

        public override string ToString()
        {
            return string.Format("{0} ({1}kW)", ResourceId, MaxOutputPower);
        }
    }

    /// <summary>
    /// 버전 2 시간 구간. start ≤ 현재 < end 인 구간을 적용한다.
    /// PVCurtailment 는 Resources, ESS 종류는 Mode·PowerKw·TargetSoc 등을 쓴다.
    /// </summary>
    [TypeConverter(typeof(ExpandableObjectConverter))]
    public class clsScenarioSegment
    {
        [DisplayName("시작")]
        [JsonProperty("start")]
        [TypeConverter(typeof(clsDateTimeMinuteConverter))]
        public DateTime Start { get; set; }

        [DisplayName("끝")]
        [JsonProperty("end")]
        [TypeConverter(typeof(clsDateTimeMinuteConverter))]
        public DateTime End { get; set; }

        [DisplayName("PV 제한 목록")]
        [Editor(typeof(clsViewCollectionEditor), typeof(System.Drawing.Design.UITypeEditor))]
        [JsonProperty("resources")]
        public List<clsPvResourceLimit> Resources { get; set; }

        [DisplayName("운전 모드")]
        [JsonProperty("mode")]
        public string Mode { get; set; }

        [DisplayName("출력(kW)")]
        [JsonProperty("powerKw")]
        public float? PowerKw { get; set; }

        [DisplayName("출력 기준")]
        [JsonProperty("powerBasis")]
        public string PowerBasis { get; set; }

        [DisplayName("충전 비율(%)")]
        [JsonProperty("chargeRatio")]
        public float? ChargeRatio { get; set; }

        [DisplayName("목표 SoC(%)")]
        [JsonProperty("targetSoc")]
        public float? TargetSoc { get; set; }

        /// <summary>
        /// 충·방전 전력 offset(kW, 선택, 음수 가능). 출력 기준으로 구한 전력에 더한다.
        /// 예: PV 기준 충전 + offset 3 → ESS 충전 = PV 발전량 × 충전 비율 + 3 kW. 생략하면 0.
        /// 충전은 태양광 발전량이 0 보다 클 때만 더한다. 방전은 항상 더한다.
        /// </summary>
        [DisplayName("전력 offset(kW)")]
        [JsonProperty("powerOffsetKw", NullValueHandling = NullValueHandling.Ignore)]
        public float? PowerOffsetKw { get; set; }

        public bool Contains(DateTime now)
        {
            return (Start <= now) && (now < End);
        }

        public override string ToString()
        {
            //  매일 반복 구간의 끝 "24:00" 은 기준일 다음 날 00:00 으로 들고 있다
            string strEnd = (End == clsScenarioCommandBase.DAILY_REF.AddDays(1)) ? "24:00" : End.ToString("HH:mm");
            string strTime = string.Format("{0:HH:mm}~{1}", Start, strEnd);

            if (Resources != null && Resources.Count > 0)
            {
                return strTime + " " + string.Join(", ", Resources);
            }

            string strOffset = (PowerOffsetKw.HasValue && PowerOffsetKw.Value != 0) ? string.Format(" {0}{1}kW", PowerOffsetKw.Value > 0 ? "+" : "", PowerOffsetKw.Value) : "";

            return string.Format("{0} {1} {2}kW{3}{4}", strTime, Mode, PowerKw, strOffset, TargetSoc.HasValue ? " SoC " + TargetSoc.Value + "%" : "");
        }
    }

    [TypeConverter(typeof(ExpandableObjectConverter))]
    public class clsPvCurtailmentCommand : clsScenarioCommandBase
    {
        [Category("제어 대상")]
        [DisplayName("PV 자원 목록")]
        [Editor(typeof(clsViewCollectionEditor), typeof(System.Drawing.Design.UITypeEditor))]
        [JsonProperty("resources")]
        public List<clsPvResourceLimit> Resources { get; set; } = new List<clsPvResourceLimit>();

        /// <summary>
        /// 출력 제어 명령 주기 전송 간격(초, 선택). 생략하면 60초, 60 미만(0·음수 포함)은 60초로 올린다.
        /// 상한 변경·해제 때의 즉시 전송에는 적용하지 않는다. 출력이 상한의 70% 미만·0 일 때는 이 값과 관계없이 1분마다 보낸다.
        /// </summary>
        [Category("제어 대상")]
        [DisplayName("전송 주기(초)")]
        [JsonProperty("sendPeriodSec", NullValueHandling = NullValueHandling.Ignore)]
        public int? SendPeriodSec { get; set; }

        /// <summary>실제로 쓰는 전송 주기(초): 생략 60, 최소 60.</summary>
        [Browsable(false)]
        [JsonIgnore]
        public int EffectiveSendPeriodSec
        {
            get { return Math.Max(SendPeriodSec ?? clsUdpClient.PCS_SEND_MIN_PERIOD_SEC, clsUdpClient.PCS_SEND_MIN_PERIOD_SEC); }
        }

        //  PV 출력제한은 ESS 를 다루지 않으므로 SoC 기준은 화면에 보이지 않게 한다(값은 그대로 읽고 쓴다).
        [Browsable(false)]
        [JsonProperty("chargeSocLimit")]
        public override float? ChargeSocLimit { get { return base.ChargeSocLimit; } set { base.ChargeSocLimit = value; } }

        [Browsable(false)]
        [JsonProperty("dischargeSocLimit")]
        public override float? DischargeSocLimit { get { return base.DischargeSocLimit; } set { base.DischargeSocLimit = value; } }
    }

    [TypeConverter(typeof(ExpandableObjectConverter))]
    public class clsChargeRule
    {
        [DisplayName("충전율(%)")]
        [JsonProperty("chargeRatio")]
        public int ChargeRatio { get; set; }

        public override string ToString()
        {
            return string.Format("{0}%", ChargeRatio);
        }
    }

    [TypeConverter(typeof(ExpandableObjectConverter))]
    public class clsDischargeRule
    {
        [DisplayName("방전 출력 비율(%)")]
        [JsonProperty("dischargePowerPercent")]
        public int DischargePowerPercent { get; set; }

        public override string ToString()
        {
            return string.Format("{0}%", DischargePowerPercent);
        }
    }

    [TypeConverter(typeof(ExpandableObjectConverter))]
    public class clsPvEssControlCommand : clsScenarioCommandBase
    {
        [Category("제어 대상")]
        [DisplayName("PV 자원 ID")]
        [JsonProperty("pvResourceId")]
        public string PvResourceId { get; set; }

        [Category("제어 대상")]
        [DisplayName("ESS 자원 ID")]
        [JsonProperty("essResourceId")]
        public string EssResourceId { get; set; }

        [Category("충전 규칙")]
        [DisplayName("충전 규칙")]
        [JsonProperty("chargeRule")]
        public clsChargeRule ChargeRule { get; set; } = new clsChargeRule();

        [Category("방전 규칙")]
        [DisplayName("방전 규칙")]
        [JsonProperty("dischargeRule")]
        public clsDischargeRule DischargeRule { get; set; } = new clsDischargeRule();
    }

    [TypeConverter(typeof(ExpandableObjectConverter))]
    public class clsEssFrequencySupportCommand : clsScenarioCommandBase
    {
        [Category("제어 대상")]
        [DisplayName("ESS 자원 ID")]
        [JsonProperty("essResourceId")]
        public string EssResourceId { get; set; }

        /// <summary>버전 2 구간의 출력 기준이 PV 인 충전에서 발전량을 볼 PV(S6 태양광 기준 충전).</summary>
        [Category("제어 대상")]
        [DisplayName("PV 자원 ID")]
        [JsonProperty("pvResourceId")]
        public string PvResourceId { get; set; }

        [Category("동작")]
        [DisplayName("운전 모드")]
        [JsonProperty("operationMode")]
        public string OperationMode { get; set; }

        [Category("동작")]
        [DisplayName("목표 출력 비율(%)")]
        [JsonProperty("targetPowerPercent")]
        public int TargetPowerPercent { get; set; }
    }


    /// <summary>scenarioName을 보고 알맞은 커맨드 타입으로 역직렬화한다.</summary>
    public static class clsScenarioCommandParser
    {
        public const int MaxSupportedVersion = 2;

        private static readonly JsonSerializer s_serializer = JsonSerializer.Create(new JsonSerializerSettings
        {
            ContractResolver = clsIgnoreTypeConverterContractResolver.Instance
        });

        public static clsScenarioCommandBase Parse(string json)
        {
            return Parse(JObject.Parse(json));
        }

        public static clsScenarioCommandBase Parse(JObject root)
        {
            string scenarioName = (string)root["scenarioName"];
            clsScenarioCommandBase cmd;

            NormalizeDailySegments(root);

            switch (ScenarioKind(scenarioName))
            {
                case "PVCurtailment":
                    cmd = root.ToObject<clsPvCurtailmentCommand>(s_serializer);
                    break;
                case "PVESSControl":
                    cmd = root.ToObject<clsPvEssControlCommand>(s_serializer);
                    break;
                case "ESSFrequencySupport":
                    cmd = root.ToObject<clsEssFrequencySupportCommand>(s_serializer);
                    break;
                default:
                    throw new NotSupportedException("알 수 없는 scenarioName: " + scenarioName);
            }

            if (cmd.Segments == null)
            {
                cmd.Segments = new List<clsScenarioSegment>();
            }

            string strError = Validate(cmd);

            if (strError != null)
            {
                throw new FormatException(string.Format("{0}({1}) : {2}", scenarioName, cmd.CommandId, strError));
            }

            return cmd;
        }

        /// <summary>
        /// 2팀 PPT 시나리오 이름(영문)을 실행 종류로 바꾼다. 목록에 없으면 이름을 그대로 종류로 본다.
        /// S4 태양광 발전량 감축 운영 = PVCurtailment, S5 자가소비용 PV-ESS 연동 = PVESSControl,
        /// S6 계통 주파수 지원 ESS 충방전 = ESSFrequencySupport.
        /// </summary>
        private static readonly Dictionary<string, string> s_scenarioAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "S4_PVGenerationCurtailment", "PVCurtailment" },
            { "S5_PVESSSelfConsumption", "PVESSControl" },
            { "S6_FrequencySupportESS", "ESSFrequencySupport" },
        };

        public static string ScenarioKind(string strScenarioName)
        {
            string strKind;

            if (strScenarioName != null && s_scenarioAliases.TryGetValue(strScenarioName, out strKind))
            {
                return strKind;
            }

            return strScenarioName;
        }

        /// <summary>repeat 가 daily 면 segments 의 "HH:mm" 시각을 기준일 날짜·시각 문자열로 바꾼다.</summary>
        private static void NormalizeDailySegments(JObject root)
        {
            if (!string.Equals((string)root["repeat"], "daily", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            JArray segs = root["segments"] as JArray;

            if (segs == null)
            {
                return;
            }

            foreach (JToken t in segs)
            {
                JObject o = t as JObject;

                if (o == null)
                {
                    continue;
                }

                foreach (string k in new[] { "start", "end" })
                {
                    JToken v = o[k];

                    if (v != null && v.Type == JTokenType.String)
                    {
                        string s = DailyTimeToDateTime((string)v);

                        if (s != null)
                        {
                            o[k] = s;
                        }
                    }
                }
            }
        }

        /// <summary>"HH:mm" 을 기준일 시각 문자열로. "24:00" 은 다음 날 00:00. 형식이 아니면 null.</summary>
        public static string DailyTimeToDateTime(string strTime)
        {
            Match m = Regex.Match(strTime.Trim(), @"^(\d{1,2}):(\d{2})$");

            if (!m.Success)
            {
                return null;
            }

            int h = int.Parse(m.Groups[1].Value);
            int mi = int.Parse(m.Groups[2].Value);

            if (h == 24 && mi == 0)
            {
                return clsScenarioCommandBase.DAILY_REF.AddDays(1).ToString("yyyy-MM-ddTHH:mm");
            }

            if (h > 23 || mi > 59)
            {
                return null;
            }

            return clsScenarioCommandBase.DAILY_REF.AddHours(h).AddMinutes(mi).ToString("yyyy-MM-ddTHH:mm");
        }

        /// <summary>JSON 객체 하나 또는 배열(여러 시나리오)을 받아 차례로 돌려준다.</summary>
        public static List<JObject> SplitJson(string json)
        {
            List<JObject> list = new List<JObject>();
            JToken token = JToken.Parse(json);

            if (token.Type == JTokenType.Array)
            {
                foreach (JToken item in (JArray)token)
                {
                    if (item.Type == JTokenType.Object)
                    {
                        list.Add((JObject)item);
                    }
                }
            }
            else if (token.Type == JTokenType.Object)
            {
                list.Add((JObject)token);
            }

            return list;
        }

        /// <summary>규격 위반이면 이유를, 정상이면 null 을 돌려준다.</summary>
        public static string Validate(clsScenarioCommandBase cmd)
        {
            if (cmd.Version < 1 || cmd.Version > MaxSupportedVersion)
            {
                return "지원하지 않는 version " + cmd.Version;
            }

            if (string.IsNullOrEmpty(cmd.CommandId))
            {
                return "commandId 없음";
            }

            if (cmd.Cancel)
            {
                return null;
            }

            if (cmd.Version == 1)
            {
                if (!string.IsNullOrEmpty(cmd.Repeat))
                {
                    return "repeat 는 version 2 가 필요";
                }

                return null;
            }

            if (!string.IsNullOrEmpty(cmd.Repeat) && !cmd.IsDaily)
            {
                return "지원하지 않는 repeat " + cmd.Repeat;
            }

            //  매일 반복은 startTime·endTime 을 생략할 수 있다. 둘 다 있을 때만 앞뒤를 검사한다.
            bool bNoPeriod = cmd.IsDaily && (cmd.StartTime == DateTime.MinValue || cmd.EndTime == DateTime.MinValue);

            if (!bNoPeriod && cmd.EndTime <= cmd.StartTime)
            {
                return "endTime 이 startTime 보다 늦어야 함";
            }

            if (cmd.Segments.Count == 0)
            {
                return "segments 없음";
            }

            bool bPv = cmd is clsPvCurtailmentCommand;

            if (cmd.ChargeSocLimit.HasValue && (cmd.ChargeSocLimit.Value < 0 || cmd.ChargeSocLimit.Value > 100))
            {
                return "chargeSocLimit 범위 0~100";
            }

            if (cmd.DischargeSocLimit.HasValue && (cmd.DischargeSocLimit.Value < 0 || cmd.DischargeSocLimit.Value > 100))
            {
                return "dischargeSocLimit 범위 0~100";
            }

            if (cmd.ChargeSocLimit.HasValue && cmd.DischargeSocLimit.HasValue && cmd.DischargeSocLimit.Value >= cmd.ChargeSocLimit.Value)
            {
                return "dischargeSocLimit 는 chargeSocLimit 보다 작아야 함";
            }

            for (int i = 0; i < cmd.Segments.Count; i++)
            {
                clsScenarioSegment seg = cmd.Segments[i];

                if (seg == null || seg.End <= seg.Start)
                {
                    return string.Format("segments[{0}] 시작·끝이 잘못됨", i);
                }

                if (cmd.IsDaily)
                {
                    if (seg.Start < clsScenarioCommandBase.DAILY_REF || seg.End > clsScenarioCommandBase.DAILY_REF.AddDays(1))
                    {
                        return string.Format("segments[{0}] 매일 반복 구간은 HH:mm(00:00~24:00)으로 적어야 함", i);
                    }
                }
                else if (seg.Start < cmd.StartTime || seg.End > cmd.EndTime)
                {
                    return string.Format("segments[{0}] 가 전체 구간 밖", i);
                }

                if (i > 0 && seg.Start < cmd.Segments[i - 1].End)
                {
                    return string.Format("segments[{0}] 가 앞 구간과 겹치거나 순서가 다름", i);
                }

                if (bPv)
                {
                    if (seg.Resources == null || seg.Resources.Count == 0)
                    {
                        return string.Format("segments[{0}] resources 없음", i);
                    }

                    foreach (clsPvResourceLimit res in seg.Resources)
                    {
                        if (clsEmsPlanner.PvIndex(res.ResourceId) < 0)
                        {
                            return string.Format("segments[{0}] 알 수 없는 resourceId {1}", i, res.ResourceId);
                        }

                        if (!(res.MaxOutputPower > 0))
                        {
                            return string.Format("segments[{0}] maxOutputPower 는 0 보다 커야 함", i);
                        }
                    }
                }
                else
                {
                    if (seg.Mode != "CHARGE" && seg.Mode != "DISCHARGE")
                    {
                        return string.Format("segments[{0}] mode 는 CHARGE 또는 DISCHARGE", i);
                    }

                    if (!seg.PowerKw.HasValue || seg.PowerKw.Value < 0)
                    {
                        return string.Format("segments[{0}] powerKw 는 0 이상", i);
                    }

                    if (seg.PowerBasis != null && seg.PowerBasis != "FIXED" && seg.PowerBasis != "PV")
                    {
                        return string.Format("segments[{0}] powerBasis 는 FIXED 또는 PV", i);
                    }

                    //  PV 기준: 충전은 발전량 × chargeRatio, 방전은 powerKw − 발전량(PV 와 합쳐 powerKw)
                    if (seg.PowerBasis == "PV" && seg.Mode == "CHARGE" && !seg.ChargeRatio.HasValue)
                    {
                        return string.Format("segments[{0}] 충전 powerBasis=PV 는 chargeRatio 가 필요", i);
                    }

                    if (seg.TargetSoc.HasValue && (seg.TargetSoc.Value < 0 || seg.TargetSoc.Value > 100))
                    {
                        return string.Format("segments[{0}] targetSoc 범위 0~100", i);
                    }
                }
            }

            return null;
        }
    }

    /// <summary>
    /// PVCurtailment / PVESSControl / ESSFrequencySupport 3개 커맨드를 한 번에 담아
    /// PropertyGridControl.SelectedObject 하나로 세 시나리오를 동시에 표시하기 위한 컨테이너.
    /// 각 항목은 ExpandableObjectConverter가 붙어 있어 그리드에서 펼침/접힘 노드로 보인다.
    /// </summary>
    public class clsScenarioCommandSet
    {
        //  화면은 이름순으로 정렬하므로 "S1."~"S6." 을 앞에 붙여 순서를 정한다.
        //  S1~S3 는 기존 이름(PVCurtailment 등), S4~S6 은 매일 반복 시나리오 이름(S4_PVGenerationCurtailment 등)으로 들어온 것이다.
        //  S1~S6 는 서로 독립이다. 받은 시나리오는 자기 칸에만 들어간다.
        [Category("시나리오")]
        [DisplayName("S1. PV 출력제한 (PVCurtailment)")]
        public clsPvCurtailmentCommand PvCurtailment { get; set; }

        [Category("시나리오")]
        [DisplayName("S2. PV-ESS 연계 제어 (PVESSControl)")]
        public clsPvEssControlCommand PvEssControl { get; set; }

        [Category("시나리오")]
        [DisplayName("S3. ESS 주파수 지원 (ESSFrequencySupport)")]
        public clsEssFrequencySupportCommand EssFrequencySupport { get; set; }

        //  S4~S6 실행용 명령. 화면에는 아래 S4View~S6View 로 Setting 전용 편집 화면과 같은 항목·번호로 보인다.
        [Browsable(false)]
        public clsPvCurtailmentCommand S4PvCurtailment { get; set; }

        [Browsable(false)]
        public clsPvEssControlCommand S5PvEssControl { get; set; }

        [Browsable(false)]
        public clsEssFrequencySupportCommand S6FrequencySupport { get; set; }

        [Category("시나리오")]
        [DisplayName("S4. 태양광 발전량 감축 (S4_PVGenerationCurtailment)")]
        public clsS4View S4View
        {
            get
            {
                clsPvCurtailmentCommand c = S4PvCurtailment;

                //  편집한 내용이 남도록 같은 명령이면 같은 화면 객체를 쓴다
                if (c == null) m_s4View = null;
                else if (m_s4View == null || m_s4View.Command != c) m_s4View = new clsS4View(c);

                return m_s4View;
            }
        }

        [Category("시나리오")]
        [DisplayName("S5. 자가소비 PV-ESS 연동 (S5_PVESSSelfConsumption)")]
        public clsDailyEssView S5View
        {
            get
            {
                clsPvEssControlCommand c = S5PvEssControl;

                if (c == null) m_s5View = null;
                else if (m_s5View == null || m_s5View.Command != c)
                    m_s5View = new clsDailyEssView(c, () => c.EssResourceId, v => c.EssResourceId = v, () => c.PvResourceId, v => c.PvResourceId = v);

                return m_s5View;
            }
        }

        [Category("시나리오")]
        [DisplayName("S6. 계통 주파수 지원 ESS (S6_FrequencySupportESS)")]
        public clsDailyEssView S6View
        {
            get
            {
                clsEssFrequencySupportCommand c = S6FrequencySupport;

                if (c == null) m_s6View = null;
                else if (m_s6View == null || m_s6View.Command != c)
                    m_s6View = new clsDailyEssView(c, () => c.EssResourceId, v => c.EssResourceId = v, () => c.PvResourceId, v => c.PvResourceId = v);

                return m_s6View;
            }
        }

        private clsS4View m_s4View;
        private clsDailyEssView m_s5View, m_s6View;

        /// <summary>
        /// 시나리오 목록 한 칸(그리드 속성 이름: PvCurtailment, S4View 등)을 지운다.
        /// 지운 칸의 화면 이름을 돌려주고, 비어 있거나 모르는 이름이면 null.
        /// </summary>
        public string ClearSlot(string strProperty)
        {
            switch (strProperty)
            {
                case "PvCurtailment": if (PvCurtailment == null) return null; PvCurtailment = null; return "S1";
                case "PvEssControl": if (PvEssControl == null) return null; PvEssControl = null; return "S2";
                case "EssFrequencySupport": if (EssFrequencySupport == null) return null; EssFrequencySupport = null; return "S3";
                case "S4View": if (S4PvCurtailment == null) return null; S4PvCurtailment = null; return "S4";
                case "S5View": if (S5PvEssControl == null) return null; S5PvEssControl = null; return "S5";
                case "S6View": if (S6FrequencySupport == null) return null; S6FrequencySupport = null; return "S6";
            }

            return null;
        }

        /// <summary>시나리오 목록 한 칸에 시나리오가 들어 있는지.</summary>
        public bool HasSlot(string strProperty)
        {
            switch (strProperty)
            {
                case "PvCurtailment": return PvCurtailment != null;
                case "PvEssControl": return PvEssControl != null;
                case "EssFrequencySupport": return EssFrequencySupport != null;
                case "S4View": return S4PvCurtailment != null;
                case "S5View": return S5PvEssControl != null;
                case "S6View": return S6FrequencySupport != null;
            }

            return false;
        }

        /// <summary>시나리오를 모두 지운다.</summary>
        public void Clear()
        {
            PvCurtailment = null;
            PvEssControl = null;
            EssFrequencySupport = null;
            S4PvCurtailment = null;
            S5PvEssControl = null;
            S6FrequencySupport = null;
        }

        private static bool IsDailyName(clsScenarioCommandBase cmd)
        {
            return !string.Equals(clsScenarioCommandParser.ScenarioKind(cmd.ScenarioName), cmd.ScenarioName, StringComparison.OrdinalIgnoreCase);
        }

        private static bool SameId<T>(T slot, clsScenarioCommandBase cmd) where T : clsScenarioCommandBase
        {
            return slot != null && slot.CommandId == cmd.CommandId;
        }

        /// <summary>
        /// JSON 객체 하나 또는 배열을 받아 종류별 슬롯에 채운다. 같은 종류가 다시 들어오면 덮어쓴다.
        /// 잘못된 항목은 건너뛰고 그 이유를 돌려준다(없으면 빈 목록).
        /// </summary>
        public List<string> AddJson(string json)
        {
            List<string> errors = new List<string>();

            foreach (JObject obj in clsScenarioCommandParser.SplitJson(json))
            {
                try
                {
                    Add(clsScenarioCommandParser.Parse(obj));
                }
                catch (Exception ex)
                {
                    errors.Add(ex.Message);
                }
            }

            return errors;
        }

        /// <summary>취소 행이면 같은 종류·같은 commandId 슬롯을 비운다. 그 밖에는 슬롯을 덮어쓴다.</summary>
        public void Add(clsScenarioCommandBase cmd)
        {
            if (cmd.Cancel)
            {
                if (cmd is clsPvCurtailmentCommand)
                {
                    if (SameId(PvCurtailment, cmd)) PvCurtailment = null;
                    if (SameId(S4PvCurtailment, cmd)) S4PvCurtailment = null;
                }

                if (cmd is clsPvEssControlCommand)
                {
                    if (SameId(PvEssControl, cmd)) PvEssControl = null;
                    if (SameId(S5PvEssControl, cmd)) S5PvEssControl = null;
                }

                if (cmd is clsEssFrequencySupportCommand)
                {
                    if (SameId(EssFrequencySupport, cmd)) EssFrequencySupport = null;
                    if (SameId(S6FrequencySupport, cmd)) S6FrequencySupport = null;
                }

                return;
            }

            bool bDaily = IsDailyName(cmd);

            //  S1~S6 는 각자 칸에 독립으로 둔다(다른 칸은 건드리지 않는다)
            clsPvCurtailmentCommand pvCurtailment = cmd as clsPvCurtailmentCommand;
            if (pvCurtailment != null)
            {
                if (bDaily) S4PvCurtailment = pvCurtailment;
                else PvCurtailment = pvCurtailment;
                return;
            }

            clsPvEssControlCommand pvEssControl = cmd as clsPvEssControlCommand;
            if (pvEssControl != null)
            {
                if (bDaily) S5PvEssControl = pvEssControl;
                else PvEssControl = pvEssControl;
                return;
            }

            clsEssFrequencySupportCommand essFrequencySupport = cmd as clsEssFrequencySupportCommand;
            if (essFrequencySupport != null)
            {
                if (bDaily) S6FrequencySupport = essFrequencySupport;
                else EssFrequencySupport = essFrequencySupport;
            }
        }

        /// <summary>3개(또는 그 이하) JSON 문자열을 순서 상관없이 넣어 하나의 세트로 만든다.</summary>
        public static clsScenarioCommandSet FromJsonArray(IEnumerable<string> jsonList)
        {
            clsScenarioCommandSet set = new clsScenarioCommandSet();

            foreach (string json in jsonList)
            {
                set.AddJson(json);
            }

            return set;
        }
    }
}
