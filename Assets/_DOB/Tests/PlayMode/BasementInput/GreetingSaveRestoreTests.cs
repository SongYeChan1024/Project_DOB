#if UNITY_EDITOR
// 데모 완성 검수(2026-12-03) 4·5번 회귀 검사.
// 4번 — 대사 단서를 찾고 「따라오세요」를 누른 뒤 착석 전에 수동 저장하면, 이어하기에서 같은 손님이 안내 단계로 플레이어를 따라오고
//        뒤 구간 대기가 이어지며 그 방문의 대사 발견 표시가 남는다. 같은 단서를 다시 찾아도 단서 보관소에는 한 번만 남는다.
// 5번 — 입구 두 자리가 찬 채 셋째 입장이 밀려 있을 때 앞 손님을 맞이하면, 응대 확대 화면이 떠 있는 동안 셋째가 들어오지 않고
//        닫은 뒤(따라오세요로 자리가 나면) 한 번 들어온다. 입장 효과음도 그 한 번만 울린다.
// 의사코드: 실제 Title → 새로 시작(1일차 영업) 경로로 열고, 맞이·대사 클릭·따라오세요는 화면 버튼과 링크를 누른다. 저장은 화면이 부르는 SaveManual로,
//           불러오기는 Title → 이어하기로 한다.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using DOB.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        [UnityTest]
        public IEnumerator AGuestSavedWhileFollowingResumesFollowingWithItsBackWaitAndFoundLine()
        {
            TestGuestRoster.Use(guests: 1);
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "손님 줄 섬");
            var guest = s.Guests.Agents[0];
            string visitId = guest.VisitId;
            yield return Greet(s, guest);

            var line = guest.Visit.Clues.First(c => c.Channel == DialogueClueChannel.Dialogue);
            var view = Object.FindAnyObjectByType<GuestDialogueView>();
            yield return ClickPhrase(view.GetComponentInChildren<TextLinkClick>().GetComponent<TMP_Text>(), line.Text);
            Assert.That(guest.Visit.IsDiscovered(line.Key), Is.True);
            int? risk = guest.Visit.NotebookRisk(line.Axis);
            Assert.That(risk, Is.Not.Null);

            yield return Click("FollowButton");
            yield return Until(() => !s.Hud.Dialogue.BlocksWorldInput && !s.Service.IsCloseUp, "동행 시작, 줌아웃 끝");
            yield return Until(() => s.Guests.Roster.Find(visitId).BackWaitSeconds > 0.5f, "뒤 구간 대기가 흐른다");

            // 같은 프레임에서 저장하고 값을 적어 둔다(시계가 흐르기 전).
            BasementComposition.Current.Game.SaveManual();
            var saved = s.Guests.Roster.Find(visitId);
            float front = saved.FrontWaitSeconds, back = saved.BackWaitSeconds;
            Assert.That((saved.Stage, guest.Move), Is.EqualTo((ServiceVisitStage.Guided, GuestAgent.Movement.Following)));

            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(1) && FindScene().Guests.Roster?.Find(visitId) != null && FindScene().Guests.Find(visitId), "수동 저장의 영업 진행 복원");
            s = FindScene();
            var visit = s.Guests.Roster.Find(visitId);
            var restored = s.Guests.Find(visitId);
            Assert.That((visit.Stage, visit.Followed, restored.Move), Is.EqualTo((ServiceVisitStage.Guided, true, GuestAgent.Movement.Following)),
                "입구로 돌아가지 않고 계속 따라온다");
            Assert.That(visit.FrontWaitSeconds, Is.EqualTo(front), "앞 구간은 저장값");
            Assert.That(visit.BackWaitSeconds, Is.GreaterThanOrEqualTo(back).And.LessThan(back + 1f), "뒤 구간이 0으로 돌아가지 않는다");
            Assert.That(restored.Visit.IsDiscovered(line.Key), Is.True, "찾은 대사 표시가 남는다");
            Assert.That(restored.Visit.NotebookRisk(line.Axis), Is.EqualTo(risk), "방문 위험 칸도 저장 때와 같다");

            var relationship = Object.FindAnyObjectByType<RelationshipManager>();
            Assert.That(relationship.TodaysClues.Count(c => c.Key == line.Key), Is.EqualTo(1));
            Assert.That(restored.Visit.Discover(line.Key), Is.False, "다시 찾아도 새 발견이 아니다");
            Assert.That(restored.Visit.NotebookRisk(line.Axis), Is.EqualTo(risk), "같은 원인의 위험은 한 번만");

            // 불러온 뒤에도 그대로 자리로 안내해 앉힐 수 있다.
            var seat = s.Layout.GetSeat(0);
            Place(s.Player, seat.position + Vector3.back * .6f);
            yield return Until(() => Vector3.Distance(restored.transform.position, seat.position) < 1.6f, "손님이 자리 근처에 도착");
            yield return Retry(s.Service.TryInteract, "자리 안내 E");
            yield return Until(() => restored.Move == GuestAgent.Movement.Seated, "착석");
            Assert.That(visit.Stage, Is.EqualTo(ServiceVisitStage.Seated));
        }

        [UnityTest]
        public IEnumerator AnArrivalWaitingForTheFullQueueStaysOutWhileTheFrontGuestIsGreeted()
        {
            var played = new List<SoundCue>();
            void Record(SoundCue cue) => played.Add(cue);
            int Entered() => played.Count(c => c == SoundCue.GuestEntered);
            SoundManager.Played += Record;
            try
            {
                TestGuestRoster.Use(guests: 3, arrivalSeconds: 1f, queue: 2);
                yield return StartFromTitle();
                var s = FindScene();
                var roster = s.Guests.Roster;
                yield return Until(() => s.Guests.Agents.Count == 2 && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued) && roster.ArrivalDue,
                    "두 손님 줄 섬, 셋째 입장은 밀림");
                Assert.That(Entered(), Is.EqualTo(2));

                yield return Greet(s, s.Guests.Agents[0]);
                Assert.That(s.Service.IsCloseUp, Is.True);
                yield return new WaitForSeconds(1.5f);
                Assert.That((roster.Entered, s.Guests.Agents.Count, Entered(), roster.ArrivalDue), Is.EqualTo((2, 2, 2, true)),
                    "응대 화면이 떠 있는 동안 밀린 손님이 들어오지 않는다");

                yield return Click("FollowButton");
                yield return Until(() => !s.Service.IsCloseUp, "줌아웃 끝");
                yield return Until(() => roster.Entered == 3, "응대를 닫은 뒤 밀린 손님 입장");
                yield return null;
                Assert.That((s.Guests.Agents.Count, Entered()), Is.EqualTo((3, 3)), "밀린 손님은 한 번만 들어온다");
            }
            finally
            {
                SoundManager.Played -= Record;
            }
        }
    }
}
#endif
