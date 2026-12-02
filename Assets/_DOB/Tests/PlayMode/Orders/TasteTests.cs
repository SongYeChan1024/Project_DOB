// TasteTests — 입맛 채점(taste-scoring)·싫어하는 맛(disliked-taste) 명세의 태그 고정·이전 저장 보충·접시 채점 시나리오를 검증한다.
// 의사코드: Resources의 SO_TasteRules(💡 기획 표 값)를 읽어 TasteDraw·TasteJudge·GuestLedger를 직접 부른다.
//   좋아하는 맛 불변 기대값은 싫어하는 맛을 더하기 전 코드(main 7d4a92c)로 뽑아 둔 값이다.
using System.Linq;
using DOB.Define;
using DOB.Systems;
using NUnit.Framework;
using UnityEngine;

namespace DOB.Tests
{
    public sealed class TasteTests
    {
        private static TasteRules Rules()
        {
            var rules = Resources.Load<TasteRules>(TasteRules.ResourceName);
            Assert.That(rules, Is.Not.Null, "Resources/SO_TasteRules");
            return rules;
        }

        [Test]
        public void TheTasteRulesAssetIsValid() => Assert.That(Rules().Validate(), Is.Null);

        [Test]
        public void ARaceWithASignatureKeepsItAndAddsADifferentTaste()
        {
            for (int i = 0; i < 50; i++)
            {
                var tastes = TasteDraw.Draw(Rules(), "guest" + i, "하플링");
                Assert.That(tastes[0], Is.EqualTo("달콤"));
                Assert.That(tastes[1], Is.Not.EqualTo("달콤"));
                Assert.That(Rules().Flavors, Does.Contain(tastes[1]));
            }
        }

        [Test]
        public void AHumanGetsTwoDifferentRandomTastes()
        {
            for (int i = 0; i < 50; i++)
            {
                var tastes = TasteDraw.Draw(Rules(), "guest" + i, "인간");
                Assert.That(tastes.Length, Is.EqualTo(2));
                Assert.That(tastes[0], Is.Not.EqualTo(tastes[1]));
            }
        }

        [Test]
        public void TheSameGuestIdAlwaysGetsTheSameTastes() =>
            Assert.That(TasteDraw.Draw(Rules(), "abc123", "인간"), Is.EqualTo(TasteDraw.Draw(Rules(), "abc123", "인간")));

        [Test]
        public void ALedgerFillsMissingTastesOfAnOlderSaveOnce()
        {
            var old = new GuestRecord("g1", "하루", "수인", "사제", null, 3);
            var first = new GuestLedger(new[] { old }, Rules()).Find("g1");
            var again = new GuestLedger(new[] { old }, Rules()).Find("g1");
            Assert.That(first.Tastes.Count, Is.EqualTo(2));
            Assert.That(first.Tastes[0], Is.EqualTo("고소"), "수인 대표 맛");
            Assert.That(again.Tastes, Is.EqualTo(first.Tastes), "다시 읽어도 같다");
            Assert.That(first.Affinity, Is.EqualTo(3), "장기 상태는 그대로");
        }

        [Test]
        public void ExistingTastesAreKeptAndSurviveSettlement()
        {
            var rules = ScriptableObject.CreateInstance<AffinityRules>();
            try
            {
                var guest = new GuestRecord("g1", "하루", "인간", "전사", null, 0, false, 1, new[] { "쌉쌀", "쿰쿰" });
                var ledger = new GuestLedger(new[] { guest }, Rules());
                ledger.SettleDay(rules, 1, null, new[] { new VisitAffinity("g1", "v1", ServiceVisitEnd.Dispatched, 0, 0, 0, 2) }, null);
                Assert.That(ledger.Find("g1").Tastes, Is.EqualTo(new[] { "쌉쌀", "쿰쿰" }));
                Assert.That(ledger.Find("g1").Affinity, Is.EqualTo(2));
            }
            finally { Object.DestroyImmediate(rules); }
        }

        [TestCase(new[] { "고소", "향긋" }, true, 2)]
        [TestCase(new[] { "고소", "달콤" }, false, 0)]
        [TestCase(new[] { "진한", "달콤" }, false, -2)]
        public void TasteScoreCountsTheGuestsTastesInTheDish(string[] guest, bool garlic, int expected)
        {
            var dish = TasteJudge.DishFlavors(Rules(), "구운 빵", garlic ? new[] { "마늘" } : null);
            Assert.That(TasteJudge.Score(guest, dish), Is.EqualTo(expected));
        }

        [Test]
        public void ANewGuestDrawnForTheDayHasTastes()
        {
            var settings = ScriptableObject.CreateInstance<ServiceRosterSettings>();
            var pool = Resources.Load<GuestArrivalPool>(GuestArrivalPool.ResourceName);
            try
            {
                var roster = DailyRoster.Compose(settings, pool, 1, null, null, 0, new System.Random(3), Rules());
                Assert.That(roster, Is.Not.Empty);
                Assert.That(roster.All(g => g.Tastes.Count == 2), Is.True);
                Assert.That(roster[0].Tastes, Is.EqualTo(TasteDraw.Draw(Rules(), roster[0].GuestId, roster[0].Race)));
                Assert.That(roster.All(g => g.Dislikes.Count == Rules().DislikeCount && !g.Dislikes.Intersect(g.Tastes).Any()), Is.True, "신규 손님의 싫어하는 맛");
                Assert.That(roster[0].Dislikes, Is.EqualTo(TasteDraw.DrawDislikes(Rules(), roster[0].GuestId, roster[0].Tastes)));
            }
            finally { Object.DestroyImmediate(settings); }
        }

        [Test]
        public void DislikesAreCandidatesThatDoNotOverlapTheLikes()
        {
            Assert.That(Rules().DislikeCount, Is.EqualTo(1), "💡 1개");
            foreach (string race in new[] { "인간", "엘프", "수인", "드워프", "하플링" })
                for (int i = 0; i < 50; i++)
                {
                    var likes = TasteDraw.Draw(Rules(), "guest" + i, race);
                    var dislikes = TasteDraw.DrawDislikes(Rules(), "guest" + i, likes);
                    Assert.That(dislikes.Length, Is.EqualTo(1));
                    Assert.That(Rules().Flavors, Does.Contain(dislikes[0]));
                    Assert.That(likes, Does.Not.Contain(dislikes[0]), race + i);
                }
        }

        [Test]
        public void TheSameGuestIdAlwaysGetsTheSameDislikes()
        {
            var likes = TasteDraw.Draw(Rules(), "abc123", "인간");
            Assert.That(TasteDraw.DrawDislikes(Rules(), "abc123", likes), Is.EqualTo(TasteDraw.DrawDislikes(Rules(), "abc123", likes)));
            var guest = new GuestRecord("abc123", "하루", "인간", "전사", null);
            Assert.That(TasteDraw.Fill(Rules(), guest).Dislikes, Is.EqualTo(TasteDraw.Fill(Rules(), guest).Dislikes));
        }

        // 싫어하는 맛은 다른 시드로 뽑으므로 좋아하는 맛은 변경 전과 같다.
        [TestCase("abc123", "인간", "상큼", "달콤")]
        [TestCase("guest7", "엘프", "향긋", "달콤")]
        [TestCase("g1", "수인", "고소", "알싸")]
        [TestCase("guest42", "인간", "향긋", "담백")]
        public void LikesAreTheSameAsBeforeDislikesExisted(string id, string race, string first, string second)
        {
            Assert.That(TasteDraw.Draw(Rules(), id, race), Is.EqualTo(new[] { first, second }));
            Assert.That(TasteDraw.Fill(Rules(), new GuestRecord(id, "하루", race, "전사", null)).Tastes, Is.EqualTo(new[] { first, second }));
        }

        [Test]
        public void TooFewCandidatesForTheLikesAndDislikesAreAnError()
        {
            var rules = ScriptableObject.CreateInstance<TasteRules>();
            try
            {
                JsonUtility.FromJsonOverwrite("{\"flavors\":[\"고소\",\"담백\"],\"dislikeCount\":1}", rules);
                Assert.That(rules.Validate(), Is.Not.Null, "좋아하는 맛 2 + 싫어하는 맛 1 > 후보 2");
                JsonUtility.FromJsonOverwrite("{\"flavors\":[\"고소\",\"담백\",\"진한\"],\"dislikeCount\":1}", rules);
                Assert.That(rules.Validate(), Is.Null);
                JsonUtility.FromJsonOverwrite("{\"flavors\":[\"고소\",\"담백\",\"진한\"],\"dislikeCount\":2}", rules);
                Assert.That(rules.Validate(), Is.Not.Null);
            }
            finally { Object.DestroyImmediate(rules); }
        }

        [Test]
        public void ALedgerFillsMissingDislikesOfAnOlderSaveAndKeepsTheRest()
        {
            var old = new GuestRecord("g1", "하루", "인간", "전사", "독", 7, false, 3, new[] { "쌉쌀", "쿰쿰" }, 2);
            var first = new GuestLedger(new[] { old }, Rules()).Find("g1");
            var again = new GuestLedger(new[] { old }, Rules()).Find("g1");
            Assert.That(first.Dislikes.Count, Is.EqualTo(1));
            Assert.That(first.Dislikes, Is.EqualTo(TasteDraw.DrawDislikes(Rules(), "g1", new[] { "쌉쌀", "쿰쿰" })));
            Assert.That(again.Dislikes, Is.EqualTo(first.Dislikes), "다시 읽어도 같다");
            Assert.That((first.Tastes, first.Affinity, first.ReturnDay, first.Visits, first.Weakness),
                Is.EqualTo((old.Tastes, 7, 3, 2, "독")), "좋아하는 맛·장기 상태는 그대로");
            var settled = first.WithState(9, false, 4, 3).WithTastes(new[] { "쌉쌀", "쿰쿰" });
            Assert.That(settled.Dislikes, Is.EqualTo(first.Dislikes), "사본도 싫어하는 맛을 잃지 않는다");
        }
    }
}
