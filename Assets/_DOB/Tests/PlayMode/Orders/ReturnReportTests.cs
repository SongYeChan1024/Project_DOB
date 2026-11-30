using System;
using System.Collections.Generic;
using System.Linq;
using DOB.Define;
using DOB.Systems;
using NUnit.Framework;

namespace DOB.Tests
{
    /// <summary>방문 결과 확정 → 귀환 보고 → 던전 재료 재고의 순수 C# 규칙.</summary>
    public sealed class ReturnReportTests
    {
        private const string Rare = "숲 송로";
        private static readonly string[] Common = { "슬라임 젤리", "숲버섯", "들풀", "숲 당근" };
        // #81 시험안 수량(대성공 3 · 희귀 2~3, 성공 2 · 희귀 0~1). 7층은 희귀 재료만, 8층은 일반 재료만 있다. 9층은 등록되지 않았다.
        private const string RewardsJson =
            "{\"giftAffinityMin\":9," +
            "\"grades\":[{\"grade\":0,\"materials\":3,\"rareMin\":2,\"rareMax\":3},{\"grade\":1,\"materials\":2,\"rareMin\":0,\"rareMax\":1}]," +
            "\"floors\":[{\"floor\":1,\"materials\":[\"슬라임 젤리\",\"숲버섯\",\"들풀\",\"숲 당근\"],\"rareMaterial\":\"숲 송로\"}," +
            "{\"floor\":7,\"materials\":[],\"rareMaterial\":\"칠층 보석\"},{\"floor\":8,\"materials\":[\"팔층 이끼\"],\"rareMaterial\":\"\"}]}";

        private ExpeditionRewards rewards;

        [SetUp]
        public void CreateRewards() => rewards = ExpeditionRewardsTests.FromJson(RewardsJson);

        [TearDown]
        public void DestroyRewards() => UnityEngine.Object.DestroyImmediate(rewards);

        private static VisitResultLog NewLog() => new VisitResultLog();

        // 정산 뒤 누적 호감·영구 거절과 그날 시드로 전리품을 정한 보고 목록.
        private IReadOnlyList<VisitResult> Gifted(VisitResultLog log, int affinity, bool rejected = false, int seed = 1) =>
            log.WithGifts(id => new GuestRecord(id, "하루", "인간", "전사", null, affinity, rejected), rewards, seed);

        private static int Rares(VisitResult report) => report.Loot.Count(id => id == Rare);
        private static string[] Commons(VisitResult report) => report.Loot.Where(id => id != Rare).ToArray();

        // 독 축에만 부족을 넣어 부족 합을 정한다.
        private static int[] Short(int total) => new[] { total, 0, 0, 0, 0, 0 };

        private static VisitResult Record(VisitResultLog log, string visit, int shortfall, int floor = 1)
        {
            Assert.That(log.TryRecord("guest-" + visit, visit, "하루", floor, "구운 빵", true, Short(shortfall), out var result), Is.True);
            return result;
        }

        [Test]
        public void AServedVisitIsRecordedOnceWithItsGradeAndShortfalls()
        {
            var log = NewLog();
            var result = Record(log, "v1", 1);
            Assert.That(result.Grade, Is.EqualTo(ExpeditionGrade.Success));
            Assert.That(result.Shortfalls, Is.EqualTo(Short(1)));
            Assert.That(result.Floor, Is.EqualTo(1));
            Assert.That(result.Dish, Is.EqualTo("구운 빵"));
            Assert.That(result.UsedSeasoning, Is.True);

            Assert.That(log.TryRecord("guest-v1", "v1", "하루", 1, "구운 빵", true, Short(0), out _), Is.False);
            Assert.That(log.Results.Count, Is.EqualTo(1));
            Assert.That(log.Results[0].Grade, Is.EqualTo(ExpeditionGrade.Success));
        }

        [Test]
        public void InvalidRecordsChangeNothing()
        {
            var log = NewLog();
            Assert.That(log.TryRecord("", "v1", "하루", 1, "구운 빵", false, Short(0), out _), Is.False);
            Assert.That(log.TryRecord("g", "", "하루", 1, "구운 빵", false, Short(0), out _), Is.False);
            Assert.That(log.TryRecord("g", "v1", "하루", 1, "구운 빵", false, new[] { 0, 0 }, out _), Is.False);
            Assert.That(log.TryRecord("g", "v1", "하루", 1, "구운 빵", false, new[] { -1, 0, 0, 0, 0, 0 }, out _), Is.False);
            Assert.That(log.Results, Is.Empty);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void ServingRecordsNoLootYetWhateverTheGrade(int shortfall)
        {
            // 전리품 자격은 그날 정산 뒤 누적 호감으로 정하므로 서빙 시점에는 비어 있다.
            Assert.That(Record(NewLog(), "v1", shortfall).Loot, Is.Empty);
        }

        // 기존 "자격이 있으면 등급과 관계없이 희귀 재료 1개"를 #81 시험안으로 바꿨다:
        // 던전 재료는 누적 호감·영구 거절과 무관하게 성공 2 · 대성공 3, 간신히 돌아옴(부족 2)·부상(부족 3)은 0.
        [TestCase(0, 3)]
        [TestCase(1, 2)]
        [TestCase(2, 0)]
        [TestCase(3, 0)]
        public void DungeonMaterialsOfTheFloorFollowTheGradeWhateverTheAffinity(int shortfall, int expected)
        {
            var log = NewLog();
            Record(log, "v1", shortfall);
            foreach (var (affinity, rejected) in new[] { (0, false), (8, false), (9, true) })
            {
                var loot = Gifted(log, affinity, rejected).Single().Loot;
                Assert.That(loot.Count, Is.EqualTo(expected), $"호감 {affinity} 거절 {rejected}");
                Assert.That(loot.All(Common.Contains), Is.True, "다녀온 층의 일반 재료에서만 나오고 희귀 재료는 없다");
            }
            Assert.That(log.WithGifts(_ => null, rewards, 1).Single().Loot.Count, Is.EqualTo(expected), "명부에 없는 손님도 던전 재료는 받는다");
            Assert.That(log.Results.Single().Loot, Is.Empty, "기록 자체는 바꾸지 않는다");
        }

        [Test]
        public void RegularsGetRareMaterialsOnTopByGrade()
        {
            // 자격 경계: 같은 층·같은 대성공에서 누적 호감 8과 9 — 둘 다 던전 재료 3개, 9만 희귀 재료 2~3개.
            var great = NewLog();
            Record(great, "v1", 0);
            var eight = Gifted(great, 8).Single();
            var nine = Gifted(great, 9).Single();
            Assert.That((Commons(eight).Length, Rares(eight)), Is.EqualTo((3, 0)));
            Assert.That(Commons(nine).Length, Is.EqualTo(3));
            Assert.That(Rares(nine), Is.InRange(2, 3));
            Assert.That(nine.Loot.Skip(3), Has.All.EqualTo(Rare), "던전 재료 다음에 희귀 재료");
            Assert.That(Rares(Gifted(great, 36).Single()), Is.InRange(2, 3));

            var success = NewLog();
            Record(success, "v1", 1);
            var regular = Gifted(success, 9).Single();
            Assert.That(Commons(regular).Length, Is.EqualTo(2));
            Assert.That(Rares(regular), Is.InRange(0, 1), "단골의 성공은 희귀 재료 0~1개");

            foreach (int shortfall in new[] { 2, 3 })
            {
                var hurt = NewLog();
                Record(hurt, "v1", shortfall);
                Assert.That(Gifted(hurt, 36).Single().Loot, Is.Empty, "간신히 돌아옴·부상은 단골도 받지 않는다");
            }

            Assert.That(great.WithGifts(_ => null, rewards, 1).Single().Loot, Has.None.EqualTo(Rare), "명부에 없는 손님");
            var rareOnly = NewLog();
            Record(rareOnly, "v7", 0, floor: 7);
            var rareLoot = Gifted(rareOnly, 9).Single().Loot;
            Assert.That(rareLoot.Count, Is.InRange(2, 3), "일반 재료가 없는 층은 던전 재료 0개");
            Assert.That(rareLoot, Has.All.EqualTo("칠층 보석"));
            var commonOnly = NewLog();
            Record(commonOnly, "v8", 0, floor: 8);
            Assert.That(Gifted(commonOnly, 9).Single().Loot, Is.EqualTo(new[] { "팔층 이끼", "팔층 이끼", "팔층 이끼" }), "희귀 재료가 없는 층, 같은 재료가 여러 번");
            var unknown = NewLog();
            Record(unknown, "v9", 0, floor: 9);
            Assert.That(Gifted(unknown, 9).Single().Loot, Is.Empty, "등록되지 않은 층");
        }

        [Test]
        public void RareCountsStayInTheirRangeAndBothValuesAppear()
        {
            // 💡 범위 안 균등(각 50%). 비율은 재지 않고 고정 시드 여러 개에서 범위와 두 값의 등장만 본다.
            foreach (var (shortfall, min, max) in new[] { (0, 2, 3), (1, 0, 1) })
            {
                var log = NewLog();
                Record(log, "v1", shortfall);
                var counts = Enumerable.Range(1, 40).Select(seed => Rares(Gifted(log, 9, seed: seed).Single())).ToArray();
                Assert.That(counts, Has.All.InRange(min, max), "부족 " + shortfall);
                Assert.That(counts.Distinct().OrderBy(c => c), Is.EqualTo(new[] { min, max }), "두 값이 모두 나온다 " + shortfall);
            }
        }

        [Test]
        public void TheSameDayAndVisitAlwaysGiveTheSameLootWhateverTheOtherVisits()
        {
            var alone = NewLog();
            Record(alone, "v1", 0);
            var crowded = NewLog();
            Record(crowded, "v0", 1);
            Record(crowded, "v2", 0);
            Record(crowded, "v1", 0);

            var first = Gifted(alone, 9, seed: 42).Single().Loot;
            Assert.That(Gifted(alone, 9, seed: 42).Single().Loot, Is.EqualTo(first), "같은 시드·같은 방문을 다시 정산");
            Assert.That(Gifted(crowded, 9, seed: 42).Single(r => r.VisitId == "v1").Loot, Is.EqualTo(first), "다른 방문의 수·순서와 무관");
            Assert.That(Enumerable.Range(1, 20).Select(seed => string.Join(",", Gifted(alone, 9, seed: seed).Single().Loot)).Distinct().Count(),
                Is.GreaterThan(1), "시드가 다르면 달라질 수 있다");
        }

        [Test]
        public void ChangingTheDataChangesTheAmountsWithoutCode()
        {
            var log = NewLog();
            Record(log, "v1", 1);
            UnityEngine.JsonUtility.FromJsonOverwrite("{\"grades\":[{\"grade\":1,\"materials\":1,\"rareMin\":0,\"rareMax\":0}]}", rewards);
            Assert.That(Gifted(log, 9).Single().Loot.Count, Is.EqualTo(1), "성공 등급 던전 재료를 1로 바꾸면 1개");
        }

        [Test]
        public void GiftsKeepTheRestOfTheResultAndRejectBadArguments()
        {
            var log = NewLog();
            int[] risks = { 2, 0, 0, 0, 1, 1 }, protections = { 1, 0, 0, 0, 1, 3 }, shortfalls = { 1, 0, 0, 0, 0, 0 };
            Assert.That(log.TryRecord("g1", "v1", "하루", 1, "구운 빵", true, shortfalls, risks, protections, out _), Is.True);
            var gifted = Gifted(log, 9).Single();
            Assert.That((gifted.GuestId, gifted.VisitId, gifted.GuestName, gifted.Floor, gifted.Dish, gifted.UsedSeasoning, gifted.Grade),
                Is.EqualTo(("g1", "v1", "하루", 1, "구운 빵", true, ExpeditionGrade.Success)));
            Assert.That(gifted.Shortfalls, Is.EqualTo(shortfalls));
            Assert.That(gifted.Risks, Is.EqualTo(risks));
            Assert.That(gifted.Protections, Is.EqualTo(protections));
            Assert.Throws<ArgumentNullException>(() => log.WithGifts(null, rewards, 1));
            Assert.Throws<ArgumentNullException>(() => log.WithGifts(_ => null, null, 1));
        }

        [Test]
        public void TheReportedLootIsExactlyWhatGoesIntoStockOnce()
        {
            // 단골의 대성공: 던전 재료 3개 + 희귀 재료 2~3개가 보고 목록 그대로 재고에 한 번 들어간다.
            var log = NewLog();
            Record(log, "v1", 0);
            var report = Gifted(log, 9).Single();
            var stock = new MaterialStock();
            var reports = new ReturnReportLog(new[] { report }, stock);
            Assert.That(reports.Confirm("v1"), Is.EqualTo(ReportConfirmResult.Confirmed));
            Assert.That(Total(stock), Is.EqualTo(report.Loot.Count).And.InRange(5, 6));
            foreach (var group in report.Loot.GroupBy(id => id))
                Assert.That(stock.Count(group.Key), Is.EqualTo(group.Count()), group.Key);
            Assert.That(reports.Confirm("v1"), Is.EqualTo(ReportConfirmResult.AlreadyConfirmed));
            Assert.That(Total(stock), Is.EqualTo(report.Loot.Count), "다시 확정해도 재고는 그대로");
        }

        [Test]
        public void StockCountsMaterialsAndRejectsInvalidAmounts()
        {
            var stock = new MaterialStock(new[] { new MaterialCount("숲버섯", 1) });
            Assert.That(stock.Count("들풀"), Is.Zero);
            Assert.That(stock.TryAdd("숲버섯", 2), Is.True);
            Assert.That(stock.Count("숲버섯"), Is.EqualTo(3));
            Assert.That(stock.TryAdd("숲버섯", 0), Is.False);
            Assert.That(stock.TryAdd("숲버섯", -1), Is.False);
            Assert.That(stock.TryAdd("", 1), Is.False);
            Assert.That(stock.Count("숲버섯"), Is.EqualTo(3));
            Assert.That(stock.All().Single().Count, Is.EqualTo(3));
            Assert.Throws<ArgumentException>(() => new MaterialStock(new[] { new MaterialCount("들풀", -1) }));
        }

        [Test]
        public void RisksAndProtectionsAreKeptForTheReportAndMustAgreeWithTheShortfalls()
        {
            var log = NewLog();
            int[] risks = { 2, 0, 0, 0, 1, 1 }, protections = { 1, 0, 0, 0, 1, 3 }, shortfalls = { 1, 0, 0, 0, 0, 0 };
            Assert.That(log.TryRecord("g1", "v1", "하루", 1, "구운 빵", true, shortfalls, risks, protections, out var result), Is.True);
            Assert.That(result.Risks, Is.EqualTo(risks));
            Assert.That(result.Protections, Is.EqualTo(protections));
            Assert.That(result.Grade, Is.EqualTo(ExpeditionGrade.Success));
            risks[0] = 9;
            Assert.That(result.Risks[0], Is.EqualTo(2), "넘긴 배열을 나중에 바꿔도 기록은 그대로다");

            // 위험·효과를 남기지 않은 기록은 null로 구분한다.
            Assert.That(Record(log, "v2", 1).Risks, Is.Null);
            Assert.That(log.Results[1].Protections, Is.Null);

            // 한쪽만 주거나, 축 수가 다르거나, 음수거나, 부족과 맞지 않으면 아무것도 남기지 않는다.
            int[] ok = { 2, 0, 0, 0, 1, 1 };
            Assert.That(log.TryRecord("g", "v3", "하루", 1, "구운 빵", true, shortfalls, ok, null, out _), Is.False);
            Assert.That(log.TryRecord("g", "v3", "하루", 1, "구운 빵", true, shortfalls, new[] { 2, 0 }, protections, out _), Is.False);
            Assert.That(log.TryRecord("g", "v3", "하루", 1, "구운 빵", true, shortfalls, new[] { 2, 0, 0, 0, 1, -1 }, protections, out _), Is.False);
            Assert.That(log.TryRecord("g", "v3", "하루", 1, "구운 빵", true, Short(0), ok, protections, out _), Is.False);
            Assert.That(log.Results.Count, Is.EqualTo(2));
        }

        [Test]
        public void AMaterialIsNewForTheWholeMorningWhenItWasNotOwnedAtTheStartOfTheDay()
        {
            var log = NewLog();
            Record(log, "v1", 0);
            var stock = new MaterialStock(new[] { new MaterialCount("숲버섯", 2), new MaterialCount("들풀", 0) });
            var reports = new ReturnReportLog(Gifted(log, 9), stock);
            Assert.That(reports.IsNewMaterial("숲버섯"), Is.False);
            Assert.That(reports.IsNewMaterial("들풀"), Is.True, "보유 수가 0이면 아직 얻지 못한 재료다");
            Assert.That(reports.IsNewMaterial(Rare), Is.True);
            Assert.That(reports.IsNewMaterial(""), Is.False);
            Assert.That(reports.IsNewMaterial(null), Is.False);

            reports.ConfirmAll();
            Assert.That(reports.IsNewMaterial(Rare), Is.True, "보고를 확정한 뒤 화면을 다시 열어도 그날은 신규로 남는다");
            Assert.That(reports.IsNewMaterial("숲버섯"), Is.False);
        }

        [Test]
        public void ConfirmingAReportAddsItsLootExactlyOnce()
        {
            var log = NewLog();
            Record(log, "v1", 1);
            var report = Gifted(log, 8).Single(); // 성공, 희귀 재료 자격 없음 → 던전 재료 2개
            var stock = new MaterialStock();
            var reports = new ReturnReportLog(new[] { report }, stock);

            Assert.That(reports.Reports.Single().VisitId, Is.EqualTo("v1"));
            Assert.That(reports.Reports.Single().VisitId, Is.EqualTo("v1"), "조회는 상태를 바꾸지 않는다");
            Assert.That(stock.All(), Is.Empty);
            Assert.That(reports.IsConfirmed("v1"), Is.False);

            Assert.That(reports.Confirm("v1"), Is.EqualTo(ReportConfirmResult.Confirmed));
            Assert.That(reports.IsConfirmed("v1"), Is.True);
            Assert.That(Total(stock), Is.EqualTo(2));
            foreach (var group in report.Loot.GroupBy(id => id))
                Assert.That(stock.Count(group.Key), Is.EqualTo(group.Count()));

            Assert.That(reports.Confirm("v1"), Is.EqualTo(ReportConfirmResult.AlreadyConfirmed));
            Assert.That(reports.Confirm("missing"), Is.EqualTo(ReportConfirmResult.NotFound));
            Assert.That(reports.Confirm(null), Is.EqualTo(ReportConfirmResult.NotFound));
            Assert.That(Total(stock), Is.EqualTo(2));
        }

        [Test]
        public void ConfirmAllPaysOnlyTheReportsStillPending()
        {
            var log = NewLog();
            Record(log, "v1", 0);
            Record(log, "v2", 1);
            var stock = new MaterialStock();
            var reports = new ReturnReportLog(Gifted(log, 8), stock); // 대성공 3 + 성공 2

            Assert.That(reports.Confirm("v1"), Is.EqualTo(ReportConfirmResult.Confirmed));
            Assert.That(reports.ConfirmAll(), Is.EqualTo(1));
            Assert.That(reports.ConfirmAll(), Is.Zero);
            Assert.That(Total(stock), Is.EqualTo(3 + 2));
            Assert.That(reports.Reports.Select(r => r.VisitId), Is.EqualTo(new[] { "v1", "v2" }));
        }

        [Test]
        public void ADayWithoutDispatchedGuestsHasNoReports()
        {
            var stock = new MaterialStock();
            var reports = new ReturnReportLog(null, stock);
            Assert.That(reports.Reports, Is.Empty);
            Assert.That(reports.ConfirmAll(), Is.Zero);
            Assert.That(stock.All(), Is.Empty);
        }

        // seen-materials: 「처음 얻는 재료」는 일차 시작까지 얻은 적 있는 재료 기록으로 정한다(가진 수가 0이어도 얻은 적 있으면 처음이 아님).
        [Test]
        public void NewMaterialFollowsTheSeenRecordNotTheHeldCount()
        {
            var a = new VisitResult("g1", "a", "하루", 1, "구운 빵", true, Short(0), ExpeditionGrade.Success, new[] { "들풀", "숲 송로" });
            var b = new VisitResult("g2", "b", "바람", 1, "구운 빵", true, Short(0), ExpeditionGrade.Success, new[] { "숲 송로" });
            var stock = new MaterialStock(new[] { new MaterialCount("숲버섯", 1) });
            var reports = new ReturnReportLog(new[] { a, b }, stock, new[] { "들풀" });

            Assert.That(reports.IsNewMaterial("들풀"), Is.False, "전에 얻었다 다 쓴 재료");
            Assert.That(reports.IsNewMaterial("숲버섯"), Is.False, "가진 재료");
            Assert.That(reports.IsNewMaterial("숲 송로"), Is.True);
            Assert.That(reports.Confirm("a"), Is.EqualTo(ReportConfirmResult.Confirmed));
            Assert.That(reports.IsNewMaterial("숲 송로"), Is.True, "같은 날 두 보고의 같은 새 재료는 둘 다 처음");
        }

        private static int Total(MaterialStock stock) => stock.All().Sum(entry => entry.Count);
    }
}
