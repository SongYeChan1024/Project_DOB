// GuestDestinationTests — 손님 목적지(guest-destination) 명세의 기준 데이터·추첨·층별 방문 생성 시나리오를 검증한다 (이슈 #82 PR 4).
// 의사코드:
//   기준 데이터 — Resources의 SO_FloorProgress가 검증을 통과하고 가장 깊은 층 비중이 💡 3인지, 비중 0인 기준은 검증 오류인지.
//   추첨       — FloorDraw.Pick을 직접 부른다. 비율은 재지 않고 고정 시드로 많은 손님 ID를 돌려 "깊은 층이 더 많음"·"열린 층 밖 없음"만 본다.
//   방문 생성  — 실제 대사 규칙(SO_GuestDialogueRules)으로 1~5층 방문을 만들어 위험 축이 층 기준의 축과 같은지 본다.
//                수인(독 +1)·사제(독 −1)는 서로 지워지고 1일차는 사건·피로·개인 취약점이 없어 층 원인만 남는다.
using System;
using System.Collections.Generic;
using System.Linq;
using DOB.Define;
using DOB.Systems;
using NUnit.Framework;
using UnityEngine;
using Random = System.Random;

namespace DOB.Tests
{
    public sealed class GuestDestinationTests
    {
        private const int Seed = 12345;

        private static FloorProgressRules Floors()
        {
            var rules = FloorProgressRules.Load();
            Assert.That(rules, Is.Not.Null, "Resources/SO_FloorProgress");
            return rules;
        }

        private static IEnumerable<string> Guests(int count) => Enumerable.Range(0, count).Select(i => "guest" + i);

        // ── 기준 데이터 ──

        [Test]
        public void TheFloorAssetIsValidAndGivesTheDeepestFloorWeightThree()
        {
            Assert.That(Floors().Validate(), Is.Null);
            Assert.That(Floors().DeepestFloorWeight, Is.EqualTo(3), "💡 가장 깊은 층 비중");
        }

        [Test]
        public void AZeroDeepestFloorWeightIsAValidationError()
        {
            var rules = ScriptableObject.CreateInstance<FloorProgressRules>();
            try
            {
                JsonUtility.FromJsonOverwrite("{\"openWins\":2,\"revealPerReport\":2,\"deepestFloorWeight\":0," +
                    "\"floors\":[{\"name\":\"숲\",\"axes\":[\"독\"]},{\"name\":\"동굴\",\"axes\":[\"어둠\"]}]}", rules);
                Assert.That(rules.Validate(), Is.Not.Null);
                JsonUtility.FromJsonOverwrite("{\"deepestFloorWeight\":1}", rules);
                Assert.That(rules.Validate(), Is.Null, "1이면 통과");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(rules);
            }
        }

        // ── 추첨 ──

        [Test]
        public void WithOneOpenFloorEveryGuestGoesToTheFirstFloor()
        {
            foreach (string guest in Guests(100))
            {
                Assert.That(FloorDraw.Pick(1, 3, Seed, guest), Is.EqualTo(1));
                Assert.That(FloorDraw.Pick(0, 3, Seed, guest), Is.EqualTo(1), "열린 층 0 이하는 1층으로");
                Assert.That(FloorDraw.Pick(-2, 3, Seed, guest), Is.EqualTo(1));
            }
        }

        [Test]
        public void TheDestinationIsAlwaysAnOpenFloorAndTheSameInputGivesTheSameFloor()
        {
            for (int open = 2; open <= 5; open++)
                foreach (string guest in Guests(200))
                {
                    int floor = FloorDraw.Pick(open, 3, Seed, guest);
                    Assert.That(floor, Is.InRange(1, open), $"열린 층 {open}");
                    Assert.That(FloorDraw.Pick(open, 3, Seed, guest), Is.EqualTo(floor), "같은 입력은 같은 결과");
                }
        }

        [Test]
        public void ADifferentGuestOrSeedCanGoToADifferentFloor()
        {
            var bySeed = Guests(50).Select(g => FloorDraw.Pick(3, 3, Seed, g)).ToArray();
            var otherSeed = Guests(50).Select(g => FloorDraw.Pick(3, 3, Seed + 1, g)).ToArray();
            Assert.That(bySeed.Distinct().Count(), Is.GreaterThan(1), "손님 ID가 다르면 달라질 수 있다");
            Assert.That(otherSeed, Is.Not.EqualTo(bySeed), "시드가 다르면 달라질 수 있다");
        }

        [Test]
        public void WithTwoFloorsAndWeightThreeTheSecondFloorGetsMoreGuests()
        {
            var floors = Guests(400).Select(g => FloorDraw.Pick(2, 3, Seed, g)).ToArray();
            Assert.That(floors, Has.All.InRange(1, 2), "열린 층 밖은 없다");
            Assert.That(floors.Count(f => f == 2), Is.GreaterThan(floors.Count(f => f == 1)), "가장 깊은 층이 더 많다");
        }

        [Test]
        public void WithWeightOneBothOpenFloorsAppear()
        {
            var floors = Guests(200).Select(g => FloorDraw.Pick(2, 1, Seed, g)).ToArray();
            Assert.That(floors, Has.Some.EqualTo(1).And.Some.EqualTo(2));
        }

        [Test]
        public void AnEmptyGuestIdOrAWeightBelowOneIsRejected()
        {
            Assert.Throws<ArgumentException>(() => FloorDraw.Pick(2, 3, Seed, ""));
            Assert.Throws<ArgumentException>(() => FloorDraw.Pick(1, 3, Seed, null));
            Assert.Throws<ArgumentOutOfRangeException>(() => FloorDraw.Pick(2, 0, Seed, "guest"));
        }

        // ── 층별 방문 생성 ──

        private static GuestDialogueVisit VisitTo(int floor) =>
            GuestDialogueGenerator.Generate(Resources.Load<GuestDialogueRules>("SO_GuestDialogueRules"), new GuestVisitInput
            {
                GuestId = "g1", VisitId = "v1", GuestName = "시험 손님", Day = 1, Floor = floor, Race = "수인", Job = "사제"
            }, new Random(Seed));

        [Test]
        public void EveryFloorMakesAVisitWhoseRiskAxesAreTheFloorAxes()
        {
            for (int floor = 1; floor <= Floors().FloorCount; floor++)
            {
                var visit = VisitTo(floor);
                Assert.That(visit.Floor, Is.EqualTo(floor));
                var axes = RiskAxes.All.Where(axis => visit.ActualRisk(axis) > 0).ToArray();
                Assert.That(axes, Is.EquivalentTo(Floors().AxesOf(floor)), $"{floor}층 위험 축");
            }
        }

        [Test]
        public void ASecondFloorVisitHasTheSecondFloorRisks()
        {
            var visit = VisitTo(2);
            Assert.That(RiskAxes.All.ToDictionary(axis => axis, visit.ActualRisk), Is.EquivalentTo(new Dictionary<string, int>
            {
                ["독"] = 2, ["열"] = 0, ["냉기"] = 0, ["어둠"] = 1, ["체력"] = 0, ["함정"] = 1
            }));
        }
    }
}
