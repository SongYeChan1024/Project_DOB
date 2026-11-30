// 찾은 단서 보관소(ClueLog) 단위 검증 (이슈 #82 PR 3a, found-clues 명세).
// 의사코드: 저장된 단서로 열고 오늘 단서를 더한 뒤, 순서·중복 거절·잘못된 단서 거절을 확인한다.
using DOB.Define;
using DOB.Systems;
using NUnit.Framework;

namespace DOB.Tests
{
    public sealed class ClueLogTests
    {
        private static ClueRecord Clue(string guestId, string key) =>
            new ClueRecord(guestId, "인간", "전사", "1층", key, "젖은 장화", "냉기", 1, "wet", 0, 0);

        [Test]
        public void KeepsDayStartThenTodayAndEachGuestsClueOnce()
        {
            var log = new ClueLog(new[] { Clue("g1", "line:a"), Clue("g1", "line:a"), Clue("", "line:b"), null });
            Assert.That(log.DayStart.Count, Is.EqualTo(1), "저장의 중복·잘못된 단서는 건너뛴다");

            Assert.That(log.Add(Clue("g1", "line:a")), Is.False, "어제 찾은 단서는 다시 보관하지 않는다");
            Assert.That(log.Add(Clue("g2", "line:a")), Is.True, "다른 손님의 같은 단서는 따로 남는다");
            Assert.That(log.Add(Clue("g2", "line:a")), Is.False, "화면 재열기·중복 알림");
            Assert.That(log.Add(Clue("g2", null)), Is.False);
            Assert.That(log.Add(null), Is.False);

            Assert.That(log.Today.Count, Is.EqualTo(1));
            Assert.That(log.All.Count, Is.EqualTo(2));
            Assert.That((log.All[0].GuestId, log.All[1].GuestId), Is.EqualTo(("g1", "g2")), "일차 시작까지 → 오늘 순서");
        }
    }
}
