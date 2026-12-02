// disliked-taste 명세: 싫어하는 맛이 든 접시의 맛 점수·판매가 감점(한 번, 0 아래 없음), 방문 호감 입맛 점수 불변,
// 서빙 때 방문에 「싫어하는 맛을 먹었다」 기록과 수동 저장 왕복, 저장 스키마 14와 이전 스키마(13) 저장 읽기.
// 의사코드: 기준은 Resources의 SO_Market(💡 기본 2·보너스 최대 2·감점 2)과 SO_TasteRules(마늘 구운 빵 = 고소·담백·향긋)를 쓴다.
//   점수는 PriceJudge·TasteJudge를 직접 부르고, 저장은 실제 저장소로 쓰고 다시 연다. 이전 스키마 파일은 저장한 JSON에서
//   새 칸(dislikes·disliked)을 지우고 번호를 13으로 바꿔 만든다.
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DOB.Define;
using DOB.Systems;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DOB.Tests
{
    public sealed class DislikedTasteTests
    {
        private static MarketRules Market => MarketRules.Load();
        private static TasteRules Tastes => Resources.Load<TasteRules>(TasteRules.ResourceName);
        private static System.Collections.Generic.ICollection<string> GarlicBread() => TasteJudge.DishFlavors(Tastes, "구운 빵", new[] { "마늘" });
        private static MaterialCount[] Garlic() => new[] { new MaterialCount("garlic", 1) };

        private string directory;
        private FirstServiceSaveStore store;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "DOB-DislikeTest-" + Guid.NewGuid().ToString("N"));
            store = new FirstServiceSaveStore(directory);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        [Test]
        public void TheMarketHasTheDislikePenalty() => Assert.That(Market.DislikePenalty, Is.EqualTo(2), "💡 2");

        // 마늘 구운 빵(고소·담백·향긋). 싫어하는 맛은 좋아하는 맛과 겹치지 않는다.
        [TestCase(new[] { "진한", "달콤" }, new[] { "고소" }, 0, TestName = "싫어하는 맛만 → 0")]
        [TestCase(new[] { "향긋", "달콤" }, new[] { "고소" }, 1, TestName = "좋아하는 맛 하나 + 싫어하는 맛 → 1")]
        [TestCase(new[] { "담백", "향긋" }, new[] { "고소" }, 2, TestName = "좋아하는 맛 둘 + 싫어하는 맛 → 2")]
        [TestCase(new[] { "향긋", "달콤" }, new[] { "고소", "담백" }, 1, TestName = "싫어하는 맛 둘이 들어도 한 번")]
        [TestCase(new[] { "담백", "향긋" }, new[] { "쿰쿰" }, 4, TestName = "싫어하는 맛이 없는 접시는 그대로")]
        public void ADislikedFlavorInTheDishTakesThePenaltyOnce(string[] likes, string[] dislikes, int expected)
        {
            Assert.That(PriceJudge.FlavorScore(Market, likes, GarlicBread(), dislikes), Is.EqualTo(expected));
            if (!PriceJudge.HasDisliked(dislikes, GarlicBread()))
                Assert.That(PriceJudge.FlavorScore(Market, likes, GarlicBread(), dislikes), Is.EqualTo(PriceJudge.FlavorScore(Market, likes, GarlicBread())),
                    "싫어하는 맛 없이 부른 것과 같다");
        }

        [Test]
        public void TheScoreNeverGoesBelowZero()
        {
            var market = ScriptableObject.CreateInstance<MarketRules>();
            try
            {
                JsonUtility.FromJsonOverwrite("{\"baseTasteScore\":2,\"maxTasteBonus\":2,\"dislikePenalty\":5}", market);
                Assert.That(PriceJudge.FlavorScore(market, new[] { "향긋" }, GarlicBread(), new[] { "고소" }), Is.Zero);
            }
            finally { Object.DestroyImmediate(market); }
        }

        [Test]
        public void ADislikedOnlyDishSellsAtTheLowestRate()
        {
            int score = PriceJudge.FlavorScore(Market, new[] { "진한", "달콤" }, GarlicBread(), new[] { "고소" });
            Assert.That(PriceJudge.Payment(Market, 8, score, 1), Is.EqualTo((int)Math.Round(8 * 0.6m, MidpointRounding.AwayFromZero) + 1), "반올림(기본가 × 0.6) + 양념 수");
        }

        [Test]
        public void TheVisitTasteScoreIgnoresTheDislike()
        {
            // 좋아하는 맛 둘 + 싫어하는 맛: 방문 호감의 입맛 점수 +2, 금화 맛 점수 2.
            Assert.That(TasteJudge.Score(new[] { "담백", "향긋" }, GarlicBread()), Is.EqualTo(2));
            Assert.That(PriceJudge.FlavorScore(Market, new[] { "담백", "향긋" }, GarlicBread(), new[] { "고소" }), Is.EqualTo(2));
        }

        private static ServiceRosterSettings Settings()
        {
            var settings = ScriptableObject.CreateInstance<ServiceRosterSettings>();
            JsonUtility.FromJsonOverwrite("{\"firstArrivalSeconds\":0,\"baseGuests\":2,\"arrivalMinSeconds\":8,\"arrivalMaxSeconds\":20,\"queueCapacity\":3," +
                "\"waitStartScore\":2,\"scoreStepSeconds\":10,\"leaveAfterSeconds\":30}", settings);
            return settings;
        }

        private static ServiceRoster Open(ServiceRosterSettings settings)
        {
            var roster = new ServiceRoster(settings, new System.Random(7), 2);
            roster.Tick(0f);
            return roster;
        }

        private static void Serve(ServiceRoster roster, string visitId, bool disliked)
        {
            roster.TryBeginGreeting(visitId);
            roster.TryGuide(visitId);
            roster.TrySeat(visitId);
            Assert.That(roster.TryServe(visitId, 2, disliked), Is.True);
            roster.TryEnd(visitId, ServiceVisitEnd.Dispatched);
        }

        private static GuestRecord[] Ledger() =>
            new[] { new GuestRecord("g1", "하루", "인간", "전사", "독", 7, false, 2, new[] { "담백", "향긋" }, 2, new[] { "고소" }) };

        // 서빙 때 남긴 「싫어하는 맛을 먹었다」가 수동 저장 파일을 거쳐 다시 연 명단에도 그대로다.
        [Test]
        public void AteDislikedSurvivesAManualSave()
        {
            var settings = Settings();
            try
            {
                var played = Open(settings);
                played.Admit("v1", "g1");
                played.Tick(played.NextArrivalSeconds);
                played.Admit("v2", "g2");
                Serve(played, "v1", true);
                Serve(played, "v2", false);
                Assert.That((played.Find("v1").AteDisliked, played.Find("v1").TasteScore), Is.EqualTo((true, (int?)2)), "입맛 점수는 그대로 +2");

                var roster = new RosterProgress(played.NextArrivalSeconds, played.ArrivalDue, played.Visits.Select(v =>
                    new VisitProgress(v.VisitId, v.GuestId, v.Stage, v.End, v.FrontWaitSeconds, v.BackWaitSeconds, v.Followed, v.WaitScore, v.TasteScore, -1, v.AteDisliked)));
                store.SavePreparation(FirstServiceSaveSlot.Manual, 2, 50, Garlic(), guests: Ledger(), progress: new DayProgress(DayPhase.Service, null, 60, Garlic(), roster));
                Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Manual, out var loaded), Is.True);
                Assert.That(loaded.SchemaVersion, Is.EqualTo(FirstServiceSaveData.CurrentSchemaVersion));
                Assert.That(loaded.Progress.Roster.Visits.Select(v => v.AteDisliked), Is.EqualTo(new[] { true, false }));
                Assert.That(loaded.Guests.Single().Dislikes, Is.EqualTo(new[] { "고소" }));

                var restored = Open(settings);
                Assert.That(restored.AdmitRestored("v1", "g1") && restored.AdmitRestored("v2", "g2") && restored.Restore(loaded.Progress.Roster), Is.True);
                Assert.That((restored.Find("v1").AteDisliked, restored.Find("v2").AteDisliked), Is.EqualTo((true, false)));
            }
            finally { Object.DestroyImmediate(settings); }
        }

        // 스키마 13 저장: 명부의 싫어하는 맛은 읽을 때 채우고 다른 값은 그대로, 방문은 먹지 않음. 다시 저장해도 같은 싫어하는 맛이다.
        [Test]
        public void ASchemaThirteenSaveFillsDislikesAndReadsVisitsAsNotDisliked()
        {
            var roster = new RosterProgress(3f, false, new[]
                { new VisitProgress("v1", "g1", ServiceVisitStage.Ended, ServiceVisitEnd.Dispatched, 1f, 2f, true, 2, 2, -1, true) });
            store.SavePreparation(FirstServiceSaveSlot.Manual, 2, 50, Garlic(), guests: Ledger(), progress: new DayProgress(DayPhase.Service, null, 60, Garlic(), roster));
            string path = Path.Combine(directory, "manual.json");
            string schemaThirteen = Regex.Replace(File.ReadAllText(path), ",?\"(dislikes|disliked)\":(\\[[^\\]]*\\]|true|false|null)", "").Replace("{,", "{")
                .Replace("\"schemaVersion\":" + FirstServiceSaveData.CurrentSchemaVersion, "\"schemaVersion\":13");
            Assert.That(schemaThirteen, Does.Contain("\"schemaVersion\":13").And.Not.Contain("dislike"));
            File.WriteAllText(path, schemaThirteen);
            File.Delete(path + ".bak");

            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Manual, out var old), Is.True);
            Assert.That(old.Progress.Roster.Visits.Single().AteDisliked, Is.False, "이전 스키마 방문은 먹지 않음");
            var oldGuest = old.Guests.Single();
            Assert.That((oldGuest.HasDislikes, oldGuest.Affinity, oldGuest.ReturnDay, oldGuest.Visits, oldGuest.Weakness), Is.EqualTo((false, 7, 2, 2, "독")));
            Assert.That(oldGuest.Tastes, Is.EqualTo(new[] { "담백", "향긋" }));

            var filled = new GuestLedger(old.Guests, Tastes).Find("g1");
            Assert.That(filled.Dislikes, Is.EqualTo(TasteDraw.DrawDislikes(Tastes, "g1", new[] { "담백", "향긋" })), "같은 규칙으로 채운다");
            Assert.That(filled.Dislikes.Intersect(filled.Tastes), Is.Empty);
            Assert.That((filled.Tastes, filled.Affinity, filled.Visits), Is.EqualTo((oldGuest.Tastes, 7, 2)), "좋아하는 맛·누적 호감·방문 수는 그대로");

            // 새 스키마로 다시 저장하고 불러와도 첫 불러오기 때와 같다.
            store.SavePreparation(FirstServiceSaveSlot.Manual, 2, 50, Garlic(), guests: new GuestLedger(old.Guests, Tastes).Records);
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out var again), Is.True);
            Assert.That((again.SchemaVersion, again.Guests.Single().HasDislikes), Is.EqualTo((FirstServiceSaveData.CurrentSchemaVersion, true)));
            Assert.That(again.Guests.Single().Dislikes, Is.EqualTo(filled.Dislikes));
        }
    }
}
