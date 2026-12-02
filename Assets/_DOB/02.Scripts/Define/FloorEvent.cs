// =====================================================================
// FloorEvent — 그날의 이변 하나: 층 · 위험 축 · 소식 문장 (읽기 전용 값)
// 호출자 : FloorEventDraw(만든다), GuestManager(하루 동안 보관하고 방문 입력의 이변 층·축에 넣는다),
//          PrepScreenPresenter(준비 화면 「오늘의 소식」 한 줄)
// 상태   : 뽑힌 원인 ID를 소식과 함께 보관한다. 같은 축의 다른 원인을 열람한 것으로 처리하지 않는다.
// 소식 문장은 이변 원인 데이터(SO_GuestDialogueRules)의 문장 그대로라 층 이름이 들어 있지 않다. 층 이름은 화면이 붙인다.
// =====================================================================
namespace DOB.Define
{
    /// <summary>그날 이변이 생긴 층과 위험 축, 아침에 알리는 소식 문장.</summary>
    public sealed class FloorEvent
    {
        /// <summary>이변이 생긴 층(1부터 센다). 그날 아침 시작 때 열려 있던 층 중 하나다.</summary>
        public int Floor { get; }
        /// <summary>위험이 +1 되는 축 이름(RiskAxes.All의 이름). 그 층이 원래 가진 축 중 하나다.</summary>
        public string Axis { get; }
        /// <summary>그 축 이변 원인의 소식 문장. 층 이름은 없다. 원고가 비어 있으면 빈 문자열일 수 있다.</summary>
        public string News { get; }
        /// <summary>이 소식이 가리키는 이변 원인 ID.</summary>
        public string CauseId { get; }

        public FloorEvent(int floor, string axis, string news, string causeId = null)
        {
            Floor = floor;
            Axis = axis;
            News = news;
            CauseId = causeId;
        }
    }
}
