// 응대 수첩의 「같은 원인」은 이번 방문에서 찾은 단서끼리만 묶는지 확인한다.
// 다시 온 손님은 지난 방문 단서가 수첩에 남아 있어, 이번에 처음 누른 단서가 「같은 원인」으로 붙으면 안 된다.
// 첫 표현이 다른 줄(대사 ↔ 초상화)에 있는 「같은 원인」은 그 첫 표현을 가리켜야 한다. 바로 위의 다른 원인 태그(예: 수인 마법사의
// 「지팡이」 아래 「짐승 귀와 꼬리」)에 매단 것처럼 보이면 안 된다.
using System.Collections.Generic;
using System.Linq;
using DOB.UI;
using NUnit.Framework;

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

        // 예전 저장에는 같은 종족 원인을 가리킨 대사·초상이 서로 다른 줄에 있다.
        // 정렬 도우미가 태그를 옆의 다른 원인에 매달지 않는지 두 발견 순서로 확인한다.
        [TestCase(true)]
        [TestCase(false)]
        public void LegacyDialogueAndPortraitRowsPointToTheirSharedCauseInEitherDiscoveryOrder(bool dialogueFirst)
        {
            var smell = new FoundClue { key = "race.beastfolk.poison/Dialogue/톡 쏘는 냄새", cause = "race.beastfolk.poison", source = ClueSource.Line };
            var ears = new FoundClue { key = "race.beastfolk.poison/Observation", cause = "race.beastfolk.poison", source = ClueSource.Portrait };
            var staff = new FoundClue { key = "job.mage.heat/Observation", cause = "job.mage.heat", source = ClueSource.Portrait };
            var found = dialogueFirst ? new List<FoundClue> { smell, staff, ears } : new List<FoundClue> { ears, staff, smell };
            var line = found.Where(c => c.source == ClueSource.Line).ToList();
            var portrait = found.Where(c => c.source != ClueSource.Line).ToList();
            var lineRows = GuestDialogueView.GroupByCause(line, found);
            var portraitRows = GuestDialogueView.GroupByCause(portrait, found);

            Assert.That(portraitRows.Single(r => r.clue == staff).same, Is.False, "지팡이는 제 원인의 첫 단서");
            Assert.That(GuestDialogueView.SameCauseElsewhere(staff, portrait, found), Is.Null);
            var later = dialogueFirst ? ears : smell;
            var first = dialogueFirst ? smell : ears;
            var laterSection = dialogueFirst ? portrait : line;
            var laterRows = dialogueFirst ? portraitRows : lineRows;
            Assert.That(laterRows.Single(r => r.clue == later).same, Is.True, "같은 원인의 두 번째 표현");
            Assert.That(GuestDialogueView.SameCauseElsewhere(later, laterSection, found), Is.SameAs(first),
                "다른 줄의 첫 표현을 가리킨다 (바로 위 지팡이가 아님)");
            Assert.That((dialogueFirst ? lineRows : portraitRows).Single(r => r.clue == first).same, Is.False);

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
