#if UNITY_EDITOR
// 오늘의 이변(daily-floor-event) — 실제 Title → 이어하기 경로의 하루 흐름.
// 의사코드: SetUp의 테스트 도우미가 켠 이변 끄기 스위치를 각 테스트에서 끄고 실제 SO(💡 확률 0.6)를 쓴다. 시드는 FloorEventDraw로 찾는다.
//   같은 저장을 두 번 연다   — 2일차 시작 저장(1층만 열림, 2층을 여는 보고 두 건)을 두 번 불러오면 같은 이변이고,
//                              보고를 확정해 2층이 열려도 그날 이변은 그대로다. 저장 스키마는 이변 때문에 바뀌지 않는다(지금 12는 화덕·양념 선반이 올렸다).
//   소식과 판정              — 1층 독 이변 날 시장의 오늘의 소식에 「1층 슬라임 숲 — 소식 문장」이 보이고, 1층 손님의 독 위험만 이변 없을 때보다 1 크다.
//                              마늘 구운 빵(해독)을 서빙하면 그 위험으로 독 부족이 정해지고, 다음 아침 보고에 같은 부족이 남는다.
//   이변 없는 날             — 시장에 오늘의 소식 줄이 없다.
//   영업 중 수동 저장        — 이변 날 손님 둘이 들어온 뒤 저장·불러오기하면 같은 이변, 같은 방문 ID, 같은 위험이고 뒤이은 손님도 같다.
using System.Collections;
using System.Linq;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using DOB.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        private static GuestDialogueRules EventDialogue => Resources.Load<GuestDialogueRules>("SO_GuestDialogueRules");

        private static string RiskText(GuestDialogueVisit visit) => string.Join(",", RiskAxes.All.Select(visit.ActualRisk));

        private IEnumerator ContinueToMorning(int day)
        {
            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(day), day + "일차 아침");
        }

        [UnityTest]
        public IEnumerator TheSameDayStartSaveGivesTheSameEventAndTheMorningReportDoesNotChangeIt()
        {
            GuestManager.NoFloorEventOverride = false;
            int seed = FloorEventManagerTests.SeedWhere(1, e => e != null);
            var expected = FloorEventDraw.Pick(2, 1, FloorProgressRules.Load(), EventDialogue, seed);
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 59, Garlic(1), null, ReportsOpeningTheSecondFloor(),
                daySeed: seed);
            for (int run = 0; run < 2; run++)
            {
                yield return ContinueToMorning(2);
                var guests = FindScene().Guests;
                var before = guests.TodaysEvent;
                Assert.That((before.Floor, before.Axis, before.News), Is.EqualTo((expected.Floor, expected.Axis, expected.News)), "같은 저장의 같은 하루 " + run);
                yield return ConfirmMorningReport();
                Assert.That(Object.FindAnyObjectByType<SettlementManager>().OpenFloors, Is.EqualTo(2), "아침 보고로 2층이 열린다");
                Assert.That(guests.TodaysEvent, Is.SameAs(before), "층이 새로 열려도 그날 이변은 그대로");
            }
            Assert.That(FirstServiceSaveData.CurrentSchemaVersion, Is.EqualTo(16), "이변은 저장하지 않는다(스키마 12는 화덕·양념 선반, 13은 진행 좌석, 14는 싫어하는 맛, 15는 그날 쓴 금화, 16은 입맛 짐작)");
        }

        [UnityTest]
        public IEnumerator TheNewsNamesTheEventAndTheEventRaisesTheRiskUsedForTheResultAndTheNextReport()
        {
            GuestManager.NoFloorEventOverride = false;
            int seed = FloorEventManagerTests.SeedWhere(1, e => e != null && e.Axis == "독");
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 59, Garlic(1), wordOfMouthBonus: 1, daySeed: seed);
            yield return ContinueToMorning(2);
            yield return ConfirmMorningReport();
            var s = FindScene();
            var ev = s.Guests.TodaysEvent;
            Assert.That((ev.Floor, ev.Axis), Is.EqualTo((1, "독")));

            Assert.That(UIManager.OpenPrepScreen(PrepScreen.Market), Is.True);
            yield return null;
            string news = $"오늘의 소식: 1층 {FloorProgressRules.Load().NameOf(1)} — {ev.News}";
            Assert.That(Shows(news), Is.True, "시장에 " + news);
            UIManager.ClosePrepScreen();

            yield return OpenDoorAndStartService();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "손님 입장");
            var guest = s.Guests.Agents[0];
            var visit = guest.Visit;
            Assert.That(visit.Floor, Is.EqualTo(1));
            // 같은 손님이 이변 없이 왔을 때의 위험. 위험 계산은 난수를 쓰지 않는다.
            var calm = GuestDialogueGenerator.Generate(EventDialogue, new GuestVisitInput
            {
                GuestId = visit.GuestId, VisitId = visit.VisitId, GuestName = visit.GuestName, Race = visit.Race, Job = visit.Job,
                Day = 2, Floor = visit.Floor, Affinity = visit.AffinityBefore, IsTired = visit.IsTired, PersonalWeakness = visit.PersonalWeakness
            }, new System.Random(0));
            int poison = RiskAxes.All.ToList().IndexOf("독");
            var expectedRisk = RiskAxes.All.Select(calm.ActualRisk).ToArray();
            expectedRisk[poison]++;
            Assert.That(RiskAxes.All.Select(visit.ActualRisk), Is.EqualTo(expectedRisk), "소식이 알린 독 위험만 +1");

            yield return GreetAndSeat(s, guest, 0);
            yield return CookAndServe(s, guest);
            Assert.That(KitchenRules.Load().TryGet("Bread", out var bread), Is.True);
            int protection = RecipeJudge.Protection(bread, MarketRules.Load(), "garlic", "독");
            Assert.That(protection, Is.EqualTo(1), "전제: 마늘 구운 빵은 해독 1칸");
            var served = Object.FindAnyObjectByType<SettlementManager>().TodayResults.Single();
            Assert.That(served.Risks[poison], Is.EqualTo(expectedRisk[poison]));
            Assert.That(served.Shortfalls[poison], Is.EqualTo(System.Math.Max(0, expectedRisk[poison] - protection)), "이변 위험으로 정한 독 부족");
            Assert.That(served.Shortfalls[poison], Is.GreaterThanOrEqualTo(1), "이변이 없으면 막았을 독이 한 칸 모자란다");

            yield return Until(() => ClosingReached(), "마감");
            yield return EndDayByGuestbook();
            yield return Until(() => ReadyDay(3), "3일차");
            var report = Object.FindAnyObjectByType<SettlementManager>().Reports.Single();
            Assert.That(report.VisitId, Is.EqualTo(visit.VisitId));
            Assert.That((report.Risks[poison], report.Shortfalls[poison]), Is.EqualTo((served.Risks[poison], served.Shortfalls[poison])), "다음 아침 보고의 독 줄");
        }

        [UnityTest]
        public IEnumerator ADayWithoutAnEventShowsNoNews()
        {
            GuestManager.NoFloorEventOverride = false;
            int seed = FloorEventManagerTests.SeedWhere(1, e => e == null);
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 59, Garlic(1), daySeed: seed);
            yield return ContinueToMorning(2);
            yield return ConfirmMorningReport();
            Assert.That(FindScene().Guests.TodaysEvent, Is.Null);
            Assert.That(UIManager.OpenPrepScreen(PrepScreen.Market), Is.True);
            yield return null;
            Assert.That(Shows("오늘의 소식"), Is.False, "이변이 없는 날은 소식 줄이 없다");
            UIManager.ClosePrepScreen();
        }

        [UnityTest]
        public IEnumerator AManualSaveOnAnEventDayRestoresTheSameEventVisitsAndRisks()
        {
            TestGuestRoster.Use(guests: 3, arrivalSeconds: 3f);
            GuestManager.NoFloorEventOverride = false;
            int seed = FloorEventManagerTests.SeedWhere(1, e => e != null);
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 59, Garlic(1), wordOfMouthBonus: 3, daySeed: seed);
            yield return ContinueToService(2);
            var guests = Object.FindAnyObjectByType<GuestManager>();
            var ev = guests.TodaysEvent;
            Assert.That(ev, Is.Not.Null);
            yield return Until(() => guests.Agents.Count == 2, "두 손님 입장");
            BasementComposition.Current.Game.SaveManual();
            var saved = guests.Agents.ToDictionary(a => a.VisitId, a => RiskText(a.Visit));
            yield return Until(() => guests.Agents.Count == 3, "저장 뒤 세 번째 손님");
            var third = (guests.Agents[2].VisitId, RiskText(guests.Agents[2].Visit));

            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(2) && FindScene().Guests.Roster != null && FindScene().Guests.Roster.Visits.Count == 2, "수동 저장의 영업 복원");
            guests = FindScene().Guests;
            Assert.That((guests.TodaysEvent.Floor, guests.TodaysEvent.Axis), Is.EqualTo((ev.Floor, ev.Axis)), "같은 이변");
            CollectionAssert.AreEqual(saved.Keys, guests.Roster.Visits.Select(v => v.VisitId).ToArray(), "같은 방문 ID");
            Assert.That(guests.Agents.ToDictionary(a => a.VisitId, a => RiskText(a.Visit)), Is.EqualTo(saved), "입장한 손님의 위험이 같다");
            yield return Until(() => guests.Agents.Count == 3, "불러온 뒤 세 번째 손님");
            Assert.That((guests.Agents[2].VisitId, RiskText(guests.Agents[2].Visit)), Is.EqualTo(third), "뒤이은 손님도 같다");
        }
    }
}
#endif
