using System;
using System.Diagnostics;

namespace EssPcsServer
{
    /// <summary>
    /// 시험용 시뮬레이션 시계.
    /// 활성화하면 clsClock.Now 를 모의 시각으로 바꿔 EMS(시나리오 구간·일반운영 시간대)가 모의 시각으로 동작한다.
    /// 통신 재시도·BMS SoC 유효 시간처럼 실제 경과 시간이 필요한 곳은 clsClock 을 쓰지 않으므로 영향이 없다.
    /// 모의 시각 = 기준 모의 시각 + (기준 이후 실제 경과 시간 × 배속). 일시정지 중에는 기준 모의 시각에 멈춘다.
    /// </summary>
    public static class clsSimClock
    {
        public const double MIN_SPEED = 0.1;
        public const double MAX_SPEED = 3600;

        private static readonly object m_lock = new object();
        private static readonly Stopwatch m_sw = new Stopwatch();
        private static DateTime m_dtBase = DateTime.Now;
        private static double m_dSpeed = 1;
        private static bool m_bRunning = false;
        private static bool m_bActive = false;

        /// <summary>시각·배속·진행 상태가 바뀌면 알린다(화면·로그 갱신용).</summary>
        public static event Action Changed;

        /// <summary>시뮬레이션 시계를 EMS 시각으로 쓰고 있는지.</summary>
        public static bool Active
        {
            get { lock (m_lock) { return m_bActive; } }
        }

        public static bool Running
        {
            get { lock (m_lock) { return m_bRunning; } }
        }

        public static double Speed
        {
            get { lock (m_lock) { return m_dSpeed; } }
        }

        /// <summary>현재 모의 시각.</summary>
        public static DateTime Now()
        {
            lock (m_lock)
            {
                return CurrentNoLock();
            }
        }

        private static DateTime CurrentNoLock()
        {
            if (!m_bRunning)
            {
                return m_dtBase;
            }

            return m_dtBase.AddTicks((long)(m_sw.Elapsed.Ticks * m_dSpeed));
        }

        /// <summary>지금 모의 시각을 기준점으로 다시 잡는다(배속·진행 상태를 바꾸기 전에 부른다).</summary>
        private static void RebaseNoLock()
        {
            m_dtBase = CurrentNoLock();
            m_sw.Reset();

            if (m_bRunning)
            {
                m_sw.Start();
            }
        }

        public static double ClampSpeed(double dSpeed)
        {
            if (double.IsNaN(dSpeed) || dSpeed < MIN_SPEED) return MIN_SPEED;
            if (dSpeed > MAX_SPEED) return MAX_SPEED;
            return dSpeed;
        }

        /// <summary>시뮬레이션 시계를 켜고 EMS 시각을 모의 시각으로 바꾼다.</summary>
        public static void Activate(DateTime dtStart, double dSpeed, bool bRun = true)
        {
            lock (m_lock)
            {
                m_dtBase = dtStart;
                m_dSpeed = ClampSpeed(dSpeed);
                m_bRunning = bRun;
                m_sw.Reset();

                if (m_bRunning)
                {
                    m_sw.Start();
                }

                m_bActive = true;
                clsClock.Now = Now;
            }

            RaiseChanged();
        }

        /// <summary>시뮬레이션 시계를 끄고 EMS 시각을 PC 시각으로 되돌린다.</summary>
        public static void Deactivate()
        {
            lock (m_lock)
            {
                m_bActive = false;
                m_bRunning = false;
                m_sw.Reset();
                clsClock.Now = () => DateTime.Now;
            }

            RaiseChanged();
        }

        public static void SetTime(DateTime dtSim)
        {
            lock (m_lock)
            {
                m_dtBase = dtSim;
                m_sw.Reset();

                if (m_bRunning)
                {
                    m_sw.Start();
                }
            }

            RaiseChanged();
        }

        public static void AddTime(TimeSpan ts)
        {
            lock (m_lock)
            {
                RebaseNoLock();
                m_dtBase = m_dtBase.Add(ts);
            }

            RaiseChanged();
        }

        public static void SetSpeed(double dSpeed)
        {
            lock (m_lock)
            {
                RebaseNoLock();
                m_dSpeed = ClampSpeed(dSpeed);
            }

            RaiseChanged();
        }

        public static void Pause()
        {
            lock (m_lock)
            {
                RebaseNoLock();
                m_bRunning = false;
                m_sw.Reset();
            }

            RaiseChanged();
        }

        public static void Resume()
        {
            lock (m_lock)
            {
                if (!m_bRunning)
                {
                    m_bRunning = true;
                    m_sw.Reset();
                    m_sw.Start();
                }
            }

            RaiseChanged();
        }

        /// <summary>로그 앞에 붙이는 표시. 시뮬레이션 시계를 쓰지 않으면 빈 문자열.</summary>
        public static string LogTag()
        {
            lock (m_lock)
            {
                if (!m_bActive)
                {
                    return "";
                }

                return string.Format("[모의 {0:MM-dd HH:mm}] ", CurrentNoLock());
            }
        }

        private static void RaiseChanged()
        {
            Action h = Changed;

            if (h != null)
            {
                try { h(); } catch { }
            }
        }
    }
}
