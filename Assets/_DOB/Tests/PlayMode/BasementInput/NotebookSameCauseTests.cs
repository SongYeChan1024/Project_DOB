// 응대 수첩의 「같은 원인」은 이번 방문에서 찾은 단서끼리만 묶는지 확인한다.
// 다시 온 손님은 지난 방문 단서가 수첩에 남아 있어, 이번에 처음 누른 단서가 「같은 원인」으로 붙으면 안 된다.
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
    }
}
