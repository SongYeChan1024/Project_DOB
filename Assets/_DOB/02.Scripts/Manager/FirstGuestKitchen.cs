// FirstGuestKitchen — 주문 장부(OrderBook)를 요리 화면, 식당 상호작용, 경제(금화·재료·양념), 주방 기준(레시피·화구)에 연결한다.
// 호출자: FirstGuestService(E 입력·안내 위임, 착석 알림), GameManager(StartDay·ConnectHud·조리 Δ Tick, Served·CookFinished 구독).
// 호출  : OrderBook, KitchenManager(레시피 판정·화구 위치), EconomyManager(재고·서빙 대금), RecipeJudge, PriceJudge,
//         GuestManager(방문 원고·입맛 조회, VisitEnded), ExpeditionJudge.
// 상태  : 하루 주문 장부. 금화·재고는 경제, 레시피 기준·열린 레시피는 KitchenManager가 소유한다.
// 의사코드:
//   착석 알림마다 그 방문의 주문을 연다. 서빙 전에 방문이 끝나면(돌려보냄·대기 이탈) 그 주문을 취소한다.
//   E(주방 근처): 완성된 접시가 있으면 먼저 연 완성 주문을 든다. 아니면 빈 화구가 있을 때 먼저 연 대기 주문으로 요리 화면을 연다.
//   요리 화면은 재료·양념·도구 조합을 보내고, KitchenManager가 열린 레시피 중 재료가 정확히 같은 것을 고른다(kitchen-recipes).
//   조리 시간은 GameManager가 넘기는 조리 Δ로만 흐른다(응대·재료 선택 중에도 흐르고, 일시 정지·전환에 멈춘다).
//   (김언호 2026-11-29, 이슈 #64 4번) 같은 Tick에서 화구마다 상태(빈·조리 중·완성)와 진행도(1 − 남은 / 조리 시간)를 KitchenManager 연출에 넘긴다.
//   E(접시를 든 채 손님 자리 근처): 가장 가까운 착석 손님에게 서빙을 요청한다. 접시 주인이 아니면 장부가 거절한다.
//   서빙이 성공하면 대금 = PriceJudge(레시피 기본가, 손님 입맛과 접시 맛의 맛 점수, 넣은 양념 수)을 경제에 한 번 더한다.
//   판정의 보호 칸 = 레시피 효과(+ 화덕 가산) + 양념마다 효과 1칸(RecipeJudge.Protection) + 그 방문이 앉은 자리의 소품 효과 1칸(경제의 Seats.EffectAt).
//     (김언호 2026-11-30, 이슈 #82 PR 3b) 서빙 판정과 미리보기는 이 합을 내는 한 함수(Protection)만 부른다. 자리는 방문 손님의 좌석 번호다.
//     서빙 순간의 값이 방문 결과(축별 보호 칸·부족)로 남으므로 뒤에 소품 소유가 바뀌어도 보고는 그대로다.
//     (김언호 2026-12-02, hearth-and-spice-shelf) 화덕 단계(KitchenManager.HearthLevel)도 이 함수에서만 넘긴다. 양념은 주문의 목록이다:
//     대금의 양념 수 = 목록 길이(같은 양념 둘이면 2), 접시 맛은 양념 이름 목록(같은 맛은 한 번), ServedMeal의 양념 이름도 목록 그대로다.
//     맛 소감 원고는 구운 빵의 양념 없음·마늘 하나만 있고, 그 밖(양념 둘 포함)은 「양념·양념 넣은 요리」 임의 문장이다(💡 송예찬 원고 전).
//   축별 부족을 한 번 계산해 출발 한마디를 고르고, 같은 값을 Served로 알려
//   GameManager가 방명록 글 등록·방문 결과 확정·명단의 파견 종료를 요청하게 한다.
//   화면 약속(켜질 때 UIManager에 연결, 꺼질 때 해제): IServiceStatus(영업 HUD), IKitchenBurners(화구 표시), IKitchenOrders(요리 화면).
//     값은 모두 OrderBook·명단에서 읽기만 한다. 주문표는 착석해 연 주문부터 서빙 전까지(취소 제외), 들고 있는 접시는 완성으로 보인다.
//     요리 화면이 다룰 주문은 완성 > (빈 화구가 있으면) 대기 > 조리 중 순의 첫 주문이다.
//     조리 시작 요청은 주문 없음 → 착석 안 함 → 주방에서 멂 → 일시 정지 → 화구 사용 중 → 재료 틀림 → 잠긴 레시피 → 도구 틀림
//     → 양념 칸 초과 → 재고 부족(양념은 넣은 개수만큼) 순으로 거절하고, 통과하면 OrderBook에 맡긴다. 미리보기는 같은 검사를 상태를 바꾸지 않고 한다.
//     모르는 양념 id·null 항목은 재료 틀림이다. 양념 하나짜리 Preview·TryStartCooking은 목록 하나(null이면 빈 목록)로 목록 멤버를 부른다.
//     접시 들기 요청은 이미 들고 있음 → 주방에서 멂 → 안 익음 순으로 거절한다. 거절이면 상태를 바꾸지 않는다.
//   E(주방, 재료 확인): 요리 화면을 연다(열린 동안 이동·E를 막는다). 화면이 등록되지 않았으면 열지 않는다 (옛 패널은 홍준우 2026-11-30 삭제, PR #87 인계).
//   MealPrompt — E 처리(Interact)와 같은 조건으로 지금 E의 대상과 동작 이름을 돌려준다([E] 표시용).
//   (김언호 2026-11-29, 이슈 #64 6·7번) "주방 근처"는 주방 기준점·가진 화구 외형·픽업대 중 상호작용 지점(InteractPoint)이
//     반경 안인 가장 가까운 것이고, [E] 대상도 그 기구다(KitchenSpot). 완성 접시 자리는 픽업대 PlatePoint_0{i+1}, 없으면 화구 위치.
using System.Collections.Generic;
using System.Linq;
using DOB.Define;
using DOB.Systems;
using DOB.UI;
using UnityEngine;
using UnityEngine.UI;

namespace DOB.Manager
{
    /// <summary>그날 손님들의 주문을 주방 버튼, 식당 상호작용 및 영업 중 지갑에 연결한다.</summary>
    public sealed partial class FirstGuestKitchen : MonoBehaviour, IServiceStatus, IKitchenBurners, IKitchenOrders
    {
        [SerializeField] private FirstGuestService service;
        private Text receipt;

        private OrderBook book;
        private readonly List<Transform> spots = new List<Transform>();
        private EconomyManager economy;
        private KitchenManager kitchenManager;
        private KitchenRules Rules => kitchenManager.Rules;
        /// <summary>지금 금화(경제의 값).</summary>
        public int Gold => economy ? economy.Gold : 0;
        /// <summary>지금 마늘 재고(경제의 양념 재고).</summary>
        public int GarlicStock => economy ? economy.SpiceCount(GarlicId) : 0;
        /// <summary>오늘 서빙한 주문이 하나라도 있다.</summary>
        public bool HasServed
        {
            get
            {
                if (book != null)
                    foreach (var order in book.Orders)
                        if (order.State == FirstGuestOrderState.Served) return true;
                return false;
            }
        }
        /// <summary>플레이어가 완성된 접시를 들고 있다.</summary>
        public bool IsCarrying => book?.Carried != null;
        /// <summary>서빙이 성공한 한 끼. 축별 부족·실제 위험·요리가 막은 칸은 RiskAxes.All 순서다.</summary>
        public readonly struct ServedMeal
        {
            public readonly string VisitId;
            public readonly string GuestName;
            public readonly string Line;
            public readonly string Dish;
            public readonly bool UsedSeasoning;
            /// <summary>넣은 양념 이름(입맛 기준의 이름과 같다). 없으면 빈 목록.</summary>
            public readonly IReadOnlyList<string> Seasonings;
            public readonly IReadOnlyList<int> Shortfalls;
            public readonly IReadOnlyList<int> Risks;
            public readonly IReadOnlyList<int> Protections;

            public ServedMeal(string visitId, string guestName, string line, string dish, bool usedSeasoning,
                IReadOnlyList<int> shortfalls, IReadOnlyList<int> risks, IReadOnlyList<int> protections,
                IReadOnlyList<string> seasonings = null)
            {
                VisitId = visitId;
                GuestName = guestName;
                Line = line;
                Dish = dish;
                UsedSeasoning = usedSeasoning;
                Seasonings = seasonings ?? System.Array.Empty<string>();
                Shortfalls = shortfalls;
                Risks = risks;
                Protections = protections;
            }
        }

        // 구운 빵 맛 소감 원고가 다루는 레시피와 양념.
        private const string BreadId = "Bread";
        private const string GarlicId = "garlic";
        /// <summary>서빙이 성공할 때 한 번 알린다 (방명록 등록·방문 결과 확정·파견 종료용).</summary>
        public event System.Action<ServedMeal> Served;
        /// <summary>조리가 끝나 접시가 완성될 때 한 번 알린다 (효과음). 불러오기 복원에서는 알리지 않는다.</summary>
        public event System.Action<string> CookFinished;
        // 입맛 기준(SO_TasteRules)의 양념 이름은 시장 표의 이름과 같다.
        private string SpiceName(string spiceId) => spiceId != null && economy.Rules.TryGet(spiceId, out var spice) ? spice.name : spiceId;
        // 양념 id 목록의 이름(넣은 순서). 양념이 없으면 null(맛 채점·ServedMeal의 양념 없음).
        private string[] SpiceNames(IReadOnlyList<string> spiceIds) => spiceIds == null || spiceIds.Count == 0 ? null : spiceIds.Select(SpiceName).ToArray();
        private static IReadOnlyList<string> One(string spiceId) => spiceId != null ? new[] { spiceId } : System.Array.Empty<string>();
        private string RecipeName(string recipeId) => recipeId != null && Rules.TryGet(recipeId, out var recipe) ? recipe.name : "요리";

        private bool ScreenOpen => UIManager.IsKitchenOpen;
        private bool HasRoster => book != null && service.Guests && service.Guests.Roster != null;

        // ---- IServiceStatus: 영업 HUD ----
        int IServiceStatus.Day => service.Day;
        int IServiceStatus.GuestsArrived => HasRoster ? service.Guests.Roster.Entered : 0;
        int IServiceStatus.OrderCount
        {
            get
            {
                int count = 0;
                if (HasRoster)
                    foreach (var order in book.Orders)
                        if (IsTicket(order)) count++;
                return count;
            }
        }
        string IServiceStatus.OrderIdAt(int index) => TicketAt(index)?.VisitId;
        string IServiceStatus.GuestNameAt(int index) => TicketAt(index) is FirstGuestOrder order ? NameOf(order.VisitId) : null;
        string IServiceStatus.PortraitIdAt(int index) => TicketAt(index) is FirstGuestOrder order ? VisitOf(order.VisitId)?.PortraitId : null;
        // 대기 주문은 아직 요리가 정해지지 않아 null이다.
        string IServiceStatus.DishIdAt(int index) => TicketAt(index)?.RecipeId;
        OrderTicketState IServiceStatus.StateAt(int index)
        {
            switch (TicketAt(index)?.State)
            {
                case FirstGuestOrderState.Cooking: return OrderTicketState.Cooking;
                case FirstGuestOrderState.Ready:
                case FirstGuestOrderState.Carrying: return OrderTicketState.Ready;
                default: return OrderTicketState.Waiting;
            }
        }
        string IServiceStatus.HeldDishId => HasRoster ? book.Carried?.RecipeId : null;
        string IServiceStatus.HeldOrderId => HasRoster ? book.Carried?.VisitId : null;

        private static bool IsTicket(FirstGuestOrder order) =>
            order.State != FirstGuestOrderState.Served && order.State != FirstGuestOrderState.Cancelled;

        // 주문표 순서 = 착석해 주문을 연 순서. 목록을 새로 만들지 않고 센다.
        private FirstGuestOrder TicketAt(int index)
        {
            if (!HasRoster || index < 0)
                return null;
            foreach (var order in book.Orders)
                if (IsTicket(order) && index-- == 0)
                    return order;
            return null;
        }

        // ---- IKitchenBurners: 화구 표시 ----
        int IKitchenBurners.Count => HasRoster && service.Kitchen ? book.BurnerCount : 0;
        Transform IKitchenBurners.BurnerAt(int index) =>
            HasRoster && index >= 0 && index < book.BurnerCount ? kitchenManager.BurnerAt(index, service.Kitchen) : null;
        BurnerState IKitchenBurners.StateAt(int index) => BurnerStateAt(index);
        string IKitchenBurners.DishIdAt(int index) => HasRoster ? book.AtBurner(index)?.RecipeId : null;
        float IKitchenBurners.RemainingSecondsAt(int index) => HasRoster ? book.AtBurner(index)?.RemainingSeconds ?? 0f : 0f;
        float IKitchenBurners.CookSecondsAt(int index) => Rules.CookSeconds;

        private BurnerState BurnerStateAt(int index)
        {
            var order = HasRoster ? book.AtBurner(index) : null;
            return order == null ? BurnerState.Empty : order.State == FirstGuestOrderState.Cooking ? BurnerState.Cooking : BurnerState.Done;
        }

        // ---- IKitchenOrders: 요리 화면 ----
        private FirstGuestOrder ScreenOrder => !HasRoster ? null
            : book.NextReady ?? (book.FreeBurner >= 0 ? book.NextWaiting : null) ?? book.Cooking ?? book.NextWaiting;
        string IKitchenOrders.GuestName => ScreenOrder is FirstGuestOrder order ? NameOf(order.VisitId) : null;
        string IKitchenOrders.OrderId => ScreenOrder?.VisitId;
        FirstGuestOrderState? IKitchenOrders.State => ScreenOrder?.State;
        float IKitchenOrders.CookSeconds => Rules.CookSeconds;
        float IKitchenOrders.RemainingSeconds => ScreenOrder?.RemainingSeconds ?? 0f;
        IReadOnlyList<string> IKitchenOrders.UnlockedRecipes => kitchenManager ? kitchenManager.Unlocked : (IReadOnlyList<string>)System.Array.Empty<string>();
        int IKitchenOrders.StockOf(string id) =>
            id == null || economy == null ? 0 : Rules.IsBasic(id) ? int.MaxValue : economy.Rules.TryGet(id, out _) ? economy.SpiceCount(id) : economy.Materials.Count(id);

        int IKitchenOrders.SpiceSlots => book != null ? book.SpiceSlots : kitchenManager ? kitchenManager.SpiceSlots : 1;

        DishPreview IKitchenOrders.Preview(string orderId, IReadOnlyDictionary<string, int> ingredients, string spiceId, string toolId) =>
            ((IKitchenOrders)this).Preview(orderId, ingredients, One(spiceId), toolId);

        DishPreview IKitchenOrders.Preview(string orderId, IReadOnlyDictionary<string, int> ingredients, IReadOnlyList<string> spiceIds, string toolId)
        {
            spiceIds = spiceIds ?? System.Array.Empty<string>();
            var check = CheckCooking(orderId, ingredients, spiceIds, toolId, out var recipe);
            if (string.IsNullOrEmpty(recipe.id))
                return new DishPreview(check, null, null, null, null, 0, 0);
            var protections = ExpeditionJudge.PerAxis(axis => Protection(orderId, recipe, spiceIds, axis));
            string guestId = VisitOf(orderId)?.GuestId;
            int taste = service.Guests.FlavorScoreFor(economy.Rules, guestId, recipe.name, SpiceNames(spiceIds));
            return new DishPreview(check, recipe.id, recipe.name, recipe.tool, protections, taste, PaymentFor(orderId, recipe, spiceIds));
        }

        /// <summary>요리 화면의 조리 시작 요청(재료·양념 하나·도구 조합). 양념 목록 하나(null이면 빈 목록)로 요청한 것과 같다.</summary>
        public CookStartResult TryStartCooking(string orderId, IReadOnlyDictionary<string, int> ingredients, string spiceId, string toolId) =>
            TryStartCooking(orderId, ingredients, One(spiceId), toolId);

        /// <summary>요리 화면의 조리 시작 요청(재료·양념 목록·도구 조합). 거절이면 재고·주문을 바꾸지 않는다.</summary>
        public CookStartResult TryStartCooking(string orderId, IReadOnlyDictionary<string, int> ingredients, IReadOnlyList<string> spiceIds, string toolId)
        {
            spiceIds = spiceIds ?? System.Array.Empty<string>();
            var check = CheckCooking(orderId, ingredients, spiceIds, toolId, out var recipe);
            if (check != CookStartResult.Started)
                return check;
            switch (book.TryStart(orderId, recipe, spiceIds.ToArray()))
            {
                case OrderStartResult.Started: return CookStartResult.Started;
                case OrderStartResult.BurnerBusy: return CookStartResult.BurnerBusy;
                case OrderStartResult.NotEnoughStock: return CookStartResult.NotEnoughStock;
                case OrderStartResult.TooManySpices: return CookStartResult.TooManySpices;
                default: return CookStartResult.NoOrder;
            }
        }

        // 조리 시작과 미리보기가 같은 순서로 검사한다. 재료가 어떤 레시피와 맞으면 거절이어도 recipe를 채운다.
        private CookStartResult CheckCooking(string orderId, IReadOnlyDictionary<string, int> ingredients, IReadOnlyList<string> spiceIds, string toolId, out RecipeEntry recipe)
        {
            recipe = default;
            var order = HasRoster ? book.Find(orderId) : null;
            if (order == null || order.State == FirstGuestOrderState.Cancelled || order.State == FirstGuestOrderState.Served)
                return CookStartResult.NoOrder;
            var match = kitchenManager.Identify(ingredients, toolId, out recipe);
            if (!service.SeatOf(orderId))
                return CookStartResult.NotSeated;
            if (!KitchenSpot())
                return CookStartResult.NotNearKitchen;
            if (Time.timeScale <= 0f)
                return CookStartResult.Paused;
            if (order.State != FirstGuestOrderState.Waiting)
                return CookStartResult.NoOrder;
            if (book.FreeBurner < 0)
                return CookStartResult.BurnerBusy;
            if (match == RecipeMatch.WrongIngredients || !spiceIds.All(id => id != null && economy.Rules.TryGet(id, out _)))
                return CookStartResult.WrongIngredients;
            if (match == RecipeMatch.Locked)
                return CookStartResult.RecipeLocked;
            if (match == RecipeMatch.WrongTool)
                return CookStartResult.WrongTool;
            // 칸 초과는 재고 부족보다 먼저다(계약의 검사 순서, OrderBook.TryStart와 같다).
            if (spiceIds.Count > book.SpiceSlots)
                return CookStartResult.TooManySpices;
            // 0일차 튜토리얼 첫 방문만: 찾아낸 위험 칸을 모두 채워야 한다(FirstGuestKitchen.Tutorial). 꺼져 있으면 본영업과 같다.
            if (TutorialLocks(orderId, recipe, spiceIds))
                return CookStartResult.RisksNotCovered;
            foreach (var item in recipe.ingredients)
                if (!Rules.IsBasic(item.id) && economy.Materials.Count(item.id) < item.count)
                    return CookStartResult.NotEnoughStock;
            // 같은 양념 둘이면 두 개가 있어야 한다.
            foreach (string id in spiceIds)
                if (economy.SpiceCount(id) < spiceIds.Count(other => other == id))
                    return CookStartResult.NotEnoughStock;
            return CookStartResult.Started;
        }
        private GuestDialogueVisit ScreenVisit => ScreenOrder is FirstGuestOrder order ? VisitOf(order.VisitId) : null;
        int? IKitchenOrders.KnownRisk(string axis) => ScreenVisit?.NotebookRisk(axis);
        IReadOnlyList<GuestVisitClue> IKitchenOrders.KnownCauses => ScreenVisit?.KnownCauses ?? System.Array.Empty<GuestVisitClue>();

        /// <summary>요리 화면의 접시 들기 요청. 거절이면 든 접시를 바꾸지 않는다.</summary>
        public PickUpResult TryPickUp(string orderId)
        {
            if (HasRoster && book.Carried != null)
                return PickUpResult.AlreadyHolding;
            if (!KitchenSpot())
                return PickUpResult.NotNearKitchen;
            var order = HasRoster ? book.Find(orderId) : null;
            return order != null && order.State == FirstGuestOrderState.Ready && book.TryPickUp(orderId)
                ? PickUpResult.PickedUp : PickUpResult.NotCooked;
        }

        /// <summary>지금 E를 누르면 주방·서빙에서 처리될 대상과 동작 이름. Interact와 같은 조건이다. 없으면 (null, null).</summary>
        public (Transform Target, string Action) MealPrompt()
        {
            if (book == null || ScreenOpen)
                return (null, null);
            if (book.Carried is FirstGuestOrder carried)
                return service.NearestSeatedVisit() == carried.VisitId ? (service.SeatOf(carried.VisitId), "서빙") : (null, null);
            if (!KitchenSpot())
                return (null, null);
            if (book.NextReady != null)
                return (KitchenSpot(), "접시 들기");
            return book.NextWaiting != null && book.FreeBurner >= 0 ? (KitchenSpot(), "재료 확인") : (null, null);
        }

        // 주방 E 대상: 주방 기준점·가진 화구·픽업대 중 반경 안에서 가장 가까운 것(상호작용 지점 기준). 없으면 null.
        private Transform KitchenSpot()
        {
            if (!service.Kitchen)
                return null;
            spots.Clear();
            spots.Add(service.Kitchen);
            for (int i = 0; HasRoster && kitchenManager && i < book.BurnerCount; i++)
                spots.Add(kitchenManager.BurnerAt(i, service.Kitchen));
            spots.Add(service.PickupCounter);
            return service.NearestToPlayer(spots);
        }

        /// <summary>화구 i에서 완성된 접시를 둘 자리. 픽업대의 그 화구 접시 자리, 없으면 화구 위치.</summary>
        public Transform PlateSpotAt(int index)
        {
            var point = service ? service.PlatePoint(index) : null;
            return point ? point : HasRoster && kitchenManager ? kitchenManager.BurnerAt(index, service.Kitchen) : null;
        }

        /// <summary>들고 있는 접시의 요리 id. 없으면 null.</summary>
        public string CarriedDishId => book?.Carried?.RecipeId;

        private GuestDialogueVisit VisitOf(string visitId) => service.Guests.Find(visitId)?.Visit;

        /// <summary>그 방문의 축별 보호 칸 = 레시피(+ 화덕) + 양념 목록 + 앉은 자리의 소품 효과. 서빙 판정과 미리보기가 함께 쓴다.</summary>
        private int Protection(string visitId, RecipeEntry recipe, IReadOnlyList<string> spiceIds, string axis)
        {
            int seat = service.Guests.Find(visitId)?.SeatIndex ?? -1;
            string seatEffect = economy.Seats?.EffectAt(seat);
            // 기획 4-5: 소품 자리 효과는 +1칸(🟡 송예찬 검증 항목). 자리 하나에 효과 하나라 중첩하지 않는다.
            int fromSeat = seatEffect != null && RiskAxes.AxisOfEffect(seatEffect) == axis ? 1 : 0;
            return RecipeJudge.Protection(recipe, economy.Rules, spiceIds, axis, kitchenManager.HearthLevel) + fromSeat;
        }
        private string NameOf(string visitId) => VisitOf(visitId)?.GuestName ?? "손님";

        /// <summary>오늘 금화·재고를 소유한 경제와 레시피를 소유한 주방 총괄을 연결한다. GameManager가 하루를 열 때 부른다.</summary>
        public void StartDay(EconomyManager dayEconomy, KitchenManager dayKitchen)
        {
            economy = dayEconomy;
            kitchenManager = dayKitchen;
            // 영업 HUD(일차 · 금화)는 준비 단계부터 보인다. 주문서 · 접시는 영업(OnEnable 뒤)에만 채워진다 (홍준우 2026-11-30)
            UIManager.ConnectServiceStatus(this);
        }

        // 서빙 대금: 레시피 기본가·맛 점수·넣은 양념 수(목록 길이). 맛 점수는 손님 입맛과 접시 맛(레시피 + 양념)으로 정한다.
        private int PaymentFor(string visitId, RecipeEntry recipe, IReadOnlyList<string> spiceIds)
        {
            string guestId = VisitOf(visitId)?.GuestId;
            int taste = service.Guests.FlavorScoreFor(economy.Rules, guestId, recipe.name, SpiceNames(spiceIds));
            return PriceJudge.Payment(economy.Rules, recipe.basePrice, taste, spiceIds.Count);
        }

        // Additive UI가 로드되면 해당 씬이 소유한 버튼과 표시창을 한 번 연결한다.
        public void ConnectHud(BasementHud hud)
        {
            receipt = hud.Receipt;
        }

        /// <summary>연 순서의 주문(취소·서빙 포함). 주방이 꺼져 있으면 빈 목록.</summary>
        public IReadOnlyList<FirstGuestOrder> Orders => book != null ? book.Orders : (IReadOnlyList<FirstGuestOrder>)System.Array.Empty<FirstGuestOrder>();

        /// <summary>수동 저장을 불러올 때 영업 중 주문을 되살린다. 주방이 켜진 뒤에만, 주문이 비어 있을 때만 된다. 착석 알림은 다시 보내지 않는다.
        /// 금화·양념은 경제가 따로 되살린다.</summary>
        public bool RestoreProgress(IEnumerable<OrderProgress> orders) => book != null && book.Restore(orders);

        /// <summary>조리 시계가 허용한 경과 시간을 조리 중인 주문에 넘기고 화구 연출을 갱신한다. GameManager가 영업 중에만 부른다.</summary>
        public void Tick(float cookingDeltaSeconds)
        {
            book?.Advance(cookingDeltaSeconds);
            // 화구 연출은 같은 조리 시계로 갱신한다(ESC에서 Δ가 0이면 진행도도 멈춘다). 이슈 #64 4번
            if (!HasRoster || !kitchenManager)
                return;
            for (int i = 0; i < book.BurnerCount; i++)
            {
                var order = book.AtBurner(i);
                float progress = order == null || Rules.CookSeconds <= 0f ? 0f : 1f - order.RemainingSeconds / Rules.CookSeconds;
                kitchenManager.ShowCooking(i, BurnerStateAt(i), progress);
            }
        }

        private void OnEnable()
        {
            receipt.text = string.Empty;
            book = new OrderBook(Rules, economy.Materials, economy.Spices, () => kitchenManager.OwnedBurners, () => kitchenManager.SpiceSlots);
            book.Finished += OnFinished;
            service.GuestSeated += OpenOrder;
            service.Guests.VisitEnded += CancelOrder;
            service.MealInteraction = Interact;
            service.MealGuidance = GetGuidance;
            service.KitchenIsOpen = () => ScreenOpen;
            service.MealPrompt = MealPrompt;
            UIManager.ConnectKitchenBurners(this);
            UIManager.ConnectKitchenOrders(this);
        }

        // 준비 단계에만 열고 끝난 하루(켜진 적 없어 OnDisable이 안 불림)도 HUD 연결을 푼다
        private void OnDestroy() => UIManager.DisconnectServiceStatus(this);

        private void OnDisable()
        {
            service.GuestSeated -= OpenOrder;
            if (service.Guests) service.Guests.VisitEnded -= CancelOrder;
            service.MealInteraction = null;
            service.MealGuidance = null;
            service.KitchenIsOpen = null;
            service.MealPrompt = null;
            UIManager.DisconnectServiceStatus(this);
            UIManager.DisconnectKitchenBurners(this);
            UIManager.DisconnectKitchenOrders(this);
            UIManager.CloseKitchen();
        }

        private void OpenOrder(string visitId, Transform seat) => book.TryOpen(visitId);

        private void OnFinished(FirstGuestOrder order) => CookFinished?.Invoke(order.VisitId);

        // 파견은 서빙을 마친 뒤라 취소할 주문이 없다. 돌려보냄·대기 이탈이면 조리 칸과 들고 있던 접시가 함께 빈다.
        private void CancelOrder(string visitId, ServiceVisitEnd end) => book?.Cancel(visitId);

        private string GetGuidance()
        {
            if (book == null)
                return null;
            bool atKitchen = KitchenSpot();
            if (book.Carried is FirstGuestOrder carried)
            {
                string name = NameOf(carried.VisitId);
                return service.IsNearPlayer(service.SeatOf(carried.VisitId)) ? $"E  {name}에게 서빙" : $"접시를 들었어요. {name}의 자리로 돌아가세요.";
            }
            if (book.NextReady is FirstGuestOrder ready)
                return atKitchen ? $"E  {NameOf(ready.VisitId)}의 접시 들기" : $"{RecipeName(ready.RecipeId)}이(가) 완성됐어요. 주방에서 접시를 들어 주세요.";
            if (book.NextWaiting is FirstGuestOrder waiting && book.FreeBurner >= 0)
                return atKitchen ? "E  주방에서 재료 확인" : $"오른쪽 주방에서 {NameOf(waiting.VisitId)}의 요리를 준비하세요.";
            if (book.Cooking is FirstGuestOrder cooking)
                return $"{NameOf(cooking.VisitId)}의 {RecipeName(cooking.RecipeId)}을(를) 만들고 있어요.  {Mathf.CeilToInt(cooking.RemainingSeconds)}초";
            return null;
        }

        private bool Interact()
        {
            if (book == null || ScreenOpen)
                return false;

            if (book.Carried != null)
            {
                // 접시 주인이 아닌 손님 자리에서는 장부가 거절해 접시를 계속 든다.
                string target = service.NearestSeatedVisit();
                if (target == null || !book.TryServe(target))
                    return false;
                Serve(book.Find(target));
                return true;
            }

            if (!KitchenSpot())
                return false;
            if (book.NextReady != null)
                return book.TryPickUp();
            var next = book.NextWaiting;
            if (next == null || book.FreeBurner < 0)
                return false;
            return UIManager.OpenKitchen(0);
        }

        private void Serve(FirstGuestOrder order)
        {
            Rules.TryGet(order.RecipeId, out var recipe);
            var spices = order.Spices;
            int payment = PaymentFor(order.VisitId, recipe, spices);
            economy.Earn(payment);
            var visit = VisitOf(order.VisitId);
            string name = NameOf(order.VisitId);
            string line = string.Empty, resolve = string.Empty;
            int[] shortfalls = null, risks = null, protections = null;
            if (visit != null)
            {
                line = TasteLine(visit, recipe, spices);
                // 출발 한마디와 방문 결과의 등급이 어긋나지 않도록 부족을 한 번만 계산해 함께 쓴다.
                shortfalls = ExpeditionJudge.Shortfalls(visit.ActualRisk, axis => Protection(order.VisitId, recipe, spices, axis));
                // 보고 화면이 "막아냈다" 줄을 그릴 수 있도록 같은 입력의 위험과 효과 칸도 함께 넘긴다.
                risks = ExpeditionJudge.PerAxis(visit.ActualRisk);
                protections = ExpeditionJudge.PerAxis(axis => Protection(order.VisitId, recipe, spices, axis));
                resolve = $"\n“{visit.DepartureLine(ExpeditionJudge.Total(shortfalls))}”";
            }
            receipt.text = $"{name}   “{line}”{resolve}\n서빙 +{payment}금화   ·   보유 {Gold}금화";
            if (receipt.preferredHeight > receipt.rectTransform.rect.height)
                receipt.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, receipt.preferredHeight);
            Served?.Invoke(new ServedMeal(order.VisitId, name, line, recipe.name, order.UsedSeasoning, shortfalls, risks, protections,
                SpiceNames(spices)));
        }

        // 맛 소감 원고는 구운 빵(양념 없음·마늘 하나)만 있다. 💡 다른 요리·양념(양념 둘 포함)은 원고 전까지 임의 문장을 쓴다(송예찬 인계).
        private string TasteLine(GuestDialogueVisit visit, RecipeEntry recipe, IReadOnlyList<string> spices)
        {
            bool garlicOnly = spices.Count == 1 && spices[0] == GarlicId;
            if (recipe.id == BreadId && (spices.Count == 0 || garlicOnly))
                return visit.TasteLine(garlicOnly);
            return spices.Count > 0 ? $"{string.Join("·", SpiceNames(spices))} 넣은 {recipe.name}, 잘 먹었어." : $"{recipe.name}, 잘 먹었어.";
        }
    }
}
