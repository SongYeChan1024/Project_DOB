// 방문 원인 → 주방 근거 계약. 미선택 원인을 회상한 뒤의 키, 중복 발견, 부호와 방문 경계를 확인한다.
using System.Linq;
using DOB.Define;
using DOB.Systems;
using NUnit.Framework;
using UnityEngine;

namespace DOB.Tests
{
    public sealed class KitchenRiskEvidenceTests
    {
        private sealed class FirstChoice : System.Random
        {
            public override int Next(int maxValue) => 0;
        }

        private static GuestDialogueVisit Visit(int floor) => GuestDialogueGenerator.Generate(
            Resources.Load<GuestDialogueRules>("SO_GuestDialogueRules"),
            new GuestVisitInput
            {
                GuestId = "g", VisitId = "v", Day = 2, Floor = floor, EventFloor = 3, EventAxis = "독",
                Race = "수인", Job = "사제", PersonalWeakness = "독", IsTired = true
            }, new FirstChoice());

        [Test]
        public void RememberingAnUnspokenFloorOrEventDoesNotDiscoverAnExpression()
        {
            var visit = Visit(3);
            Assert.That(visit.KnownCauses, Is.Empty);
            Assert.That(visit.NotebookRisk("체력"), Is.Null);
            Assert.That(visit.Clues.Any(c => c.CauseId == "floor.3.stamina"), Is.False);
            var news = visit.Clues.Single(c => c.Channel == DialogueClueChannel.News);
            Assert.That(visit.Clues.Any(c => c.CauseId == news.CauseId && c.Channel == DialogueClueChannel.Dialogue), Is.False);
            Assert.That(visit.RememberCause("floor.3.stamina"), Is.True);
            Assert.That(visit.RememberCause(news.CauseId), Is.True);
            Assert.That(visit.KnownCauses.Select(c => (c.Condition.SourceLabel(), c.ItemName, c.Delta)), Is.EqualTo(new[]
            {
                ("던전", "3층 체력", 1), ("오늘의 이변", "3층 독", 1)
            }));
            Assert.That(visit.KnownCauses.All(c => c.Key == null && c.Text == null && c.Channel == DialogueClueChannel.Remembered), Is.True);
            Assert.That(visit.IsDiscovered(news.Key), Is.False);
            Assert.That(visit.Discover(news.Key), Is.True);
            Assert.That(visit.RememberCause(news.CauseId), Is.False);
            Assert.That(visit.NotebookRisk("독"), Is.EqualTo(1));
            Assert.That(visit.KnownCauses.Count, Is.EqualTo(2));
            var elsewhere = Visit(1);
            Assert.That(elsewhere.RememberCause("floor.3.stamina"), Is.False);
            Assert.That(elsewhere.RememberCause(news.CauseId), Is.False);
            Assert.That(elsewhere.KnownCauses, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DiscoverRememberAndAliasesCountEachSignedCauseOnce(bool rememberFirst)
        {
            var visit = Visit(1);
            var priest = visit.Clues.Single(c => c.Condition == DialogueCondition.Job);
            if (rememberFirst)
            {
                Assert.That(visit.RememberTrait(priest.CauseId), Is.True);
                Assert.That(visit.IsDiscovered(priest.Key), Is.False);
            }
            Assert.That(visit.Discover(priest.Key), Is.True);
            Assert.That(visit.RememberTrait(priest.CauseId), Is.True);
            Assert.That(visit.RememberCause(priest.CauseId), Is.False);
            Assert.That(visit.NotebookRisk("독"), Is.Zero);
            var aliases = visit.Clues.Where(c => c.CauseId == "floor.1.poison").ToArray();
            Assert.That(aliases.Length, Is.GreaterThan(1));
            foreach (var alias in aliases) Assert.That(visit.Discover(alias.Key), Is.True);
            Assert.That(visit.NotebookRisk("독"), Is.Zero, "사제 -1과 층 +1");
            Assert.That(visit.RememberCause("race.beastfolk.poison"), Is.True);
            Assert.That(visit.RememberTrait("race.beastfolk.poison"), Is.True);
            foreach (var clue in visit.Clues.Where(c => c.Condition == DialogueCondition.PersonalWeakness || c.Condition == DialogueCondition.Fatigue))
                visit.Discover(clue.Key);
            Assert.That(visit.NotebookRisk("독"), Is.EqualTo(2));
            Assert.That(visit.NotebookRisk("체력"), Is.EqualTo(1));
            Assert.That(visit.KnownCauses.Select(c => (c.Condition.SourceLabel(), c.ItemName, c.Delta)), Is.EquivalentTo(new[]
            {
                ("직업", "사제", -1), ("던전", "1층 독", 1), ("종족", "수인", 1), ("상태이상", "독 취약", 1), ("상태이상", "지침", 1)
            }));
        }
    }
}
