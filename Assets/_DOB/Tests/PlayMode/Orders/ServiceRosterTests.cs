// ServiceRosterTests — 정지 사유와 하루 방문 명단(입장 일정·입구 줄·단계 전이·대기 시계·종료·서빙 인원)을 검증한다.
// 의사코드: JsonUtility로 시험 기준값(3명, 8~20초, 줄 2명, 2점, 10초, 30초)을 만들고, 시간·난수를 주입해
// service-roster·service-clocks 명세의 시나리오를 그대로 따라간다.
using System;
using System.Collections.Generic;
using DOB.Define;
using DOB.Systems;
using NUnit.Framework;
using UnityEngine;

namespace DOB.Tests
{
    public sealed class ServiceRosterTests
    {
        private readonly List<ServiceRosterSettings> created = new List<ServiceRosterSettings>();

        [TearDown]
        public void TearDown()
        {
            foreach (var settings in created)
                UnityEngine.Object.DestroyImmediate(settings);
            created.Clear();
        }

        private ServiceRosterSettings Settings(int guests = 3, float min = 8f, float max = 20f, int queue = 2)
        {
            var settings = ScriptableObject.CreateInstance<ServiceRosterSettings>();
            JsonUtility.FromJsonOverwrite(
                $"{{\"firstArrivalSeconds\":0,\"baseGuests\":{guests},\"arrivalMinSeconds\":{min},\"arrivalMaxSeconds\":{max},\"queueCapacity\":{queue}," +
                "\"waitStartScore\":2,\"scoreStepSeconds\":10,\"leaveAfterSeconds\":30}", settings);
            created.Add(settings);
            return settings;
        }

        private ServiceRoster Open(int guests = 3, float min = 8f, float max = 20f, int queue = 2, int seed = 1)
        {
            var roster = new ServiceRoster(Settings(guests, min, max, queue), new System.Random(seed));
            roster.Tick(0f);
            return roster;
        }

        [Test]
        public void FirstGuestWaitsForTheFirstArrivalDelay()
        {
            var settings = Settings();
            JsonUtility.FromJsonOverwrite("{\"firstArrivalSeconds\":3}", settings);
            var roster = new ServiceRoster(settings, new System.Random(1));
            roster.Tick(0f);
            Assert.That(roster.CanAdmit, Is.False, "영업을 열자마자는 들어오지 않는다");
            roster.Tick(2.9f);
            Assert.That(roster.CanAdmit, Is.False);
            roster.Tick(0.2f);
            Assert.That(roster.CanAdmit, Is.True, "첫 입장 대기가 지나면 들어온다");
        }

        // 맞이 → 동행 → 착석까지 단계를 옮긴다.
        private static void SeatVisit(ServiceRoster roster, string visit)
        {
            Assert.That(roster.TryBeginGreeting(visit), Is.True);
            Assert.That(roster.TryGuide(visit), Is.True);
            Assert.That(roster.TrySeat(visit), Is.True);
        }

        // ── 정지 사유 ──

        [Test]
        public void OverlappingReasonsKeepTheClockStoppedUntilAllAreOff()
        {
            var pauses = new ServicePauseReasons();
            pauses.Set(ServicePauseReason.PauseMenu, true);
            pauses.Set(ServicePauseReason.PauseMenu, true);
            pauses.Set(ServicePauseReason.Transition, true);
            pauses.Set(ServicePauseReason.PauseMenu, false);
            Assert.That(pauses.IsStopped, Is.True, "전환이 남아 있다");
            pauses.Set(ServicePauseReason.Transition, false);
            Assert.That(pauses.IsStopped, Is.False);
        }

        [Test]
        public void PauseMenuTransitionGreetingAndKitchenStopTheClock()
        {
            // Esc·전환·응대 클로즈업·요리 화면만 시간을 멈춘다 (F2, 2026-12-02 송예찬 확인). 수첩·준비 화면은 사유가 아니다.
            var stopping = new[] { ServicePauseReason.PauseMenu, ServicePauseReason.Transition, ServicePauseReason.Greeting, ServicePauseReason.Kitchen };
            CollectionAssert.AreEquivalent(stopping, (ServicePauseReason[])System.Enum.GetValues(typeof(ServicePauseReason)));
            foreach (var reason in stopping)
            {
                var pauses = new ServicePauseReasons();
                pauses.Set(reason, true);
                Assert.That(pauses.IsStopped, Is.True, reason.ToString());
            }
        }

        // ── 예정 수·입장 ──

        [Test]
        public void PlannedCountComesFromTheBaseGuestsAndTheFirstVisitArrivesImmediately()
        {
            var roster = new ServiceRoster(Settings(), new System.Random(1));
            Assert.That(roster.Planned, Is.EqualTo(3));
            Assert.That(roster.Entered, Is.Zero);
            roster.Tick(0f);
            Assert.That(roster.CanAdmit, Is.True, "첫 방문은 영업 시작 직후");
            Assert.That(roster.Admit("v1", "g1"), Is.True);
            Assert.That(roster.Entered, Is.EqualTo(1));
            Assert.That(roster.NextArrivalSeconds, Is.InRange(8f, 20f));
        }

        [Test]
        public void PlannedCountIsGivenByTheCallerAndZeroEndsTheDayAtOnce()
        {
            Assert.That(new ServiceRoster(Settings(), new System.Random(1), 4).Planned, Is.EqualTo(4));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ServiceRoster(Settings(), new System.Random(1), -1));
            var empty = new ServiceRoster(Settings(), new System.Random(1), 0);
            empty.Tick(0f);
            Assert.That((empty.Planned, empty.CanAdmit, empty.AllEnded), Is.EqualTo((0, false, true)), "손님이 없는 날은 열자마자 마감할 수 있다");
        }

        [Test]
        public void WaitScoreNowAndPatienceLeftFollowTheWaitClock()
        {
            var roster = Open();
            Assert.That(roster.Admit("v1", "g1"), Is.True);
            var visit = roster.Find("v1");
            Assert.That((roster.WaitScoreNow(visit), roster.PatienceLeft(visit)), Is.EqualTo((2, 30f)));
            roster.Tick(12f);
            // 앞 구간 중에는 뒤 구간을 0초로 본다: (1 + 2) ÷ 2 = 1.5 → 2.
            Assert.That((roster.WaitScoreNow(visit), roster.PatienceLeft(visit)), Is.EqualTo((2, 18f)));
            roster.Tick(25f);
            Assert.That(visit.End, Is.EqualTo(ServiceVisitEnd.WaitedOut));
            Assert.That((visit.WaitScore, roster.PatienceLeft(visit)), Is.EqualTo(((int?)null, 0f)), "서빙 없이 끝나면 대기 점수가 없다");
        }

        [Test]
        public void InvalidSettingsAreRejected()
        {
            Assert.Throws<ArgumentException>(() => new ServiceRoster(Settings(guests: 0), new System.Random(1)));
            Assert.Throws<ArgumentException>(() => new ServiceRoster(Settings(min: 20f, max: 8f), new System.Random(1)));
            Assert.Throws<ArgumentException>(() => new ServiceRoster(Settings(queue: 0), new System.Random(1)));
            Assert.That(Settings(guests: -1).Validate(), Is.Not.Null);
            Assert.That(Settings().Validate(), Is.Null);
        }

        [Test]
        public void TheNextVisitArrivesWhenTheIntervalPasses()
        {
            var roster = Open();
            roster.Admit("v1", "g1");
            float interval = roster.NextArrivalSeconds;
            roster.Tick(interval - 0.5f);
            Assert.That(roster.CanAdmit, Is.False);
            roster.Tick(0.5f);
            Assert.That(roster.CanAdmit, Is.True);
            Assert.That(roster.Admit("v1", "g2"), Is.False, "중복 방문 ID");
            Assert.That(roster.Admit("v2", "g2"), Is.True);
            Assert.That(roster.Find("v2"), Is.Not.Null);
        }

        [Test]
        public void TheSameSeedGivesTheSameIntervals()
        {
            float[] Intervals(int seed)
            {
                var roster = Open(seed: seed);
                var result = new float[2];
                roster.Admit("v1", "g1");
                result[0] = roster.NextArrivalSeconds;
                roster.TryBeginGreeting("v1");
                roster.Tick(result[0]);
                roster.Admit("v2", "g2");
                result[1] = roster.NextArrivalSeconds;
                return result;
            }
            Assert.That(Intervals(7), Is.EqualTo(Intervals(7)));
        }

        [Test]
        public void NoMoreVisitsArriveAfterThePlannedCount()
        {
            var roster = Open(guests: 1);
            roster.Admit("v1", "g1");
            roster.TryBeginGreeting("v1");
            roster.Tick(1000f);
            Assert.That(roster.CanAdmit, Is.False);
            Assert.That(roster.Admit("v2", "g2"), Is.False);
            Assert.That(roster.Entered, Is.EqualTo(1));
        }

        [Test]
        public void AFullQueueDefersTheNextArrivalUntilASpotOpens()
        {
            var roster = Open(min: 5f, max: 5f, queue: 2);
            roster.Admit("v1", "g1");
            roster.Tick(5f);
            roster.Admit("v2", "g2");
            roster.Tick(5f);
            Assert.That(roster.QueueCount, Is.EqualTo(2));
            Assert.That(roster.CanAdmit, Is.False, "줄이 차 있으면 기다린다");
            Assert.That(roster.TryBeginGreeting("v1"), Is.True);
            Assert.That(roster.CanAdmit, Is.True, "줄의 한 방문을 맞이하면 바로 입장");
            Assert.That(roster.Admit("v3", "g3"), Is.True);
        }

        [Test]
        public void AWaitedOutVisitFreesItsQueueSpot()
        {
            var roster = Open(min: 5f, max: 5f, queue: 2);
            roster.Admit("v1", "g1");
            roster.Tick(5f);
            roster.Admit("v2", "g2");
            roster.Tick(5f);
            Assert.That(roster.CanAdmit, Is.False);
            roster.Tick(20f); // v1은 30초째 이탈한다.
            Assert.That(roster.Find("v1").End, Is.EqualTo(ServiceVisitEnd.WaitedOut));
            Assert.That(roster.CanAdmit, Is.True);
        }

        // ── 단계·종료 ──

        [Test]
        public void TransitionsFollowTheOrderAndRejectUnknownIds()
        {
            var roster = Open();
            roster.Admit("v1", "g1");
            Assert.That(roster.TrySeat("v1"), Is.False, "입구에서 바로 착석");
            Assert.That(roster.TryBeginGreeting("v1"), Is.True);
            Assert.That(roster.TryServe("v1"), Is.False, "응대 중 서빙");
            Assert.That(roster.TryCancelGreeting("v1"), Is.True);
            Assert.That(roster.Find("v1").Stage, Is.EqualTo(ServiceVisitStage.AtEntrance));
            Assert.That(roster.TryBeginGreeting("missing"), Is.False);
            Assert.That(roster.TryEnd("missing", ServiceVisitEnd.SentHome), Is.False);
            Assert.That(roster.Entered, Is.EqualTo(1));
        }

        [Test]
        public void AVisitEndsOnlyOnce()
        {
            var roster = Open();
            var ended = new List<(string, ServiceVisitEnd)>();
            roster.VisitEnded += (id, end) => ended.Add((id, end));
            roster.Admit("v1", "g1");
            roster.TryBeginGreeting("v1");
            Assert.That(roster.TryEnd("v1", ServiceVisitEnd.SentHome), Is.True);
            Assert.That(roster.TryEnd("v1", ServiceVisitEnd.WaitedOut), Is.False);
            Assert.That(roster.Find("v1").End, Is.EqualTo(ServiceVisitEnd.SentHome));
            Assert.That(ended, Is.EqualTo(new[] { ("v1", ServiceVisitEnd.SentHome) }));
        }

        [Test]
        public void AServedVisitIsDispatched()
        {
            var roster = Open();
            roster.Admit("v1", "g1");
            SeatVisit(roster, "v1");
            Assert.That(roster.TryEnd("v1", ServiceVisitEnd.Dispatched), Is.False, "서빙 전 파견");
            Assert.That(roster.TryServe("v1"), Is.True);
            Assert.That(roster.TryEnd("v1", ServiceVisitEnd.Dispatched), Is.True);
            Assert.That(roster.Find("v1").End, Is.EqualTo(ServiceVisitEnd.Dispatched));
        }

        // ── 대기 시계 ──

        [Test]
        public void GreetingCountsToTheFrontSegmentAndFollowStartsTheBack()
        {
            var roster = Open();
            roster.Admit("v1", "g1");
            roster.Tick(5f);
            roster.TryBeginGreeting("v1");
            roster.Tick(8f);
            var visit = roster.Find("v1");
            Assert.That(visit.FrontWaitSeconds, Is.EqualTo(13f), "맞이 중에도 흐른다");
            roster.Tick(9f);
            Assert.That(roster.TryGuide("v1"), Is.True);
            Assert.That((visit.FrontWaitSeconds, visit.BackWaitSeconds, roster.PatienceLeft(visit)), Is.EqualTo((22f, 0f, 30f)), "따라오세요에서 떠나는 시계가 0으로");
            roster.Tick(8f);
            roster.TrySeat("v1");
            roster.Tick(4f);
            Assert.That((visit.FrontWaitSeconds, visit.BackWaitSeconds), Is.EqualTo((22f, 12f)), "안내·착석은 뒤 구간");
            Assert.That(roster.TryServe("v1"), Is.True);
            Assert.That(visit.WaitScore, Is.EqualTo(1), "(0 + 1) ÷ 2 = 0.5 → 1");
        }

        [Test]
        public void ClosingTheGreetingKeepsTheFrontSegmentRunning()
        {
            var roster = Open();
            roster.Admit("v1", "g1");
            roster.TryBeginGreeting("v1");
            roster.Tick(10f);
            roster.TryCancelGreeting("v1");
            roster.Tick(3f);
            roster.TryBeginGreeting("v1");
            Assert.That(roster.Find("v1").FrontWaitSeconds, Is.EqualTo(13f));
        }

        [Test]
        public void ARejectedFollowLeavesTheSegmentsAlone()
        {
            var roster = Open();
            roster.Admit("v1", "g1");
            roster.Tick(7f);
            Assert.That(roster.TryGuide("v1"), Is.False, "맞이 전 따라오세요");
            var visit = roster.Find("v1");
            Assert.That((visit.Followed, visit.FrontWaitSeconds, visit.BackWaitSeconds), Is.EqualTo((false, 7f, 0f)));
        }

        [TestCase(9f, 7f, 2)]
        [TestCase(14f, 7f, 2)]
        [TestCase(25f, 8f, 1)]
        [TestCase(22f, 12f, 1)]
        [TestCase(25f, 25f, 0)]
        public void TheWaitScoreIsTheRoundedAverageOfBothSegments(float front, float back, int expected)
        {
            var roster = Open();
            roster.Admit("v1", "g1");
            roster.Tick(front);
            roster.TryBeginGreeting("v1");
            roster.TryGuide("v1");
            roster.TrySeat("v1");
            roster.Tick(back);
            Assert.That(roster.TryServe("v1"), Is.True);
            Assert.That(roster.Find("v1").WaitScore, Is.EqualTo(expected));
        }

        [Test]
        public void WaitingStopsAfterServingAndTheScoreDropsEveryStep()
        {
            var roster = Open(guests: 2, min: 100f, max: 100f);
            roster.Admit("v1", "g1");
            SeatVisit(roster, "v1");
            roster.Tick(19f);
            Assert.That(roster.TryServe("v1"), Is.True);
            roster.Tick(5f);
            Assert.That(roster.Find("v1").WaitSeconds, Is.EqualTo(19f), "서빙 후에는 멈춘다");
            Assert.That(roster.Find("v1").WaitScore, Is.EqualTo(2), "앞 0초·뒤 19초: (2 + 1) ÷ 2 = 1.5 → 2");

            roster.Tick(76f);
            roster.Admit("v2", "g2");
            SeatVisit(roster, "v2");
            roster.Tick(25f);
            roster.TryServe("v2");
            Assert.That(roster.Find("v2").WaitScore, Is.EqualTo(1), "뒤 구간 점수는 0에서 멈춘다: (2 + 0) ÷ 2");
        }

        [Test]
        public void WaitingAtTheEntranceTooLongLeavesTheQueue()
        {
            var roster = Open();
            roster.Admit("v1", "g1");
            roster.Tick(29.5f);
            Assert.That(roster.Find("v1").Stage, Is.EqualTo(ServiceVisitStage.AtEntrance));
            roster.Tick(0.5f);
            Assert.That(roster.Find("v1").End, Is.EqualTo(ServiceVisitEnd.WaitedOut));
            Assert.That(roster.QueueCount, Is.Zero);
        }

        [Test]
        public void SeatedVisitsCanAlsoWaitOut()
        {
            var roster = Open();
            string left = null;
            roster.VisitEnded += (id, end) => left = id;
            roster.Admit("v1", "g1");
            SeatVisit(roster, "v1");
            roster.Tick(30f);
            Assert.That(left, Is.EqualTo("v1"));
            Assert.That(roster.TryServe("v1"), Is.False);
        }

        [Test]
        public void AVisitBeingGreetedWaitsOutOnceAtTheLimit()
        {
            var roster = Open();
            var ended = new List<(string, ServiceVisitEnd)>();
            roster.VisitEnded += (id, end) => ended.Add((id, end));
            roster.Admit("v1", "g1");
            roster.Tick(27f);
            roster.TryBeginGreeting("v1");
            roster.Tick(3f);
            roster.Tick(5f);
            Assert.That(ended, Is.EqualTo(new[] { ("v1", ServiceVisitEnd.WaitedOut) }));
            Assert.That(roster.TryGuide("v1"), Is.False, "닫힌 뒤 늦은 따라오세요");
            Assert.That(roster.TryEnd("v1", ServiceVisitEnd.SentHome), Is.False, "닫힌 뒤 늦은 돌려보내기");
        }

        [Test]
        public void TheBackSegmentGetsAFreshLimitAfterFollow()
        {
            var roster = Open();
            roster.Admit("v1", "g1");
            roster.Tick(25f);
            SeatVisit(roster, "v1");
            roster.Tick(20f);
            Assert.That(roster.Find("v1").Stage, Is.EqualTo(ServiceVisitStage.Seated), "뒤 구간 20초는 떠나지 않는다");
        }

        // ── 마감·서빙 인원 ──

        [Test]
        public void AllEndedNeedsEveryPlannedVisitToArriveAndEnd()
        {
            var roster = Open(min: 5f, max: 5f, queue: 3);
            roster.Admit("v1", "g1");
            roster.Tick(5f);
            roster.Admit("v2", "g2");
            SeatVisit(roster, "v1");
            roster.TryServe("v1");
            roster.TryEnd("v1", ServiceVisitEnd.Dispatched);
            roster.TryBeginGreeting("v2");
            roster.TryEnd("v2", ServiceVisitEnd.SentHome);
            Assert.That(roster.AllEnded, Is.False, "예정 3명 중 1명이 아직 입장 전");

            roster.Tick(5f);
            roster.Admit("v3", "g3");
            Assert.That(roster.AllEnded, Is.False);
            roster.Tick(30f);
            Assert.That(roster.Find("v3").End, Is.EqualTo(ServiceVisitEnd.WaitedOut));
            Assert.That(roster.AllEnded, Is.True);
        }

        [Test]
        public void ServedCountOnlyCountsDistinctDispatchedGuests()
        {
            var roster = Open(guests: 4, min: 1f, max: 1f, queue: 4);
            roster.Admit("v1", "same-guest");
            for (int i = 2; i <= 4; i++)
            {
                roster.Tick(1f);
                roster.Admit("v" + i, i == 2 ? "same-guest" : "g" + i);
            }
            foreach (var visit in new[] { "v1", "v2" })
            {
                SeatVisit(roster, visit);
                roster.TryServe(visit);
                roster.TryEnd(visit, ServiceVisitEnd.Dispatched);
            }
            roster.TryBeginGreeting("v3");
            roster.TryEnd("v3", ServiceVisitEnd.SentHome);
            roster.TryEnd("v4", ServiceVisitEnd.WaitedOut);
            Assert.That(roster.ServedGuestCount, Is.EqualTo(1), "같은 손님 ID는 한 번만 센다");
            Assert.That(Open().ServedGuestCount, Is.Zero, "새 일차는 0부터");
        }

        [Test]
        public void TwoDistinctDispatchedGuestsCountAsTwo()
        {
            var roster = Open(guests: 4, min: 1f, max: 1f, queue: 4);
            roster.Admit("v1", "g1");
            for (int i = 2; i <= 4; i++)
            {
                roster.Tick(1f);
                roster.Admit("v" + i, "g" + i);
            }
            foreach (var visit in new[] { "v1", "v2" })
            {
                SeatVisit(roster, visit);
                roster.TryServe(visit);
                roster.TryEnd(visit, ServiceVisitEnd.Dispatched);
            }
            roster.TryBeginGreeting("v3");
            roster.TryEnd("v3", ServiceVisitEnd.SentHome);
            roster.TryEnd("v4", ServiceVisitEnd.WaitedOut);
            Assert.That(roster.ServedGuestCount, Is.EqualTo(2));
            Assert.That(roster.AllEnded, Is.True);
        }
    }
}
