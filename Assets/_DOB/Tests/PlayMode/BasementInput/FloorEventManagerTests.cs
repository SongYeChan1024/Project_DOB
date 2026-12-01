#if UNITY_EDITOR
// 오늘의 이변(daily-floor-event) — 손님 총괄 연결.
// 의사코드:
//   씬 없이 GuestManager만 만들어 PrepareDay·BeginService로 손님을 들인다. 테스트 도우미가 켠 이변 끄기 스위치를 끈 채 실제 SO(💡 확률 0.6)를 쓴다.
//   시드는 FloorEventDraw로 이변이 생기는(또는 생기지 않는) 값을 찾아 쓴다. 이변이 첫 손님 앞에서 그날 난수를 쓰지 않으므로
//   같은 시드의 첫 손님은 이변을 켜고 끈 두 하루에서 같은 방문 ID·신원·피로로 온다. 그 둘의 위험을 비교한다.
//   이변 층 손님  — 그 축 +1, 다른 축은 같음, 대사 원고의 소식 단서는 이변 원인의 소식 문장.
//   다른 층 손님  — 위험·대사가 같음.
//   이변 없는 날  — 이변을 끈 하루와 손님 셋이 모두 같음. 1일차와 준비된 입력이 없는 영업은 이변 없음.
//   아침에 층이 열림 — PrepareDay 뒤 열린 층 수가 늘어도 그날 이변은 그대로.
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace DOB.Tests
{
    public sealed class FloorEventManagerTests
    {
        private readonly List<GameObject> spawned = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            TestGuestRoster.Use(guests: 3);
            GuestManager.NoFloorEventOverride = false;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var item in spawned)
                if (item) Object.DestroyImmediate(item);
            spawned.Clear();
            TestGuestRoster.Clear();
        }

        private static FloorProgressRules Floors() => FloorProgressRules.Load();
        private static GuestDialogueRules Dialogue() => Resources.Load<GuestDialogueRules>("SO_GuestDialogueRules");

        /// <summary>2일차에 열린 층 수로 조건에 맞는 이변이 나오는 첫 시드.</summary>
        internal static int SeedWhere(int open, System.Func<FloorEvent, bool> wanted, int from = 0) =>
            Enumerable.Range(from, 5000).First(seed => wanted(FloorEventDraw.Pick(2, open, Floors(), Dialogue(), seed)));

        private GuestManager NewGuests(out Transform entrance)
        {
            var root = new GameObject("FloorEventTest");
            spawned.Add(root);
            root.SetActive(false);
            var template = new GameObject("Template").transform;
            template.SetParent(root.transform);
            entrance = new GameObject("Entrance").transform;
            entrance.SetParent(root.transform);
            var guests = root.AddComponent<GuestManager>();
            var serialized = new SerializedObject(guests);
            serialized.FindProperty("template").objectReferenceValue = template;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            root.SetActive(true);
            return guests;
        }

        // 2일차를 준비하고 손님 셋을 모두 들인다. 외형 표 없이 여는 테스트라 그 오류 한 줄은 기대한다.
        private GuestManager OpenDay(int seed, int open, bool events, int day = 2)
        {
            GuestManager.NoFloorEventOverride = !events;
            var guests = NewGuests(out var entrance);
            // 2일차부터 신규 인원은 입소문 인원이다.
            guests.PrepareDay(day, 3, null, null, seed, () => open);
            LogAssert.Expect(LogType.Error, new Regex("손님 외형 표가 연결되지 않아"));
            Assert.That(guests.BeginService(day, entrance), Is.True);
            for (int i = 0; i < 10 && guests.Agents.Count < 3; i++)
                guests.Tick(1f);
            Assert.That(guests.Agents.Count, Is.EqualTo(3));
            return guests;
        }

        private static int[] Risks(GuestDialogueVisit visit) => RiskAxes.All.Select(visit.ActualRisk).ToArray();

        [Test]
        public void AGuestHeadingToTheEventFloorHasOneMoreRiskOnThatAxis()
        {
            int seed = SeedWhere(1, e => e != null);
            var expected = FloorEventDraw.Pick(2, 1, Floors(), Dialogue(), seed);
            var eventDay = OpenDay(seed, 1, events: true);
            Assert.That((eventDay.TodaysEvent.Floor, eventDay.TodaysEvent.Axis, eventDay.TodaysEvent.News), Is.EqualTo((expected.Floor, expected.Axis, expected.News)));
            var calmDay = OpenDay(seed, 1, events: false);
            Assert.That(calmDay.TodaysEvent, Is.Null, "스위치를 켜면 이변 없음");

            var (a, b) = (eventDay.Agents[0].Visit, calmDay.Agents[0].Visit);
            Assert.That((a.VisitId, a.GuestId, a.IsTired, a.Floor), Is.EqualTo((b.VisitId, b.GuestId, b.IsTired, 1)), "첫 손님은 같은 방문");
            var expectedRisk = Risks(b);
            int axis = RiskAxes.All.ToList().IndexOf(expected.Axis);
            expectedRisk[axis]++;
            Assert.That(Risks(a), Is.EqualTo(expectedRisk), expected.Axis + " 위험만 +1");
            Assert.That(a.Clues.Where(c => c.Channel == DialogueClueChannel.News).Select(c => c.Text), Does.Contain(expected.News), "이변 원인의 소식 단서");
        }

        [Test]
        public void AGuestHeadingToAnotherFloorIsNotAffected()
        {
            // 2층까지 열린 날, 첫 손님이 이변과 다른 층으로 가는 시드.
            int seed;
            for (int from = 0; ; from = seed + 1)
            {
                seed = SeedWhere(2, e => e != null, from);
                var draw = FloorEventDraw.Pick(2, 2, Floors(), Dialogue(), seed);
                if (OpenDay(seed, 2, events: false).Agents[0].Visit.Floor != draw.Floor)
                    break;
            }
            var eventDay = OpenDay(seed, 2, events: true);
            var calmDay = OpenDay(seed, 2, events: false);
            Assert.That(eventDay.Agents[0].Visit.Floor, Is.Not.EqualTo(eventDay.TodaysEvent.Floor));
            var (a, b) = (eventDay.Agents[0].Visit, calmDay.Agents[0].Visit);
            Assert.That((a.VisitId, a.Line), Is.EqualTo((b.VisitId, b.Line)));
            Assert.That(Risks(a), Is.EqualTo(Risks(b)), "다른 층 손님의 위험은 그대로");
        }

        [Test]
        public void ADayWithoutAnEventIsTheSameAsBefore()
        {
            int seed = SeedWhere(3, e => e == null);
            var eventDay = OpenDay(seed, 3, events: true);
            var calmDay = OpenDay(seed, 3, events: false);
            Assert.That(eventDay.TodaysEvent, Is.Null);
            Assert.That(eventDay.Agents.Select(g => (g.VisitId, g.Visit.Floor, g.Visit.Line, string.Join(",", Risks(g.Visit)))),
                Is.EqualTo(calmDay.Agents.Select(g => (g.VisitId, g.Visit.Floor, g.Visit.Line, string.Join(",", Risks(g.Visit))))));
        }

        [Test]
        public void TheFirstDayAndAnUnpreparedServiceHaveNoEvent()
        {
            int seed = SeedWhere(1, e => e != null);
            Assert.That(OpenDay(seed, 1, events: true, day: 1).TodaysEvent, Is.Null, "1일차");

            var guests = NewGuests(out var entrance);
            LogAssert.Expect(LogType.Error, new Regex("손님 외형 표가 연결되지 않아"));
            Assert.That(guests.BeginService(2, entrance), Is.True);
            Assert.That(guests.TodaysEvent, Is.Null, "준비된 입력이 없으면(씬만 따로 실행) 이변 없음");
        }

        [Test]
        public void FloorsOpenedAfterTheMorningStartDoNotChangeTheEvent()
        {
            int seed = SeedWhere(1, e => e != null);
            int open = 1;
            var guests = NewGuests(out var entrance);
            guests.PrepareDay(2, 3, null, null, seed, () => open);
            var before = guests.TodaysEvent;
            Assert.That(before.Floor, Is.EqualTo(1));
            open = 3; // 아침 보고 확정으로 층이 열림
            LogAssert.Expect(LogType.Error, new Regex("손님 외형 표가 연결되지 않아"));
            Assert.That(guests.BeginService(2, entrance), Is.True);
            Assert.That(guests.TodaysEvent, Is.SameAs(before), "그날 이변은 아침 시작 때 정한 그대로");
        }
    }
}
#endif
