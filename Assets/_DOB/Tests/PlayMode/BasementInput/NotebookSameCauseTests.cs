// 응대 수첩의 「같은 원인」은 이번 방문에서 찾은 단서끼리만 묶는지 확인한다.
// 다시 온 손님은 지난 방문 단서가 수첩에 남아 있어, 이번에 처음 누른 단서가 「같은 원인」으로 붙으면 안 된다.
// 첫 표현이 다른 줄(대사 ↔ 초상화)에 있는 「같은 원인」은 그 첫 표현을 가리켜야 한다. 바로 위의 다른 원인 태그(예: 수인 마법사의
// 「지팡이」 아래 「짐승 귀와 꼬리」)에 매단 것처럼 보이면 안 된다.
using System.Collections.Generic;
using System.Linq;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using DOB.UI;
using NUnit.Framework;
using UnityEngine;

namespace DOB.Tests
{
    public sealed class NotebookSameCauseTests
    {
        private static FoundClue Clue(string key, string cause) => new FoundClue { key = key, cause = cause, tag = key };

        [Test]
        public void AClueFoundOnAnEarlierVisitDoesNotMakeThisVisitsFirstClueASameCause()
        {
            var old = Clue("old", "c1");
            var now = Clue("now", "c1");
            var thisVisit = new HashSet<string> { "now" };
            var all = new List<FoundClue> { old, now };

            var grouped = GuestDialogueView.GroupByCause(all, all, c => thisVisit.Contains(c.key));

            Assert.That(grouped.Select(g => (g.clue.key, g.same)),
                Is.EqualTo(new[] { ("old", false), ("now", false) }), "지난 방문 단서는 묶지 않고, 이번 첫 단서는 보통 태그");
        }

        [Test]
        public void TwoCluesOfOneCauseFoundThisVisitStillGroupUnderTheFirst()
        {
            var old = Clue("old", "c1");
            var first = Clue("a", "c1");
            var other = Clue("x", "c2");
            var second = Clue("b", "c1");
            var thisVisit = new HashSet<string> { "a", "x", "b" };
            var all = new List<FoundClue> { old, first, other, second };

            var grouped = GuestDialogueView.GroupByCause(all, all, c => thisVisit.Contains(c.key));

            Assert.That(grouped.Select(g => (g.clue.key, g.same)),
                Is.EqualTo(new[] { ("old", false), ("a", false), ("b", true), ("x", false) }), "이번 방문의 두 번째 표현만 첫 표현 아래에 매단다");
        }

        // 출시 규칙으로 1층 수인 마법사 방문을 만든다. 대사가 수인 원인(톡 쏘는 냄새)을 고른 시드를 쓴다.
        private static GuestDialogueVisit BeastMageVisit()
        {
            var rules = Resources.Load<GuestDialogueRules>("SO_GuestDialogueRules");
            Assert.That(rules, Is.Not.Null);
            for (int seed = 0; seed < 200; seed++)
            {
                var visit = GuestDialogueGenerator.Generate(rules, new GuestVisitInput
                {
                    GuestId = "g-beast-mage", VisitId = "v1", GuestName = "시험 손님", Day = 1, Floor = 1, Race = "수인", Job = "마법사"
                }, new System.Random(seed));
                if (visit.Clues.Any(c => c.Channel == DialogueClueChannel.Dialogue && c.CauseId == "race.beastfolk.poison"))
                    return visit;
            }
            Assert.Fail("수인 원인 대사를 고르는 시드가 없습니다.");
            return null;
        }

        // 응대 화면이 누를 때 만드는 것과 같은 모양의 수첩 단서 (대사 키워드 · 초상 단서).
        private static FoundClue Found(GuestDialogueData data, string cause, ClueSource source)
        {
            if (source == ClueSource.Line)
            {
                var k = data.keywords.First(m => m.cause == cause);
                return new FoundClue { key = k.key, cause = k.cause, tag = k.phrase, risk = k.risk, delta = k.delta, source = ClueSource.Line };
            }
            var m2 = data.clues.First(m => m.cause == cause);
            return new FoundClue
            {
                key = m2.key, cause = m2.cause, tag = string.IsNullOrEmpty(m2.tagName) ? m2.description : m2.tagName,
                risk = m2.risk, delta = m2.delta, source = ClueSource.Portrait
            };
        }

        [TestCase(true, TestName = "BeastMage_DialogueFirst_EarsPointAtTheSmellNotTheStaff")]
        [TestCase(false, TestName = "BeastMage_EarsFirst_SmellPointsAtTheEarsNotAnything")]
        public void ABeastMagesEarsAreTheSameCauseAsTheSmellNeverAsTheStaff(bool dialogueFirst)
        {
            var visit = BeastMageVisit();
            var data = FirstGuestDialogue.BuildDisplayData(visit);
            var smell = Found(data, "race.beastfolk.poison", ClueSource.Line);
            var ears = Found(data, "race.beastfolk.poison", ClueSource.Portrait);
            var staff = Found(data, "job.mage.heat", ClueSource.Portrait);
            Assert.That(staff.cause, Is.Not.EqualTo(ears.cause), "지팡이와 짐승 귀는 다른 원인");

            var found = dialogueFirst ? new List<FoundClue> { smell, staff, ears } : new List<FoundClue> { ears, staff, smell };
            foreach (var c in found) Assert.That(visit.Discover(c.key), Is.True, c.key);
            bool ThisVisit(FoundClue c) => visit.IsDiscovered(c.key);
            var line = found.Where(c => c.source == ClueSource.Line).ToList();
            var portrait = found.Where(c => c.source != ClueSource.Line).ToList();
            var lineRows = GuestDialogueView.GroupByCause(line, found, ThisVisit);
            var portraitRows = GuestDialogueView.GroupByCause(portrait, found, ThisVisit);

            Assert.That(portraitRows.Single(r => r.clue == staff).same, Is.False, "지팡이는 제 원인의 첫 단서");
            Assert.That(GuestDialogueView.SameCauseElsewhere(staff, portrait, found, ThisVisit), Is.Null);
            var later = dialogueFirst ? ears : smell;
            var first = dialogueFirst ? smell : ears;
            var laterSection = dialogueFirst ? portrait : line;
            var laterRows = dialogueFirst ? portraitRows : lineRows;
            Assert.That(laterRows.Single(r => r.clue == later).same, Is.True, "같은 원인의 두 번째 표현");
            Assert.That(GuestDialogueView.SameCauseElsewhere(later, laterSection, found, ThisVisit), Is.SameAs(first),
                "다른 줄의 첫 표현을 가리킨다 (바로 위 지팡이가 아님)");
            Assert.That((dialogueFirst ? lineRows : portraitRows).Single(r => r.clue == first).same, Is.False);

            // 수첩 셈: 같은 원인은 대사·관찰 어느 쪽을 먼저 찾아도 독 +1 한 번, 마법사 열 보정은 −1 그대로(표시는 0).
            Assert.That(visit.NotebookRisk("독"), Is.EqualTo(1), "수인 원인은 한 번만 센다");
            Assert.That(visit.NotebookRisk("열"), Is.EqualTo(0), "마법사의 열 낮춤은 수인 단서와 섞이지 않는다");
        }

        [Test]
        public void ASameCauseInTheSameSectionHangsUnderItsFirstAndNamesNoOtherAnchor()
        {
            var a = Clue("a", "c1");
            var x = Clue("x", "c2");
            var b = Clue("b", "c1");
            var all = new List<FoundClue> { a, x, b };

            var grouped = GuestDialogueView.GroupByCause(all, all);

            Assert.That(grouped.Select(g => (g.clue.key, g.same)), Is.EqualTo(new[] { ("a", false), ("b", true), ("x", false) }),
                "같은 줄의 두 번째 표현은 첫 표현 바로 아래");
            Assert.That(GuestDialogueView.SameCauseElsewhere(b, all, all), Is.Null, "같은 줄이면 따로 이름을 적지 않는다");
            Assert.That(GuestDialogueView.SameCauseElsewhere(Clue("solo", null), all, all), Is.Null, "원인이 없으면 묶지 않는다");
        }
    }
}
