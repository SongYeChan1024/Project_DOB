using System.Collections.Generic;
using DOB.Define;
using DOB.Systems;
using NUnit.Framework;

namespace DOB.Tests
{
    public sealed class DayCycleTests
    {
        [Test]
        public void FirstDayStartsAtPreparationAndLaterDaysAtMorningReport()
        {
            // 하루 영업 순서: 1일차는 귀환 보고 없이 영업 준비(시장)부터, 2일차부터는 귀환 보고부터.
            var cycle = new DayCycle();
            var seen = new List<DayPhase>();
            cycle.PhaseChanged += seen.Add;
            cycle.Begin(1);
            Assert.That(cycle.Phase, Is.EqualTo(DayPhase.Preparation));
            Assert.That(cycle.TryComplete(DayPhase.MorningReport, out _), Is.False, "1일차에는 확정할 귀환 보고가 없다");
            Assert.That(cycle.TrySettle(true, out _), Is.False, "문을 열기 전에는 정산하지 않는다");
            Assert.That(cycle.TryComplete(DayPhase.Preparation, out _), Is.True, "문 열기");
            Assert.That(cycle.TryComplete(DayPhase.Preparation, out _), Is.False, "문 열기 연속 클릭은 한 번만");
            Assert.That(cycle.Phase, Is.EqualTo(DayPhase.Service));
            CollectionAssert.AreEqual(new[] { DayPhase.Preparation, DayPhase.Service }, seen);
            cycle.Begin(2);
            Assert.That(cycle.Phase, Is.EqualTo(DayPhase.MorningReport));
            Assert.That(cycle.Day, Is.EqualTo(2));
        }

        [Test]
        public void PhasesAdvanceInOrderAndDuplicateRequestsDoNotSkip()
        {
            var cycle = new DayCycle();
            var seen = new List<DayPhase>();
            cycle.PhaseChanged += seen.Add;
            cycle.Begin(2);

            Assert.That(cycle.TryComplete(DayPhase.Preparation, out _), Is.False, "아침보고 중 준비 완료 요청은 거절");
            Assert.That(cycle.TryComplete(DayPhase.MorningReport, out _), Is.True);
            Assert.That(cycle.TryComplete(DayPhase.MorningReport, out _), Is.False, "같은 확인 두 번은 한 번만");
            Assert.That(cycle.TryComplete(DayPhase.Preparation, out _), Is.True);
            Assert.That(cycle.TryComplete(DayPhase.Preparation, out _), Is.False, "문 열기 연속 클릭은 한 번만");
            Assert.That(cycle.TryComplete(DayPhase.Service, out _), Is.False, "영업은 화면 확인으로 끝나지 않음");
            Assert.That(cycle.TrySettle(true, out _), Is.True);
            CollectionAssert.AreEqual(new[] { DayPhase.MorningReport, DayPhase.Preparation, DayPhase.Service, DayPhase.Closing }, seen);
        }

        [Test]
        public void ServiceHasNoClockAndSettlesOnceWhenAllVisitsEnd()
        {
            var cycle = new DayCycle();
            cycle.Begin(2);
            Assert.That(cycle.TrySettle(true, out _), Is.False, "영업 전에는 정산 불가");
            cycle.TryComplete(DayPhase.MorningReport, out _);
            cycle.TryComplete(DayPhase.Preparation, out _);
            Assert.That(cycle.TrySettle(false, out _), Is.False, "남은 방문이 있으면 영업 계속");
            Assert.That(cycle.Phase, Is.EqualTo(DayPhase.Service));
            Assert.That(cycle.TrySettle(true, out _), Is.True, "마지막 방문이 끝나면 바로 마감·정산");
            Assert.That(cycle.Phase, Is.EqualTo(DayPhase.Closing));
            Assert.That(cycle.TrySettle(true, out _), Is.False, "두 번째 정산은 거절");
            Assert.That(cycle.IsSettled, Is.True);
        }

        [Test]
        public void DemoEndsOnlyFromClosingWhenEnoughGuestsWereServed()
        {
            var cycle = new DayCycle();
            cycle.Begin(1);
            cycle.TryComplete(DayPhase.Preparation, out _);
            Assert.That(cycle.TryEndDemo(12, 12, out _), Is.False, "영업 중에는 엔딩으로 가지 않는다");
            cycle.TrySettle(true, out _);
            Assert.That(cycle.TryEndDemo(11, 12, out _), Is.False, "11명 이하면 다음 일차로 간다");
            Assert.That(cycle.Phase, Is.EqualTo(DayPhase.Closing));
            Assert.That(cycle.TryEndDemo(12, 12, out _), Is.True);
            Assert.That(cycle.Phase, Is.EqualTo(DayPhase.DemoEnding));
            Assert.That(cycle.TryEndDemo(12, 12, out _), Is.False, "엔딩 전환은 한 번만");
        }

        [Test]
        public void GuestbookCompletesOnceAndIgnoresDuplicateVisits()
        {
            var log = new GuestbookLog(3f);
            int completed = 0;
            log.EntryCompleted += _ => completed++;
            Assert.That(log.AllComplete, Is.True, "글이 없으면(돌려보냄) 막지 않음");
            Assert.That(log.TryBegin("haru", "visit-1", "하루", "맛있어요"), Is.True);
            Assert.That(log.TryBegin("haru", "visit-1", "하루", "맛있어요"), Is.False);
            Assert.That(log.TryBegin("", "visit-2", "?", "?"), Is.False);
            Assert.That(log.AllComplete, Is.False);
            Assert.That(log.StartWriting("visit-1"), Is.True, "손님이 방명록 앞에서 쓰기 시작");
            log.Tick(2f);
            log.Tick(0f);
            Assert.That(completed, Is.Zero, "정지 중에는 작성 시간이 흐르지 않음");
            log.Tick(1f);
            log.Tick(5f);
            Assert.That(completed, Is.EqualTo(1));
            Assert.That(log.AllComplete, Is.True);
        }

        [Test]
        public void PastGuestbookLinesCarryOverAndOnlyCompletedLinesJoinTheArchive()
        {
            var log = new GuestbookLog(3f, new[] { new GuestbookProgress("haru", "day1-visit", "하루", "어제의 빵", 0f) });
            Assert.That(log.Past.Count, Is.EqualTo(1));
            Assert.That(log.Entries, Is.Empty, "지난 글은 오늘 글이 아니다");
            Assert.That(log.AllComplete, Is.True, "지난 글은 마감을 막지 않는다");
            Assert.That(log.Snapshot(), Is.Empty, "지난 글은 수동 저장 진행에 들지 않는다");
            log.TryBegin("bori", "day2-a", "보리", "스튜");
            log.StartWriting("day2-a");
            log.Tick(3f);
            log.TryBegin("sol", "day2-b", "솔", "쓰는 중");
            var archive = log.Archive();
            Assert.That(archive.ConvertAll(e => e.VisitId), Is.EqualTo(new[] { "day1-visit", "day2-a" }), "지난 글 뒤에 오늘 완성된 글만 붙는다");
            Assert.That(archive[1].RemainingSeconds, Is.Zero);
            Assert.That(log.Past.Count, Is.EqualTo(1), "Archive는 상태를 바꾸지 않는다");
        }

        // guestbook-writing (이슈 #82 PR 5): 서빙 때 등록한 글은 손님이 쓰기 시작할 때까지 시간이 흐르지 않는다.
        [Test]
        public void GuestbookLinesWaitUntilTheGuestStartsWriting()
        {
            var log = new GuestbookLog(3f);
            var completed = new System.Collections.Generic.List<string>();
            log.EntryCompleted += e => completed.Add(e.VisitId);
            Assert.That(log.TryBegin("haru", "v1", "하루", "맛있어요"), Is.True);
            log.Tick(10f);
            Assert.That((log.Entries[0].IsComplete, log.AllComplete, completed.Count), Is.EqualTo((false, false, 0)), "등록만 한 글은 시간이 지나도 미완성");
            Assert.That(log.StartWriting("missing"), Is.False, "없는 방문");
            Assert.That(log.StartWriting("v1"), Is.True);
            Assert.That(log.StartWriting("v1"), Is.False, "이미 시작한 글");
            log.Tick(2f);
            Assert.That(completed, Is.Empty);
            log.Tick(1f);
            log.Tick(1f);
            CollectionAssert.AreEqual(new[] { "v1" }, completed, "시작 뒤 쓰는 시간이 지나면 완성 알림 한 번");
            Assert.That(log.StartWriting("v1"), Is.False, "완성한 글");

            // 쓰는 시간 0: 등록과 동시에 완성되고, 도착해서 시작할 것이 없다.
            var instant = new GuestbookLog(0f);
            int instantDone = 0;
            instant.EntryCompleted += _ => instantDone++;
            instant.TryBegin("bori", "v2", "보리", "스튜");
            Assert.That((instant.AllComplete, instantDone, instant.StartWriting("v2")), Is.EqualTo((true, 1, false)));

            // 저장 왕복: 시작하지 않은 글도 남은 시간 그대로 저장되고, 복원한 글은 시작 없이 시간이 흐른다.
            var waiting = new GuestbookLog(3f);
            waiting.TryBegin("sol", "v3", "솔", "쓰는 중");
            var saved = waiting.Snapshot();
            Assert.That(saved[0].RemainingSeconds, Is.EqualTo(3f));
            var restored = new GuestbookLog(3f);
            int restoredDone = 0;
            restored.EntryCompleted += _ => restoredDone++;
            Assert.That(restored.Restore(saved[0].GuestId, saved[0].VisitId, saved[0].GuestName, saved[0].Line, saved[0].RemainingSeconds), Is.True);
            Assert.That(restored.StartWriting("v3"), Is.False, "복원한 글은 이미 시작한 상태");
            restored.Tick(3f);
            Assert.That((restoredDone, restored.AllComplete), Is.EqualTo((1, true)));
            Assert.That(restored.Archive().ConvertAll(e => e.VisitId), Is.EqualTo(new[] { "v3" }));
        }

        [Test]
        public void ArchivedGuestbookLinesKeepTheDayTheyWereWritten()
        {
            // 방명록 일차별 보기 (홍준우 2026-11-30): 오늘 글에는 오늘 일차를, 지난 글은 받은 일차를 그대로 넘긴다
            var log = new GuestbookLog(0f, new[] { new GuestbookProgress("haru", "v1", "하루", "어제의 빵", 0f, 1), new GuestbookProgress("old", "v0", "솔", "옛 저장", 0f) }, 2);
            log.TryBegin("bori", "v2", "보리", "스튜");
            var archive = log.Archive();
            Assert.That(archive.ConvertAll(e => e.Day), Is.EqualTo(new int?[] { 1, null, 2 }));
            var roundTrip = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(GuestbookProgress));
            using (var stream = new System.IO.MemoryStream())
            {
                roundTrip.WriteObject(stream, archive[2]);
                stream.Position = 0;
                Assert.That(((GuestbookProgress)roundTrip.ReadObject(stream)).Day, Is.EqualTo(2), "저장 왕복 뒤에도 일차가 남는다");
            }
        }
    }
}
