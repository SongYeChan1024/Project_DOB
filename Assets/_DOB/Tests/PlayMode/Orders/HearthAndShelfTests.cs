// HearthAndShelfTests — 화덕 개량의 효과 가산과 양념 선반(양념 두 칸)의 판정·소비·대금·맛을 검증한다 (hearth-upgrade · spice-shelf 명세).
// 의사코드: 실제 주방 기준(SO_Kitchen)·시장 기준(SO_Market)·맛 기준(SO_TasteRules)으로 계산한다.
//   화덕: 효과 하나(용암 고추 볶음 방한 3)는 1·2단계 모두 +1, 동률(구운 빵 활력 1 · 감각 1)은 먼저 적힌 활력부터,
//         효과 없는 레시피는 그대로, 양념·0단계는 이 변경 전과 같다.
//   양념: 칸 수를 넘으면 재고를 바꾸지 않고 거절, 서로 다른 둘·같은 둘은 넣은 개수만큼 소비, 같은 둘인데 재고 하나면 거절.
//         효과는 양념마다 +1을 더하고, 대금은 양념 수를 더하며, 맛은 종류로 센다.
using System.Linq;
using DOB.Define;
using DOB.Systems;
using NUnit.Framework;
using UnityEngine;

namespace DOB.Tests
{
    public sealed class HearthAndShelfTests
    {
        private static KitchenRules Rules => KitchenRules.Load();
        private static MarketRules Market => MarketRules.Load();
        private static RecipeEntry Recipe(string id) { Rules.TryGet(id, out var r); return r; }
        private static string Axis(string effect) => RiskAxes.AxisOfEffect(effect);

        private static int Cells(string recipe, string effect, int hearth, params string[] spices) =>
            RecipeJudge.Protection(Recipe(recipe), Market, spices, Axis(effect), hearth);

        [Test]
        public void TheKitchenAssetHasTheUpgradePrices()
        {
            Assert.That(Rules.Validate(Resources.Load<TasteRules>(TasteRules.ResourceName)), Is.Null);
            Assert.That(Rules.HearthPrices, Is.EqualTo(new[] { 80, 160 }), "💡 기획 4-9 값");
            Assert.That((Rules.MaxHearth, Rules.ShelfPrice, Rules.BaseSpiceSlots, Rules.ShelfSpiceSlots), Is.EqualTo((2, 150, 1, 2)));
        }

        [Test]
        public void ASingleEffectDishGainsOneAtBothHearthLevels()
        {
            Assert.That(Cells("LavaPepperStirFry", "방한", 0), Is.EqualTo(3));
            Assert.That(Cells("LavaPepperStirFry", "방한", 1), Is.EqualTo(4));
            Assert.That(Cells("LavaPepperStirFry", "방한", 2), Is.EqualTo(4), "효과가 하나뿐이면 2단계에서 더 받는 것이 없다");
        }

        [Test]
        public void TiedEffectsFollowTheRecipeOrder()
        {
            Assert.That((Cells("Bread", "활력", 1), Cells("Bread", "감각", 1)), Is.EqualTo((2, 1)), "먼저 적힌 활력이 첫째");
            Assert.That((Cells("Bread", "활력", 2), Cells("Bread", "감각", 2)), Is.EqualTo((2, 2)));
        }

        [Test]
        public void ADishWithoutEffectsGainsNothing()
        {
            var plain = new RecipeEntry { id = "Plain", effects = new RecipeEffect[0] };
            Assert.That(RiskAxes.All.Select(axis => RecipeJudge.Protection(plain, Market, new string[0], axis, 2)), Has.All.EqualTo(0));
        }

        [Test]
        public void TheHearthDoesNotAddToSpices()
        {
            Assert.That((Cells("PotatoStew", "활력", 1, "garlic"), Cells("PotatoStew", "해독", 1, "garlic")), Is.EqualTo((3, 1)));
        }

        [Test]
        public void WithoutAHearthAndOneSpiceProtectionIsUnchanged()
        {
            var spices = new string[] { null }.Concat(Market.Spices.Select(s => s.id));
            foreach (var recipe in Rules.Recipes)
                foreach (string spice in spices)
                    foreach (string axis in RiskAxes.All)
                        Assert.That(RecipeJudge.Protection(recipe, Market, spice == null ? new string[0] : new[] { spice }, axis, 0),
                            Is.EqualTo(RecipeJudge.Protection(recipe, Market, spice, axis)), $"{recipe.id}·{spice}·{axis}");
        }

        [Test]
        public void EverySpiceAddsOneToItsAxis()
        {
            Assert.That((Cells("Bread", "해독", 0, "garlic", "salt"), Cells("Bread", "활력", 0, "garlic", "salt"), Cells("Bread", "감각", 0, "garlic", "salt")),
                Is.EqualTo((1, 2, 1)), "마늘 + 소금");
            Assert.That(Cells("Bread", "해독", 0, "garlic", "garlic"), Is.EqualTo(2), "마늘 둘");
        }

        [Test]
        public void TwoSpicesAddTwoGoldAndBothFlavorsCount()
        {
            Assert.That(PriceJudge.Payment(Market, 8, 2, 2), Is.EqualTo(10), "맛 점수 2 구운 빵 + 양념 둘");
            var taste = Resources.Load<TasteRules>(TasteRules.ResourceName);
            var dish = TasteJudge.DishFlavors(taste, "구운 빵", new[] { "마늘", "소금" });
            Assert.That(dish, Does.Contain("향긋").And.Contain("짭짤"));
            Assert.That(PriceJudge.FlavorScore(Market, new[] { "향긋", "짭짤" }, dish), Is.EqualTo(4), "두 입맛이 모두 맞는다");
            Assert.That(TasteJudge.DishFlavors(taste, "구운 빵", new[] { "마늘", "마늘" }).SetEquals(TasteJudge.DishFlavors(taste, "구운 빵", new[] { "마늘" })),
                Is.True, "같은 맛은 한 번");
        }

        // ---- 주문 장부: 양념 칸 수와 소비 ----

        private static OrderBook Book(int slots, out MaterialStock spices, int garlic, int salt = 0)
        {
            spices = new MaterialStock(new[] { new MaterialCount("garlic", garlic), new MaterialCount("salt", salt) });
            var book = new OrderBook(Rules, new MaterialStock(), spices, () => 1, () => slots);
            book.TryOpen("v1");
            return book;
        }

        [Test]
        public void WithoutAShelfTwoSpicesAreRejectedWithoutConsuming()
        {
            var book = Book(1, out var spices, 1, 1);
            Assert.That(book.TryStart("v1", Recipe("Bread"), "garlic", "salt"), Is.EqualTo(OrderStartResult.TooManySpices));
            Assert.That((spices.Count("garlic"), spices.Count("salt"), book.Find("v1").State), Is.EqualTo((1, 1, FirstGuestOrderState.Waiting)));
        }

        [Test]
        public void TooManySpicesComesBeforeAMissingDungeonIngredient()
        {
            var book = Book(1, out var spices, 1, 1);
            Assert.That(book.TryStart("v1", Recipe("HerbPie"), "garlic", "salt"), Is.EqualTo(OrderStartResult.TooManySpices), "들풀도 없지만 칸 초과가 먼저");
            Assert.That((spices.Count("garlic"), spices.Count("salt"), book.Find("v1").State), Is.EqualTo((1, 1, FirstGuestOrderState.Waiting)));
        }

        [Test]
        public void TwoDifferentSpicesAreBothConsumed()
        {
            var book = Book(2, out var spices, 1, 1);
            Assert.That(book.TryStart("v1", Recipe("Bread"), "garlic", "salt"), Is.EqualTo(OrderStartResult.Started));
            Assert.That((spices.Count("garlic"), spices.Count("salt")), Is.EqualTo((0, 0)));
            Assert.That(book.Find("v1").Spices, Is.EqualTo(new[] { "garlic", "salt" }));
            Assert.That(book.Find("v1").UsedSeasoning, Is.True);
        }

        [Test]
        public void TheSameSpiceTwiceConsumesTwo()
        {
            var book = Book(2, out var spices, 2);
            Assert.That(book.TryStart("v1", Recipe("Bread"), "garlic", "garlic"), Is.EqualTo(OrderStartResult.Started));
            Assert.That(spices.Count("garlic"), Is.Zero);
        }

        [Test]
        public void TheSameSpiceTwiceWithOneInStockIsRejected()
        {
            var book = Book(2, out var spices, 1);
            Assert.That(book.TryStart("v1", Recipe("Bread"), "garlic", "garlic"), Is.EqualTo(OrderStartResult.NotEnoughStock));
            Assert.That((spices.Count("garlic"), book.Find("v1").State), Is.EqualTo((1, FirstGuestOrderState.Waiting)));
        }

        [Test]
        public void RestoredOrdersKeepTheirSpiceList()
        {
            var book = new OrderBook(Rules, new MaterialStock(), new MaterialStock(), () => 1, () => 2);
            var saved = new OrderProgress("v1", FirstGuestOrderState.Cooking, 3f, "Bread", null, 0, new[] { "garlic", "salt" });
            Assert.That(book.Restore(new[] { saved }), Is.True);
            Assert.That(book.Find("v1").Spices, Is.EqualTo(new[] { "garlic", "salt" }));
            Assert.That(book.Find("v1").Spice, Is.EqualTo("garlic"), "한 칸 값은 첫 양념");
        }
    }
}
