// 스키마 11 기록(이슈 #82 PR 3a)과 스키마 15 그날 쓴 금화(daily-spending-total)를 소유하는 Manager의 단위 검증.
// 의사코드: 씬 없이 Manager 컴포넌트 하나를 빈 오브젝트에 붙여 하루를 열고, 명세 시나리오의 요청을 직접 넣은 뒤 읽기 값을 확인한다.
using System.Collections.Generic;
using System.Linq;
using DOB.Manager;
using DOB.Systems;
using NUnit.Framework;
using UnityEngine;

namespace DOB.Tests
{
    public sealed class SaveRecordsManagerTests
    {
        private GameObject host;

        [SetUp]
        public void SetUp() => host = new GameObject("SaveRecordsManagerTest");

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(host);

        // daily-income 명세: 그날 수입은 서빙 대금(Earn)만 센다. 구매는 빼지 않고 불러오기 복원은 수입이 아니다. 어제 번 금화는 없음과 0을 구분한다.
        [Test]
        public void TodayIncomeCountsOnlyServingAndYesterdayIncomeKeepsNoneApartFromZero()
        {
            var economy = host.AddComponent<EconomyManager>();
            economy.MarketOpen = () => true;
            economy.BeginDay(null, null, null);
            Assert.That((economy.TodayIncome, economy.YesterdayIncome), Is.EqualTo((0, (int?)null)), "새 게임 1일차는 어제 번 금화 없음");
            Assert.That(economy.Buy(new Dictionary<string, int> { ["salt"] = 1 }).Result, Is.EqualTo(PurchaseResult.Purchased), "준비 단계에 양념을 산다");
            Assert.That(economy.Spend(1), Is.EqualTo(PurchaseResult.Purchased));
            Assert.That(economy.TodayIncome, Is.EqualTo(0), "구매로 쓴 금화는 빼지 않는다");
            economy.Earn(10);
            economy.Earn(12);
            Assert.That(economy.Earn(-1), Is.False);
            Assert.That(economy.TodayIncome, Is.EqualTo(22), "두 번 서빙한 합");

            int earnedEvents = 0;
            economy.GoldEarned += _ => earnedEvents++;
            Assert.That(economy.Restore(30, null, 10), Is.True);
            Assert.That((economy.TodayIncome, earnedEvents), Is.EqualTo((10, 0)), "불러오기 복원은 수입으로 세지 않고 저장 시점 값에서 잇는다");
            economy.Earn(12);
            Assert.That(economy.TodayIncome, Is.EqualTo(22), "불러와 이어 번 합");
            Assert.That(economy.Restore(30, null, -1), Is.False);

            economy.BeginDay(50, null, null, 22);
            Assert.That((economy.TodayIncome, economy.YesterdayIncome), Is.EqualTo((0, (int?)22)), "다음 날 아침");
            economy.BeginDay(50, null, null, 0);
            Assert.That(economy.YesterdayIncome, Is.EqualTo(0), "서빙 없는 날은 0(없음과 다르다)");
        }

        // daily-spending-total 명세: 오늘 쓴 금화는 실제로 나간 구매(시장 양념·좌석·소품)만 센다. 거절은 그대로, 수입과 따로,
        // 불러오기 복원은 저장한 값에서 잇고 음수는 거절, 다음 날 0. 가격은 기준 에셋에서 읽고 금화 변화와 지출이 같은지 본다.
        // 화구·화덕·양념 선반은 KitchenManager가 같은 Spend를 부르므로 이어하기 흐름(DailySpendingFlowTests)에서 본다.
        [Test]
        public void TodaySpentCountsOnlyGoldThatLeftByPurchases()
        {
            var economy = host.AddComponent<EconomyManager>();
            bool open = true;
            economy.MarketOpen = () => open;
            economy.BeginDay(500, null, null);
            Assert.That(economy.TodaySpent, Is.EqualTo(0), "하루를 열 때");

            Assert.That(economy.Buy(new Dictionary<string, int> { ["salt"] = 2, ["carrot"] = 1 }).Result, Is.EqualTo(PurchaseResult.Purchased));
            int market = 500 - economy.Gold;
            Assert.That(market, Is.GreaterThan(0));
            Assert.That(economy.TodaySpent, Is.EqualTo(market), "시장 구매는 빠진 금화만큼");

            int seat = economy.NextSeatPrice.Value;
            Assert.That(economy.TryBuySeat(), Is.EqualTo(PurchaseResult.Purchased));
            var prop = economy.PropOffers.First(o => o.ForSale);
            Assert.That(economy.TryBuyProp(prop.Id), Is.EqualTo(PurchaseResult.Purchased));
            int spent = market + seat + prop.Price;
            Assert.That((economy.TodaySpent, economy.Gold), Is.EqualTo((spent, 500 - spent)), "좌석·소품 대금의 합");

            var refused = new (string name, System.Func<PurchaseResult> buy, PurchaseResult expected)[]
            {
                ("잘못된 수량", () => economy.Buy(new Dictionary<string, int> { ["salt"] = 0 }).Result, PurchaseResult.InvalidCount),
                ("팔지 않는 시장 품목", () => economy.Buy(new Dictionary<string, int> { ["밀가루"] = 1 }).Result, PurchaseResult.NotForSale),
                ("팔지 않는 소품", () => economy.TryBuyProp("NoSuchProp"), PurchaseResult.NotForSale),
                ("잘못된 대금", () => economy.Spend(0), PurchaseResult.InvalidCount),
                ("시장 금화 부족", () => economy.Buy(new Dictionary<string, int> { ["salt"] = 9999 }).Result, PurchaseResult.NotEnoughGold),
                ("시설 금화 부족", () => economy.Spend(economy.Gold + 1), PurchaseResult.NotEnoughGold),
            };
            foreach (var (name, buy, expected) in refused)
            {
                Assert.That(buy(), Is.EqualTo(expected), name);
                Assert.That((economy.TodaySpent, economy.Gold), Is.EqualTo((spent, 500 - spent)), name + " 거절은 그대로");
            }
            open = false;
            Assert.That(economy.Buy(new Dictionary<string, int> { ["salt"] = 1 }).Result, Is.EqualTo(PurchaseResult.MarketClosed));
            Assert.That(economy.Spend(1), Is.EqualTo(PurchaseResult.MarketClosed));
            Assert.That((economy.TodaySpent, economy.Gold), Is.EqualTo((spent, 500 - spent)), "시장 닫힘은 그대로");

            Assert.That(economy.Earn(20), Is.True);
            Assert.That((economy.TodaySpent, economy.TodayIncome), Is.EqualTo((spent, 20)), "수입과 따로 센다");

            Assert.That(economy.Restore(100, null, 20, 10), Is.True);
            Assert.That((economy.TodaySpent, economy.Gold), Is.EqualTo((10, 100)), "불러오기 복원은 저장한 값이고 지출로 세지 않는다");
            open = true;
            Assert.That(economy.Spend(5), Is.EqualTo(PurchaseResult.Purchased));
            Assert.That(economy.TodaySpent, Is.EqualTo(15), "불러온 뒤 이어 센다");
            Assert.That(economy.Restore(100, null, 20, -1), Is.False);
            Assert.That((economy.TodaySpent, economy.Gold), Is.EqualTo((15, 95)), "음수 지출 복원은 거절하고 아무것도 바꾸지 않는다");

            economy.BeginDay(economy.Gold, null, null, economy.TodayIncome);
            Assert.That(economy.TodaySpent, Is.EqualTo(0), "다음 날은 0");
        }

        // seen-materials 명세: 처음 얻으면 기록하고 다 써도 지우지 않는다. 기록이 없는 저장(스키마 ≤10)은 가진 재료만 기록으로 본다.
        [Test]
        public void SeenMaterialsAreRecordedOnFirstGainAndNeverRemoved()
        {
            var economy = host.AddComponent<EconomyManager>();
            economy.BeginDay(50, null, new[] { new MaterialCount("숲버섯", 1), new MaterialCount("빈칸", 0) });
            CollectionAssert.AreEqual(new[] { "숲버섯" }, economy.DayStartSeenMaterials, "기록이 없으면 1개 이상 가진 재료");

            Assert.That(economy.Materials.TryAdd("들풀", 2), Is.True);
            Assert.That(economy.Materials.TryAdd("들풀", 1), Is.True);
            Assert.That(economy.Materials.TryConsume("들풀", 3), Is.True);
            CollectionAssert.AreEqual(new[] { "숲버섯", "들풀" }, economy.SeenMaterials, "처음 얻은 순서, 한 번만, 다 써도 유지");
            Assert.That((economy.HasSeen("들풀"), economy.HasSeen("빈칸")), Is.EqualTo((true, false)));
            CollectionAssert.AreEqual(new[] { "숲버섯" }, economy.DayStartSeenMaterials, "일차 시작 기록은 그대로");

            economy.BeginDay(50, null, null, null, economy.SeenMaterials);
            CollectionAssert.AreEqual(new[] { "숲버섯", "들풀" }, economy.DayStartSeenMaterials, "다음 날 아침으로 넘어간 기록");
        }
    }
}
