// 일차 시작 스냅샷: 일차·금화·마늘에 더해 던전 재료 재고와 그날 아침의 미처리 귀환 보고를 저장한다.
// 읽을 때 슬롯·스키마·단계·UTC 시각과 재료 수·보고 내용이 올바른지 검증한다.
// 스키마 3에서 전날 방문 호감 기록과 이 일차의 입소문 추가 인원을 더했다.
// 스키마 4에서 손님 명부(신원·누적 호감·영구 거절·복귀 일차)와 이 일차의 난수 시드를 더했다 (💡 홍준우와 저장 계약 합의 전).
// 스키마 5에서 수동 저장을 누른 시점의 진행(DayProgress)을 선택 항목으로 더했다 (F13, 2026-11-25. 💡 홍준우와 저장 계약 합의 전).
// 진행이 없으면 일차 시작 스냅샷이고, 있으면 시작 스냅샷으로 하루를 연 뒤 그 진행으로 복원한다. 손님 명부 줄에는 입맛 태그가 더해졌다.
// 스키마 1(재료·보고 없음)·2(호감·입소문 없음)·3(명부·시드 없음)·4(진행 없음)도 읽는다. 없는 항목은 빈 목록·0·진행 없음으로 본다.
// (김언호 2026-11-29, PR #48) 시드가 없는 저장은 DaySeed가 일차와 저장 시각으로 항상 같은 시드를 계산해 돌려준다.
//   같은 저장을 몇 번 이어해도 같은 손님 명단이 나오게 하려는 것이다. 파일은 다시 쓰지 않는다(옛 파일을 고쳐 쓰다 손상될 위험을 피한다).
//   그날 수동 저장·정산은 이 값을 그대로 저장하므로, 이후로는 시드가 있는 저장과 같다.
// 새로 쓰는 스냅샷은 항상 최신 스키마이다. 시작 스냅샷의 보고는 항상 미처리이고, 확정한 보고는 진행의 확정 ID로 남긴다.
// 데모 완료 슬롯은 엔딩을 본 일차의 시작 스냅샷을 보관한다(진행 없음).
// 스키마 6에서 마늘 개수(garlicStock) 대신 양념 재고 목록(spices)과 층 진행(floors)을 더했다 (F8·F9, 💡 홍준우와 저장 계약 합의 전).
// 스키마 7에서 열린 레시피(recipes)·가진 화구 수(burners)와 진행 중 주문의 레시피·양념·화구를 더했다 (F6, 💡 홍준우와 저장 계약 합의 전).
// 스키마 1~5의 garlicStock은 마늘 재고로 읽고 다른 양념은 0, 층 진행이 없으면 1층만 열림·성공 0·공개 없음으로 본다.
// 음수 재고·겹치는 양념·시장 기준(SO_Market)에 없는 양념 id가 든 슬롯은 유효하지 않다.
// 수동 슬롯은 번호를 가진다 (2026-11-29). 슬롯 이름 규칙은 백엔드가 먼저 정했고, 홍준우 확인 뒤 고칠 점이 있으면 반영한다. 스키마는 그대로이고 slot 문자열만 늘어난다.
//   번호 1 → "manual"(이전 수동 저장과 같은 이름이라 그대로 1번으로 읽힌다), 번호 n ≥ 2 → "manual{n}".
//   ManualIndex는 slot 문자열에서 번호를 읽는다. 자동·데모 완료 슬롯은 0.
// 스키마 9에서 미처리 보고에 종족·직업·층 이름·초상 id·정산 전 누적 호감·한마디를 선택 항목으로 더했다 (김언호 2026-11-29, 이슈 #64 11·12번).
//   스키마 8 이하 보고는 이 값들이 null로 읽히고 나머지는 그대로 쓴다. 정산 전 누적 호감이 있으면 0 이상이어야 한다.
//   💡 데이터 계약은 백엔드가 먼저 정했고 홍준우 확인 뒤 고칠 점을 반영한다. 이 변경을 되돌린 이전 빌드는 스키마 9 저장을 유효하지 않은 저장으로 본다.
// 스키마 10에서 지난 날의 방명록 글(guestbook)을 일차 시작 스냅샷의 선택 항목으로 더했다 (김언호 2026-11-30).
//   마감 정산이 지난 글 뒤에 그날 완성된 글을 붙여 다음 일차로 넘긴다. 스키마 9 이하면 빈 목록으로 읽는다. 글마다 손님 ID·방문 ID가 있어야 한다.
//   💡 보관 일수 제한 없음(송예찬 확정 전). 데이터 계약은 백엔드가 먼저 정했고 홍준우 확인 뒤 고칠 점을 반영한다. 이전 빌드는 스키마 10 저장을 유효하지 않은 저장으로 본다.
// 스키마 11에서 일차 시작 스냅샷에 어제 번 금화(yesterdayIncome)·찾은 단서(clues)·얻은 적 있는 재료(seenMaterials)·가진 좌석 수(seats)·가진 소품(props)을,
//   손님 명부 줄에 방문 수(visits)를, 수동 저장 진행에 그 시점까지의 그날 수입(income)·그날 찾은 단서(clues)를 선택 항목으로 더했다 (김언호 2026-11-30, 이슈 #82 PR 3a).
//   스키마 10 이하는 어제 번 금화 없음(null, 0과 구분), 단서 없음, 얻은 적 있는 재료 = 그 저장의 재료 재고 중 수량 1 이상, 좌석 수 없음(시작 좌석 수로 연다), 소품 없음,
//   명부 손님의 방문 수 1, 진행의 수입 0·단서 없음으로 읽는다. 기본값은 읽는 프로퍼티가 정하고 옛 파일은 다시 쓰지 않는다.
//   좌석·소품은 좌석·소품 구매(PR 3b)가 쓸 칸이다. 이 단계에서는 시작 좌석 수와 빈 목록만 쓰고 게임 동작에 쓰지 않는다.
//   음수인 어제 번 금화·방문 수·좌석 수·진행 수입, 손님 ID나 단서 구분 이름이 빈 단서, 이름이 비었거나 겹치는 얻은 재료·소품이 든 슬롯은 유효하지 않다.
//   💡 데이터 계약은 백엔드가 먼저 정했고 홍준우 확인 뒤 고칠 점을 반영한다. 이전 빌드는 스키마 11 저장을 유효하지 않은 저장으로 본다.
// 스키마 12에서 화덕 단계(hearth)·양념 칸 수(spiceSlots)를 일차 시작 스냅샷과 수동 저장 진행에, 주문마다 넣은 양념 목록(spices)을 주문 진행에 더했다
//   (김언호 2026-12-02, hearth-and-spice-shelf). 진행에도 두는 이유는 준비 단계에 산 개량이 수동 저장의 누른 시점 값으로 남게 하려는 것이다(화구 수와 같은 방식).
//   의사코드: 쓰기 — 칸을 받은 그대로 쓴다. 주문은 양념 목록만 쓰고 옛 spice 칸은 쓰지 않는다.
//             읽기 — 스키마 11 이하는 화덕·칸 수 없음(null → KitchenManager가 0단계·기본 칸 수로 연다), 주문의 옛 양념 하나 → 목록 하나.
//             검증 — 화덕 단계가 0 미만이거나 주방 기준의 최대보다 크면, 칸 수가 기본보다 작거나 선반보다 크면,
//                    주문 양념에 빈 id·시장 기준에 없는 id가 있거나 개수가 그 저장의 칸 수(진행 → 스냅샷 → 기본 순)보다 많으면 유효하지 않다.
//                    주방 기준을 읽지 못하면 화덕 0 이상·칸 수 1 이상만 본다.
//   💡 데이터 계약은 백엔드가 먼저 정했고 홍준우 확인 뒤 고칠 점을 반영한다. 이전 빌드는 스키마 12 저장을 유효하지 않은 저장으로 본다.
// 스키마 13에서 수동 저장 진행에 누른 시점의 가진 좌석 수(seats)·소품(props)을 더했다 (김언호 2026-12-02, seat-progress-save-fix, #95).
//   일차 시작 칸의 seats·props는 언제나 일차를 연 때의 값이다. 전에는 진행과 함께 쓸 때 지금 좌석을 일차 시작 칸에 써서,
//   그 저장을 불러온 하루의 진행 없는 저장(데모 완료 슬롯 등)이 구매 전 금화와 산 좌석을 한 파일에 썼다.
//   의사코드: 쓰기 — 칸을 받은 그대로 쓴다.
//             읽기 — 스키마 12 이하는 진행 좌석 없음(null → 일차 시작 칸의 좌석·소품으로 연다, 지금 동작). 옛 파일은 다시 쓰지 않는다.
//             검증 — 진행에 좌석 수가 있으면: 일차 시작 칸(없으면 0)보다 적거나 좌석 기준(SO_SeatUpgrades)의 최대보다 크면,
//                    진행 소품에 빈·겹치는·기준에 없는 id가 있거나 일차 시작 소품이 진행 소품에 빠져 있으면 유효하지 않다.
//                    좌석 기준을 읽지 못하면 최대·소품 id는 보지 않는다. 일차 시작 칸의 검증·보정(SeatUpgrades)은 바꾸지 않는다.
//   💡 데이터 계약은 백엔드가 먼저 정했고 홍준우 확인 뒤 고칠 점을 반영한다. 이전 빌드는 스키마 13 저장을 유효하지 않은 저장으로 본다.
// 스키마 14에서 손님 명부 줄에 싫어하는 맛(dislikes)을, 수동 저장 진행의 방문에 싫어하는 맛을 먹었는지(disliked)를 더했다 (김언호 2026-12-02, disliked-taste).
//   의사코드: 쓰기 — 칸을 받은 그대로 쓴다.
//             읽기 — 스키마 13 이하 명부 손님은 싫어하는 맛 없음(null → GuestLedger가 TasteDraw로 같은 규칙에 따라 채운다), 방문은 먹지 않음(거짓).
//                    옛 파일은 다시 쓰지 않는다. 검증에 더하는 것은 없다.
//   💡 데이터 계약은 백엔드가 먼저 정했고 홍준우 확인 뒤 고칠 점을 반영한다. 이전 빌드는 스키마 14 저장을 유효하지 않은 저장으로 본다.
// 스키마 15에서 수동 저장 진행에 누른 시점까지 그날 구매로 쓴 금화(spent)를 더했다 (김언호 2026-12-02, daily-spending-total). 그날 수입(income)과 같은 방식이다.
//   일차 시작 스냅샷·마감 정산에는 칸을 더하지 않는다(그날 지출은 다음 날로 넘기지 않는다).
//   의사코드: 쓰기 — 칸을 받은 그대로 쓴다.
//             읽기 — 스키마 14 이하 진행은 지출 0으로 읽는다. 옛 파일은 다시 쓰지 않는다.
//             검증 — 진행의 지출이 음수면 유효하지 않다(DayProgress.Validate).
//   💡 데이터 계약은 백엔드가 먼저 정했고 홍준우 확인 뒤 고칠 점을 반영한다. 이전 빌드는 스키마 15 저장을 유효하지 않은 저장으로 본다.
// 스키마 16에서 플레이어가 수첩 「방문」에 적은 손님별 입맛 짐작(tasteNotes)을 선택 항목으로 더했다 (2026-12-02, visit-history).
//   다른 칸과 달리 일차 시작 값이 아니라 저장한 순간의 메모를 쓴다. 판정·금화에 쓰지 않는 플레이어 메모라 진행과 나눌 까닭이 없다.
//   의사코드: 쓰기 — 받은 그대로 쓴다. 슬롯마다 따로 담기므로 슬롯끼리 섞이지 않는다. 새 게임·연습은 빈 메모로 시작한다.
//             읽기 — 스키마 15 이하는 빈 메모로 읽는다. 옛 파일은 다시 쓰지 않는다.
//             검증 — 손님 ID가 비었거나 겹치는 줄, 맛 이름이 비었거나 한 줄 안에서 겹치면 유효하지 않다.
//   💡 데이터 계약은 홍준우·김언호 확인 전이다. 이전 빌드는 스키마 16 저장을 유효하지 않은 저장으로 본다.
// 스키마 17은 수동 저장의 DayProgress에 그날 읽은 던전 소식을 기록한다. 일차 시작·다음 아침에는 넘기지 않는다.
// 영업으로 넘어간 직후 명단이 아직 없으면 같은 영업 시작 시점으로 복원한다. 스키마 16 이하에는 두 항목이 없다.
// 스키마 18은 엔딩을 달성한 날의 마감(Closing)을 진행으로 보관한다. 방명록 확인 후 다음 아침을 저장한다.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.Serialization;
using DOB.Define;

namespace DOB.Systems
{
    public enum FirstServiceSaveSlot { Auto, Manual, DemoComplete }

    /// <summary>저장 검증에 쓰는 주방 기준의 화덕·양념 칸 범위(SO_Kitchen에서 읽은 값). 저장소가 만들 때 한 번 읽어 다른 스레드에서도 쓴다.</summary>
    public readonly struct UpgradeLimits
    {
        public readonly int MaxHearth;
        public readonly int BaseSpiceSlots;
        public readonly int ShelfSpiceSlots;

        public UpgradeLimits(int maxHearth, int baseSpiceSlots, int shelfSpiceSlots)
        {
            MaxHearth = maxHearth;
            BaseSpiceSlots = baseSpiceSlots;
            ShelfSpiceSlots = shelfSpiceSlots;
        }
    }

    /// <summary>저장 검증에 쓰는 좌석 기준의 최대 좌석 수와 소품 id(SO_SeatUpgrades에서 읽은 값). 저장소가 만들 때 한 번 읽어 다른 스레드에서도 쓴다.</summary>
    public readonly struct SeatLimits
    {
        public readonly int MaxSeats;
        public readonly ICollection<string> Props;

        public SeatLimits(int maxSeats, ICollection<string> props)
        {
            MaxSeats = maxSeats;
            Props = props;
        }
    }

    [DataContract]
    public sealed class FirstServiceSaveData
    {
        public const int CurrentSchemaVersion = 18;
        // 스키마 5까지 저장하던 유일한 양념. 스키마 6의 시장 id와 같다.
        internal const string LegacyGarlicId = "garlic";
        // 스키마 6까지 주문은 모두 구운 빵이었다.
        internal const string LegacyRecipeId = "Bread";
        private const int OldestReadableSchemaVersion = 1;
        public const string PreparationStage = "Preparation";

        [DataMember(Name = "schemaVersion", IsRequired = true)] public int SchemaVersion { get; private set; }
        [DataMember(Name = "day", IsRequired = true)] public int Day { get; private set; }
        [DataMember(Name = "gold", IsRequired = true)] public int Gold { get; private set; }
        // 스키마 1~5에서만 쓴다. 스키마 6은 쓰지 않고 spices를 쓴다.
        [DataMember(Name = "garlicStock", EmitDefaultValue = false)] private int garlicStock;
        [DataMember(Name = "stage", IsRequired = true)] public string Stage { get; private set; }
        [DataMember(Name = "savedAtUtc", IsRequired = true)] private string savedAtUtc;
        [DataMember(Name = "slot", IsRequired = true)] private string slot;
        // 스키마 1에는 없는 항목이라 필수로 두지 않는다.
        [DataMember(Name = "materials")] private MaterialCount[] materials;
        [DataMember(Name = "pendingReports")] private VisitResult[] pendingReports;
        // 스키마 1·2에는 없는 항목이라 필수로 두지 않는다.
        [DataMember(Name = "visitAffinities")] private VisitAffinity[] visitAffinities;
        [DataMember(Name = "wordOfMouthBonus")] private int wordOfMouthBonus;
        // 스키마 1~3에는 없는 항목이라 필수로 두지 않는다.
        [DataMember(Name = "guests")] private GuestRecord[] guests;
        [DataMember(Name = "daySeed")] private int? daySeed;
        // 스키마 1~4에는 없고, 스키마 5에서도 일차 시작 스냅샷이면 없다.
        [DataMember(Name = "progress")] private DayProgress progress;
        // 스키마 1~5에는 없다.
        [DataMember(Name = "spices")] private MaterialCount[] spices;
        [DataMember(Name = "floors")] private FloorProgressState floors;
        // 스키마 7: 열린 레시피 id. 이전 스키마는 null이며 불러오는 쪽이 시작 레시피와 저장된 재료로 다시 연다.
        [DataMember(Name = "recipes")] private string[] recipes;
        [DataMember(Name = "burners")] private int? burners;
        // 스키마 10: 지난 날의 방명록 글. 오늘 쓰는 글은 progress.guestbook에 따로 있다.
        [DataMember(Name = "guestbook")] private GuestbookProgress[] guestbook;
        // 스키마 11: 어제 번 금화·찾은 단서·얻은 적 있는 재료·가진 좌석 수·가진 소품. 이전 스키마에는 없다.
        [DataMember(Name = "yesterdayIncome")] private int? yesterdayIncome;
        [DataMember(Name = "clues")] private ClueRecord[] clues;
        [DataMember(Name = "seenMaterials")] private string[] seenMaterials;
        [DataMember(Name = "seats")] private int? seats;
        [DataMember(Name = "props")] private string[] props;
        // 스키마 12: 화덕 단계·양념 칸 수. 이전 스키마에는 없다.
        [DataMember(Name = "hearth")] private int? hearth;
        [DataMember(Name = "spiceSlots")] private int? spiceSlots;
        // 스키마 16: 손님별 입맛 짐작(플레이어 메모). 이전 스키마에는 없다.
        [DataMember(Name = "tasteNotes")] private TasteNote[] tasteNotes;

        /// <summary>일차 시작 때의 던전 재료 재고.</summary>
        public IReadOnlyList<MaterialCount> Materials => materials ?? Array.Empty<MaterialCount>();
        /// <summary>이 일차 아침에 받을 귀환 보고(전날 방문 결과). 모두 미처리 상태다.</summary>
        public IReadOnlyList<VisitResult> PendingReports => pendingReports ?? Array.Empty<VisitResult>();
        /// <summary>전날 마감 정산에서 확정한 방문 호감 기록(정산 순서). 없으면 빈 목록.</summary>
        public IReadOnlyList<VisitAffinity> VisitAffinities => visitAffinities ?? Array.Empty<VisitAffinity>();
        /// <summary>이 일차 영업의 입소문 추가 인원(명). 0 이상, 없으면 0.</summary>
        public int WordOfMouthBonus => wordOfMouthBonus;
        /// <summary>손님 명부(등록 순서). 없으면 빈 목록.</summary>
        public IReadOnlyList<GuestRecord> Guests => guests ?? Array.Empty<GuestRecord>();
        /// <summary>이 일차의 난수 시드. 저장에 없으면(스키마 1~3) 일차·저장 시각으로 계산한 같은 값.</summary>
        public int? DaySeed => daySeed ?? LegacySeed();
        /// <summary>수동 저장을 누른 시점의 진행. 일차 시작 스냅샷이면 null.</summary>
        public DayProgress Progress => progress;
        /// <summary>일차 시작 양념 재고. 스키마 1~5는 마늘만 있다.</summary>
        public IReadOnlyList<MaterialCount> Spices => SchemaVersion < 6 ? LegacyGarlic(garlicStock) : (IReadOnlyList<MaterialCount>)(spices ?? Array.Empty<MaterialCount>());
        /// <summary>일차 시작 마늘 재고(양념 재고에서 읽는다).</summary>
        public int GarlicStock
        {
            get
            {
                foreach (var spice in Spices)
                    if (spice.Id == LegacyGarlicId) return spice.Count;
                return 0;
            }
        }
        /// <summary>일차 시작 층 진행. 이전 스키마면 null(1층만 열림·성공 0·공개 없음).</summary>
        public FloorProgressState Floors => floors;
        /// <summary>열린 레시피 id. 스키마 6 이하이면 null.</summary>
        public IReadOnlyList<string> UnlockedRecipes => recipes;
        /// <summary>가진 화구 수. 이전 스키마면 null(시작 화구 수로 연다).</summary>
        public int? Burners => burners;
        /// <summary>지난 날에 완성된 방명록 글(오래된 방문부터). 없으면 빈 목록.</summary>
        public IReadOnlyList<GuestbookProgress> Guestbook => guestbook ?? Array.Empty<GuestbookProgress>();
        /// <summary>전날 서빙으로 번 금화(금). 1일차·스키마 10 이하면 null(0과 구분한다).</summary>
        public int? YesterdayIncome => yesterdayIncome;
        /// <summary>일차 시작까지 찾은 단서(찾은 순서). 없으면 빈 목록.</summary>
        public IReadOnlyList<ClueRecord> Clues => clues ?? Array.Empty<ClueRecord>();
        /// <summary>일차 시작까지 얻은 적 있는 던전 재료 이름. 스키마 10 이하면 그 저장의 재료 재고 중 수량 1 이상인 것.</summary>
        public IReadOnlyList<string> SeenMaterials => SchemaVersion < 11 ? HeldMaterials() : (IReadOnlyList<string>)(seenMaterials ?? Array.Empty<string>());
        /// <summary>일차를 연 때의 가진 좌석 수. 없으면 null(시작 좌석 수로 연다). 수동 저장의 누른 시점 좌석은 Progress에 있다(스키마 13).</summary>
        public int? Seats => seats;
        /// <summary>일차를 연 때의 가진 소품 id. 없으면 빈 목록. 수동 저장의 누른 시점 소품은 Progress에 있다(스키마 13).</summary>
        public IReadOnlyList<string> Props => props ?? Array.Empty<string>();
        /// <summary>화덕 개량 단계. 스키마 11 이하면 null(0단계로 연다).</summary>
        public int? Hearth => hearth;
        /// <summary>요리 하나의 양념 칸 수. 스키마 11 이하면 null(기본 칸 수로 연다).</summary>
        public int? SpiceSlots => spiceSlots;
        /// <summary>저장한 순간의 손님별 입맛 짐작. 스키마 15 이하면 빈 목록.</summary>
        public IReadOnlyList<TasteNote> TasteNotes => tasteNotes ?? Array.Empty<TasteNote>();

        public DateTime SavedAtUtc => DateTime.ParseExact(savedAtUtc, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

        // long.GetHashCode는 값만으로 정해진다(문자열 해시와 달리 실행마다 바뀌지 않는다).
        private int LegacySeed() => unchecked(SavedAtUtc.Ticks.GetHashCode() * 31 + Day);
        public FirstServiceSaveSlot Slot => slot == "autosave" ? FirstServiceSaveSlot.Auto
            : slot == "democomplete" ? FirstServiceSaveSlot.DemoComplete : FirstServiceSaveSlot.Manual;
        /// <summary>수동 슬롯 번호(1부터). 자동·데모 완료 슬롯이면 0.</summary>
        public int ManualIndex => ManualIndexOf(slot);

        internal FirstServiceSaveData(FirstServiceSaveSlot destination, int day, int gold, IEnumerable<MaterialCount> spices, DateTime timestamp,
            IEnumerable<MaterialCount> materials = null, IEnumerable<VisitResult> pendingReports = null,
            IEnumerable<VisitAffinity> visitAffinities = null, int wordOfMouthBonus = 0,
            IEnumerable<GuestRecord> guests = null, int? daySeed = null, DayProgress progress = null, FloorProgressState floors = null,
            IEnumerable<string> unlockedRecipes = null, int? ownedBurners = null, ICollection<string> knownSpices = null, ICollection<string> knownRecipes = null,
            int manualIndex = 1, IEnumerable<GuestbookProgress> guestbook = null, int? yesterdayIncome = null, IEnumerable<ClueRecord> clues = null,
            IEnumerable<string> seenMaterials = null, int? seats = null, IEnumerable<string> props = null,
            int? hearth = null, int? spiceSlots = null, UpgradeLimits? upgradeLimits = null, SeatLimits? seatLimits = null,
            IEnumerable<TasteNote> tasteNotes = null)
        {
            if (day < 1) throw new ArgumentOutOfRangeException(nameof(day));
            if (gold < 0) throw new ArgumentOutOfRangeException(nameof(gold));
            SchemaVersion = CurrentSchemaVersion;
            Stage = PreparationStage;
            Day = day;
            Gold = gold;
            this.spices = new List<MaterialCount>(spices ?? Array.Empty<MaterialCount>()).ToArray();
            this.floors = floors;
            recipes = unlockedRecipes == null ? null : new List<string>(unlockedRecipes).ToArray();
            burners = ownedBurners;
            savedAtUtc = timestamp.ToString("O", CultureInfo.InvariantCulture);
            slot = SlotName(destination, manualIndex);
            this.materials = materials == null ? null : new List<MaterialCount>(materials).ToArray();
            this.pendingReports = pendingReports == null ? null : new List<VisitResult>(pendingReports).ToArray();
            this.visitAffinities = visitAffinities == null ? null : new List<VisitAffinity>(visitAffinities).ToArray();
            this.wordOfMouthBonus = wordOfMouthBonus;
            this.guests = guests == null ? null : new List<GuestRecord>(guests).ToArray();
            this.daySeed = daySeed;
            this.progress = progress;
            this.guestbook = guestbook == null ? null : new List<GuestbookProgress>(guestbook).ToArray();
            this.yesterdayIncome = yesterdayIncome;
            this.clues = clues == null ? null : new List<ClueRecord>(clues).ToArray();
            this.seenMaterials = seenMaterials == null ? null : new List<string>(seenMaterials).ToArray();
            this.seats = seats;
            this.props = props == null ? null : new List<string>(props).ToArray();
            this.hearth = hearth;
            this.spiceSlots = spiceSlots;
            this.tasteNotes = tasteNotes == null ? null : new List<TasteNote>(tasteNotes).ToArray();
            if (!ContentIsValid(knownSpices, knownRecipes, upgradeLimits, seatLimits))
                throw new ArgumentException("양념·재료 수량, 귀환 보고, 방문 호감, 입소문 인원, 손님 명부, 층 진행, 레시피, 방명록, 수입, 단서, 얻은 재료, 좌석, 소품, 화덕 단계, 양념 칸 또는 입맛 짐작이 올바르지 않습니다.");
        }

        /// <param name="knownSpices">시장 기준의 양념 id. null이면 id 검사를 건너뛴다.</param>
        /// <param name="knownRecipes">주방 기준의 레시피 id. null이면 id 검사를 건너뛴다.</param>
        /// <param name="manualIndex">수동 슬롯이면 기대하는 번호(1부터). 다른 슬롯이면 무시한다.</param>
        /// <param name="upgradeLimits">주방 기준의 화덕·양념 칸 범위. null이면 화덕 0 이상·칸 수 1 이상만 본다.</param>
        /// <param name="seatLimits">좌석 기준의 최대 좌석 수·소품 id. null이면 진행 좌석의 최대·소품 id를 보지 않는다.</param>
        internal bool IsValidFor(FirstServiceSaveSlot expectedSlot, ICollection<string> knownSpices = null, ICollection<string> knownRecipes = null,
            int manualIndex = 1, UpgradeLimits? upgradeLimits = null, SeatLimits? seatLimits = null)
        {
            return SchemaVersion >= OldestReadableSchemaVersion && SchemaVersion <= CurrentSchemaVersion &&
                Stage == PreparationStage && Day >= 1 &&
                Gold >= 0 && garlicStock >= 0 && slot == SlotName(expectedSlot, manualIndex) && ContentIsValid(knownSpices, knownRecipes, upgradeLimits, seatLimits) &&
                DateTime.TryParseExact(savedAtUtc, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time) &&
                time.Kind == DateTimeKind.Utc;
        }

        // 손상된 파일의 재료·보고·호감이 재고, 보고 목록, 다음 영업 인원에 들어가지 않도록 읽을 때와 쓸 때 같은 기준으로 검사한다.
        private bool ContentIsValid(ICollection<string> knownSpices, ICollection<string> knownRecipes, UpgradeLimits? upgradeLimits, SeatLimits? seatLimits)
        {
            if (!RecipesAreValid(knownRecipes) || !UpgradesAreValid(knownSpices, upgradeLimits) || !ProgressSeatsAreValid(seatLimits))
                return false;
            if (wordOfMouthBonus < 0 || progress != null && !progress.Validate() || !SpicesAreValid(Spices, knownSpices) || progress != null && !SpicesAreValid(progress.Spices, knownSpices) || floors != null && !floors.Validate())
                return false;
            foreach (var entry in Guestbook)
                if (entry == null || string.IsNullOrEmpty(entry.GuestId) || string.IsNullOrEmpty(entry.VisitId))
                    return false;
            if (yesterdayIncome < 0 || seats < 0 || !CluesAreValid(Clues) || !NamesAreValid(seenMaterials) || !NamesAreValid(props))
                return false;
            var notedGuests = new HashSet<string>();
            foreach (var note in TasteNotes)
                if (note == null || string.IsNullOrEmpty(note.GuestId) || !notedGuests.Add(note.GuestId) || !NamesAreValid(note.Tastes))
                    return false;
            var guestIds = new HashSet<string>();
            foreach (var guest in Guests)
                if (guest == null || string.IsNullOrEmpty(guest.GuestId) || !guestIds.Add(guest.GuestId) ||
                    string.IsNullOrEmpty(guest.Name) || guest.Affinity < 0 || guest.ReturnDay < 1 || guest.Visits < 0)
                    return false;
            var affinityVisits = new HashSet<string>();
            foreach (var affinity in VisitAffinities)
                if (affinity == null || string.IsNullOrEmpty(affinity.VisitId) || !affinityVisits.Add(affinity.VisitId) ||
                    affinity.End == ServiceVisitEnd.None || !Enum.IsDefined(typeof(ServiceVisitEnd), affinity.End))
                    return false;
            foreach (var material in Materials)
                if (material == null || string.IsNullOrEmpty(material.Id) || material.Count < 0)
                    return false;
            var visits = new HashSet<string>();
            foreach (var report in PendingReports)
            {
                if (report == null || string.IsNullOrEmpty(report.GuestId) || string.IsNullOrEmpty(report.VisitId) ||
                    !visits.Add(report.VisitId) || !Enum.IsDefined(typeof(ExpeditionGrade), report.Grade) ||
                    report.Shortfalls == null || report.Shortfalls.Count != RiskAxes.All.Count || report.Loot == null)
                    return false;
                foreach (int shortfall in report.Shortfalls)
                    if (shortfall < 0) return false;
                if (report.AffinityBefore < 0) return false;
                // 위험·효과 칸은 나중에 추가된 선택 항목이다. 없으면 통과하고, 있으면 여섯 축의 0 이상 값이어야 한다.
                foreach (var cells in new[] { report.Risks, report.Protections })
                {
                    if (cells == null) continue;
                    if (cells.Count != RiskAxes.All.Count) return false;
                    foreach (int cell in cells)
                        if (cell < 0) return false;
                }
                foreach (string loot in report.Loot)
                    if (string.IsNullOrEmpty(loot)) return false;
            }
            return true;
        }

        // 열린 레시피는 비거나 겹치지 않고 아는 id여야 한다. 진행 중 주문의 레시피도 아는 id여야 한다(양념은 UpgradesAreValid).
        private bool RecipesAreValid(ICollection<string> knownRecipes)
        {
            if (burners < 1)
                return false;
            var seen = new HashSet<string>();
            if (recipes != null)
                foreach (string id in recipes)
                    if (string.IsNullOrEmpty(id) || !seen.Add(id) || knownRecipes != null && !knownRecipes.Contains(id))
                        return false;
            if (progress != null)
                foreach (var order in progress.Orders)
                    if (order != null && knownRecipes != null && !knownRecipes.Contains(order.Recipe))
                        return false;
            return true;
        }

        // 화덕 단계·양념 칸 수가 범위 안이고, 주문 양념이 아는 id이며 그 저장의 칸 수를 넘지 않아야 한다 (스키마 12).
        private bool UpgradesAreValid(ICollection<string> knownSpices, UpgradeLimits? limits)
        {
            int baseSlots = limits?.BaseSpiceSlots ?? 1;
            foreach (var (level, slots) in new[] { (hearth, spiceSlots), (progress?.Hearth, progress?.SpiceSlots) })
                if (level < 0 || level > limits?.MaxHearth || slots < baseSlots || slots > limits?.ShelfSpiceSlots)
                    return false;
            if (progress == null)
                return true;
            int allowed = progress.SpiceSlots ?? spiceSlots ?? baseSlots;
            foreach (var order in progress.Orders)
            {
                if (order == null)
                    continue;
                if (order.Spices.Count > allowed)
                    return false;
                foreach (string id in order.Spices)
                    if (string.IsNullOrEmpty(id) || knownSpices != null && !knownSpices.Contains(id))
                        return false;
            }
            return true;
        }

        // 진행의 좌석·소품은 일차 시작 칸에 이날 산 것만 더한 값이어야 한다 (스키마 13). 진행에 좌석 칸이 없으면(스키마 12 이하) 보지 않는다.
        private bool ProgressSeatsAreValid(SeatLimits? limits)
        {
            if (!(progress?.Seats is int owned))
                return true;
            var bought = progress.Props ?? Array.Empty<string>();
            if (owned < (seats ?? 0) || owned > limits?.MaxSeats || !NamesAreValid(bought))
                return false;
            var held = new HashSet<string>(bought);
            foreach (string id in bought)
                if (limits?.Props != null && !limits.Value.Props.Contains(id))
                    return false;
            foreach (string id in Props)
                if (!held.Contains(id))
                    return false;
            return true;
        }

        /// <summary>좌석 기준(SO_SeatUpgrades)의 최대 좌석 수·소품 id. 기준이 없거나 잘못됐으면 null. Resources를 읽으므로 메인 스레드에서만 부른다.</summary>
        public static SeatLimits? LoadSeatLimits()
        {
            var rules = SeatUpgradeRules.Load();
            if (!rules || rules.Validate() != null)
                return null;
            var ids = new HashSet<string>();
            foreach (var prop in rules.Props) ids.Add(prop.id);
            return new SeatLimits(rules.MaxSeats, ids);
        }

        /// <summary>주방 기준(SO_Kitchen)의 화덕·양념 칸 범위. 기준이 없거나 잘못됐으면 null. Resources를 읽으므로 메인 스레드에서만 부른다.</summary>
        public static UpgradeLimits? LoadUpgradeLimits()
        {
            var kitchen = KitchenRules.Load();
            return kitchen && kitchen.Validate() == null
                ? new UpgradeLimits(kitchen.MaxHearth, kitchen.BaseSpiceSlots, kitchen.ShelfSpiceSlots) : (UpgradeLimits?)null;
        }

        /// <summary>주방 기준(SO_Kitchen)의 레시피 id. 기준이 없으면 null. Resources를 읽으므로 메인 스레드에서만 부른다.</summary>
        public static ICollection<string> LoadKnownRecipes()
        {
            var kitchen = KitchenRules.Load();
            if (!kitchen) return null;
            var ids = new HashSet<string>();
            foreach (var recipe in kitchen.Recipes) ids.Add(recipe.id);
            return ids;
        }

        /// <summary>시장 기준(SO_Market)의 양념 id. 기준이 없으면 null. Resources를 읽으므로 메인 스레드에서만 부른다.</summary>
        public static ICollection<string> LoadKnownSpices()
        {
            var market = MarketRules.Load();
            if (!market) return null;
            var ids = new HashSet<string>();
            foreach (var spice in market.Spices) ids.Add(spice.id);
            return ids;
        }

        // 스키마 5까지의 마늘 개수를 양념 목록으로 바꾼다. 0개면 빈 목록.
        internal static IReadOnlyList<MaterialCount> LegacyGarlic(int count) =>
            count > 0 ? new[] { new MaterialCount(LegacyGarlicId, count) } : Array.Empty<MaterialCount>();

        /// <summary>양념 재고 목록이 올바른지: id가 비거나 겹치지 않고, 0 이상이며, 알려 준 시장 양념 id 안에 있다(null이면 id 검사 생략).</summary>
        internal static bool SpicesAreValid(IEnumerable<MaterialCount> list, ICollection<string> knownSpices = null)
        {
            var seen = new HashSet<string>();
            foreach (var spice in list)
                if (spice == null || string.IsNullOrEmpty(spice.Id) || !seen.Add(spice.Id) || spice.Count < 0 ||
                    knownSpices != null && !knownSpices.Contains(spice.Id))
                    return false;
            return true;
        }

        /// <summary>단서 목록이 올바른지: 항목이 있고 손님 ID와 단서 구분 이름이 비지 않았다. 진행의 단서도 같은 기준으로 검사한다.</summary>
        internal static bool CluesAreValid(IEnumerable<ClueRecord> list)
        {
            foreach (var clue in list)
                if (clue == null || string.IsNullOrEmpty(clue.GuestId) || string.IsNullOrEmpty(clue.Key))
                    return false;
            return true;
        }

        // 얻은 재료·소품 이름은 비거나 겹치지 않아야 한다. 칸이 없으면(null) 통과한다.
        private static bool NamesAreValid(IEnumerable<string> names)
        {
            if (names == null)
                return true;
            var seen = new HashSet<string>();
            foreach (string name in names)
                if (string.IsNullOrEmpty(name) || !seen.Add(name))
                    return false;
            return true;
        }

        // 스키마 10 이하의 얻은 적 있는 재료: 그때 가진 재료(수량 1 이상).
        private IReadOnlyList<string> HeldMaterials()
        {
            var held = new List<string>();
            foreach (var material in Materials)
                if (material != null && material.Count > 0 && !held.Contains(material.Id))
                    held.Add(material.Id);
            return held;
        }

        /// <summary>파일 이름이자 저장 데이터의 slot 값. 수동 1번은 이전 수동 저장과 같은 "manual"이다.</summary>
        internal static string SlotName(FirstServiceSaveSlot value, int manualIndex = 1)
        {
            switch (value)
            {
                case FirstServiceSaveSlot.Auto: return "autosave";
                case FirstServiceSaveSlot.Manual:
                    if (manualIndex < 1 || manualIndex > SaveRules.MaxManualSlots) throw new ArgumentOutOfRangeException(nameof(manualIndex));
                    return manualIndex == 1 ? "manual" : "manual" + manualIndex.ToString(CultureInfo.InvariantCulture);
                case FirstServiceSaveSlot.DemoComplete: return "democomplete";
                default: throw new ArgumentOutOfRangeException(nameof(value));
            }
        }

        private static int ManualIndexOf(string name)
        {
            if (name == "manual") return 1;
            // "manual2"~"manual9"만 수동 번호다. "manual1"·"manual10"처럼 SlotName이 만들지 않는 이름은 0으로 본다.
            return name != null && name.Length == 7 && name.StartsWith("manual", StringComparison.Ordinal) &&
                name[6] >= '2' && name[6] <= '9' ? name[6] - '0' : 0;
        }
    }
}
