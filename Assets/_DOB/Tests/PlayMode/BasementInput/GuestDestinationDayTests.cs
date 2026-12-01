#if UNITY_EDITOR
// 손님 목적지(guest-destination) — 실제 Title → 이어하기 경로의 하루 흐름 (이슈 #82 PR 4).
// 의사코드:
//   같은 저장을 두 번 연다     — 3층까지 열린 일차 시작 저장을 두 번 불러와 영업하면 손님마다 같은 층으로 간다.
//   아침 보고가 2층을 연 날    — 1층 성공 보고 두 건을 확정하면 2층이 열리고, 그날 손님이 2층으로 갈 수 있다(고정 시드).
//                               그 손님을 응대하면 간판에 「2층 곰팡이 동굴」, 서빙 결과에 2층이 남고, 다음 날 보고 확정이 2층 축을 공개한다.
//   영업 중 수동 저장          — 같은 날(보고로 2층이 열림) 손님 둘이 들어온 뒤 저장·불러오기하면 복원이 성공하고 입장한 손님·뒤이은 손님의 층이 같다.
//                               불러오기는 확정 보고를 다시 확정한 뒤 영업을 되살리므로, 첫 입장 대기 0으로 BeginService가 첫 손님을 바로 들일 때도 2층이 열려 있다.
// 1층만 열린 하루·기존 형식의 영업 중 저장은 이 변경 전부터 있던 테스트(새 게임 흐름, AManualSaveDuringServiceResumesTheSameVisitsSeatAndCooking)가 그대로 확인한다.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        // 고정 시드. 손님 ID는 시드로 정해지므로, 바꾸면 2층 손님이 나오는지 다시 확인해야 한다.
        private const int DestinationSeed = 12345;

        private static int DeepestWeight => FloorProgressRules.Load().DeepestFloorWeight;

        // 1층에서 체력 한 칸 모자란 성공 귀환 두 건 → 아침 보고를 확정하면 2층이 열린다.
        private static VisitResult[] ReportsOpeningTheSecondFloor() => new[]
        {
            new VisitResult("guest-a", "visit-a", "하루", 1, "구운 빵", true, new[] { 0, 0, 0, 0, 1, 0 }, ExpeditionGrade.Success, new string[0]),
            new VisitResult("guest-b", "visit-b", "보리", 1, "구운 빵", true, new[] { 0, 0, 0, 0, 1, 0 }, ExpeditionGrade.Success, new string[0])
        };

        private IEnumerator ContinueToService(int day)
        {
            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(day), day + "일차 아침");
            yield return ConfirmMorningReport();
            yield return OpenDoorAndStartService();
        }

        private static bool Shows(string part) => Object.FindObjectsByType<TMP_Text>()
            .Any(t => t.isActiveAndEnabled && t.text != null && t.text.Contains(part));

        [UnityTest]
        public IEnumerator ASaveWithThreeOpenFloorsSendsEachGuestToTheSameFloorBothTimes()
        {
            TestGuestRoster.Use(guests: 3);
            // 2일차부터 신규 인원은 입소문 인원이다.
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 59, Garlic(1), wordOfMouthBonus: 3,
                daySeed: DestinationSeed, floors: new FloorProgressState(3, 0, null));
            var runs = new List<Dictionary<string, int>>();
            for (int run = 0; run < 2; run++)
            {
                yield return ContinueToService(2);
                var guests = Object.FindAnyObjectByType<GuestManager>();
                yield return Until(() => guests.Agents.Count == 3, "세 손님 입장 " + run);
                runs.Add(guests.Agents.ToDictionary(a => a.GuestId, a => a.Visit.Floor));
            }
            Assert.That(runs[1], Is.EqualTo(runs[0]), "같은 저장의 같은 하루는 손님마다 같은 목적지");
            foreach (var pair in runs[0])
                Assert.That(pair.Value, Is.EqualTo(FloorDraw.Pick(3, DeepestWeight, DestinationSeed, pair.Key)), "열린 세 층 중 그 손님의 층");
            Assert.That(runs[0].Values, Has.Some.GreaterThan(1), "고정 시드에서 1층 밖 손님이 나온다: " + string.Join(",", runs[0].Values));
        }

        [UnityTest]
        public IEnumerator TheFloorOpenedByTheMorningReportReceivesThatDaysGuestAndItsReportComesFromThere()
        {
            TestGuestRoster.Use(guests: 1);
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 59, Garlic(1), null, ReportsOpeningTheSecondFloor(),
                daySeed: DestinationSeed);
            yield return ContinueToService(2);
            Assert.That(Object.FindAnyObjectByType<SettlementManager>().OpenFloors, Is.EqualTo(2), "아침 보고로 2층이 열린다");
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "손님 입장");
            var guest = s.Guests.Agents[0];
            Assert.That(guest.Visit.Floor, Is.EqualTo(FloorDraw.Pick(2, DeepestWeight, DestinationSeed, guest.GuestId)));
            Assert.That(guest.Visit.Floor, Is.EqualTo(2), "고정 시드에서 그날 손님이 새로 열린 2층으로 간다");

            yield return Greet(s, guest);
            Assert.That(Shows("2층 곰팡이 동굴"), Is.True, "응대 화면의 목적지 간판");
            yield return Click("FollowButton");
            yield return Until(() => !s.Hud.Dialogue.BlocksWorldInput, "동행 시작");
            var seat = s.Layout.GetSeat(0);
            Place(s.Player, seat.position + Vector3.back * .6f);
            yield return Until(() => Vector3.Distance(guest.transform.position, seat.position) < 1.6f, "손님이 자리 근처에 도착");
            yield return Retry(s.Service.TryInteract, "자리 안내 E");
            yield return Until(() => guest.Move == GuestAgent.Movement.Seated, "착석");
            yield return CookAndServe(s, guest);

            var result = Object.FindAnyObjectByType<SettlementManager>().TodayResults.Single();
            Assert.That((result.Floor, result.FloorName), Is.EqualTo((2, "곰팡이 동굴")), "서빙 결과에 다녀온 층");
            yield return Until(() => ClosingReached(), "마감");
            yield return EndDayByGuestbook();
            yield return Until(() => ReadyDay(3), "3일차");

            var settlement = Object.FindAnyObjectByType<SettlementManager>();
            var report = settlement.Reports.Single();
            Assert.That(report.Floor, Is.EqualTo(2));
            yield return ConfirmMorningReport();
            var revealed = settlement.FloorOutcomeOf(report.VisitId).Revealed;
            Assert.That(revealed, Is.Not.Empty.And.SubsetOf(FloorProgressRules.Load().AxesOf(2)), "다음 날 보고가 2층 축을 공개");
            Assert.That(revealed.All(axis => settlement.IsRiskRevealed(2, axis)), Is.True);
        }

        [UnityTest]
        public IEnumerator AManualSaveOnADayWithTwoOpenFloorsRestoresTheSameDestinations()
        {
            TestGuestRoster.Use(guests: 3, arrivalSeconds: 3f);
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 59, Garlic(1), null, ReportsOpeningTheSecondFloor(),
                wordOfMouthBonus: 3, daySeed: DestinationSeed);
            yield return ContinueToService(2);
            var guests = Object.FindAnyObjectByType<GuestManager>();
            yield return Until(() => guests.Agents.Count == 2, "두 손님 입장");
            BasementComposition.Current.Game.SaveManual();
            var saved = guests.Agents.ToDictionary(a => a.VisitId, a => a.Visit.Floor);
            yield return Until(() => guests.Agents.Count == 3, "저장 뒤 세 번째 손님");
            var third = guests.Agents[2];
            var (thirdVisit, thirdFloor) = (third.VisitId, third.Visit.Floor);
            Assert.That(saved.Values.Append(thirdFloor), Has.Some.EqualTo(2), "고정 시드에서 2층 손님이 있다: " + string.Join(",", saved.Values.Append(thirdFloor)));

            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(2) && FindScene().Guests.Roster != null && FindScene().Guests.Roster.Visits.Count == 2, "수동 저장의 영업 복원");
            guests = FindScene().Guests;
            Assert.That(Object.FindAnyObjectByType<SettlementManager>().OpenFloors, Is.EqualTo(2), "다시 확정한 보고로 2층이 열려 있다");
            CollectionAssert.AreEqual(saved.Keys, guests.Roster.Visits.Select(v => v.VisitId).ToArray(), "같은 방문 ID");
            Assert.That(guests.Agents.ToDictionary(a => a.VisitId, a => a.Visit.Floor), Is.EqualTo(saved), "입장한 손님의 목적지가 같다");
            yield return Until(() => guests.Agents.Count == 3, "불러온 뒤 세 번째 손님");
            Assert.That((guests.Agents[2].VisitId, guests.Agents[2].Visit.Floor), Is.EqualTo((thirdVisit, thirdFloor)), "뒤이은 손님의 목적지도 같다");
        }
    }
}
#endif
