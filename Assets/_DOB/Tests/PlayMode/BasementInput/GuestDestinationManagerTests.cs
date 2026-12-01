#if UNITY_EDITOR
// 손님 목적지(guest-destination) — Manager 연결 확인 (이슈 #82 PR 4).
// 의사코드:
//   목적지 글자   — FirstGuestDialogue가 층 기준의 이름으로 「N층 이름」(이름이 없으면 「N층」)을 만든다.
//   손님 총괄     — 씬 없이 GuestManager만 만들어 BeginService·Tick으로 손님을 들인다(첫 입장 대기 0이라 BeginService가 첫 손님을 바로 들인다).
//                   준비된 입력이 없으면 모두 1층, 있으면 입장 순간의 열린 층 수로 FloorDraw와 같은 층, 같은 입력이면 같은 층.
//   정산 총괄     — 2층 방문 결과로 보고를 확정하면 2층 축을 공개하고, 2층 성공 2건이 3층을 열며(1층 성공은 세지 않음),
//                   대성공 전리품은 2층 재료에서만 나온다. 층 진행·전리품 경로는 이 변경에서 고치지 않았고 visit.Floor를 그대로 따른다.
using System.Collections;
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
    public sealed class GuestDestinationManagerTests
    {
        private const int Seed = 12345;
        private const string RewardsAsset = "Assets/_DOB/08.Data/SO_ExpeditionRewards.asset";
        private readonly List<GameObject> spawned = new List<GameObject>();

        [SetUp]
        public void SetUp() => TestGuestRoster.Use(guests: 3);

        [TearDown]
        public void TearDown()
        {
            foreach (var item in spawned)
                if (item) Object.DestroyImmediate(item);
            spawned.Clear();
            TestGuestRoster.Clear();
        }

        private static FloorProgressRules Floors() => FloorProgressRules.Load();

        // ── 목적지 글자 ──

        [Test]
        public void TheDestinationLabelUsesTheFloorName()
        {
            Assert.That(FirstGuestDialogue.DestinationLabel(1), Is.EqualTo("1층 슬라임 숲"), "1층은 이전과 같다");
            Assert.That(FirstGuestDialogue.DestinationLabel(2), Is.EqualTo("2층 곰팡이 동굴"));
            Assert.That(FirstGuestDialogue.DestinationLabel(Floors().FloorCount + 1), Is.EqualTo($"{Floors().FloorCount + 1}층"), "이름이 없는 층");

            var visit = GuestDialogueGenerator.Generate(Resources.Load<GuestDialogueRules>("SO_GuestDialogueRules"), new GuestVisitInput
            {
                GuestId = "g1", VisitId = "v1", GuestName = "시험 손님", Day = 1, Floor = 2, Race = "수인", Job = "사제"
            }, new System.Random(Seed));
            Assert.That(FirstGuestDialogue.BuildDisplayData(visit).destinationLabel, Is.EqualTo("2층 곰팡이 동굴"), "응대 화면에 넘기는 글자");
        }

        // ── 손님 총괄 ──

        private GuestManager NewGuests(out Transform entrance)
        {
            var root = new GameObject("GuestDestinationTest");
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

        // 외형 표 없이 여는 테스트라 그 오류 한 줄은 기대한다. 손님 3명이 모두 들어올 때까지 시계를 넘긴다.
        private static Dictionary<string, int> OpenAndAdmitAll(GuestManager guests, Transform entrance)
        {
            LogAssert.Expect(LogType.Error, new Regex("손님 외형 표가 연결되지 않아"));
            Assert.That(guests.BeginService(1, entrance), Is.True);
            Assert.That(guests.Agents.Count, Is.EqualTo(1), "첫 입장 대기 0이면 BeginService가 첫 손님을 바로 들인다");
            for (int i = 0; i < 10 && guests.Agents.Count < 3; i++)
                guests.Tick(1f);
            Assert.That(guests.Agents.Count, Is.EqualTo(3));
            return guests.Agents.ToDictionary(a => a.GuestId, a => a.Visit.Floor);
        }

        [Test]
        public void WithoutPreparedInputEveryGuestGoesToTheFirstFloor()
        {
            var guests = NewGuests(out var entrance);
            Assert.That(OpenAndAdmitAll(guests, entrance).Values, Has.All.EqualTo(1));
        }

        [Test]
        public void APreparedDayReadsTheOpenFloorsWhenTheGuestEntersAndGivesTheSameFloorsAgain()
        {
            // 아침 보고 확정 전(PrepareDay)에는 1층, 영업 전에 3층까지 열린 상황.
            int open = 1;
            var guests = NewGuests(out var entrance);
            guests.PrepareDay(1, 0, null, null, Seed, () => open);
            open = 3;
            var first = OpenAndAdmitAll(guests, entrance);
            foreach (var pair in first)
                Assert.That(pair.Value, Is.EqualTo(FloorDraw.Pick(3, Floors().DeepestFloorWeight, Seed, pair.Key)),
                    "입장 순간의 열린 층 수로, 다른 손님과 관계없이 그 손님의 층");

            var again = NewGuests(out var entrance2);
            again.PrepareDay(1, 0, null, null, Seed, () => 3);
            Assert.That(OpenAndAdmitAll(again, entrance2), Is.EqualTo(first), "같은 입력이면 같은 손님이 같은 층으로");
        }

        [Test]
        public void APreparedDayWithOneOpenFloorSendsEveryoneToTheFirstFloor()
        {
            var guests = NewGuests(out var entrance);
            guests.PrepareDay(1, 0, null, null, Seed, () => 1);
            Assert.That(OpenAndAdmitAll(guests, entrance).Values, Has.All.EqualTo(1));
        }

        // ── 정산 총괄 ──

        private SettlementManager NewSettlement()
        {
            var managers = new GameObject("TestManagers");
            spawned.Add(managers);
            managers.SetActive(false);
            var settlement = managers.AddComponent<SettlementManager>();
            var serialized = new SerializedObject(settlement);
            serialized.FindProperty("rewards").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ExpeditionRewards>(RewardsAsset);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            managers.SetActive(true);
            return settlement;
        }

        // 어둠이 한 칸 모자란 성공 귀환.
        private static readonly int[] ShortOnDark = { 0, 0, 0, 1, 0, 0 };

        private static VisitResult[] Results(params (string id, int floor)[] visits)
        {
            var log = new VisitResultLog();
            foreach (var (id, floor) in visits)
                Assert.That(log.TryRecord("g-" + id, id, "손님 " + id, floor, "구운 빵", false, ShortOnDark, out _), Is.True);
            return log.Results.ToArray();
        }

        [Test]
        public void ASecondFloorReportRevealsSecondFloorAxesAndFirstFloorSuccessesDoNotCountTowardTheThirdFloor()
        {
            var settlement = NewSettlement();
            Assert.That(settlement.BeginDay(Results(("v1", 2), ("v2", 1), ("v3", 1)), new MaterialStock(), new FloorProgressState(2, 0, null)), Is.True);
            settlement.ConfirmAllReports();

            var revealed = settlement.FloorOutcomeOf("v1").Revealed;
            Assert.That(revealed, Is.Not.Empty.And.SubsetOf(Floors().AxesOf(2)), "2층 축을 공개");
            Assert.That(revealed[0], Is.EqualTo("어둠"), "모자랐던 축부터");
            Assert.That(settlement.IsRiskRevealed(2, "어둠"), Is.True);
            Assert.That(settlement.OpenFloors, Is.EqualTo(2), "같은 날 1층 성공 두 건은 3층 개방에 세지 않는다");
        }

        [Test]
        public void TwoSecondFloorSuccessesOpenTheThirdFloor()
        {
            var settlement = NewSettlement();
            Assert.That(settlement.BeginDay(Results(("v1", 2), ("v2", 2)), new MaterialStock(), new FloorProgressState(2, 0, null)), Is.True);
            settlement.ConfirmAllReports();
            Assert.That(settlement.OpenFloors, Is.EqualTo(3));
            Assert.That(settlement.FloorOutcomeOf("v2").OpenedFloor, Is.EqualTo(3));
        }

        [Test]
        public void AGreatSuccessFromTheSecondFloorBringsOnlySecondFloorMaterials()
        {
            var settlement = NewSettlement();
            var rewards = AssetDatabase.LoadAssetAtPath<ExpeditionRewards>(RewardsAsset);
            Assert.That(settlement.BeginDay(System.Array.Empty<VisitResult>(), new MaterialStock()), Is.True);
            Assert.That(settlement.RecordVisit("g1", "v1", "하루", 2, "구운 빵", false, new[] { 0, 0, 0, 0, 0, 0 }), Is.True);
            var loot = settlement.SettledResults(_ => null, Seed).Single().Loot;
            Assert.That(loot.Count, Is.EqualTo(rewards.AmountsOf(ExpeditionGrade.GreatSuccess).materials));
            // 💡 중복 허용 추첨이라 같은 재료가 여러 번 나올 수 있어, 종류만 비교한다.
            Assert.That(loot.Distinct(), Is.SubsetOf(rewards.Materials(2)), "2층 재료에서만");
        }
    }
}
#endif
