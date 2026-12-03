#if UNITY_EDITOR
// seat-upgrades·seat-effects 명세 (이슈 #82 PR 3b): 준비 단계에 좌석·자리 소품을 사면 바로 식당에 보이고 손님을 앉힐 수 있으며,
// 저장·이어하기 뒤에도 남는다. 소품이 있는 자리에 앉은 손님은 그 효과의 보호 칸을 1 더 받고, 미리보기와 판정이 같다.
// (이기혁 2026-12-01) 소품은 업그레이드된 자리 한 세트라, 소품이 보이는 자리는 기본 가구(Furniture)를 숨긴다.
// 의사코드: 상점 카드는 아직 잠겨 있으므로(홍준우 인계) 화면이 부를 GameManager.TryBuySeat·TryBuyProp을 직접 부른다.
//           저장은 실제 Title → 이어하기 경로로 연다. 값은 SO_SeatUpgrades(시작 3석, 30·70·100금, 💡 소품 40금)를 따른다.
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
        private static Transform SeatGroup(int seat) =>
            Object.FindAnyObjectByType<RestaurantLayout>().gameObject.scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<Transform>(true)).First(t => t.name == "Dining").Find("Seat0" + seat);

        private static bool FurnitureShown(int seat) => SeatGroup(seat).Find("Furniture").gameObject.activeSelf;

        // 그 자리에서 보이는 소품 이름(EffectProp_ 뒤). 없으면 빈 목록.
        private static string[] PropsShown(int seat) => SeatGroup(seat).Cast<Transform>()
            .Where(c => c.name.StartsWith("EffectProp_") && c.gameObject.activeSelf).Select(c => c.name.Substring("EffectProp_".Length)).ToArray();

        private IEnumerator ContinueToPreparation(int day)
        {
            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(day), $"이어하기로 {day}일차 진입");
        }

        [UnityTest]
        public IEnumerator SeatsAndPropsAreBoughtInPreparationShowAtOnceAndSurviveAManualSave()
        {
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 150, Garlic(1));
            yield return ContinueToPreparation(2);
            var game = BasementComposition.Current.Game;
            var economy = Object.FindAnyObjectByType<EconomyManager>();
            var layout = Object.FindAnyObjectByType<RestaurantLayout>();
            Assert.That((economy.OwnedSeats, economy.MaxSeats, economy.NextSeatPrice, layout.SeatCount, layout.TotalSeats),
                Is.EqualTo((3, 6, (int?)30, 3, 6)), "시작 3석, 기준점은 여섯");
            Assert.That(FurnitureShown(4), Is.False);
            Assert.That(game.TryBuySeat(), Is.EqualTo(PurchaseResult.MarketClosed), "아침 보고 중");
            Assert.That(game.TryBuyProp("HerbPot"), Is.EqualTo(PurchaseResult.MarketClosed), "아침 보고 중");

            yield return ConfirmMorningReport();
            Assert.That(game.TryBuyProp("Stove"), Is.EqualTo(PurchaseResult.NotForSale), "💡 아직 없는 4번 자리의 난로");
            Assert.That(economy.Gold, Is.EqualTo(150));

            Assert.That(game.TryBuySeat(), Is.EqualTo(PurchaseResult.Purchased));
            Assert.That((economy.Gold, economy.OwnedSeats, layout.SeatCount), Is.EqualTo((120, 4, 4)));
            Assert.That(FurnitureShown(4) && layout.GetSeat(3), Is.True, "4번 자리가 바로 보이고 열린다");
            Assert.That(FurnitureShown(5), Is.False);

            Assert.That(game.TryBuyProp("Curtain"), Is.EqualTo(PurchaseResult.Purchased));
            Assert.That(economy.Gold, Is.EqualTo(80));
            Assert.That(Enumerable.Range(1, 6).Select(PropsShown), Is.EqualTo(new[] { new[] { "Curtain" }, new string[0], new string[0], new string[0], new string[0], new string[0] }),
                "1번 커튼만 보인다");
            Assert.That(game.TryBuyProp("Curtain"), Is.EqualTo(PurchaseResult.NotForSale), "가진 소품");
            Assert.That(game.TryBuyProp("Ghost"), Is.EqualTo(PurchaseResult.NotForSale), "기준표에 없는 소품");
            Assert.That(economy.Gold, Is.EqualTo(80), "거절은 금화를 바꾸지 않는다");

            Assert.That(game.TryBuySeat(), Is.EqualTo(PurchaseResult.Purchased), "5번 70금");
            Assert.That(game.TryBuySeat(), Is.EqualTo(PurchaseResult.NotEnoughGold), "6번 100금");
            Assert.That((economy.Gold, economy.OwnedSeats), Is.EqualTo((10, 5)));
            var offer = economy.PropOffers.Single(o => o.Id == "Sofa");
            Assert.That((offer.Seat, offer.Effect, offer.Price, offer.Owned, offer.ForSale), Is.EqualTo((5, "활력", 40, false, true)), "화면이 읽을 소품 정보");

            game.SaveManual();
            yield return ContinueToPreparation(2);
            game = BasementComposition.Current.Game;
            economy = Object.FindAnyObjectByType<EconomyManager>();
            layout = Object.FindAnyObjectByType<RestaurantLayout>();
            Assert.That((game.Phase, economy.Gold, economy.OwnedSeats, layout.SeatCount), Is.EqualTo((DayPhase.Preparation, 10, 5, 5)), "수동 저장 왕복");
            Assert.That(economy.OwnedProps, Is.EqualTo(new[] { "Curtain" }));
            // 1번은 커튼 업그레이드 자리가 기본 가구를 대신한다.
            Assert.That(Enumerable.Range(1, 6).Select(FurnitureShown), Is.EqualTo(new[] { false, true, true, true, true, false }));
            Assert.That(PropsShown(1), Is.EqualTo(new[] { "Curtain" }));
        }

        // 화면 연결 (홍준우 2026-11-30, PR 3b 인계): 가게 개량 「좌석 늘리기」 카드와 「자리 소품」 탭 카드로 실제로 사고,
        // 아직 없는 좌석의 소품은 「좌석을 늘리면 열려요」로 잠기며, 문패 「좌석」 칸은 가진 좌석 수를 보인다.
        [UnityTest]
        public IEnumerator TheShopCardsBuySeatsAndPropsAndTheDoorSignCountsSeats()
        {
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 150, Garlic(1));
            yield return ContinueToPreparation(2);
            yield return ConfirmMorningReport();
            var economy = Object.FindAnyObjectByType<EconomyManager>();
            var shop = Object.FindObjectsByType<PrepScreensView>(FindObjectsInactive.Include).Single(v => v.Has(PrepScreen.SeatProps));
            UnityEngine.UI.Button Buy(string panel, int card) => shop.transform.Find($"Content/Shop/{panel}/Card_{card}/BuyButton").GetComponent<UnityEngine.UI.Button>();
            TMPro.TMP_Text Text(string panel, int card, string part) => shop.transform.Find($"Content/Shop/{panel}/Card_{card}/{part}").GetComponent<TMPro.TMP_Text>();

            Assert.That(UIManager.OpenPrepScreen(PrepScreen.Upgrade), Is.True);
            Assert.That(Buy("Upgrade", 2).interactable, Is.True, "좌석 늘리기 카드가 열려 있다");
            Buy("Upgrade", 2).onClick.Invoke();
            Assert.That((economy.OwnedSeats, economy.Gold), Is.EqualTo((4, 120)), "카드로 4번 좌석 30금");
            Assert.That(Text("Upgrade", 2, "Detail").text, Is.EqualTo("4석 → 5석"));

            shop.transform.Find("Content/Shop/SeatPropsTab").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            Assert.That(shop.Current, Is.EqualTo(PrepScreen.SeatProps), "자리 소품 탭");
            Assert.That(Text("SeatProps", 2, "Name").text, Is.EqualTo("약초 화분"));
            Buy("SeatProps", 2).onClick.Invoke();
            Assert.That((economy.OwnedProps.Contains("HerbPot"), economy.Gold), Is.EqualTo((true, 80)), "카드로 약초 화분 40금");
            Assert.That(PropsShown(2), Is.EqualTo(new[] { "HerbPot" }), "산 소품이 식당 2번 자리에 보인다");
            Assert.That(shop.transform.Find("Content/Shop/SeatProps/Card_2/BuyButton/Label").GetComponent<TMPro.TMP_Text>().text, Is.EqualTo("놓음"));
            Assert.That((Text("SeatProps", 5, "Lack").gameObject.activeSelf, Text("SeatProps", 5, "Lack").text), Is.EqualTo((true, "좌석을 늘리면 열려요")),
                "5번 좌석이 없으면 소파는 잠김");
            UIManager.ClosePrepScreen();
            yield return null;

            Assert.That(UIManager.OpenPrepScreen(PrepScreen.DoorSign), Is.True);
            var doorSign = Object.FindObjectsByType<PrepScreensView>(FindObjectsInactive.Include).Single(v => v.Has(PrepScreen.DoorSign));
            Assert.That(doorSign.GetComponentsInChildren<TMPro.TMP_Text>().Select(t => t.text), Has.Member("4석"), "문패 좌석 칸 = 가진 좌석 수");
            // 영업 전에는 명단이 없지만 문패는 그날 올 인원을 미리 센다 (#101: 2일차 「0명」)
            var guests = Object.FindAnyObjectByType<GuestManager>();
            Assert.That(guests.ExpectedGuests, Is.GreaterThan(0), "입소문이 0이어도 최소 인원");
            Assert.That(doorSign.GetComponentsInChildren<TMPro.TMP_Text>().Select(t => t.text), Has.Member($"{guests.ExpectedGuests}명"), "문패 오늘 손님");
            UIManager.ClosePrepScreen();
            yield return OpenDoorAndStartService();
            yield return Until(() => guests.Roster != null, "영업 명단이 열림");
            Assert.That(guests.TodaysGuests.Count, Is.EqualTo(guests.ExpectedGuests), "영업을 열면 미리 센 인원만큼 명단");
        }

        // 데모 검수 2·3 (2026-12-03): 금화가 넉넉해도 화덕 · 양념 선반은 금화 부족이 아니라 데모 잠금 안내를 보이고,
        // 자리 소품 여섯 장은 식당 소품과 같은 그림(T_UI_Prop{id})을 제작용 점선 · 「소품 그림」 문구 없이 보인다.
        [UnityTest]
        public IEnumerator TheShopShowsDemoLocksAndRealPropPicturesWithoutPlaceholders()
        {
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 600, Garlic(1));
            yield return ContinueToPreparation(2);
            yield return ConfirmMorningReport();
            var shop = Object.FindObjectsByType<PrepScreensView>(FindObjectsInactive.Include).Single(v => v.Has(PrepScreen.SeatProps));
            Transform Card(string panel, int card) => shop.transform.Find($"Content/Shop/{panel}/Card_{card}");
            TMPro.TMP_Text Lack(string panel, int card) => Card(panel, card).Find("Lack").GetComponent<TMPro.TMP_Text>();
            bool CanBuy(string panel, int card) => Card(panel, card).Find("BuyButton").GetComponent<UnityEngine.UI.Button>().interactable;

            Assert.That(UIManager.OpenPrepScreen(PrepScreen.Upgrade), Is.True);
            Assert.That(Enumerable.Range(1, 4).Select(i => CanBuy("Upgrade", i)), Is.EqualTo(new[] { true, true, false, false }), "화구 · 좌석만 살 수 있다");
            Assert.That(Enumerable.Range(1, 2).Select(i => Lack("Upgrade", i).gameObject.activeSelf), Is.All.False, "살 수 있는 카드에는 안내가 없다");
            foreach (int i in new[] { 3, 4 })
                Assert.That((Lack("Upgrade", i).gameObject.activeSelf, Lack("Upgrade", i).text), Is.EqualTo((true, PrepScreenPresenter.DemoLocked)), $"개량 카드 {i}");

            shop.transform.Find("Content/Shop/SeatPropsTab").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            var props = SeatUpgradeRules.Load().Props.OrderBy(p => p.seat).ToArray();
            Assert.That(props.Length, Is.EqualTo(6));
            for (int i = 1; i <= props.Length; i++)
            {
                var picture = Card("SeatProps", i).Find("Picture").GetComponent<UnityEngine.UI.Image>();
                Assert.That((picture.enabled, picture.sprite ? picture.sprite.name : null), Is.EqualTo((true, "T_UI_Prop" + props[i - 1].id)), $"소품 카드 {i} 그림");
                Assert.That(Card("SeatProps", i).GetComponentsInChildren<TMPro.TMP_Text>().Select(t => t.text), Has.No.Member("소품 그림"), $"소품 카드 {i} 제작용 문구");
                Assert.That(Card("SeatProps", i).Find("PictureFrame").gameObject.activeSelf, Is.False, $"소품 카드 {i} 점선");
            }
            Assert.That(Enumerable.Range(1, 6).Select(i => CanBuy("SeatProps", i)), Is.EqualTo(new[] { true, true, true, false, false, false }), "가진 3석의 소품만 살 수 있다");
            Assert.That(Lack("SeatProps", 4).text, Is.EqualTo("좌석을 늘리면 열려요"));
            Card("SeatProps", 1).Find("BuyButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            Assert.That((Card("SeatProps", 1).Find("BuyButton/Label").GetComponent<TMPro.TMP_Text>().text, CanBuy("SeatProps", 1), Lack("SeatProps", 1).gameObject.activeSelf),
                Is.EqualTo(("놓음", false, false)), "산 소품 카드");
            Assert.That(Card("SeatProps", 1).Find("Picture").GetComponent<UnityEngine.UI.Image>().sprite.name, Is.EqualTo("T_UI_PropCurtain"), "산 뒤에도 그림 유지");
            Assert.That(PropsShown(1), Is.EqualTo(new[] { "Curtain" }), "카드 그림과 같은 소품이 식당 1번 자리에 놓인다");
            UIManager.ClosePrepScreen();
        }

        // 연속 두 번 요청은 한 번만, 영업 중에는 시장 닫힘, 저장하지 않고 일차 시작 저장을 불러오면 구매 전 상태다.
        [UnityTest]
        public IEnumerator ARepeatedSeatRequestBuysOnceAndTheDayStartSaveIsBeforeThePurchase()
        {
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 30, Garlic(1));
            yield return ContinueToPreparation(2);
            var game = BasementComposition.Current.Game;
            var economy = Object.FindAnyObjectByType<EconomyManager>();
            yield return ConfirmMorningReport();
            Assert.That((game.TryBuySeat(), game.TryBuySeat()), Is.EqualTo((PurchaseResult.Purchased, PurchaseResult.NotEnoughGold)));
            Assert.That((economy.Gold, economy.OwnedSeats), Is.EqualTo((0, 4)));
            yield return OpenDoorAndStartService();
            Assert.That(game.TryBuySeat(), Is.EqualTo(PurchaseResult.MarketClosed), "영업 중");
            Assert.That(game.TryBuyProp("Curtain"), Is.EqualTo(PurchaseResult.MarketClosed), "영업 중");

            yield return ContinueToPreparation(2);
            economy = Object.FindAnyObjectByType<EconomyManager>();
            Assert.That((economy.Gold, economy.OwnedSeats, Object.FindAnyObjectByType<RestaurantLayout>().SeatCount), Is.EqualTo((30, 3, 3)), "구매 전 일차 시작");
            Assert.That(FurnitureShown(4), Is.False);
        }

        // 범위 밖 좌석 수·모르는 소품 id가 든 저장은 보정해 연다. 6석이면 더 팔지 않고, 소파 자리는 의자를 숨긴다.
        [UnityTest]
        public IEnumerator ASaveWithTooManySeatsAndUnknownPropsOpensClampedWithAllSixAnchors()
        {
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 500, Garlic(1), seats: 99, props: new[] { "Sofa", "Ghost" });
            yield return ContinueToPreparation(2);
            var game = BasementComposition.Current.Game;
            var economy = Object.FindAnyObjectByType<EconomyManager>();
            var layout = Object.FindAnyObjectByType<RestaurantLayout>();
            Assert.That((economy.OwnedSeats, economy.NextSeatPrice, layout.SeatCount), Is.EqualTo((6, (int?)null, 6)));
            Assert.That(economy.OwnedProps, Is.EqualTo(new[] { "Sofa" }), "모르는 소품 id는 버린다");
            yield return ConfirmMorningReport();
            Assert.That(game.TryBuySeat(), Is.EqualTo(PurchaseResult.NotForSale), "6석");
            Assert.That(economy.Gold, Is.EqualTo(500));

            Assert.That(Enumerable.Range(1, 6).Select(FurnitureShown), Is.EqualTo(new[] { true, true, true, true, false, true }),
                "소파 자리는 기본 가구 대신 소파 업그레이드 자리를 보인다");
            Assert.That(PropsShown(5), Is.EqualTo(new[] { "Sofa" }));

            // 여섯 기준점은 LayoutAnchors의 자식이고 서로 다른 위치다(Dining 쪽 같은 이름과 섞이지 않는다).
            var anchors = Enumerable.Range(0, 6).Select(layout.GetSeat).ToArray();
            Assert.That(anchors.All(a => a && a.parent == layout.transform), Is.True);
            Assert.That(anchors.Select(a => a.position).Distinct().Count(), Is.EqualTo(6));
            // 기준 데이터의 소품 id마다 그 자리 묶음에 같은 이름의 외형이 있다.
            foreach (var prop in SeatUpgradeRules.Load().Props)
                Assert.That(SeatGroup(prop.seat).Find("EffectProp_" + prop.id), Is.Not.Null, prop.id);
        }

        // 3석 만석이면 빈자리가 없고 아직 사지 않은 4번 기준점 앞에서는 안내할 수 없다.
        [UnityTest]
        public IEnumerator WithThreeSeatsFullTheFourthAnchorCannotBeUsed()
        {
            TestGuestRoster.Use(guests: 4, queue: 4);
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 4 && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued), "네 손님 입장");
            for (int i = 0; i < 3; i++)
                yield return GreetAndSeat(s, s.Guests.Agents[i], i);
            Assert.That(s.Layout.HasFreeSeat(), Is.False, "3석 만석");
            var fourth = s.Layout.transform.Find("Seat04");
            Assert.That(s.Layout.GetSeat(3), Is.Null);
            Assert.That(s.Layout.FindNearbySeat(fourth.position, 1f), Is.EqualTo(-1), "4번 기준점 앞");
            Assert.That(s.Layout.TryAssign(3, s.Guests.Agents[3].VisitId), Is.False);
        }

        // 준비 단계에 네 번째 좌석을 사면 그날 영업에서 네 번째 손님을 4번 자리에 안내한다.
        [UnityTest]
        public IEnumerator AFourthSeatBoughtInPreparationSeatsTheFourthGuest()
        {
            TestGuestRoster.Use(guests: 4, queue: 4);
            // 2일차부터 새 손님 수는 입소문 인원이다(DailyRoster).
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 50, Garlic(1), wordOfMouthBonus: 4);
            yield return ContinueToPreparation(2);
            yield return ConfirmMorningReport();
            Assert.That(BasementComposition.Current.Game.TryBuySeat(), Is.EqualTo(PurchaseResult.Purchased));
            yield return OpenDoorAndStartService();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 4 && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued), "네 손님 입장");
            for (int i = 0; i < 4; i++)
                yield return GreetAndSeat(s, s.Guests.Agents[i], i);
            Assert.That(s.Guests.Agents[3].SeatIndex, Is.EqualTo(3), "4번 자리");
            Assert.That(s.Layout.HasFreeSeat(), Is.False);
        }

        // 마감한 날의 좌석·소품은 다음 일차와 그 자동 저장에 그대로 남는다.
        [UnityTest]
        public IEnumerator SeatsAndPropsBoughtBeforeClosingCarryIntoTheNextDay()
        {
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 200, Garlic(1));
            yield return ContinueToPreparation(2);
            var game = BasementComposition.Current.Game;
            yield return ConfirmMorningReport();
            Assert.That((game.TryBuySeat(), game.TryBuyProp("Stove")), Is.EqualTo((PurchaseResult.Purchased, PurchaseResult.Purchased)));
            yield return OpenDoorAndStartService();
            yield return ServeTheOnlyGuestAndSettle();
            yield return Until(() => ReadyDay(3), "다음 일차");
            void AssertCarried(string step)
            {
                var economy = Object.FindAnyObjectByType<EconomyManager>();
                Assert.That((economy.OwnedSeats, Object.FindAnyObjectByType<RestaurantLayout>().SeatCount), Is.EqualTo((4, 4)), step);
                Assert.That(economy.OwnedProps, Is.EqualTo(new[] { "Stove" }), step);
                Assert.That(!FurnitureShown(4) && PropsShown(4).SequenceEqual(new[] { "Stove" }), Is.True, step + " — 난로 업그레이드 자리가 기본 가구를 대신한다");
            }
            AssertCarried("마감 뒤 다음 일차");
            yield return ContinueToPreparation(3);
            AssertCarried("다음 일차 자동 저장 이어하기");
        }

        // 소품 자리 효과: 약초 화분(2번·해독)은 독 +1, 소품 없는 1번은 그대로, 소파(5번·활력)는 요리·양념·자리의 합. 미리보기 = 판정.
        // 서빙 순간의 보호 칸은 수동 저장 왕복과 다음 날 보고·그 자동 저장에서도 같다.
        [UnityTest]
        public IEnumerator ASeatPropAddsOneProtectionToItsGuestInPreviewJudgeSaveAndReport()
        {
            TestGuestRoster.Use(guests: 3, queue: 3);
            var spices = new[] { new MaterialCount("garlic", 2), new MaterialCount("salt", 2) };
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 50, spices, wordOfMouthBonus: 3, seats: 5, props: new[] { "HerbPot", "Sofa" });
            yield return ContinueToPreparation(2);
            yield return ConfirmMorningReport();
            yield return OpenDoorAndStartService();
            var s = FindScene();
            var served = new List<FirstGuestKitchen.ServedMeal>();
            void Record(FirstGuestKitchen.ServedMeal meal) => served.Add(meal);
            s.Kitchen.Served += Record;
            int poison = RiskAxes.All.ToList().IndexOf("독"), heat = RiskAxes.All.ToList().IndexOf("열"), vigor = RiskAxes.All.ToList().IndexOf("체력");
            var expected = new Dictionary<string, int[]>();
            try
            {
                yield return Until(() => s.Guests.Agents.Count == 3 && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued), "세 손님 입장");
                var plan = new[] { (seat: 1, spice: "garlic"), (seat: 0, spice: "garlic"), (seat: 4, spice: "salt") };
                for (int i = 0; i < plan.Length; i++)
                {
                    var guest = s.Guests.Agents[i];
                    yield return GreetAndSeat(s, guest, plan[i].seat);
                    Place(s.Player, s.Layout.Kitchen.position);
                    yield return Retry(s.Service.TryInteract, "주방 E");
                    var orders = UIManager.KitchenOrders;
                    Assert.That(orders.OrderId, Is.EqualTo(guest.VisitId));
                    var preview = orders.Preview(guest.VisitId, BreadFlour(), plan[i].spice, null);
                    Assert.That(orders.TryStartCooking(guest.VisitId, BreadFlour(), plan[i].spice, null), Is.EqualTo(CookStartResult.Started));
                    UIManager.CloseKitchen();
                    yield return Until(() => s.Service.MealGuidance().Contains("접시 들기"), "조리 완료");
                    Assert.That(s.Service.TryInteract(), Is.True, "접시 들기");
                    Place(s.Player, s.Service.SeatOf(guest.VisitId).position);
                    Assert.That(s.Service.TryInteract(), Is.True, "서빙");
                    var meal = served.Last();
                    Assert.That(meal.VisitId, Is.EqualTo(guest.VisitId));
                    Assert.That(preview.Protections, Is.EqualTo(meal.Protections), $"{plan[i].seat + 1}번 자리 미리보기 = 판정");
                    expected[guest.VisitId] = meal.Protections.ToArray();
                }
                var herb = expected[s.Guests.Agents[0].VisitId];
                var plain = expected[s.Guests.Agents[1].VisitId];
                var sofa = expected[s.Guests.Agents[2].VisitId];
                Assert.That((herb[poison], herb[heat]), Is.EqualTo((2, 0)), "구운 빵 + 마늘(해독 1) + 약초 화분 자리(해독 1), 열은 그대로");
                Assert.That(plain[poison], Is.EqualTo(1), "소품 없는 1번 자리");
                Assert.That(sofa[vigor], Is.EqualTo(3), "구운 빵(활력 1) + 소금(활력 1) + 소파 자리(활력 1)");
            }
            finally
            {
                s.Kitchen.Served -= Record;
            }

            // 방문별 축 보호 칸을 "방문:독,열,…" 문장으로 맞춘다(배열을 품은 튜플은 값으로 비교되지 않는다).
            string[] Recorded(IEnumerable<VisitResult> results) =>
                results.Where(r => expected.ContainsKey(r.VisitId)).OrderBy(r => r.VisitId).Select(r => r.VisitId + ":" + string.Join(",", r.Protections)).ToArray();
            var want = expected.OrderBy(e => e.Key).Select(e => e.Key + ":" + string.Join(",", e.Value)).ToArray();
            Assert.That(Recorded(Object.FindAnyObjectByType<SettlementManager>().TodayResults), Is.EqualTo(want), "방문 결과에 서빙 순간의 값");

            BasementComposition.Current.Game.SaveManual();
            yield return ContinueToPreparation(2);
            var game = BasementComposition.Current.Game;
            yield return Until(() => game.Phase == DayPhase.Service && Object.FindAnyObjectByType<SettlementManager>().TodayResults.Count == 3, "영업 진행 복원");
            Assert.That(Recorded(Object.FindAnyObjectByType<SettlementManager>().TodayResults), Is.EqualTo(want), "수동 저장 왕복");

            yield return Until(() => ClosingReached(), "마감");
            yield return EndDayByGuestbook();
            yield return Until(() => ReadyDay(3), "다음 일차");
            Assert.That(Recorded(Object.FindAnyObjectByType<SettlementManager>().Reports), Is.EqualTo(want), "다음 날 아침 보고");
            yield return ContinueToPreparation(3);
            Assert.That(Recorded(Object.FindAnyObjectByType<SettlementManager>().Reports), Is.EqualTo(want), "그 자동 저장을 이어하기 한 보고");
        }
    }
}
#endif
