// 수동 저장에 일차 시작 스냅샷과 함께 넣는 「누른 시점」의 진행 상태 (F13, 2026-11-25 결정). 스키마 7부터 주문에 레시피·양념·화구를 담는다.
// 스키마 8부터 방문의 대기를 앞·뒤 두 구간과 「따라오세요」 여부로 담는다. 그 전의 대기 시간 하나는 착석·서빙 단계면 뒤 구간, 아니면 앞 구간으로 읽는다.
// 저장(FirstServiceSaveData 스키마 5)이 담고, 불러올 때 GameManager가 일차 시작으로 하루를 연 뒤 각 System에 복원을 요청한다.
// 재고는 따로 저장하지 않는다. 「시작 재고 + 확정한 보고의 전리품」으로 다시 계산되므로 같은 보고를 두 번 받지 않는다(FeatureManagerMap A·B 사례).
// 스키마 11부터 누른 시점까지의 그날 수입(income)과 그날 찾은 단서(clues)를 담는다. 그 전 진행은 수입 0·단서 없음으로 읽는다.
//   얻은 적 있는 재료는 담지 않는다. 그날 새로 얻는 재료는 아침 보고 확정에서만 생기고, 불러올 때 확정 보고를 다시 확정하며 기록도 다시 생긴다.
// 스키마 12부터 누른 시점의 화덕 단계(hearth)·양념 칸 수(spiceSlots)와 주문마다 넣은 양념 목록(spices)을 담는다 (김언호 2026-12-02).
//   주문은 양념 목록만 쓰고 옛 spice 칸은 읽기만 한다. 옛 양념 하나는 목록 하나로, 없는 화덕·칸 수는 null(일차 시작 값 → 0단계·기본 칸 수)로 읽는다.
//   양념 id·개수가 칸 수 안인지는 기준을 아는 FirstServiceSaveData가 본다.
// 스키마 13부터 누른 시점의 가진 좌석 수(seats)·소품(props)을 담는다 (김언호 2026-12-02, #95). 화구 수와 같은 방식이다.
//   없으면 null로 읽고, 불러오는 쪽은 일차 시작 칸의 좌석·소품을 그대로 쓴다. 일차 시작 칸과의 관계·최대·소품 id는 FirstServiceSaveData가 본다.
// 스키마 14부터 방문마다 서빙한 접시에 싫어하는 맛이 들었는지(disliked)를 담는다 (김언호 2026-12-02, disliked-taste). 퇴장 표정에 쓴다.
//   스키마 13 이하 방문은 거짓으로 읽는다(그날 이미 서빙한 방문의 표정이 불러온 뒤 달라질 수 있다 — 감수).
// 스키마 15부터 누른 시점까지 그날 구매로 쓴 금화(spent)를 담는다 (김언호 2026-12-02, daily-spending-total). 그날 수입(income)과 같은 방식이다.
//   스키마 14 이하 진행은 0으로 읽는다(그날 이미 쓴 금화는 되살리지 못한다 — 감수, 금화 자체는 맞게 복원된다).
// 스키마 17에서 오늘의 이변 열람과 명단이 준비되기 전 영업 시작 순간을 기록한다. 두 항목이 없는 옛 저장은 거짓으로 읽는다.
// 의사코드: Validate — 단계가 아침 보고·준비·영업 중 하나, 금화·마늘·수입·지출 ≥ 0, 화덕 ≥ 0·칸 수 ≥ 1, 확정 보고 ID 중복 없음, 단서마다 손님 ID·단서 구분 이름이 있음.
//           영업 단계면 명단이 있고, 방문 ID가 겹치지 않으며 대기·남은 시간이 0 이상, 주문·방명록·결과의 방문 ID가 모두 명단에 있어야 한다.
using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using DOB.Define;

namespace DOB.Systems
{
    /// <summary>명단 안 방문 하나의 저장 상태.</summary>
    [DataContract]
    public sealed class VisitProgress
    {
        // 같은 손님이 전날에도 본 단서를 오늘 다시 눌렀는지는 장기 수첩만으로 복원할 수 없다.
        [DataMember(Name = "discoveredKeys", EmitDefaultValue = false)] private string[] discoveredKeys;
        /// <summary>이번 방문에서 찾은 순서. null이면 이 칸이 없던 저장이므로 그날 수첩 기록을 사용한다.</summary>
        public IReadOnlyList<string> DiscoveredKeys => discoveredKeys;
        [DataMember(Name = "visitId")] public string VisitId { get; private set; }
        [DataMember(Name = "guestId")] public string GuestId { get; private set; }
        // Mono JSON 직렬화기에서 enum 표현이 달라지지 않도록 숫자로 저장한다.
        [DataMember(Name = "stage")] private int stage;
        [DataMember(Name = "end")] private int end;
        // 스키마 7까지의 대기 시간 하나. 스키마 8은 쓰지 않는다.
        [DataMember(Name = "waitSeconds", EmitDefaultValue = false)] private float legacyWaitSeconds;
        [DataMember(Name = "frontWaitSeconds")] private float? frontWaitSeconds;
        [DataMember(Name = "backWaitSeconds")] private float? backWaitSeconds;
        [DataMember(Name = "followed")] private bool? followed;
        [DataMember(Name = "waitScore")] public int? WaitScore { get; private set; }
        [DataMember(Name = "tasteScore")] public int? TasteScore { get; private set; }
        /// <summary>앉은 좌석 번호. 앉지 않았으면 -1.</summary>
        [DataMember(Name = "seat")] public int Seat { get; private set; }
        // 스키마 13 이하 저장에는 없어서 null로 읽힌다.
        [DataMember(Name = "disliked")] private bool? disliked;

        /// <summary>서빙한 접시에 손님이 싫어하는 맛이 들었는지. 스키마 13 이하면 거짓.</summary>
        public bool AteDisliked => disliked ?? false;
        public ServiceVisitStage Stage => (ServiceVisitStage)stage;
        public ServiceVisitEnd End => (ServiceVisitEnd)end;
        // 이전 스키마는 「따라오세요」를 몰랐으므로 착석·서빙 단계였던 방문만 뒤 구간을 센 것으로 본다.
        private bool LegacyFollowed => Stage == ServiceVisitStage.Seated || Stage == ServiceVisitStage.Served;
        /// <summary>「따라오세요」를 해서 뒤 구간을 세던 방문인지.</summary>
        public bool Followed => followed ?? LegacyFollowed;
        /// <summary>앞 구간 대기 시간(초).</summary>
        public float FrontWaitSeconds => frontWaitSeconds ?? (LegacyFollowed ? 0f : legacyWaitSeconds);
        /// <summary>뒤 구간 대기 시간(초).</summary>
        public float BackWaitSeconds => backWaitSeconds ?? (LegacyFollowed ? legacyWaitSeconds : 0f);

        public VisitProgress(string visitId, string guestId, ServiceVisitStage stage, ServiceVisitEnd end,
            float frontWaitSeconds, float backWaitSeconds, bool followed, int? waitScore, int? tasteScore, int seat, bool ateDisliked = false,
            IEnumerable<string> discoveredKeys = null)
        {
            this.discoveredKeys = discoveredKeys == null ? null : new List<string>(discoveredKeys).ToArray();
            disliked = ateDisliked;
            VisitId = visitId;
            GuestId = guestId;
            this.stage = (int)stage;
            this.end = (int)end;
            this.frontWaitSeconds = frontWaitSeconds;
            this.backWaitSeconds = backWaitSeconds;
            this.followed = followed;
            WaitScore = waitScore;
            TasteScore = tasteScore;
            Seat = seat;
        }
    }

    /// <summary>그날 명단의 저장 상태.</summary>
    [DataContract]
    public sealed class RosterProgress
    {
        [DataMember(Name = "nextArrivalSeconds")] public float NextArrivalSeconds { get; private set; }
        [DataMember(Name = "arrivalDue")] public bool ArrivalDue { get; private set; }
        [DataMember(Name = "visits")] private VisitProgress[] visits;

        /// <summary>입장한 순서의 방문.</summary>
        public IReadOnlyList<VisitProgress> Visits => visits ?? Array.Empty<VisitProgress>();

        public RosterProgress(float nextArrivalSeconds, bool arrivalDue, IEnumerable<VisitProgress> visits)
        {
            NextArrivalSeconds = nextArrivalSeconds;
            ArrivalDue = arrivalDue;
            this.visits = visits == null ? Array.Empty<VisitProgress>() : new List<VisitProgress>(visits).ToArray();
        }
    }

    /// <summary>주문 하나의 저장 상태.</summary>
    [DataContract]
    public sealed class OrderProgress
    {
        [DataMember(Name = "visitId")] public string VisitId { get; private set; }
        [DataMember(Name = "state")] private int state;
        [DataMember(Name = "remainingSeconds")] public float RemainingSeconds { get; private set; }
        // 스키마 6까지는 구운 빵에 넣은 마늘 수만 저장했다. 스키마 7부터는 recipe·spice를 쓴다.
        [DataMember(Name = "usedGarlic", EmitDefaultValue = false)] private int usedGarlic;
        [DataMember(Name = "recipe", EmitDefaultValue = false)] private string recipe;
        // 스키마 7~11의 양념 하나. 스키마 12는 쓰지 않고 spices를 쓴다.
        [DataMember(Name = "spice", EmitDefaultValue = false)] private string spice;
        [DataMember(Name = "burner", EmitDefaultValue = false)] private int? burner;
        // 스키마 12: 넣은 양념 목록(넣은 순서, 같은 양념 반복 가능). 양념이 없으면 쓰지 않는다.
        [DataMember(Name = "spices", EmitDefaultValue = false)] private string[] spices;

        public FirstGuestOrderState State => (FirstGuestOrderState)state;
        /// <summary>확정한 레시피 id. 이전 스키마는 구운 빵.</summary>
        public string Recipe => recipe ?? FirstServiceSaveData.LegacyRecipeId;
        /// <summary>넣은 양념 id 목록(넣은 순서). 스키마 11 이하는 옛 양념 하나를 목록 하나로 읽는다. 없으면 빈 목록.</summary>
        public IReadOnlyList<string> Spices => spices ?? (LegacySpice != null ? new[] { LegacySpice } : Array.Empty<string>());
        /// <summary>첫 양념 id. 없으면 null. 양념 하나만 보던 호출자용.</summary>
        public string Spice => Spices.Count > 0 ? Spices[0] : null;
        // 스키마 6까지는 마늘 수가 1 이상이면 마늘, 7~11은 spice 칸.
        private string LegacySpice => recipe != null ? spice : usedGarlic > 0 ? FirstServiceSaveData.LegacyGarlicId : null;
        /// <summary>조리 중·완성 접시가 놓인 화구 번호. 이전 스키마나 화구 밖이면 null.</summary>
        public int? Burner => burner >= 0 ? burner : null;
        internal int LegacyGarlic => usedGarlic;

        /// <param name="spice">양념 하나만 넣은 호출자용. spices가 있으면 무시한다.</param>
        /// <param name="spices">넣은 양념 목록. null이면 spice 하나(또는 없음)로 본다.</param>
        public OrderProgress(string visitId, FirstGuestOrderState state, float remainingSeconds, string recipe, string spice, int burner,
            IEnumerable<string> spices = null)
        {
            VisitId = visitId;
            this.state = (int)state;
            RemainingSeconds = remainingSeconds;
            this.recipe = recipe ?? FirstServiceSaveData.LegacyRecipeId;
            var list = spices != null ? new List<string>(spices) : spice != null ? new List<string> { spice } : new List<string>();
            this.spices = list.Count > 0 ? list.ToArray() : null;
            this.burner = burner >= 0 ? burner : (int?)null;
        }
    }

    /// <summary>방명록 글 하나의 저장 상태.</summary>
    [DataContract]
    public sealed class GuestbookProgress
    {
        [DataMember(Name = "guestId")] public string GuestId { get; private set; }
        [DataMember(Name = "visitId")] public string VisitId { get; private set; }
        [DataMember(Name = "guestName")] public string GuestName { get; private set; }
        [DataMember(Name = "line")] public string Line { get; private set; }
        [DataMember(Name = "remainingSeconds")] public float RemainingSeconds { get; private set; }
        /// <summary>글을 쓴 일차. 마감 정산이 넘기는 지난 글에만 있고, 이 값이 생기기 전 저장이면 null (방명록이 일차 없이 보인다).</summary>
        [DataMember(Name = "day", EmitDefaultValue = false)] public int? Day { get; private set; }

        public GuestbookProgress(string guestId, string visitId, string guestName, string line, float remainingSeconds, int? day = null)
        {
            GuestId = guestId;
            VisitId = visitId;
            GuestName = guestName;
            Line = line;
            RemainingSeconds = remainingSeconds;
            Day = day;
        }
    }

    /// <summary>수동 저장을 누른 시점의 하루 진행.</summary>
    [DataContract]
    public sealed class DayProgress
    {
        [DataMember(Name = "phase")] private int phase;
        [DataMember(Name = "confirmedReports")] private string[] confirmedReports;
        [DataMember(Name = "gold")] public int Gold { get; private set; }
        // 스키마 5는 마늘 개수만 저장했다. 스키마 6부터는 쓰지 않고 spices를 쓴다.
        [DataMember(Name = "garlic", EmitDefaultValue = false)] private int garlic;
        [DataMember(Name = "spices")] private MaterialCount[] spices;
        // 아래는 영업 단계에서만 쓴다.
        [DataMember(Name = "roster")] public RosterProgress Roster { get; private set; }
        [DataMember(Name = "orders")] private OrderProgress[] orders;
        [DataMember(Name = "guestbook")] private GuestbookProgress[] guestbook;
        [DataMember(Name = "results")] private VisitResult[] results;
        [DataMember(Name = "burners")] private int? burners;
        // 스키마 11. 이전 진행에는 없어서 0·null로 읽힌다.
        /// <summary>누른 시점까지 그날 서빙으로 번 금화(금). 이전 스키마 진행이면 0.</summary>
        [DataMember(Name = "income")] public int Income { get; private set; }
        [DataMember(Name = "clues")] private ClueRecord[] clues;
        // 스키마 12. 이전 진행에는 없어서 null로 읽힌다.
        [DataMember(Name = "hearth")] private int? hearth;
        [DataMember(Name = "spiceSlots")] private int? spiceSlots;
        // 스키마 13. 이전 진행에는 없어서 null로 읽힌다.
        [DataMember(Name = "seats")] private int? seats;
        [DataMember(Name = "props")] private string[] props;
        // 스키마 15. 이전 진행에는 없어서 0으로 읽힌다.
        /// <summary>누른 시점까지 그날 구매로 쓴 금화(금). 이전 스키마 진행이면 0.</summary>
        [DataMember(Name = "spent")] public int Spent { get; private set; }
        /// <summary>저장한 일차의 시장 또는 문패에서 오늘의 이변을 표시했는지.</summary>
        [DataMember(Name = "readDungeonNews", EmitDefaultValue = false)] public bool ReadDungeonNews { get; private set; }
        /// <summary>영업을 열었으나 명단이 준비되기 전이면 복원 뒤 식당이 정상적으로 첫 명단을 만든다.</summary>
        [DataMember(Name = "openingService", EmitDefaultValue = false)] public bool OpeningService { get; private set; }

        public DayPhase Phase => (DayPhase)phase;
        /// <summary>저장을 누른 시점의 가진 좌석 수(준비 단계 구매 포함). 이전 스키마면 null.</summary>
        public int? Seats => seats;
        /// <summary>저장을 누른 시점의 가진 소품 id(산 순서). 이전 스키마면 null.</summary>
        public IReadOnlyList<string> Props => props;
        /// <summary>저장을 누른 시점의 화덕 단계(준비 단계 구매 포함). 이전 스키마면 null.</summary>
        public int? Hearth => hearth;
        /// <summary>저장을 누른 시점의 양념 칸 수(준비 단계 구매 포함). 이전 스키마면 null.</summary>
        public int? SpiceSlots => spiceSlots;
        /// <summary>그날 찾은 단서(찾은 순서). 일차 시작까지의 단서는 스냅샷에 있다. 이전 스키마 진행이면 빈 목록.</summary>
        public IReadOnlyList<ClueRecord> Clues => clues ?? Array.Empty<ClueRecord>();
        /// <summary>누른 시점의 양념 재고. 스키마 5 진행이면 마늘만 있다.</summary>
        public IReadOnlyList<MaterialCount> Spices => spices ?? FirstServiceSaveData.LegacyGarlic(garlic);
        /// <summary>이미 확정한 귀환 보고의 방문 ID.</summary>
        public IReadOnlyList<string> ConfirmedReports => confirmedReports ?? Array.Empty<string>();
        public IReadOnlyList<OrderProgress> Orders => orders ?? Array.Empty<OrderProgress>();
        public IReadOnlyList<GuestbookProgress> Guestbook => guestbook ?? Array.Empty<GuestbookProgress>();
        /// <summary>오늘 서빙해 확정한 방문 결과(전리품은 비어 있다).</summary>
        public IReadOnlyList<VisitResult> Results => results ?? Array.Empty<VisitResult>();
        /// <summary>저장을 누른 시점의 화구 수(준비 단계 구매 포함). 이전 스키마면 null.</summary>
        public int? Burners => burners;

        public DayProgress(DayPhase phase, IEnumerable<string> confirmedReports, int gold, IEnumerable<MaterialCount> spices, RosterProgress roster = null,
            IEnumerable<OrderProgress> orders = null, IEnumerable<GuestbookProgress> guestbook = null, IEnumerable<VisitResult> results = null,
            int? burners = null, int income = 0, IEnumerable<ClueRecord> clues = null, int? hearth = null, int? spiceSlots = null,
            int? seats = null, IEnumerable<string> props = null, int spent = 0, bool readDungeonNews = false, bool openingService = false)
        {
            ReadDungeonNews = readDungeonNews;
            OpeningService = openingService;
            Spent = spent;
            this.seats = seats;
            this.props = props == null ? null : new List<string>(props).ToArray();
            this.burners = burners;
            this.hearth = hearth;
            this.spiceSlots = spiceSlots;
            Income = income;
            this.clues = clues == null ? null : new List<ClueRecord>(clues).ToArray();
            this.phase = (int)phase;
            this.confirmedReports = confirmedReports == null ? null : new List<string>(confirmedReports).ToArray();
            Gold = gold;
            this.spices = new List<MaterialCount>(spices ?? Array.Empty<MaterialCount>()).ToArray();
            Roster = roster;
            this.orders = orders == null ? null : new List<OrderProgress>(orders).ToArray();
            this.guestbook = guestbook == null ? null : new List<GuestbookProgress>(guestbook).ToArray();
            this.results = results == null ? null : new List<VisitResult>(results).ToArray();
        }

        /// <summary>진행 상태끼리 맞는지. 손상된 저장이 명단·주문·재고에 들어가지 않게 읽을 때와 쓸 때 같은 기준으로 검사한다.</summary>
        public bool Validate()
        {
            if (Phase is not (DayPhase.MorningReport or DayPhase.Preparation or DayPhase.Service or DayPhase.Closing))
                return false;
            if (Gold < 0 || garlic < 0 || burners < 1 || hearth < 0 || spiceSlots < 1 || Income < 0 || Spent < 0 || !FirstServiceSaveData.SpicesAreValid(Spices) || !FirstServiceSaveData.CluesAreValid(Clues))
                return false;
            var confirmed = new HashSet<string>();
            foreach (string id in ConfirmedReports)
                if (string.IsNullOrEmpty(id) || !confirmed.Add(id))
                    return false;
            if (OpeningService && Phase != DayPhase.Service)
                return false;
            if (Phase is DayPhase.MorningReport or DayPhase.Preparation || OpeningService)
                return Roster == null && Orders.Count == 0 && Guestbook.Count == 0 && Results.Count == 0;
            if (Roster == null || Roster.NextArrivalSeconds < 0f || Phase == DayPhase.Closing && Roster.Visits.Count == 0)
                return false;

            var visitIds = new HashSet<string>();
            foreach (var visit in Roster.Visits)
                if (visit == null || string.IsNullOrEmpty(visit.VisitId) || string.IsNullOrEmpty(visit.GuestId) || !visitIds.Add(visit.VisitId)
                    || visit.FrontWaitSeconds < 0f || visit.BackWaitSeconds < 0f || !Enum.IsDefined(typeof(ServiceVisitStage), visit.Stage)
                    || !Enum.IsDefined(typeof(ServiceVisitEnd), visit.End) || (visit.Stage == ServiceVisitStage.Ended) != (visit.End != ServiceVisitEnd.None)
                    || Phase == DayPhase.Closing && visit.Stage != ServiceVisitStage.Ended)
                    return false;
            var orderIds = new HashSet<string>();
            foreach (var order in Orders)
                if (order == null || !visitIds.Contains(order.VisitId) || !orderIds.Add(order.VisitId) || order.RemainingSeconds < 0f
                    || order.LegacyGarlic < 0 || !Enum.IsDefined(typeof(FirstGuestOrderState), order.State))
                    return false;
            foreach (var entry in Guestbook)
                if (entry == null || !visitIds.Contains(entry.VisitId) || float.IsNaN(entry.RemainingSeconds) || float.IsInfinity(entry.RemainingSeconds))
                    return false;
            foreach (var result in Results)
                if (result == null || !visitIds.Contains(result.VisitId))
                    return false;
            return true;
        }
    }
}
