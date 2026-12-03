// 하루 진행 화면(아침보고·준비·방명록)에 넘기는 표시 데이터. DayFlowPresenter가 만들고 각 View가 읽는다.
namespace DOB.UI
{
    /// <summary>아침 귀환 보고 화면에 보일 값.</summary>
    public readonly struct MorningReportData
    {
        public readonly int Day;
        public readonly int Gold;
        public readonly int GarlicStock;

        public MorningReportData(int day, int gold, int garlicStock)
        {
            Day = day;
            Gold = gold;
            GarlicStock = garlicStock;
        }
    }

    /// <summary>준비 화면에 보일 값.</summary>
    public readonly struct PreparationData
    {
        public readonly int Day;
        public readonly int Gold;
        public readonly int GarlicStock;
        /// <summary>새 게임 또는 0일차 연습을 마치고 처음 본영업 준비에 도착했을 때만 참.</summary>
        public readonly bool IsFirstBusinessPreparation;

        public PreparationData(int day, int gold, int garlicStock, bool isFirstBusinessPreparation = false)
        {
            Day = day;
            Gold = gold;
            GarlicStock = garlicStock;
            IsFirstBusinessPreparation = isFirstBusinessPreparation;
        }
    }

    /// <summary>방명록 한 줄.</summary>
    public readonly struct GuestbookLineData
    {
        public readonly string GuestName;
        public readonly string Line;
        /// <summary>종족 · 직업 (이름에 마우스를 올리면 보인다). 모르면 null.</summary>
        public readonly string RaceJob;
        /// <summary>누적 호감(점). 모르면 -1.</summary>
        public readonly int Affinity;
        /// <summary>글을 쓴 일차. 모르면 0 (이 값이 생기기 전 저장의 지난 글).</summary>
        public readonly int Day;

        /// <summary>그 손님이 전에도 방명록을 쓴 적 있는지 (쪽 안에서 「첫 방문 · 재방문」으로 나눈다).</summary>
        public readonly bool Returning;

        public GuestbookLineData(string guestName, string line, int day = 0, string raceJob = null, int affinity = -1, bool returning = false)
        {
            GuestName = guestName;
            Line = line;
            Day = day;
            RaceJob = raceJob;
            Affinity = affinity;
            Returning = returning;
        }
    }
}
