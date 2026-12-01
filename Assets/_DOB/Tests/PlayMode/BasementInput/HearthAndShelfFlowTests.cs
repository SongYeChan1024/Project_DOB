#if UNITY_EDITOR
// hearth-upgrade·spice-shelf·save-schema-12 명세: 준비 단계에 화덕 개량(💡 80·160)·양념 선반(💡 150)을 사고, 저장·이어하기·마감 뒤에도 남는다.
// 화덕 1단계와 양념 두 칸은 요리 화면 미리보기와 서빙 판정에 같은 값으로 들어가고, 조리 중 수동 저장을 불러와도 같은 보호 칸·대금이 나온다.
// 의사코드: 상점 카드는 아직 잠겨 있으므로(홍준우 인계) 화면이 부를 GameManager.TryBuyHearth·TryBuyShelf를 직접 부르고,
//           두 칸 조리는 요리 화면 계약(IKitchenOrders)의 양념 목록 멤버로 요청한다. 저장은 실제 Title → 이어하기 경로로 연다.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using DOB.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        [UnityTest]
        public IEnumerator TheHearthAndShelfAreBoughtInPreparationAndSurviveAManualSave()
        {
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 400, Garlic(1));
            yield return ContinueToPreparation(2);
            var game = BasementComposition.Current.Game;
            var economy = Object.FindAnyObjectByType<EconomyManager>();
            Assert.That((game.HearthLevel, game.NextHearthPrice, game.SpiceSlots, game.ShelfPrice), Is.EqualTo((0, (int?)80, 1, (int?)150)), "새 저장은 0단계·한 칸");
            Assert.That((game.TryBuyHearth(), game.TryBuyShelf()), Is.EqualTo((PurchaseResult.MarketClosed, PurchaseResult.MarketClosed)), "아침 보고 중");

            yield return ConfirmMorningReport();
            Assert.That(game.TryBuyHearth(), Is.EqualTo(PurchaseResult.Purchased));
            Assert.That((economy.Gold, game.HearthLevel, game.NextHearthPrice), Is.EqualTo((320, 1, (int?)160)));
            Assert.That(game.TryBuyShelf(), Is.EqualTo(PurchaseResult.Purchased));
            Assert.That((economy.Gold, game.SpiceSlots, game.ShelfPrice), Is.EqualTo((170, 2, (int?)null)));
            Assert.That(game.TryBuyShelf(), Is.EqualTo(PurchaseResult.NotForSale), "이미 가진 선반");
            Assert.That(game.TryBuyHearth(), Is.EqualTo(PurchaseResult.Purchased));
            Assert.That((economy.Gold, game.HearthLevel, game.NextHearthPrice), Is.EqualTo((10, 2, (int?)null)));
            Assert.That(game.TryBuyHearth(), Is.EqualTo(PurchaseResult.NotForSale), "최대 단계");
            Assert.That(economy.Gold, Is.EqualTo(10), "거절은 금화를 바꾸지 않는다");

            game.SaveManual();
            yield return ContinueToPreparation(2);
            game = BasementComposition.Current.Game;
            Assert.That((game.Phase, Object.FindAnyObjectByType<EconomyManager>().Gold, game.HearthLevel, game.SpiceSlots),
                Is.EqualTo((DayPhase.Preparation, 10, 2, 2)), "수동 저장 왕복");
        }

        // 연속 두 번 요청은 한 번만, 금화 부족·영업 중에는 그대로, 저장하지 않고 일차 시작 저장을 불러오면 구매 전 상태다.
        [UnityTest]
        public IEnumerator ARepeatedHearthRequestBuysOnceAndTheDayStartSaveIsBeforeThePurchase()
        {
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 100, Garlic(1));
            yield return ContinueToPreparation(2);
            var game = BasementComposition.Current.Game;
            var economy = Object.FindAnyObjectByType<EconomyManager>();
            yield return ConfirmMorningReport();
            Assert.That((game.TryBuyHearth(), game.TryBuyHearth()), Is.EqualTo((PurchaseResult.Purchased, PurchaseResult.NotEnoughGold)));
            Assert.That(game.TryBuyShelf(), Is.EqualTo(PurchaseResult.NotEnoughGold));
            Assert.That((economy.Gold, game.HearthLevel, game.SpiceSlots), Is.EqualTo((20, 1, 1)));
            yield return OpenDoorAndStartService();
            Assert.That((game.TryBuyHearth(), game.TryBuyShelf()), Is.EqualTo((PurchaseResult.MarketClosed, PurchaseResult.MarketClosed)), "영업 중");
            Assert.That((economy.Gold, game.HearthLevel), Is.EqualTo((20, 1)));

            yield return ContinueToPreparation(2);
            game = BasementComposition.Current.Game;
            Assert.That((Object.FindAnyObjectByType<EconomyManager>().Gold, game.HearthLevel, game.SpiceSlots), Is.EqualTo((100, 0, 1)), "구매 전 일차 시작");
        }

        // 마감한 날의 화덕·선반은 다음 일차와 그 자동 저장에 그대로 남는다.
        [UnityTest]
        public IEnumerator TheHearthAndShelfBoughtBeforeClosingCarryIntoTheNextDay()
        {
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 300, Garlic(1));
            yield return ContinueToPreparation(2);
            var game = BasementComposition.Current.Game;
            yield return ConfirmMorningReport();
            Assert.That((game.TryBuyHearth(), game.TryBuyShelf()), Is.EqualTo((PurchaseResult.Purchased, PurchaseResult.Purchased)));
            yield return OpenDoorAndStartService();
            yield return ServeTheOnlyGuestAndSettle();
            yield return Until(() => ReadyDay(3), "다음 일차");
            Assert.That((BasementComposition.Current.Game.HearthLevel, BasementComposition.Current.Game.SpiceSlots), Is.EqualTo((1, 2)), "마감 뒤 다음 일차");
            yield return ContinueToPreparation(3);
            Assert.That((BasementComposition.Current.Game.HearthLevel, BasementComposition.Current.Game.SpiceSlots), Is.EqualTo((1, 2)), "다음 일차 자동 저장 이어하기");
        }

        // 화덕 1단계 + 마늘·소금 두 칸 구운 빵: 활력 1 + 화덕 1 + 소금 1 = 3, 감각 1, 해독 1. 미리보기 = 판정이고,
        // 조리 중 수동 저장을 불러와 서빙해도 같은 보호 칸·대금이다. 한 칸 멤버는 목록 하나와 같고, 칸을 넘기면 거절이다.
        [UnityTest]
        public IEnumerator TwoSpicesAndTheHearthMatchInPreviewJudgeAndAManualSave()
        {
            TestGuestRoster.Use(guests: 1, queue: 1);
            var spices = new[] { new MaterialCount("garlic", 2), new MaterialCount("salt", 2) };
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 300, spices, wordOfMouthBonus: 1);
            yield return ContinueToPreparation(2);
            var game = BasementComposition.Current.Game;
            yield return ConfirmMorningReport();
            Assert.That((game.TryBuyHearth(), game.TryBuyShelf()), Is.EqualTo((PurchaseResult.Purchased, PurchaseResult.Purchased)));
            yield return OpenDoorAndStartService();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "손님 입장");
            var guest = s.Guests.Agents[0];
            yield return GreetAndSeat(s, guest, 0);
            Place(s.Player, s.Layout.Kitchen.position);
            yield return Retry(s.Service.TryInteract, "주방 E");
            var orders = UIManager.KitchenOrders;
            Assert.That(orders.SpiceSlots, Is.EqualTo(2));
            var both = new[] { "garlic", "salt" };
            var preview = orders.Preview(guest.VisitId, BreadFlour(), both, null);
            int poison = RiskAxes.All.ToList().IndexOf(RiskAxes.AxisOfEffect("해독"));
            int vigor = RiskAxes.All.ToList().IndexOf(RiskAxes.AxisOfEffect("활력"));
            int sense = RiskAxes.All.ToList().IndexOf(RiskAxes.AxisOfEffect("감각"));
            Assert.That((preview.Check, preview.Protections[vigor], preview.Protections[sense], preview.Protections[poison]),
                Is.EqualTo((CookStartResult.Started, 3, 1, 1)));
            var market = MarketRules.Load();
            string guestId = s.Guests.Roster.Find(guest.VisitId).GuestId;
            int taste = s.Guests.FlavorScoreFor(market, guestId, "구운 빵", new[] { "마늘", "소금" });
            Assert.That((preview.Taste, preview.Price), Is.EqualTo((taste, PriceJudge.Payment(market, 8, taste, 2))), "두 양념의 맛과 대금 +2");
            Assert.That(orders.Preview(guest.VisitId, BreadFlour(), "garlic", null).Protections,
                Is.EqualTo(orders.Preview(guest.VisitId, BreadFlour(), new[] { "garlic" }, null).Protections), "한 칸 멤버 = 목록 하나");
            Assert.That(orders.TryStartCooking(guest.VisitId, BreadFlour(), new[] { "garlic", "salt", "garlic" }, null), Is.EqualTo(CookStartResult.TooManySpices));
            Assert.That((orders.StockOf("garlic"), orders.StockOf("salt")), Is.EqualTo((2, 2)), "거절은 재고를 바꾸지 않는다");
            Assert.That(orders.TryStartCooking(guest.VisitId, BreadFlour(), both, null), Is.EqualTo(CookStartResult.Started));
            Assert.That((orders.StockOf("garlic"), orders.StockOf("salt")), Is.EqualTo((1, 1)));
            UIManager.CloseKitchen();

            game.SaveManual();
            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(2) && FindScene().Kitchen.Orders.Count > 0, "수동 저장의 영업 진행 복원");
            s = FindScene();
            Assert.That(s.Kitchen.Orders.Single().Spices, Is.EqualTo(both), "주문의 양념 목록");
            var economy = Object.FindAnyObjectByType<EconomyManager>();
            int goldBefore = economy.Gold;
            var served = new List<FirstGuestKitchen.ServedMeal>();
            void Record(FirstGuestKitchen.ServedMeal meal) => served.Add(meal);
            s.Kitchen.Served += Record;
            try
            {
                Place(s.Player, s.Layout.Kitchen.position);
                yield return Until(() => s.Service.MealGuidance().Contains("접시 들기"), "조리 완료");
                Assert.That(s.Service.TryInteract(), Is.True, "접시 들기");
                Place(s.Player, s.Service.SeatOf(guest.VisitId).position);
                Assert.That(s.Service.TryInteract(), Is.True, "서빙");
            }
            finally
            {
                s.Kitchen.Served -= Record;
            }
            var meal = served.Single();
            Assert.That(meal.Protections, Is.EqualTo(preview.Protections), "불러와 서빙해도 미리보기와 같은 보호 칸");
            Assert.That(economy.Gold - goldBefore, Is.EqualTo(preview.Price), "같은 대금");
            Assert.That(meal.UsedSeasoning, Is.True);
            Assert.That(meal.Seasonings, Is.EqualTo(new[] { "마늘", "소금" }), "방명록·입맛 채점에 넘기는 양념 이름");
        }
    }
}
#endif
