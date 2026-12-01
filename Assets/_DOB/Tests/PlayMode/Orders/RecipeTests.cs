// RecipeTests — 재료 조합 → 레시피 판정(정확 일치·잠김·도구), 레시피 보호 칸, 해금 장부를 검증한다
//               (kitchen-recipes · kitchen-recipes-deeper-floors 명세).
// 의사코드: 실제 주방 기준(SO_Kitchen)과 시장 기준(SO_Market)으로 판정하고, 해금은 던전 재료 재고로 연다.
//   2~5층 레시피 14개(kitchen-recipes-deeper-floors):
//   - 레시피 22개·검증 오류 없음, 기존 8개의 id 순서 그대로.
//   - 기획 「양념과 레시피」 표의 14줄을 기대값으로 적고 이름·도구(냄비)·재료·효과·맛·기본가·잠김·여는 재료를 에셋과 비교한다.
//   - 재료 조합(이름×개수)이 서로 겹치지 않는다. 판정이 정확 일치라 겹치면 뒤 레시피에 닿지 못한다.
//   - 귀환 보상 기준의 1~5층 일반·희귀 재료가 모두 어느 레시피에 쓰인다(이름 오타면 영영 열리지 않으므로).
//   - 해금: 물이끼 → 물이끼 냉국·무침만, 들풀만으로는 무침이 안 열림, 반딧불 이끼 비빔은 반딧불 이끼로만.
//   - 판정·조리·탐험·입맛: 새 요리도 같은 계산기로 미리보기·소비·부족 칸·입맛 점수가 나온다.
using System.Collections.Generic;
using System.Linq;
using DOB.Define;
using DOB.Systems;
using NUnit.Framework;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

namespace DOB.Tests
{
    public sealed class RecipeTests
    {
        private static KitchenRules Rules => KitchenRules.Load();
        private static Dictionary<string, int> Items(params (string id, int count)[] items)
        {
            var map = new Dictionary<string, int>();
            foreach (var (id, count) in items) map[id] = count;
            return map;
        }

        private static RecipeMatch Identify(Dictionary<string, int> items, string tool, out RecipeEntry recipe, params string[] unlocked) =>
            RecipeJudge.Identify(Rules, id => System.Array.IndexOf(unlocked, id) >= 0, items, tool, out recipe);

        [Test]
        public void OnlyAnExactIngredientMatchNamesARecipe()
        {
            Assert.That(Identify(Items(("밀가루", 2)), "오븐", out var bread, "Bread"), Is.EqualTo(RecipeMatch.Matched));
            Assert.That(bread.id, Is.EqualTo("Bread"));
            Assert.That(Identify(Items(("밀가루", 3)), "오븐", out _, "Bread"), Is.EqualTo(RecipeMatch.WrongIngredients), "개수가 다름");
            Assert.That(Identify(Items(("밀가루", 2), ("감자", 1)), "오븐", out _, "Bread"), Is.EqualTo(RecipeMatch.WrongIngredients), "재료가 남음");
            Assert.That(Identify(Items(), "오븐", out _, "Bread"), Is.EqualTo(RecipeMatch.WrongIngredients));
        }

        [Test]
        public void ALockedRecipeIsRejectedBeforeTheTool()
        {
            var soup = Items(("숲버섯", 2), ("감자", 1));
            Assert.That(Identify(soup, "프라이팬", out _, "Bread"), Is.EqualTo(RecipeMatch.Locked));
            Assert.That(Identify(soup, "프라이팬", out _, "MushroomSoup"), Is.EqualTo(RecipeMatch.WrongTool));
            Assert.That(Identify(soup, "냄비", out var recipe, "MushroomSoup"), Is.EqualTo(RecipeMatch.Matched));
            Assert.That(recipe.name, Is.EqualTo("숲버섯 수프"));
            Assert.That(Identify(soup, null, out _, "MushroomSoup"), Is.EqualTo(RecipeMatch.Matched), "도구를 고르지 않는 옛 화면은 도구를 보지 않는다");
        }

        [Test]
        public void ProtectionIsTheRecipeEffectsPlusOneForAMatchingSpice()
        {
            Rules.TryGet("TruffleSoup", out var truffle);
            var market = MarketRules.Load();
            string poison = RiskAxes.AxisOfEffect("해독");
            Assert.That(RecipeJudge.Protection(truffle, market, null, poison), Is.EqualTo(3));
            Assert.That(RecipeJudge.Protection(truffle, market, null, RiskAxes.AxisOfEffect("활력")), Is.EqualTo(1));
            Assert.That(RecipeJudge.Protection(truffle, market, null, RiskAxes.AxisOfEffect("방한")), Is.Zero);
            Assert.That(market.TryGet("garlic", out var garlic), Is.True);
            string garlicAxis = RiskAxes.AxisOfEffect(garlic.effect);
            Assert.That(RecipeJudge.Protection(truffle, market, "garlic", garlicAxis),
                Is.EqualTo(RecipeJudge.Protection(truffle, market, null, garlicAxis) + 1));
        }

        [Test]
        public void TheBookStartsWithStarterRecipesAndOnlyGrows()
        {
            var book = new RecipeBook(Rules);
            Assert.That(book.Unlocked, Is.EqualTo(new[] { "Bread", "PotatoStew", "GrilledMeat" }));
            var stock = new MaterialStock(new[] { new MaterialCount("숲버섯", 1), new MaterialCount("들풀", 1) });
            Assert.That(book.RefreshFrom(stock), Is.EquivalentTo(new[] { "HerbPie", "MushroomSoup", "SlimeSalad" }), "여는 재료 중 하나만 있어도 열린다");
            Assert.That(book.RefreshFrom(stock), Is.Empty, "이미 열린 레시피는 다시 알리지 않는다");
            Assert.That(book.RefreshFrom(new MaterialStock()), Is.Empty);
            Assert.That(book.IsUnlocked("MushroomSoup"), Is.True, "재료를 다 써도 닫히지 않는다");
            Assert.That(book.IsUnlocked("TruffleSoup"), Is.False);

            var restored = new RecipeBook(Rules, new[] { "TruffleSoup", "Pizza" });
            Assert.That(restored.IsUnlocked("TruffleSoup"), Is.True);
            Assert.That(restored.IsUnlocked("Pizza"), Is.False, "모르는 저장 id는 버린다");
            Assert.That(restored.IsUnlocked("Bread"), Is.True);
        }

        // ── 2~5층 레시피 14개 (kitchen-recipes-deeper-floors) ──

        // 기획 05-데이터 「양념과 레시피」의 레시피 22개 표 중 2~5층 14줄. 에셋이 기획 표와 같은지 보는 기대값이다.
        private static readonly (string id, string name, string ingredients, string effects, string flavors, int price, string unlockBy)[] DeeperFloors =
        {
            ("MossColdSoup", "물이끼 냉국", "물이끼 2", "내열 2 · 활력 1", "시원 · 담백", 17, "물이끼"),
            ("MossSalad", "물이끼 무침", "물이끼 1 · 들풀 1", "내열 2 · 감각 1", "시원 · 향긋", 17, "물이끼"),
            ("BatWingFry", "박쥐 날개 튀김", "박쥐 날개 2", "감각 2 · 야광 1", "바삭 · 고소", 17, "박쥐 날개"),
            ("MoldGratin", "푸른곰팡이 그라탱", "푸른곰팡이 1 · 감자 1 · 고기 1", "해독 2 · 활력 1", "쿰쿰 · 진한", 12, "푸른곰팡이"),
            ("LavaPepperStirFry", "용암 고추 볶음", "용암 고추 2 · 고기 1", "방한 3", "얼큰 · 진한", 18, "용암 고추"),
            ("SalamanderSkewer", "불도마뱀 꼬리구이", "불도마뱀 꼬리 1 · 고기 1", "활력 2 · 방한 1", "진한 · 얼큰", 13, "불도마뱀 꼬리"),
            ("VolcanoPotato", "화산 소금 감자", "화산 소금 1 · 감자 2", "활력 2 · 방한 1", "짭짤 · 고소", 18, "화산 소금"),
            ("FrostParfait", "서리 베리 파르페", "서리 베리 2", "내열 2 · 감각 1", "달콤 · 시원", 19, "서리 베리"),
            ("IceCrayfishStew", "얼음 가재 스튜", "얼음 가재 1 · 감자 1", "활력 2 · 내열 1", "진한 · 시원", 14, "얼음 가재"),
            ("FrostSalad", "서리꽃 샐러드", "달빛 서리꽃 2", "야광 3", "향긋 · 쌉쌀", 19, "달빛 서리꽃"),
            ("InkRisotto", "먹물 리조또", "심연 먹물 1 · 밀가루 1 · 고기 1", "야광 3 · 활력 1", "진한 · 쌉쌀", 15, "심연 먹물"),
            ("AbyssCourse", "심연 코스", "심연 진주 1 · 심연 먹물 1 · 달빛 서리꽃 1", "야광 3 · 해독 1 · 방한 1 · 활력 1", "쌉쌀 · 향긋", 30, "심연 진주"),
            ("FireflyBibim", "반딧불 이끼 비빔", "반딧불 이끼 1 · 물이끼 1 · 박쥐 날개 1", "내열 3 · 야광 1", "시원 · 향긋", 27, "반딧불 이끼"),
            ("FrostIce", "서리 수정 빙과", "서리 수정 1 · 서리 베리 1 · 달빛 서리꽃 1", "야광 3 · 해독 1 · 방한 1", "달콤 · 시원", 29, "서리 수정"),
        };

        private static TasteRules Taste => Resources.Load<TasteRules>(TasteRules.ResourceName);
        private static RecipeEntry Recipe(string id) { Rules.TryGet(id, out var recipe); return recipe; }
        private static MaterialStock Stock(params (string id, int count)[] items) =>
            new MaterialStock(items.Select(i => new MaterialCount(i.id, i.count)));
        private static string Combination(RecipeEntry recipe) =>
            string.Join(",", recipe.ingredients.Select(i => i.id + "×" + i.count).OrderBy(s => s, System.StringComparer.Ordinal));

        [Test]
        public void TheKitchenHasAllTwentyTwoRecipesAndTheFirstEightKeepTheirOrder()
        {
            Assert.That(Rules.Recipes.Count, Is.EqualTo(22));
            Assert.That(Rules.Validate(Taste), Is.Null);
            Assert.That(Rules.Recipes.Take(8).Select(r => r.id), Is.EqualTo(new[]
                { "Bread", "PotatoStew", "GrilledMeat", "HerbPie", "MushroomSoup", "CarrotCake", "SlimeSalad", "TruffleSoup" }));
            Assert.That(Rules.Recipes.Skip(8).Select(r => r.id), Is.EqualTo(DeeperFloors.Select(r => r.id)), "새 14개는 기획 표 순서로 뒤에 붙는다");
        }

        [Test]
        public void EachDeeperFloorRecipeMatchesThePlanningTable()
        {
            foreach (var row in DeeperFloors)
            {
                Assert.That(Rules.TryGet(row.id, out var recipe), Is.True, row.id);
                Assert.That(recipe.name, Is.EqualTo(row.name), row.id);
                Assert.That(recipe.tool, Is.EqualTo("냄비"), row.name + " 도구(판정에 쓰이지 않음)");
                Assert.That(string.Join(" · ", recipe.ingredients.Select(i => i.id + " " + i.count)), Is.EqualTo(row.ingredients), row.name + " 재료");
                Assert.That(string.Join(" · ", recipe.effects.Select(e => e.effect + " " + e.amount)), Is.EqualTo(row.effects), row.name + " 효과");
                Assert.That(string.Join(" · ", Taste.FlavorsOf(row.name)), Is.EqualTo(row.flavors), row.name + " 맛");
                Assert.That(recipe.basePrice, Is.EqualTo(row.price), row.name + " 기본가");
                Assert.That(recipe.startUnlocked, Is.False, row.name + " 처음에는 잠김");
                Assert.That(recipe.unlockBy, Is.EqualTo(new[] { row.unlockBy }), row.name + " 여는 재료");
            }
        }

        [Test]
        public void NoTwoRecipesShareTheSameIngredientCombination()
        {
            var duplicates = Rules.Recipes.GroupBy(Combination).Where(g => g.Count() > 1).Select(g => string.Join("/", g.Select(r => r.name)));
            Assert.That(duplicates, Is.Empty);
        }

#if UNITY_EDITOR
        [Test]
        public void EveryRewardMaterialIsUsedBySomeRecipe()
        {
            var rewards = AssetDatabase.LoadAssetAtPath<ExpeditionRewards>("Assets/_DOB/08.Data/SO_ExpeditionRewards.asset");
            Assert.That(rewards, Is.Not.Null);
            var used = new HashSet<string>(Rules.Recipes.SelectMany(r => r.ingredients).Select(i => i.id));
            for (int floor = 1; floor <= 5; floor++)
            {
                var materials = rewards.Materials(floor).Append(rewards.RareMaterial(floor)).ToArray();
                Assert.That(materials.Length, Is.GreaterThan(1), floor + "층 보상 재료");
                // 이름이 글자·띄어쓰기까지 같아야 쓰인다. 다르면 그 재료로 만드는 레시피가 없다.
                Assert.That(materials.Where(m => !used.Contains(m)), Is.Empty, floor + "층 재료 중 쓰이지 않는 것");
            }
        }
#endif

        [Test]
        public void WaterMossOpensOnlyItsTwoRecipesAndLowerFloorHerbsDoNot()
        {
            var herbsOnly = new RecipeBook(Rules);
            herbsOnly.RefreshFrom(Stock(("들풀", 3)));
            Assert.That(herbsOnly.IsUnlocked("MossSalad"), Is.False, "들풀(1층)만으로는 물이끼 무침이 열리지 않는다");

            var book = new RecipeBook(Rules);
            Assert.That(book.RefreshFrom(Stock(("물이끼", 1))), Is.EqualTo(new[] { "MossColdSoup", "MossSalad" }));
        }

        [Test]
        public void ARareRecipeOpensOnlyWithItsRareMaterial()
        {
            var book = new RecipeBook(Rules);
            book.RefreshFrom(Stock(("물이끼", 1), ("박쥐 날개", 1)));
            Assert.That(book.IsUnlocked("FireflyBibim"), Is.False, "일반 재료만으로는 희귀 레시피가 열리지 않는다");
            Assert.That(book.RefreshFrom(Stock(("반딧불 이끼", 1))), Is.EqualTo(new[] { "FireflyBibim" }));
        }

        [Test]
        public void LavaPepperAndMeatNameTheStirFryAndPreviewColdProtection()
        {
            Assert.That(Identify(Items(("용암 고추", 2), ("고기", 1)), null, out var recipe, "LavaPepperStirFry"), Is.EqualTo(RecipeMatch.Matched));
            Assert.That(recipe.id, Is.EqualTo("LavaPepperStirFry"));
            Assert.That(RecipeJudge.Protection(recipe, MarketRules.Load(), null, RiskAxes.AxisOfEffect("방한")), Is.EqualTo(3));
            Assert.That(Identify(Items(("용암 고추", 2), ("고기", 1)), null, out _, "Bread"), Is.EqualTo(RecipeMatch.Locked), "잠긴 동안은 만들 수 없다");
        }

        [Test]
        public void CookingANewDishConsumesItsMaterialsOnceOrRefusesWithoutChange()
        {
            var materials = Stock(("물이끼", 2));
            var book = new OrderBook(Rules, materials, new MaterialStock());
            book.TryOpen("v1");
            Assert.That(book.TryStart("v1", Recipe("MossColdSoup"), null), Is.EqualTo(OrderStartResult.Started));
            Assert.That(materials.Count("물이끼"), Is.Zero);

            var short1 = Stock(("물이끼", 1));
            var refused = new OrderBook(Rules, short1, new MaterialStock());
            refused.TryOpen("v2");
            Assert.That(refused.TryStart("v2", Recipe("MossColdSoup"), null), Is.EqualTo(OrderStartResult.NotEnoughStock));
            Assert.That(short1.Count("물이끼"), Is.EqualTo(1), "거절되면 재고 그대로");
        }

        [Test]
        public void ColdMossSoupWithMintCoversThreeHeatCells()
        {
            string heat = RiskAxes.AxisOfEffect("내열");
            var market = MarketRules.Load();
            Assert.That(market.TryGet("mint", out var mint), Is.True);
            Assert.That(RiskAxes.AxisOfEffect(mint.effect), Is.EqualTo(heat), "박하는 내열 양념");
            var soup = Recipe("MossColdSoup");
            var shortfalls = ExpeditionJudge.Shortfalls(axis => axis == heat ? 3 : 0, axis => RecipeJudge.Protection(soup, market, "mint", axis));
            Assert.That(shortfalls[RiskAxes.All.ToList().IndexOf(heat)], Is.Zero);
        }

        [Test]
        public void AGuestWhoLikesCoolTasteScoresItInColdMossSoup()
        {
            var dish = TasteJudge.DishFlavors(Taste, "물이끼 냉국", null);
            Assert.That(dish, Does.Contain("시원"));
            Assert.That(TasteJudge.Score(new[] { "시원", "달콤" }, dish), Is.Zero, "시원 +1, 달콤 −1");
            Assert.That(TasteJudge.Score(new[] { "시원", "담백" }, dish), Is.EqualTo(2));
        }
    }
}
