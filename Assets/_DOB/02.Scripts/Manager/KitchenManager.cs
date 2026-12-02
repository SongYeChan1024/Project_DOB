// KitchenManager — 주방 기준(레시피·조리도구·화구 수)과 열린 레시피 장부, 화덕 개량 단계·양념 칸 수를 소유하고, 화구 위치·레시피 조회를 맡는다.
// 호출자: GameManager(하루를 열 때 BeginDay, 아침 보고 확정 뒤 Refresh, 저장 때 Unlocked, 화덕·선반 구매), FirstGuestKitchen(레시피 판정·화구 위치·화덕 단계·양념 칸 수 조회).
// 호출  : KitchenRules.Load, RecipeBook, RecipeJudge.
// 상태  : 주방 기준, 열린 레시피 장부. 주문·조리 진행은 아직 FirstGuestKitchen의 OrderBook에 있다(주방 전체 이전은 후속).
// 의사코드:
//   BeginDay(저장된 열린 목록, 던전 재료 재고) — 기준을 읽고 검증한다. 저장 목록이 있으면 그것과 시작 레시피를, 없으면(이전 스키마)
//     시작 레시피를 연 뒤, 지금 재료 재고로 열 수 있는 레시피를 더 연다.
//   Refresh(재고) — 아침 보고 전리품이 들어온 뒤 새로 열 레시피를 연다.
//   Identify — 재료 조합·도구를 열린 레시피 기준으로 판정한다(RecipeJudge).
//   화구 수 — 하루를 열 때 저장값(없으면 시작 수)을 시작~최대로 맞춘다. TryBuyBurner는 최대 미만일 때 경제에 대금을 요청하고
//             성공하면 하나 늘린다(준비 단계에서만, 시장 닫힘·금화 부족이면 그대로). 💡 시작 1칸·최대 2칸·금화 60.
//   (김언호 2026-12-02, hearth-and-spice-shelf) 화덕·양념 칸 — 하루를 열 때 저장값(없으면 0단계·기본 칸 수)을 0~최대 단계, 기본~선반 칸 수로 맞춘다.
//             수동 저장 진행의 값이 있으면 RestoreUpgrades로 바꾸고, 없으면(null) 그대로 둔다.
//             TryBuyHearth·TryBuyShelf는 TryBuyBurner와 같은 모양이다: 팔 것이 없으면 NotForSale, 아니면 경제에 대금을 요청하고
//             대금이 나갔을 때만 한 단계 올리거나 선반 칸 수로 바꾼다. 💡 화덕 80·160, 선반 150, 칸 수 1 → 2 (SO_Kitchen).
//   BurnerAt(i, 대체) — (이슈 #64 3번) 화구 외형이 있으면 그 위치를 먼저 쓴다. 다음은 화구 기준점이 연결돼 있으면 그 위치,
//             없으면 대체 위치(주방 기준점)의 자식 「Burner{i}」,
//             그것도 없으면 0번은 주방 기준점, 나머지는 💡 옆으로 벌린 임시 자식을 만든다(배지가 겹치지 않게).
//   (김언호 2026-11-29, 이슈 #64 3·4번) ConnectRestaurant(식당 배치) — 화구 외형과 그 아래 불(StoveFire)·냄비(CookingPotRattle)를 한 번 찾는다.
//             가진 화구 수가 바뀔 때(하루 열기·연결·구매·불러오기)마다 그 수만큼만 외형을 켠다. 외형이 모자라면 경고 한 번, 진행은 그대로.
//   ShowCooking(i, 상태, 진행도) — 주방이 조리 시계를 흘릴 때마다 화구마다 부른다. 지난 상태와 비교해
//             빈 → 조리 중: 불 켜기·냄비 시작, 조리 중: 진행도 전달, → 완성: 완성 연출 한 번, → 빈(접시 들기·취소): 불 끄기·냄비 멈춤.
//             불러오기로 복원된 칸은 첫 호출이 빈 → 조리 중(또는 완성)이 되어 지금 진행도부터 보인다.
//   (김언호 2026-12-02, F2 화면 정지) 연출 시간은 조리 시계로 돌린다. 연결할 때 불·냄비 컴포넌트를 꺼(enabled = false) 게임 시간으로 도는
//             Update를 막고(driveWithGameTime은 비공개 설정이라 이기혁 파일을 고치지 않는 방법), 그 아래 입자(ParticleSystem)를 모아 둔다.
//             TickBurnerEffects(Δ) — GameManager가 매 프레임 영업 시계와 같은 Δ로 부른다. Δ가 0(ESC·전환·응대·요리 화면)이면 입자를 Pause하고
//             불·냄비를 진행하지 않는다. Δ가 있으면 Pause한 입자를 다시 Play하고 불·냄비 Tick(Δ).
using System.Collections.Generic;
using DOB.Define;
using DOB.Systems;
using DOB.UI;
using UnityEngine;

namespace DOB.Manager
{
    public sealed class KitchenManager : MonoBehaviour
    {
        /// <summary>화구별 월드 기준점. 💡 비어 있으면 모든 화구가 주방 기준점을 쓴다(두 번째 화구 기준점은 이기혁 인계).</summary>
        [SerializeField] private Transform[] burnerAnchors = new Transform[0];

        /// <summary>기준점이 없을 때 임시 화구를 주방 기준점 오른쪽으로 벌리는 간격(로컬 단위). 💡 이기혁 배치 전 임시값.</summary>
        [SerializeField, Min(0f)] private float fallbackSpacing = 0.8f;

        private RecipeBook book;
        private RestaurantLayout restaurant;
        private StoveFire[] fires = new StoveFire[0];
        private CookingPotRattle[] pots = new CookingPotRattle[0];
        // 화구 외형 아래 입자(불빛·김). 영업 시계가 멈추면 함께 멈춘다.
        private ParticleSystem[] particles = new ParticleSystem[0];
        // 화구마다 마지막으로 연출에 넣은 상태·진행도. 상태가 바뀔 때만 시작·완성·정지를 부른다.
        private BurnerState[] shownStates = new BurnerState[0];
        private float[] shownProgress = new float[0];
        private bool warnedMissingBurner;
        /// <summary>지금 가진 화구 수(시작~최대).</summary>
        public int OwnedBurners { get; private set; } = 1;
        /// <summary>다음 화구 값. 다 샀거나 기준이 없으면 null.</summary>
        public int? NextBurnerPrice => Rules && OwnedBurners < Rules.MaxBurners ? Rules.BurnerPrice : (int?)null;
        /// <summary>화덕 개량 단계(0~최대). 레시피 효과 가산에 쓴다.</summary>
        public int HearthLevel { get; private set; }
        /// <summary>다음 화덕 개량 값. 최대 단계거나 기준이 없으면 null.</summary>
        public int? NextHearthPrice => Rules && HearthLevel < Rules.MaxHearth ? Rules.HearthPrices[HearthLevel] : (int?)null;
        /// <summary>요리 하나에 넣는 양념 칸 수(기본~선반).</summary>
        public int SpiceSlots { get; private set; } = 1;
        /// <summary>양념 선반 값. 이미 샀거나 기준이 없으면 null.</summary>
        public int? ShelfPrice => Rules && SpiceSlots < Rules.ShelfSpiceSlots ? Rules.ShelfPrice : (int?)null;
        public KitchenRules Rules { get; private set; }
        /// <summary>기준이 없거나 잘못됐으면 그 이유. 정상이면 null.</summary>
        public string SetupError { get; private set; }
        /// <summary>열린 레시피 id(레시피 목록 순서).</summary>
        public IReadOnlyList<string> Unlocked => book != null ? book.Unlocked : (IReadOnlyList<string>)new string[0];

        /// <summary>하루를 연다. saved가 null이면 이전 스키마로 보고 시작 레시피와 재료 재고로 다시 연다.
        /// 화덕 단계·양념 칸 수가 null이면(스키마 11 이하·새 게임) 0단계·기본 칸 수로 연다.</summary>
        public void BeginDay(IEnumerable<string> saved, MaterialStock materials, int? savedBurners = null, int? savedHearth = null, int? savedSpiceSlots = null)
        {
            Rules = KitchenRules.Load();
            SetupError = !Rules ? $"주방 기준({KitchenRules.ResourceName})이 Resources에 없습니다."
                : Rules.Validate(Resources.Load<TasteRules>(TasteRules.ResourceName));
            if (SetupError != null)
                return;
            OwnedBurners = ClampBurners(savedBurners ?? Rules.StartBurners);
            HearthLevel = ClampHearth(savedHearth ?? 0);
            SpiceSlots = ClampSpiceSlots(savedSpiceSlots ?? Rules.BaseSpiceSlots);
            book = new RecipeBook(Rules, saved);
            book.RefreshFrom(materials);
            ShowBurners();
        }

        /// <summary>식당 배치의 화구 외형과 연출을 잇고 가진 화구 수만큼 보인다. null이면 연결을 푼다.</summary>
        public void ConnectRestaurant(RestaurantLayout layout)
        {
            restaurant = layout;
            int count = layout ? layout.BurnerVisualCount : 0;
            fires = new StoveFire[count];
            pots = new CookingPotRattle[count];
            shownStates = new BurnerState[count];
            shownProgress = new float[count];
            var found = new List<ParticleSystem>();
            for (int i = 0; i < count; i++)
            {
                var visual = layout.BurnerVisual(i);
                fires[i] = visual ? visual.GetComponentInChildren<StoveFire>(true) : null;
                pots[i] = visual ? visual.GetComponentInChildren<CookingPotRattle>(true) : null;
                // 스스로 게임 시간으로 돌지 않게 끄고 TickBurnerEffects로 돌린다. 꺼도 Tick·Ignite 같은 공개 호출은 그대로 된다.
                if (fires[i]) fires[i].enabled = false;
                if (pots[i]) pots[i].enabled = false;
                if (visual) found.AddRange(visual.GetComponentsInChildren<ParticleSystem>(true));
            }
            particles = found.ToArray();
            warnedMissingBurner = false;
            ShowBurners();
        }

        // 가진 화구 수만큼 외형을 켜고 나머지는 끈다.
        private void ShowBurners()
        {
            if (!restaurant || !Rules)
                return;
            for (int i = 0; i < restaurant.BurnerVisualCount; i++)
                if (restaurant.BurnerVisual(i))
                    restaurant.BurnerVisual(i).gameObject.SetActive(i < OwnedBurners);
            if (OwnedBurners > restaurant.BurnerVisualCount && !warnedMissingBurner)
            {
                warnedMissingBurner = true;
                Debug.LogWarning($"[DOB] 가진 화구 {OwnedBurners}개보다 식당 화구 외형이 적습니다({restaurant.BurnerVisualCount}개). 표시만 빠지고 조리는 그대로입니다.", restaurant);
            }
        }

        /// <summary>화구 i의 조리 상태를 불·냄비 연출에 옮긴다. progress는 조리 진행도(0~1). 연출이 없는 화구는 건너뛴다.</summary>
        public void ShowCooking(int index, BurnerState state, float progress)
        {
            if (index < 0 || index >= shownStates.Length)
                return;
            var fire = fires[index];
            var pot = pots[index];
            var before = shownStates[index];
            if (state != before)
            {
                if (state == BurnerState.Cooking || (state == BurnerState.Done && before == BurnerState.Empty))
                {
                    if (fire) fire.Ignite();
                    if (pot) pot.StartCooking();
                }
                if (state == BurnerState.Done)
                {
                    if (fire) fire.Flare();
                    if (pot) pot.Finish();
                }
                else if (state == BurnerState.Empty)
                {
                    if (fire) fire.Extinguish();
                    if (pot) pot.Stop();
                }
                shownStates[index] = state;
            }
            float shown = state == BurnerState.Cooking ? Mathf.Clamp01(progress) : state == BurnerState.Done ? 1f : 0f;
            shownProgress[index] = shown;
            if (state != BurnerState.Cooking)
                return;
            if (fire) fire.SetProgress(shown);
            if (pot) pot.SetProgress(shown);
        }

        /// <summary>화구 불·냄비 연출을 영업 시계 Δ(초)만큼 진행한다. 0이면 입자까지 멈춘다. GameManager가 매 프레임 부른다.</summary>
        public void TickBurnerEffects(float deltaSeconds)
        {
            bool stopped = deltaSeconds <= 0f;
            foreach (var particle in particles)
            {
                if (!particle) continue;
                if (stopped && particle.isPlaying) particle.Pause(false);
                else if (!stopped && particle.isPaused) particle.Play(false);
            }
            // StoveFire.Tick은 방출량이 있으면 멈춘 입자를 Play하므로 멈춘 동안은 부르지 않는다.
            if (stopped)
                return;
            foreach (var fire in fires)
                if (fire) fire.Tick(deltaSeconds);
            foreach (var pot in pots)
                if (pot) pot.Tick(deltaSeconds);
        }

        /// <summary>화구 i에 마지막으로 보인 연출 상태와 진행도(시험·화면 확인용).</summary>
        internal (BurnerState State, float Progress) ShownCooking(int index) =>
            index >= 0 && index < shownStates.Length ? (shownStates[index], shownProgress[index]) : (BurnerState.Empty, 0f);

        /// <summary>재료가 새로 들어온 뒤 열 수 있는 레시피를 연다. 새로 연 id.</summary>
        public IReadOnlyList<string> Refresh(MaterialStock materials) => book != null ? book.RefreshFrom(materials) : new string[0];

        public bool IsUnlocked(string recipeId) => book != null && book.IsUnlocked(recipeId);

        /// <summary>열린 레시피 기준의 재료 조합 판정. tool이 null이면 도구를 보지 않는다.</summary>
        public RecipeMatch Identify(IReadOnlyDictionary<string, int> ingredients, string tool, out RecipeEntry recipe)
        {
            recipe = default;
            return Rules ? RecipeJudge.Identify(Rules, IsUnlocked, ingredients, tool, out recipe) : RecipeMatch.WrongIngredients;
        }

        /// <summary>수동 저장의 진행(누른 시점의 화구 수)으로 바꾼다. null이면 그대로.</summary>
        public void RestoreBurners(int? count)
        {
            if (Rules && count.HasValue)
                OwnedBurners = ClampBurners(count.Value);
            ShowBurners();
        }

        /// <summary>수동 저장의 진행(누른 시점의 화덕 단계·양념 칸 수)으로 바꾼다. null인 값은 그대로.</summary>
        public void RestoreUpgrades(int? hearth, int? spiceSlots)
        {
            if (!Rules)
                return;
            if (hearth.HasValue) HearthLevel = ClampHearth(hearth.Value);
            if (spiceSlots.HasValue) SpiceSlots = ClampSpiceSlots(spiceSlots.Value);
        }

        /// <summary>화덕을 한 단계 개량한다. 최대 단계면 NotForSale, 그 밖의 거절은 경제의 결과이고 아무것도 바꾸지 않는다.</summary>
        public PurchaseResult TryBuyHearth(EconomyManager economy)
        {
            if (!economy)
                return PurchaseResult.MarketClosed;
            if (!(NextHearthPrice is int price))
                return PurchaseResult.NotForSale;
            var result = economy.Spend(price);
            if (result == PurchaseResult.Purchased)
                HearthLevel++;
            return result;
        }

        /// <summary>양념 선반을 산다. 이미 샀으면 NotForSale, 그 밖의 거절은 경제의 결과이고 아무것도 바꾸지 않는다.</summary>
        public PurchaseResult TryBuyShelf(EconomyManager economy)
        {
            if (!economy)
                return PurchaseResult.MarketClosed;
            if (!(ShelfPrice is int price))
                return PurchaseResult.NotForSale;
            var result = economy.Spend(price);
            if (result == PurchaseResult.Purchased)
                SpiceSlots = Rules.ShelfSpiceSlots;
            return result;
        }

        /// <summary>화구 하나를 산다. 다 샀으면 NotForSale, 그 밖의 거절은 경제의 결과(시장 닫힘·금화 부족)이고 아무것도 바꾸지 않는다.</summary>
        public PurchaseResult TryBuyBurner(EconomyManager economy)
        {
            if (!economy)
                return PurchaseResult.MarketClosed;
            if (!(NextBurnerPrice is int price))
                return PurchaseResult.NotForSale;
            var result = economy.Spend(price);
            if (result == PurchaseResult.Purchased)
            {
                OwnedBurners++;
                ShowBurners();
            }
            return result;
        }

        /// <summary>화구의 월드 위치. 식당의 화구 외형이 먼저이고, 기준점이 없으면 fallback의 자식 「Burner{i}」 또는 임시 위치.</summary>
        public Transform BurnerAt(int index, Transform fallback)
        {
            if (restaurant && restaurant.BurnerVisual(index) is Transform visual && visual)
                return visual;
            if (index >= 0 && index < burnerAnchors.Length && burnerAnchors[index])
                return burnerAnchors[index];
            if (!fallback || index < 0)
                return fallback;
            string name = "Burner" + index;
            var anchor = fallback.Find(name);
            if (anchor || index == 0)
                return anchor ? anchor : fallback;
            anchor = new GameObject(name).transform;
            anchor.SetParent(fallback, false);
            anchor.localPosition = Vector3.right * (fallbackSpacing * index);
            return anchor;
        }

        private int ClampBurners(int count) => Mathf.Clamp(count, Rules.StartBurners, Rules.MaxBurners);
        private int ClampHearth(int level) => Mathf.Clamp(level, 0, Rules.MaxHearth);
        private int ClampSpiceSlots(int count) => Mathf.Clamp(count, Rules.BaseSpiceSlots, Rules.ShelfSpiceSlots);
    }
}
