#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using DOB.UI;
using NUnit.Framework;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        [UnityTest]
        public IEnumerator ContinuingAfterTheTwelfthServiceRestoresClosingAndSettlesOnce()
        {
            yield return CheckInterruptedEnding(12, false);
        }

        [UnityTest]
        public IEnumerator QuittingWithTheClosingGuestbookOpenResumesTheSavedEnding()
        {
            yield return CheckInterruptedEnding(1, true);
        }

        private IEnumerator CheckInterruptedEnding(int count, bool openBook)
        {
            TestGuestRoster.Use(guests: count, queue: 1);
            if (count == 1) TestGuestRoster.UseDemoEnding(1);
            yield return StartFromTitle();
            var s = FindScene();
            for (int i = 0; i < count; i++)
            {
                yield return Until(() => s.Guests.Agents.Any(a => a.Move == GuestAgent.Movement.Queued), "다음 손님");
                var guest = s.Guests.Agents.First(a => a.Move == GuestAgent.Movement.Queued);
                yield return GreetAndSeat(s, guest, 0);
                yield return CookAndServe(s, guest);
                yield return Until(() => guest.Move == GuestAgent.Movement.Gone, "서빙한 손님 퇴장");
            }
            yield return Until(ClosingReached, "마감 진입");
            int closingGold = s.Kitchen.Gold;
            var saves = new FirstServiceSaveStore(directory);
            if (openBook)
            {
                yield return Press(Key.Escape);
                yield return Click("Save");
                Assert.That(PauseMenuText(), Does.Contain("1일차 마감"));
                yield return Click("SaveSlot1");
                if (BasementPauseMenu.IsPaused) yield return Press(Key.Escape);
                StandBeside(s, s.Layout.Guestbook);
                yield return null;
                yield return Press(Key.E);
                Assert.That(((GuestbookBookView)s.Hud.Guestbook).IsOpen, Is.True);
            }
            Assert.That(saves.TryLoadLatest(out var checkpoint), Is.True);
            Assert.That(checkpoint.Slot, Is.EqualTo(openBook ? FirstServiceSaveSlot.Manual : FirstServiceSaveSlot.Auto));
            Assert.That(checkpoint.Day, Is.EqualTo(1), "엔딩을 확인하기 전의 마감 일차");
            Assert.That(checkpoint.Progress.Phase, Is.EqualTo(DayPhase.Closing));
            Assert.That(saves.TryLoad(FirstServiceSaveSlot.DemoComplete, out _), Is.False);

            // 장부를 닫으면 마감이 확정된다. 닫기 입력 없이 씬을 내린 뒤 실제 이어하기를 누른다.
            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(1) && ClosingReached(), "같은 날 마감 복구");
            var resumed = FindScene();
            Assert.That(resumed.Guests.Roster.ServedGuestCount, Is.EqualTo(count));
            Assert.That(resumed.Kitchen.Gold, Is.EqualTo(closingGold));
            if (openBook)
            {
                // 완료 슬롯만 쓸 수 없으면 마감을 보존하고, 다시 장부를 확인했을 때 정산한다.
                var blockedSlot = Directory.CreateDirectory(Path.Combine(directory, "democomplete.json"));
                try
                {
                    yield return EndDayByGuestbook();
                    Assert.That(ClosingReached(), Is.True);
                    Assert.That(saves.TryLoadLatest(out var pending) && pending.Progress?.Phase == DayPhase.Closing, Is.True);
                }
                finally { blockedSlot.Delete(); }
            }
            yield return EndDayByGuestbook();
            yield return Until(() => BasementComposition.Current.Game.Phase == DayPhase.DemoEnding, "복원한 날의 엔딩");
            Assert.That(saves.TryLoad(FirstServiceSaveSlot.DemoComplete, out var demo), Is.True);
            Assert.That((demo.Day, demo.Gold, demo.Progress), Is.EqualTo((1, 50, (DayProgress)null)));
            Assert.That(saves.TryLoadLatest(out var next), Is.True);
            Assert.That((next.Day, next.Gold), Is.EqualTo((2, closingGold)));
            Assert.That(next.YesterdayIncome, Is.EqualTo(closingGold - 50));
            Assert.That(next.PendingReports.Select(r => r.VisitId).Distinct().Count(), Is.EqualTo(count));
            Assert.That(next.PendingReports.Count, Is.EqualTo(count));
            Assert.That(next.Guestbook.Count, Is.EqualTo(count));
            BasementComposition.Current.Game.Settle();
            Assert.That(saves.TryLoadLatest(out var stillNext) && stillNext.SavedAtUtc == next.SavedAtUtc, Is.True);
            Assert.That(saves.TryLoad(FirstServiceSaveSlot.DemoComplete, out var stillDemo) && stillDemo.SavedAtUtc == demo.SavedAtUtc, Is.True);
        }
    }
}
#endif
