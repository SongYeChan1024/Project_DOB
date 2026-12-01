// 오늘의 이변(daily-floor-event) — 이변을 정하는 계산과 실제 기준 데이터.
// 의사코드:
//   확률·일차 — 1일차는 없음, 확률 0은 항상 없음, 확률 1은 항상 있음. 범위 밖 확률은 층 기준 검증이 거절한다.
//   층·축     — 1층만 열리면 1층의 독 또는 체력, 여러 층이 열려도 열린 층 안에서 그 층이 원래 가진 축만. 고정 시드 여러 개로 모든 층·축 조합이 나온다.
//   재현      — 같은 입력이면 같은 결과.
//   데이터    — 그 층의 축에 이변 원인이 없으면 없음. 실제 에셋은 모든 층의 모든 축에 2일차부터 쓰는 이변 원인과 소식 문장이 있다.
using System.Collections.Generic;
using System.Linq;
using DOB.Define;
using DOB.Systems;
using NUnit.Framework;
using UnityEngine;

namespace DOB.Tests
{
    public sealed class FloorEventDrawTests
    {
        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var item in created)
                if (item) Object.DestroyImmediate(item);
            created.Clear();
        }

        private static GuestDialogueRules Dialogue() => Resources.Load<GuestDialogueRules>("SO_GuestDialogueRules");

        // 실제 층 기준을 복제하고 확률만 바꾼다.
        private FloorProgressRules FloorsWithChance(float chance)
        {
            var rules = Object.Instantiate(FloorProgressRules.Load());
            JsonUtility.FromJsonOverwrite("{\"eventChance\":" + chance.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}", rules);
            created.Add(rules);
            return rules;
        }

        private static IEnumerable<int> Seeds(int count) => Enumerable.Range(0, count).Select(i => i * 7919 - 40000);

        [Test]
        public void TheFirstDayHasNoEvent()
        {
            var floors = FloorsWithChance(1f);
            foreach (int seed in Seeds(50))
                Assert.That(FloorEventDraw.Pick(1, 3, floors, Dialogue(), seed), Is.Null);
        }

        [Test]
        public void ChanceZeroNeverAndChanceOneAlwaysMakesAnEvent()
        {
            var never = FloorsWithChance(0f);
            var always = FloorsWithChance(1f);
            foreach (int seed in Seeds(100))
            {
                Assert.That(FloorEventDraw.Pick(2, 3, never, Dialogue(), seed), Is.Null);
                Assert.That(FloorEventDraw.Pick(2, 3, always, Dialogue(), seed), Is.Not.Null);
            }
        }

        [Test]
        public void TheChanceMustBeBetweenZeroAndOne()
        {
            Assert.That(FloorsWithChance(0f).Validate(), Is.Null);
            Assert.That(FloorsWithChance(1f).Validate(), Is.Null);
            Assert.That(FloorsWithChance(1.5f).Validate(), Does.Contain("이변 확률"));
            Assert.That(FloorsWithChance(-0.1f).Validate(), Does.Contain("이변 확률"));
        }

        [Test]
        public void WithOnlyTheFirstFloorOpenTheEventIsPoisonOrStaminaOnTheFirstFloor()
        {
            var floors = FloorsWithChance(1f);
            foreach (int seed in Seeds(100))
            {
                var e = FloorEventDraw.Pick(2, 1, floors, Dialogue(), seed);
                Assert.That(e.Floor, Is.EqualTo(1));
                Assert.That(e.Axis, Is.EqualTo("독").Or.EqualTo("체력"));
            }
        }

        [Test]
        public void TheEventStaysOnAnOpenFloorAndOneOfThatFloorsOwnAxes()
        {
            var floors = FloorsWithChance(1f);
            foreach (int open in new[] { 2, 3, floors.FloorCount, floors.FloorCount + 2 })
                foreach (int seed in Seeds(100))
                {
                    var e = FloorEventDraw.Pick(2, open, floors, Dialogue(), seed);
                    Assert.That(e.Floor, Is.InRange(1, System.Math.Min(open, floors.FloorCount)), "열린 층 " + open);
                    Assert.That(floors.AxesOf(e.Floor), Does.Contain(e.Axis), $"{e.Floor}층의 축");
                }
        }

        [Test]
        public void TheSameInputGivesTheSameEventAndSeedsCoverEveryFloorAndAxis()
        {
            var floors = FloorsWithChance(1f);
            var seen = new HashSet<(int, string)>();
            foreach (int seed in Seeds(400))
            {
                var a = FloorEventDraw.Pick(3, floors.FloorCount, floors, Dialogue(), seed);
                var b = FloorEventDraw.Pick(3, floors.FloorCount, floors, Dialogue(), seed);
                Assert.That((b.Floor, b.Axis, b.News), Is.EqualTo((a.Floor, a.Axis, a.News)), "같은 입력은 같은 결과");
                seen.Add((a.Floor, a.Axis));
            }
            var every = Enumerable.Range(1, floors.FloorCount).SelectMany(f => floors.AxesOf(f).Select(axis => (f, axis))).ToList();
            Assert.That(seen, Is.EquivalentTo(every), "고정 시드 여러 개에서 모든 층·축 조합이 나온다");
        }

        [Test]
        public void AFloorWhoseAxesHaveNoEventCauseHasNoEvent()
        {
            var floors = FloorsWithChance(1f);
            var heatOnly = ScriptableObject.CreateInstance<GuestDialogueRules>();
            created.Add(heatOnly);
            JsonUtility.FromJsonOverwrite("{\"causes\":[{\"causeId\":\"event.heat\",\"condition\":1,\"firstDay\":2,\"axis\":\"열\",\"delta\":1,\"news\":\"뜨겁대.\"}]}", heatOnly);
            Assert.That(floors.AxesOf(1), Has.No.Member("열"), "전제: 1층에는 열 축이 없다");
            foreach (int seed in Seeds(50))
                Assert.That(FloorEventDraw.Pick(2, 1, floors, heatOnly, seed), Is.Null);
            var onThird = Seeds(50).Select(seed => FloorEventDraw.Pick(2, 3, floors, heatOnly, seed)).Where(e => e != null).ToList();
            Assert.That(onThird, Is.Not.Empty.And.All.Matches<FloorEvent>(e => e.Floor == 3 && e.Axis == "열" && e.News == "뜨겁대."),
                "열 축이 있는 3층에만 생긴다");
        }

        [Test]
        public void EveryAxisOfEveryFloorHasAnEventCauseWithNewsInTheRealAssets()
        {
            var floors = FloorProgressRules.Load();
            Assert.That(floors.Validate(), Is.Null);
            Assert.That(floors.EventChance, Is.InRange(0f, 1f));
            var events = Dialogue().Causes.Where(c => c.condition == DialogueCondition.Event).ToList();
            for (int floor = 1; floor <= floors.FloorCount; floor++)
                foreach (string axis in floors.AxesOf(floor))
                {
                    var cause = events.FirstOrDefault(c => c.axis == axis);
                    Assert.That(cause, Is.Not.Null, $"{floor}층 {axis} 이변 원인");
                    Assert.That(cause.news, Is.Not.Empty, $"{floor}층 {axis} 소식 문장");
                    Assert.That(cause.delta, Is.EqualTo(1), $"{axis} 이변은 위험 +1");
                }
            int firstDay = events.Min(c => c.firstDay);
            Assert.That(FloorEventDraw.Pick(firstDay - 1, floors.FloorCount, FloorsWithChance(1f), Dialogue(), 1), Is.Null, "첫 적용일 전날은 없음");
            Assert.That(FloorEventDraw.Pick(firstDay, floors.FloorCount, FloorsWithChance(1f), Dialogue(), 1), Is.Not.Null, "첫 적용일부터");
        }
    }
}
