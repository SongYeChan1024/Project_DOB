// DayProgressTests — 수동 저장(day-save 명세)의 「영업 진행 상태의 저장과 복구」를 System 단위로 검증한다.
// 의사코드: 같은 시드로 연 두 명단 중 하나를 진행시킨 뒤 상태를 RosterProgress로 옮기고, 다른 하나에 AdmitRestored + Restore로 되살려 비교한다.
//           주문·방명록·결과도 같은 방식으로 저장 → 복원하고, 손상된 진행 상태는 Validate가 거절하는지 본다.
using System.Collections.Generic;
using System.Linq;
using DOB.Define;
using DOB.Systems;
using NUnit.Framework;
using UnityEngine;

namespace DOB.Tests
{
    public sealed class DayProgressTests
    {

        private static MaterialCount[] Garlic(int count) => new[] { new MaterialCount("garlic", count) };
        private ServiceRosterSettings settings;

        [SetUp]
        public void SetUp()
        {
            settings = ScriptableObject.CreateInstance<ServiceRosterSettings>();
            JsonUtility.FromJsonOverwrite("{\"firstArrivalSeconds\":0,\"baseGuests\":3,\"arrivalMinSeconds\":8,\"arrivalMaxSeconds\":20,\"queueCapacity\":3," +
                "\"waitStartScore\":2,\"scoreStepSeconds\":10,\"leaveAfterSeconds\":30}", settings);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(settings);

        private ServiceRoster Open(int seed)
        {
            var roster = new ServiceRoster(settings, new System.Random(seed), 3);
            roster.Tick(0f);
            return roster;
        }

        private static RosterProgress Snapshot(ServiceRoster roster) => new RosterProgress(roster.NextArrivalSeconds, roster.ArrivalDue,
            roster.Visits.Select(v => new VisitProgress(v.VisitId, v.GuestId, v.Stage, v.End, v.FrontWaitSeconds, v.BackWaitSeconds, v.Followed, v.WaitScore, v.TasteScore, -1)));

        [Test]
        public void ARestoredRosterMatchesTheSavedOneAndKeepsTheArrivalSchedule()
        {
            var played = Open(7);
            Assert.That(played.Admit("v1", "g1"), Is.True);
            played.Tick(played.NextArrivalSeconds);
            Assert.That(played.Admit("v2", "g2"), Is.True);
            played.TryBeginGreeting("v1");
            played.TryGuide("v1");
            played.TrySeat("v1");
            played.Tick(4f);
            played.TryServe("v1", 2);
            played.TryEnd("v1", ServiceVisitEnd.Dispatched);
            played.TryBeginGreeting("v2");
            var saved = Snapshot(played);

            var restored = Open(7);
            Assert.That(restored.AdmitRestored("v1", "g1") && restored.AdmitRestored("v2", "g2"), Is.True);
            Assert.That(restored.Restore(saved), Is.True);

            Assert.That(restored.NextArrivalSeconds, Is.EqualTo(played.NextArrivalSeconds));
            var first = restored.Find("v1");
            Assert.That((first.End, first.WaitScore, first.TasteScore), Is.EqualTo((ServiceVisitEnd.Dispatched, played.Find("v1").WaitScore, (int?)2)));
            Assert.That(restored.ServedGuestCount, Is.EqualTo(1));
            Assert.That(restored.Find("v2").Stage, Is.EqualTo(ServiceVisitStage.AtEntrance), "응대 중이던 방문은 입구 대기로 돌아간다");
            Assert.That(restored.Find("v2").WaitSeconds, Is.EqualTo(played.Find("v2").WaitSeconds), "대기 시간은 유지");

            // 이후 입장 간격 난수도 같은 순서로 이어진다.
            played.Tick(played.NextArrivalSeconds);
            restored.Tick(restored.NextArrivalSeconds);
            Assert.That(restored.CanAdmit, Is.EqualTo(played.CanAdmit));
        }

        [Test]
        // 데모 검수 4번(2026-12-03): 「따라오세요」 뒤 착석 전에 저장하면 안내 단계와 두 구간을 그대로 잇는다. 응대 중 저장은 입구 대기로 돌아간다.
        public void AVisitSavedWhileGuidedStaysGuidedWithBothSegments()
        {
            var played = Open(7);
            played.Admit("v1", "g1");
            played.Tick(18f);
            played.TryBeginGreeting("v1");
            played.TryGuide("v1");
            played.Tick(4f);
            var saved = Snapshot(played);

            var restored = Open(7);
            Assert.That(restored.AdmitRestored("v1", "g1") && restored.Restore(saved), Is.True);
            var visit = restored.Find("v1");
            Assert.That((visit.Stage, visit.Followed, visit.FrontWaitSeconds, visit.BackWaitSeconds),
                Is.EqualTo((ServiceVisitStage.Guided, true, 18f, 4f)), "안내 중이던 방문은 안내 단계·뒤 구간을 잇는다");
            Assert.That(restored.TrySeat("v1"), Is.True, "불러온 뒤 자리에 앉힐 수 있다");
            restored.Tick(3f);
            Assert.That(restored.Find("v1").BackWaitSeconds, Is.EqualTo(7f), "뒤 구간이 이어서 흐른다");
        }

        // 스키마 7 이하 파일의 안내 중 방문은 「따라오세요」 기록이 없어 지금까지처럼 입구 대기로 돌아가고 대기 하나를 앞 구간으로 잇는다.
        [Test]
        public void AnOlderGuidedVisitWithoutTheFollowFlagStillReturnsToTheEntrance()
        {
            const string json = "{\"visitId\":\"v1\",\"guestId\":\"g1\",\"stage\":2,\"end\":0,\"waitSeconds\":11,\"seat\":-1}";
            VisitProgress legacy;
            using (var stream = new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)))
                legacy = (VisitProgress)new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(VisitProgress)).ReadObject(stream);
            Assert.That((legacy.Stage, legacy.Followed), Is.EqualTo((ServiceVisitStage.Guided, false)));

            var restored = Open(7);
            Assert.That(restored.AdmitRestored("v1", "g1") && restored.Restore(new RosterProgress(5f, false, new[] { legacy })), Is.True);
            var visit = restored.Find("v1");
            Assert.That((visit.Stage, visit.Followed, visit.FrontWaitSeconds, visit.BackWaitSeconds),
                Is.EqualTo((ServiceVisitStage.AtEntrance, false, 11f, 0f)));
        }

        [Test]
        public void AVisitSavedWhileGreetingReturnsToTheEntranceAndKeepsItsFrontSegment()
        {
            var played = Open(7);
            played.Admit("v1", "g1");
            played.Tick(9f);
            played.TryBeginGreeting("v1");
            var restored = Open(7);
            Assert.That(restored.AdmitRestored("v1", "g1") && restored.Restore(Snapshot(played)), Is.True);
            var visit = restored.Find("v1");
            Assert.That((visit.Stage, visit.Followed, visit.FrontWaitSeconds, visit.BackWaitSeconds),
                Is.EqualTo((ServiceVisitStage.AtEntrance, false, 9f, 0f)));
        }

                [Test]
        public void ARosterRefusesASaveWhoseVisitsDoNotMatch()
        {
            var played = Open(7);
            played.Admit("v1", "g1");
            var restored = Open(7);
            restored.AdmitRestored("other", "g1");
            Assert.That(restored.Restore(Snapshot(played)), Is.False);
            Assert.That(restored.Find("other").Stage, Is.EqualTo(ServiceVisitStage.AtEntrance));
        }

        [Test]
        public void OrdersComeBackWithTheirRecipeSpiceBurnerAndTimeAndAHeldPlateReturnsToItsBurner()
        {
            var rules = KitchenRules.Load();
            rules.TryGet("Bread", out var bread);
            var book = new OrderBook(rules, new MaterialStock(), new MaterialStock(Garlic(2)), () => 2);
            book.TryOpen("v1"); book.TryOpen("v2"); book.TryOpen("v3");
            book.TryStart("v1", bread, "garlic"); book.Advance(6f); book.TryPickUp("v1");
            book.TryStart("v2", bread, null); book.Advance(2f);
            var saved = book.Orders.Select(o => new OrderProgress(o.VisitId, o.State, o.RemainingSeconds, o.RecipeId, o.Spice, o.BurnerIndex)).ToList();

            var spices = new MaterialStock(Garlic(1));
            var restored = new OrderBook(rules, new MaterialStock(), spices, () => 2);
            Assert.That(restored.Restore(saved), Is.True);
            Assert.That(spices.Count("garlic"), Is.EqualTo(1), "양념 재고는 경제가 따로 되살린다");
            Assert.That(restored.Find("v1").State, Is.EqualTo(FirstGuestOrderState.Ready));
            Assert.That(restored.Find("v1").Spice, Is.EqualTo("garlic"));
            Assert.That(restored.Find("v1").RecipeId, Is.EqualTo("Bread"));
            Assert.That(restored.Find("v2").BurnerIndex, Is.Zero, "저장된 화구 번호로 돌아온다");
            Assert.That(restored.Find("v1").BurnerIndex, Is.EqualTo(1), "든 접시는 빈 화구에 완성 접시로 돌아온다");
            Assert.That(restored.Cooking.VisitId, Is.EqualTo("v2"));
            Assert.That(restored.Cooking.RemainingSeconds, Is.EqualTo(4f));
            Assert.That(restored.NextWaiting.VisitId, Is.EqualTo("v3"));
            Assert.That(restored.Restore(saved), Is.False, "이미 주문이 있으면 다시 채우지 않는다");
        }

        [Test]
        public void GuestbookAndResultsComeBackWithoutDuplicates()
        {
            var log = new GuestbookLog(10f);
            log.TryBegin("g1", "v1", "하루", "맛있었다");
            log.StartWriting("v1");
            log.Tick(4f);
            var restored = new GuestbookLog(10f);
            int completed = 0;
            restored.EntryCompleted += _ => completed++;
            foreach (var e in log.Snapshot())
                Assert.That(restored.Restore(e.GuestId, e.VisitId, e.GuestName, e.Line, e.RemainingSeconds), Is.True);
            Assert.That(restored.Restore("g1", "v1", "하루", "맛있었다", 1f), Is.False);
            Assert.That(restored.Snapshot()[0].RemainingSeconds, Is.EqualTo(6f));
            restored.Tick(6f);
            Assert.That(completed, Is.EqualTo(1));
        }

        [Test]
        public void AProgressOutsideServiceCannotCarryARoster()
        {
            var roster = new RosterProgress(0f, false, null);
            Assert.That(Valid(new DayProgress(DayPhase.Preparation, null, 10, Garlic(1), roster)), Is.False);
            Assert.That(Valid(new DayProgress(DayPhase.Preparation, new[] { "v1" }, 10, Garlic(1))), Is.True);
            Assert.That(Valid(new DayProgress(DayPhase.MorningReport, new[] { "v1", "v1" }, 10, Garlic(1))), Is.False, "같은 보고 두 번");
        }

        [Test]
        public void AServiceProgressMustPointOnlyAtItsOwnVisits()
        {
            var roster = new RosterProgress(3f, false, new[] { new VisitProgress("v1", "g1", ServiceVisitStage.Seated, ServiceVisitEnd.None, 0f, 2f, true, null, null, 0) });
            Assert.That(Valid(new DayProgress(DayPhase.Service, null, 0, Garlic(0), roster,
                new[] { new OrderProgress("v1", FirstGuestOrderState.Waiting, 6f, null, null, -1) })), Is.True);
            Assert.That(Valid(new DayProgress(DayPhase.Service, null, 0, Garlic(0), roster,
                new[] { new OrderProgress("v9", FirstGuestOrderState.Waiting, 6f, null, null, -1) })), Is.False);
            var ended = new RosterProgress(3f, false, new[] { new VisitProgress("v1", "g1", ServiceVisitStage.Seated, ServiceVisitEnd.Dispatched, 0f, 2f, true, 2, 0, 0) });
            Assert.That(Valid(new DayProgress(DayPhase.Service, null, 0, Garlic(0), ended)), Is.False, "끝나지 않은 단계에 종료 방식");
        }

        private static bool Valid(DayProgress progress) => progress.Validate();
    }
}
