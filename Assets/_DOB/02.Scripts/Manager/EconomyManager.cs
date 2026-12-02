// =====================================================================
// EconomyManager — 금화·양념 재고·던전 재료·시장의 총괄 (FeatureManagerMap F8)
// 역할   : 하루를 열 때 금화(Wallet)·양념 재고·던전 재료 재고(MaterialStock 두 개)를 만들고,
//          시장 구매·양념 소비·서빙 대금 요청을 아래 System에 전달한다. 같은 값을 다른 곳에 따로 두지 않는다.
// 호출자 : GameManager (BeginDay, MarketOpen 연결, 수동 저장 때 조회·Restore·RestoreSeats, 정산 저장 때 Gold·Spices·Materials)
//          FirstGuestKitchen (양념 조회·OrderBook에 양념 재고 전달, 서빙 대금 Earn)
//          준비 화면의 Presenter (Buy, 조회) — 화면 연결은 프론트엔드 인계 항목
//          SettlementManager가 받는 던전 재료 재고도 여기서 만든 것이다
//          GameManager (TryBuySeat·TryBuyProp 진입점), FirstGuestKitchen (Seats.EffectAt — 자리 효과)
// 호출   : Wallet, MaterialStock, Market, MarketRules(Resources/SO_Market), SeatUpgrades, SeatUpgradeRules(Resources/SO_SeatUpgrades)
// 상태   : 일차 시작 금화·양념 (수동 저장이 일차 시작 스냅샷을 다시 쓸 때 쓴다),
//          그날 서빙 수입 합과 일차 시작 스냅샷의 어제 번 금화, 얻은 적 있는 던전 재료 기록(일차 시작 값 + 그 뒤 처음 얻은 것) (스키마 11, 김언호 2026-11-30),
//          가진 좌석 수·자리 소품(SeatUpgrades, 김언호 2026-11-30 이슈 #82 PR 3b),
//          그날 구매로 쓴 금화 합 (스키마 15, 김언호 2026-12-02, daily-spending-total — 마감 장부의 지출. 항목은 나누지 않는다)
// 의사코드:
//   BeginDay(금화, 양념, 재료, 어제 번 금화, 얻은 적 있는 재료) — 저장값이 없으면(새 게임) 시장 기준의 시작 금화·양념 시작 재고로 연다.
//                              그날 수입·그날 쓴 금화는 0에서 시작하고(지출은 다음 날로 넘기지 않는다), 어제 번 금화는 스냅샷 값(없으면 없음, 0과 구분)을 보관한다.
//                              얻은 적 있는 재료는 스냅샷 기록에 시작 재고 중 1개 이상인 재료를 더해 일차 시작 기록으로 둔다(기록이 없는 스키마 ≤10은 가진 재료).
//                              그 뒤 던전 재료 재고에 처음 더해지는 재료(MaterialStock.Added)를 기록 끝에 붙인다. 다 써도 지우지 않는다.
//                              저장의 좌석 수·소품으로 SeatUpgrades를 만든다(범위 밖 좌석 수는 맞추고 모르는 소품 id는 버림).
//   Restore(금화, 양념, 수입, 지출) — 수동 저장을 불러올 때 누른 시점의 금화·양념과 그 시점까지의 그날 수입·그날 쓴 금화로 바꾼다.
//                              수입·지출로 세지 않는다. 음수 수입·지출이면 아무것도 바꾸지 않고 거절한다. 지출이 없는 진행(스키마 14 이하)은 0.
//   RestoreSeats(좌석 수, 소품) — (김언호 2026-12-02, #95) 수동 저장을 불러올 때 진행의 좌석 수·소품으로 SeatUpgrades를 하루를 열 때와 같은
//                              생성(범위 보정·모르는 id 버림)으로 다시 만든다. 금화를 내지 않고 알림도 없다. 좌석 수가 없으면(스키마 12 이하 진행) 그대로 둔다.
//   Buy(장바구니)              — 시장이 열려 있지 않으면(준비 단계가 아니면) 시장 닫힘. 아니면 Market에 맡긴다. 구매로 쓴 금화는 수입에서 빼지 않는다.
//                              맡기기 전과 뒤의 금화 차이를 그날 쓴 금화에 더한다(거절이면 0). 장바구니 합계를 여기서 다시 계산하지 않는다.
//   Spend(금화)                — 시장 닫힘·잘못된 금액·금화 부족이면 그대로 거절. 대금이 실제로 나갔을 때만 그날 쓴 금화에 더한다.
//                              금화가 나가는 길은 Buy·Spend 둘뿐이다(시설 구매는 모두 Spend를 거친다).
//   Earn                       — 지갑에 그대로 전달하고, 성공하면 그날 수입에 더한다. 그날 수입은 여기서만 늘어난다.
//                              양념 소비는 OrderBook이 이 양념 재고(Spices)에 요청한다.
//   TryBuySeat·TryBuyProp(id)  — 팔 수 없으면(다 가짐·모르는·가진·자리를 아직 안 가진 소품) 팔지 않음. 아니면 가격으로 Spend(시장 닫힘·금화 부족은
//                              그 결과 그대로)하고, 대금이 나갔을 때만 SeatUpgrades에 더한다. 외형 갱신은 진입점 GameManager가 한다.
// 행상은 후속이다.
// =====================================================================
using System;
using System.Collections.Generic;
using DOB.Define;
using DOB.Systems;
using UnityEngine;

namespace DOB.Manager
{
    /// <summary>경제 상태의 총괄. 실제 금화·재고는 아래 System이 소유한다.</summary>
    [DisallowMultipleComponent]
    public sealed class EconomyManager : MonoBehaviour
    {
        private MarketRules rules;
        private Wallet wallet;

        /// <summary>시장 기준(Resources/SO_Market). 없으면 null.</summary>
        public MarketRules Rules => rules ? rules : rules = MarketRules.Load();
        /// <summary>기준이 빠졌거나 잘못됐으면 오류 문장, 아니면 null.</summary>
        public string SetupError => (Rules ? Rules.Validate() : "Resources/SO_Market이 없습니다.")
            ?? (SeatRules ? SeatRules.Validate() : $"Resources/{SeatUpgradeRules.ResourceName}이 없습니다.");
        /// <summary>좌석·소품 기준(Resources/SO_SeatUpgrades). 없으면 null.</summary>
        public SeatUpgradeRules SeatRules => seatRules ? seatRules : seatRules = SeatUpgradeRules.Load();
        private SeatUpgradeRules seatRules;

        /// <summary>가진 좌석 수·소품. BeginDay 전에는 null.</summary>
        public SeatUpgrades Seats { get; private set; }
        /// <summary>가진 좌석 수. BeginDay 전에는 0.</summary>
        public int OwnedSeats => Seats?.OwnedSeats ?? 0;
        /// <summary>가질 수 있는 최대 좌석 수. BeginDay 전에는 0.</summary>
        public int MaxSeats => Seats?.MaxSeats ?? 0;
        /// <summary>다음 좌석 가격(금화). 다 가졌거나 BeginDay 전이면 null. 화면 연결(「좌석 늘리기」 카드)은 홍준우 인계.</summary>
        public int? NextSeatPrice => Seats?.NextSeatPrice;
        /// <summary>가진 소품 id(산 순서).</summary>
        public IReadOnlyList<string> OwnedProps => Seats?.OwnedProps ?? (IReadOnlyList<string>)Array.Empty<string>();
        /// <summary>소품 카드용 목록(적용 자리·효과·가격·소유·지금 팔 수 있는지). 화면 연결은 홍준우 인계.</summary>
        public IReadOnlyList<SeatPropOffer> PropOffers => Seats?.Offers ?? (IReadOnlyList<SeatPropOffer>)Array.Empty<SeatPropOffer>();

        /// <summary>오늘의 던전 재료 재고. BeginDay 전에는 null.</summary>
        public MaterialStock Materials { get; private set; }
        /// <summary>오늘의 양념 재고(양념 id별). BeginDay 전에는 null.</summary>
        public MaterialStock Spices { get; private set; }
        /// <summary>지금 금화. BeginDay 전에는 0.</summary>
        public int Gold => wallet?.Gold ?? 0;
        /// <summary>이 일차를 연 금화.</summary>
        public int DayStartGold { get; private set; }
        /// <summary>이 일차를 연 양념 재고.</summary>
        public IReadOnlyList<MaterialCount> DayStartSpices { get; private set; } = Array.Empty<MaterialCount>();
        /// <summary>시장이 열려 있는지(준비 단계인지). GameManager가 연결한다.</summary>
        public Func<bool> MarketOpen { get; set; }
        /// <summary>오늘 서빙으로 번 금화의 합(금). 구매는 빼지 않고 불러오기 복원은 세지 않는다. 마감 정산이 다음 일차의 어제 번 금화로 넘긴다.</summary>
        public int TodayIncome { get; private set; }
        /// <summary>오늘 구매(시장 양념·시설)로 실제로 나간 금화의 합(금, 0 이상). 하루를 열 때 0이고 다음 날로 넘기지 않으며, 불러오기 복원은 세지 않는다.
        /// 마감 장부의 지출 표시용(화면 연결은 홍준우 인계).</summary>
        public int TodaySpent { get; private set; }
        /// <summary>어제 번 금화(금). 1일차·스키마 10 이하 저장이면 null(0과 구분한다). 화면 연결은 홍준우 인계.</summary>
        public int? YesterdayIncome { get; private set; }
        /// <summary>일차 시작까지 얻은 적 있는 던전 재료(얻은 순서). 아침 보고의 「처음 얻는 재료」 판별 기준이다.</summary>
        public IReadOnlyList<string> DayStartSeenMaterials { get; private set; } = Array.Empty<string>();
        /// <summary>지금까지 얻은 적 있는 던전 재료(얻은 순서). 다 써도 빠지지 않는다. 마감 정산이 저장에 넘긴다. 화면 연결은 홍준우 인계.</summary>
        public IReadOnlyList<string> SeenMaterials => seen;

        private List<string> seen = new List<string>();

        /// <summary>이 재료를 얻은 적 있는지(다 써서 0개여도 true).</summary>
        public bool HasSeen(string material) => material != null && seen.Contains(material);

        /// <summary>일차 시작 값으로 하루를 연다. 금화·양념이 null이면 새 게임의 시작 값.</summary>
        /// <param name="yesterdayIncome">스냅샷의 어제 번 금화. 없으면 null.</param>
        /// <param name="seenMaterials">스냅샷의 얻은 적 있는 재료. null이면 시작 재고에서 1개 이상 가진 재료로 본다.</param>
        /// <param name="seats">스냅샷의 가진 좌석 수. null이면 시작 좌석 수.</param>
        /// <param name="props">스냅샷의 가진 소품 id. null이면 없음.</param>
        public void BeginDay(int? gold, IEnumerable<MaterialCount> spices, IEnumerable<MaterialCount> startMaterials, int? yesterdayIncome = null,
            IEnumerable<string> seenMaterials = null, int? seats = null, IEnumerable<string> props = null)
        {
            Seats = new SeatUpgrades(SeatRules, seats, props);
            DayStartGold = gold ?? Rules.StartGold;
            DayStartSpices = new List<MaterialCount>(spices ?? StartSpices());
            wallet = new Wallet(DayStartGold);
            Spices = new MaterialStock(DayStartSpices);
            Materials = new MaterialStock(startMaterials);
            TodayIncome = 0;
            TodaySpent = 0;
            YesterdayIncome = yesterdayIncome;
            // 비우지 않고 새 목록을 만든다. 넘어온 기록이 이전 SeenMaterials 자체여도 잃지 않는다.
            seen = new List<string>();
            if (seenMaterials != null)
                foreach (var id in seenMaterials) See(id);
            foreach (var held in Materials.All())
                if (held.Count > 0) See(held.Id);
            DayStartSeenMaterials = seen.ToArray();
            Materials.Added += See;
        }

        // 처음 얻은 재료만 기록 끝에 붙인다. 지우는 경로는 없다.
        private void See(string material)
        {
            if (!string.IsNullOrEmpty(material) && !seen.Contains(material))
                seen.Add(material);
        }

        /// <summary>수동 저장을 불러올 때 누른 시점의 금화·양념·그날 수입·그날 쓴 금화로 바꾼다. 하루를 열기 전이거나 값이 잘못됐으면 false.</summary>
        public bool Restore(int gold, IEnumerable<MaterialCount> spices, int income = 0, int spent = 0)
        {
            if (wallet == null || gold < 0 || income < 0 || spent < 0)
                return false;
            try { Spices = new MaterialStock(spices); }
            catch (ArgumentException) { return false; }
            wallet = new Wallet(gold);
            TodayIncome = income;
            TodaySpent = spent;
            return true;
        }

        /// <summary>수동 저장을 불러올 때 누른 시점의 좌석 수·소품으로 바꾼다. 금화를 내지 않는다. 하루를 열기 전이거나 좌석 수가 없으면 아무것도 하지 않는다.
        /// 식당 외형 갱신은 호출자(GameManager)가 한다.</summary>
        public void RestoreSeats(int? seats, IEnumerable<string> props)
        {
            if (Seats != null && seats != null)
                Seats = new SeatUpgrades(SeatRules, seats, props);
        }

        /// <summary>그 양념의 보유 수.</summary>
        public int SpiceCount(string id) => Spices?.Count(id) ?? 0;

        /// <summary>시장 구매 요청. 준비 단계가 아니면 시장 닫힘이고 아무것도 바꾸지 않는다.</summary>
        public PurchaseOutcome Buy(IReadOnlyDictionary<string, int> cart)
        {
            if (wallet == null || MarketOpen?.Invoke() != true)
                return new PurchaseOutcome(PurchaseResult.MarketClosed, Gold, Spices?.All() ?? new List<MaterialCount>());
            int before = wallet.Gold;
            var outcome = Market.TryBuy(Rules, wallet, Spices, cart);
            // 합계는 Market이 정한다. 여기서는 실제로 빠진 금화만 센다(거절이면 0).
            TodaySpent = checked(TodaySpent + before - wallet.Gold);
            return outcome;
        }

        /// <summary>시설 구매 대금(화구 등). 준비 단계가 아니면 시장 닫힘, 모자라면 금화 부족이고 아무것도 바꾸지 않는다.</summary>
        public PurchaseResult Spend(int gold)
        {
            if (wallet == null || MarketOpen?.Invoke() != true)
                return PurchaseResult.MarketClosed;
            if (gold <= 0)
                return PurchaseResult.InvalidCount;
            if (!wallet.TrySpend(gold))
                return PurchaseResult.NotEnoughGold;
            TodaySpent = checked(TodaySpent + gold);
            return PurchaseResult.Purchased;
        }

        /// <summary>다음 좌석을 산다. 다 가졌으면 팔지 않음, 그 밖의 거절은 Spend의 결과(시장 닫힘·금화 부족)이고 아무것도 바꾸지 않는다.</summary>
        public PurchaseResult TryBuySeat()
        {
            if (Seats == null)
                return PurchaseResult.MarketClosed;
            if (!(Seats.NextSeatPrice is int price))
                return PurchaseResult.NotForSale;
            var result = Spend(price);
            if (result == PurchaseResult.Purchased)
                Seats.AddSeat();
            return result;
        }

        /// <summary>자리 소품을 산다. 모르는·가진·💡 자리를 아직 안 가진 소품은 팔지 않음, 그 밖의 거절은 Spend의 결과이고 아무것도 바꾸지 않는다.</summary>
        public PurchaseResult TryBuyProp(string id)
        {
            if (Seats == null)
                return PurchaseResult.MarketClosed;
            if (!(Seats.PropPrice(id) is int price))
                return PurchaseResult.NotForSale;
            var result = Spend(price);
            if (result == PurchaseResult.Purchased)
                Seats.AddProp(id);
            return result;
        }

        /// <summary>서빙 대금을 더하고 그날 수입에 센다. 하루를 열기 전이거나 음수면 false.</summary>
        public bool Earn(int gold)
        {
            if (wallet == null || !wallet.Earn(gold))
                return false;
            TodayIncome = checked(TodayIncome + gold);
            if (gold > 0)
                GoldEarned?.Invoke(gold);
            return true;
        }

        /// <summary>금화를 실제로 벌었을 때 한 번 알린다(효과음). 불러오기 복원(Restore)은 알리지 않는다.</summary>
        public event Action<int> GoldEarned;

        private IEnumerable<MaterialCount> StartSpices()
        {
            foreach (var spice in Rules.Spices)
                if (spice.startStock > 0)
                    yield return new MaterialCount(spice.id, spice.startStock);
        }
    }
}
