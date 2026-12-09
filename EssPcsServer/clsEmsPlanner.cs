using System;
using System.Collections.Generic;

namespace EssPcsServer
{
    /// <summary>EMS 가 쓰는 현재 시각. 시험할 때 Now 를 바꿔 시각을 주입한다.</summary>
    public static class clsClock
    {
        public static Func<DateTime> Now = () => DateTime.Now;

        /// <summary>현재 시각을 분 단위로 자른 값. 시나리오 시각 비교에 쓴다.</summary>
        public static DateTime NowMinute()
        {
            DateTime dt = Now();
            return new DateTime(dt.Year, dt.Month, dt.Day, dt.Hour, dt.Minute, 0);
        }
    }

    /// <summary>실행 중인 시나리오. 값은 운영모드 콤보 순서(일반운영, S1~S6)와 같다.</summary>
    public enum enEmsMode
    {
        General = 0,
        S1 = 1,     //  PV 출력제한 (PVCurtailment)
        S2 = 2,     //  PV-ESS 연계 제어 (PVESSControl)
        S3 = 3,     //  ESS 주파수 지원 (ESSFrequencySupport)
        S4 = 4,     //  태양광 발전량 감축 (S4_PVGenerationCurtailment)
        S5 = 5,     //  자가소비 PV-ESS 연동 (S5_PVESSSelfConsumption)
        S6 = 6,     //  계통 주파수 지원 ESS (S6_FrequencySupportESS)
    }

    /// <summary>ESS 판단 결과. Status -1 충전, 1 방전, 0 정지. PowerKw 는 크기(0 이상).</summary>
    public class clsEssDecision
    {
        public int Status;
        public float PowerKw;
        public string Reason = "";

        /// <summary>PCS 유효전력 지령(충전 음수, 방전 양수). 0.1 kW 단위로 반올림.</summary>
        public float OutputP
        {
            get { return (float)Math.Round(Status * PowerKw, 1); }
        }

        public override string ToString()
        {
            return string.Format("{0} {1:0.0}kW {2}", Status < 0 ? "충전" : (Status > 0 ? "방전" : "정지"), PowerKw, Reason);
        }
    }

    /// <summary>
    /// 시나리오 버전 2 의 EMS 판단(화면·통신과 무관한 순수 계산).
    /// - S1~S6 은 서로 상관없이 각자 자기 시간에 실행한다.
    /// </summary>
    public static class clsEmsPlanner
    {
        public static readonly string[] PvResourceIds = { "PV-001", "PV-002", "PV-003" };

        public static int PvIndex(string strResourceId)
        {
            return Array.IndexOf(PvResourceIds, strResourceId);
        }

        /// <summary>
        /// 전체 구간(startTime~endTime) 안인지.
        /// 버전 1 은 기존 판정대로 양 끝을 포함한다.
        /// 버전 2 는 segments 와 같이 끝을 포함하지 않는다(끝 분에 구간 없이 ESS 를 잡아 1분 정지하던 문제).
        /// </summary>
        public static bool InWindow(clsScenarioCommandBase cmd, DateTime now)
        {
            if (cmd == null)
            {
                return false;
            }

            if (cmd.IsVersion2)
            {
                bool bInPeriod = cmd.IsDaily ? cmd.InPeriod(now) : ((now >= cmd.StartTime) && (now < cmd.EndTime));

                if (!bInPeriod)
                {
                    return false;
                }

                //  매일 반복: 기간 안이면서 그날의 첫 구간 시작~마지막 구간 끝 사이일 때만 활성
                if (cmd.IsDaily)
                {
                    if (cmd.Segments == null || cmd.Segments.Count == 0)
                    {
                        return false;
                    }

                    DateTime t = SegmentClock(cmd, now);
                    return (t >= cmd.Segments[0].Start) && (t < cmd.Segments[cmd.Segments.Count - 1].End);
                }

                return true;
            }

            return (now >= cmd.StartTime) && (now <= cmd.EndTime);
        }

        /// <summary>구간과 비교할 시각. 매일 반복이면 현재 시각을 기준일(DAILY_REF)의 같은 시각으로 바꾼다.</summary>
        public static DateTime SegmentClock(clsScenarioCommandBase cmd, DateTime now)
        {
            return (cmd != null && cmd.IsDaily) ? clsScenarioCommandBase.DAILY_REF.Add(now.TimeOfDay) : now;
        }

        /// <summary>버전 2 에서 지금 적용할 구간. 없으면 null.</summary>
        public static clsScenarioSegment ActiveSegment(clsScenarioCommandBase cmd, DateTime now)
        {
            if (cmd == null || !cmd.IsVersion2 || cmd.Segments == null)
            {
                return null;
            }

            //  매일 반복은 기간(startTime~endTime) 밖이면 구간이 없다
            if (cmd.IsDaily && !cmd.InPeriod(now))
            {
                return null;
            }

            DateTime t = SegmentClock(cmd, now);

            foreach (clsScenarioSegment seg in cmd.Segments)
            {
                if (seg != null && seg.Contains(t))
                {
                    return seg;
                }
            }

            return null;
        }

        /// <summary>
        /// PV 별 출력 상한. 값이 null 인 PV 는 제한 해제 대상이다.
        /// 버전 1 은 전체 구간 동안 resources 를, 버전 2 는 현재 구간의 resources 를 쓴다.
        /// </summary>
        public static float?[] PvLimits(clsPvCurtailmentCommand cmd, DateTime now)
        {
            float?[] limits = new float?[PvResourceIds.Length];

            if (cmd == null)
            {
                return limits;
            }

            List<clsPvResourceLimit> resources = null;

            if (cmd.IsVersion2)
            {
                clsScenarioSegment seg = ActiveSegment(cmd, now);
                resources = (seg != null) ? seg.Resources : null;
            }
            else if (InWindow(cmd, now))
            {
                resources = cmd.Resources;
            }

            if (resources != null)
            {
                foreach (clsPvResourceLimit res in resources)
                {
                    int i = PvIndex(res.ResourceId);

                    if (i >= 0)
                    {
                        limits[i] = res.MaxOutputPower;
                    }
                }
            }

            return limits;
        }

        /// <summary>
        /// 버전 2 ESS 구간의 판단. 구간이 없으면(지령 없음 시간) 정지한다.
        /// SoC 는 targetSoc 와 [일반운영] SOC 한계 중 먼저 닿는 쪽에서 멈춘다.
        /// </summary>
        public static clsEssDecision DecideEss(clsScenarioSegment seg, float fSoc, bool bSocValid,
            float fChargeSocLimit, float fDischargeSocLimit, float fPcsRatingKw, float fPvGenKw)
        {
            clsEssDecision d = new clsEssDecision();

            if (seg == null)
            {
                d.Reason = "지령 없음 시간";
                return d;
            }

            if (!bSocValid)
            {
                d.Reason = "SoC 갱신 없음";
                return d;
            }

            float fPower = seg.PowerKw.HasValue ? seg.PowerKw.Value : 0;

            if (seg.Mode == "CHARGE")
            {
                if (fSoc >= fChargeSocLimit)
                {
                    d.Reason = "충전 SOC 한계 도달";
                    return d;
                }

                if (seg.TargetSoc.HasValue && fSoc >= seg.TargetSoc.Value)
                {
                    d.Reason = "목표 SoC 도달";
                    return d;
                }

                if (seg.PowerBasis == "PV")
                {
                    float fPv = Math.Max(0, fPvGenKw) * (seg.ChargeRatio.HasValue ? seg.ChargeRatio.Value : 0) * 0.01f;
                    fPower = Math.Min(fPower, fPv);
                }

                d.Status = -1;
            }
            else if (seg.Mode == "DISCHARGE")
            {
                if (fSoc <= fDischargeSocLimit)
                {
                    d.Reason = "방전 SOC 한계 도달";
                    return d;
                }

                if (seg.TargetSoc.HasValue && fSoc <= seg.TargetSoc.Value)
                {
                    d.Reason = "목표 SoC 도달";
                    return d;
                }

                //  PV 기준 방전: PV 와 합쳐 powerKw 를 맞춘다(ESS = powerKw − PV 발전량, 0 미만이면 0)
                if (seg.PowerBasis == "PV")
                {
                    fPower = Math.Max(0, fPower - Math.Max(0, fPvGenKw));
                }

                d.Status = 1;
            }
            else
            {
                d.Reason = "알 수 없는 mode";
                return d;
            }

            //  충·방전 전력 offset(kW): 출력 기준(FIXED·PV)으로 구한 전력에 더한다. 예) PV 기준 충전 + 3 → PV 발전량 + 3 kW 충전
            //  충전은 태양광 발전량이 0 보다 클 때만 더한다(발전이 없으면 offset 만큼 충전하지 않는다). 방전은 항상 더한다.
            if (seg.PowerOffsetKw.HasValue && ((seg.Mode != "CHARGE") || (fPvGenKw > 0)))
            {
                fPower += seg.PowerOffsetKw.Value;
            }

            if (fPcsRatingKw > 0 && fPower > fPcsRatingKw)
            {
                fPower = fPcsRatingKw;
            }

            d.PowerKw = (float)Math.Round(Math.Max(0, fPower), 1);
            return d;
        }

        /// <summary>지령 비교는 0.1 kW 단위로 반올림해 같은 명령의 반복을 막는다.</summary>
        public static bool SameKw(float a, float b)
        {
            return Math.Round(a, 1) == Math.Round(b, 1);
        }
    }
}
