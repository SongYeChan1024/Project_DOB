#if UNITY_EDITOR
// 방명록 작성 통합 테스트(이슈 #82 PR 5) — 식사를 마친 손님이 방명록 앞까지 걸어가 쓰고 계단으로 내려가는지,
// 한 번에 한 명씩 쓰는지, 갈 수 없거나 영업을 내리거나 영업 중 저장을 불러와도 글이 완성돼 마감되는지 확인한다.
// 의사코드: 실제 Title → 새 게임 경로로 영업을 연다. 기본 템플릿 손님(애니메이터 없음)은 서빙 즉시 출발하고,
//   외형 프리팹 손님은 일어나기(최대 3초)를 기다린다. 손님 속도는 Basement 값(2m/s)이며 단계마다 Until(40초)로 기다린다.
//   차례·영업 내림·저장 시험은 쓰는 시간을 늘려(GameManager.SettingsOverride) 앞 손님이 쓰는 동안 뒤 손님에게 서빙한다.
//   (이기혁 2026-12-01) 손님이 길찾기로 걸어 방명록까지 걸리는 시간이 달라지므로, 앞 손님이 방명록 앞에 설 때까지 기다린 뒤 상태를 확인한다.
//   (이기혁 2026-12-01) 서빙 뒤 자리에서 먹는 시간(SO_ServiceRoster eatingSeconds)이 지나야 일어난다. 방명록이 없는 식당도 먹은 뒤 계단으로 간다.
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using DOB.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        private static GuestbookLog TodaysGuestbook() => Object.FindAnyObjectByType<RelationshipManager>().Guestbook;

        // 수동 저장과 같은 값(남은 작성 시간). 글이 없으면 -1.
        private static float RemainingWrite(string visitId) =>
            TodaysGuestbook().Snapshot().FirstOrDefault(e => e.VisitId == visitId)?.RemainingSeconds ?? -1f;

        // 화면 아래 안내줄에 보일 영업 안내 문구
        private static string Notice(FirstGuestService service) =>
            (string)typeof(FirstGuestService).GetField("notice", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(service) ?? string.Empty;

        private static bool LineComplete(string visitId) => TodaysGuestbook().Entries.Any(e => e.VisitId == visitId && e.IsComplete);

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        // 하루 기준 중 쓰는 시간만 바꾼다. TestGuestRoster.Use 뒤에 부른다(Use가 덮어쓴 기준을 지운다).
        private static void UseGuestbookSeconds(float seconds)
        {
            var settings = ScriptableObject.CreateInstance<DayCycleSettings>();
            JsonUtility.FromJsonOverwrite("{\"guestbookWriteSeconds\":" + seconds.ToString(CultureInfo.InvariantCulture) + "}", settings);
            GameManager.SettingsOverride = settings;
        }

        private IEnumerator SeatGuests(Dining s, int count)
        {
            yield return Until(() => s.Guests.Agents.Count == count && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued), $"{count}명 입장");
            for (int i = 0; i < count; i++)
                yield return GreetAndSeat(s, s.Guests.Agents[i], i);
        }

        [UnityTest]
        public IEnumerator AServedGuestWalksToTheGuestbookWritesThereAndTheDayClosesAfterTheyLeave()
        {
            TestGuestRoster.Use(guests: 1);
            yield return StartFromTitle();
            var s = FindScene();
            var completed = new List<string>();
            TodaysGuestbook().EntryCompleted += e => completed.Add(e.VisitId);
            yield return SeatGuests(s, 1);
            var guest = s.Guests.Agents[0];
            yield return CookAndServe(s, guest);

            float write = RemainingWrite(guest.VisitId);
            Assert.That(write, Is.GreaterThan(0f), "서빙 때 글이 등록된다");
            // 차례는 다음 손님 이동 때 넘어가므로 한 프레임 뒤에 출발한다.
            yield return Until(() => guest.Move == GuestAgent.Movement.ToGuestbook, "서빙받으면 방명록으로 출발");
            Assert.That(s.Layout.IsOccupied(0), Is.False, "출발할 때 좌석을 푼다");
            yield return new WaitForSeconds(1f);
            Assert.That(guest.Move, Is.EqualTo(GuestAgent.Movement.ToGuestbook), "아직 걸어가는 중");
            Assert.That((RemainingWrite(guest.VisitId), LineComplete(guest.VisitId)), Is.EqualTo((write, false)), "걸어가는 동안 쓰는 시간은 줄지 않는다");
            Assert.That(UIManager.GuestMoods.StateAt(0), Is.EqualTo(GuestMoodState.Served).Or.EqualTo(GuestMoodState.Leaving), "방명록으로 걸어갈 때부터 맛 소감(기쁨 표정 뒤)");
            Assert.That(Notice(s.Service), Does.Not.Contain("내려갔어요"), "방명록으로 가는 중에는 던전 안내가 아직 없다");

            yield return Until(() => guest.Move == GuestAgent.Movement.Writing, "방명록 앞에 섬");
            var book = s.Layout.Guestbook.position;
            float stop = (float)typeof(FirstGuestService).GetField("guestbookStandDistance", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(s.Service);
            Assert.That(FlatDistance(guest.transform.position, book), Is.EqualTo(stop).Within(0.01f), "방명록 물건 앞 멈춤 거리");
            var front = -s.Layout.Guestbook.forward;
            front.y = 0f;
            var fromBook = guest.transform.position - book;
            fromBook.y = 0f;
            Assert.That(Vector3.Angle(front, fromBook), Is.LessThan(5f), "방명록 앞면(물건 회전) 쪽에 선다");
            Assert.That(guest.transform.position.y, Is.EqualTo(s.Layout.GroundedPivotY(0f)).Within(0.001f), "식당 바닥에 선다");
            var toBook = book - guest.transform.position;
            toBook.y = 0f;
            Assert.That(Vector3.Angle(guest.transform.forward, toBook), Is.LessThan(1f), "방명록을 바라본다");
            Assert.That(BasementComposition.Current.Game.Phase, Is.EqualTo(DayPhase.Service), "쓰는 중에는 마감하지 않는다");
            Assert.That(UIManager.GuestMoods.StateAt(0), Is.EqualTo(GuestMoodState.Writing), "쓰는 동안은 「쓰는 중」 말풍선");

            // 쓰는 중 일시 정지: 쓰는 시간과 손님이 함께 멈추고, 풀면 이어진다.
            yield return Press(Key.Escape);
            Assert.That(Time.timeScale, Is.Zero);
            float paused = RemainingWrite(guest.VisitId);
            yield return new WaitForSecondsRealtime(write + 0.5f);
            Assert.That((RemainingWrite(guest.VisitId), guest.Move), Is.EqualTo((paused, GuestAgent.Movement.Writing)), "일시 정지 중에는 쓰지 않는다");
            yield return Press(Key.Escape);

            yield return Until(() => guest.Move == GuestAgent.Movement.ToStairs, "다 쓰고 계단으로");
            CollectionAssert.AreEqual(new[] { guest.VisitId }, completed, "다 쓴 때 완성 알림 한 번");
            Assert.That(UIManager.GuestMoods.StateAt(0), Is.EqualTo(GuestMoodState.Leaving), "맛 소감 한마디는 쓰고 난 뒤 계단으로 갈 때도");
            Assert.That(Notice(s.Service), Does.Contain("던전으로 내려갔어요"), "계단으로 갈 때 던전 안내");
            yield return Until(() => !guest.gameObject.activeSelf, "계단으로 내려가 사라짐");
            yield return Until(() => ClosingReached(), "마지막 손님이 나간 뒤 마감");
            Assert.That(completed.Count, Is.EqualTo(1), "알림은 방문마다 한 번");
        }

        [UnityTest]
        public IEnumerator AModelGuestStandsUpInPlaceBeforeWalkingToTheGuestbook()
        {
            TestGuestRoster.Use(guests: 1);
            // 외형 프리팹(애니메이터 있음)으로 세운다.
            GuestManager.TemplateOnlyOverride = false;
            yield return StartFromTitle();
            var s = FindScene();
            yield return SeatGuests(s, 1);
            var guest = s.Guests.Agents[0];
            var animator = guest.Animator;
            Assert.That(animator && animator.HasState(0, Animator.StringToHash("Base Layer.StandUp")), Is.True, "외형 애니메이터에 StandUp");
            yield return CookAndServe(s, guest);
            var seatedAt = guest.transform.position;
            yield return Until(() => guest.Move == GuestAgent.Movement.ToGuestbook, "방명록으로 출발");

            yield return Until(() => animator.GetCurrentAnimatorStateInfo(0).IsName("StandUp") || FlatDistance(guest.transform.position, seatedAt) > 0.001f, "일어나기 시작");
            Assert.That(FlatDistance(guest.transform.position, seatedAt), Is.LessThan(0.001f), "일어나는 동안 제자리");
            float standing = Time.time;
            yield return Until(() => FlatDistance(guest.transform.position, seatedAt) > 0.001f, "일어난 뒤 걷기 시작");
            Assert.That(Time.time - standing, Is.LessThanOrEqualTo(3.1f), "일어나기 대기는 최대 3초");

            yield return Until(() => guest.Move == GuestAgent.Movement.Writing, "방명록 앞에 섬");
            yield return null;
            yield return null;
            Assert.That(animator.GetFloat("Speed"), Is.Zero, "쓰는 동안은 걷기 모션이 아니다");
            Assert.That(guest.transform.position.y, Is.EqualTo(s.Layout.GroundedPivotY(0f)).Within(0.001f), "앉을 때 올린 높이가 남지 않는다");
        }

        [UnityTest]
        public IEnumerator GuestsWriteOneAtATimeInTheOrderTheyFinishedAndWaitInTheirSeats()
        {
            TestGuestRoster.Use(guests: 3);
            UseGuestbookSeconds(12f);
            yield return StartFromTitle();
            var s = FindScene();
            var completed = new List<string>();
            TodaysGuestbook().EntryCompleted += e => completed.Add(e.VisitId);
            yield return SeatGuests(s, 3);
            var (a, b, c) = (s.Guests.Agents[0], s.Guests.Agents[1], s.Guests.Agents[2]);

            yield return CookAndServe(s, a);
            yield return Until(() => a.Move == GuestAgent.Movement.ToGuestbook, "첫째 출발");
            yield return CookAndServe(s, b);
            Assert.That(LineComplete(a.VisitId), Is.False, "앞 손님이 아직 쓰는 중");
            Assert.That((b.Move, b.SeatIndex, s.Layout.IsOccupied(1)), Is.EqualTo((GuestAgent.Movement.Seated, 1, true)), "뒤 손님은 자리에 앉아 기다리고 좌석은 빈자리가 아니다");
            Assert.That(RemainingWrite(b.VisitId), Is.EqualTo(12f), "기다리는 손님의 글은 시작하지 않았다");

            yield return Until(() => b.Move != GuestAgent.Movement.Seated, "둘째 출발");
            Assert.That(LineComplete(a.VisitId), Is.True, "첫째 글 완성 뒤에 출발");
            Assert.That(s.Layout.IsOccupied(1), Is.False, "출발할 때 좌석을 푼다");
            yield return CookAndServe(s, c);
            Assert.That(c.Move, Is.EqualTo(GuestAgent.Movement.Seated), "셋째도 차례를 기다린다");

            yield return Until(() => completed.Count == 3, "세 글 완성");
            CollectionAssert.AreEqual(new[] { a.VisitId, b.VisitId, c.VisitId }, completed, "식사를 마친 순서대로 쓴다");
            yield return Until(() => ClosingReached(), "마지막 손님이 나간 뒤 마감");
        }

        [UnityTest]
        public IEnumerator WithoutAGuestbookObjectTheGuestGoesStraightDownAndTheLineStillCompletes()
        {
            TestGuestRoster.Use(guests: 1);
            yield return StartFromTitle();
            var s = FindScene();
            // 방명록 물건을 찾지 못한 식당과 같게 만든다.
            typeof(RestaurantLayout).GetField("guestbook", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(s.Layout, null);
            yield return SeatGuests(s, 1);
            var guest = s.Guests.Agents[0];
            yield return CookAndServe(s, guest);
            Assert.That((guest.Move, guest.Eating), Is.EqualTo((GuestAgent.Movement.Seated, true)), "서빙 직후에는 자리에서 먹는다");
            Assert.That(LineComplete(guest.VisitId), Is.False);
            yield return Until(() => guest.Move == GuestAgent.Movement.ToStairs, "다 먹으면 방명록 없이 계단으로");
            Assert.That(guest.Eating, Is.False, "일어나면 먹는 동작을 끝낸다");
            yield return Until(() => LineComplete(guest.VisitId), "쓰는 시간 뒤 글 완성");
            yield return Until(() => ClosingReached(), "마감");
        }

        [UnityTest]
        public IEnumerator TurningServiceOffWhileGuestsWriteOrWaitStillCompletesEveryLine()
        {
            TestGuestRoster.Use(guests: 2);
            UseGuestbookSeconds(10f);
            yield return StartFromTitle();
            var s = FindScene();
            yield return SeatGuests(s, 2);
            var (a, b) = (s.Guests.Agents[0], s.Guests.Agents[1]);
            yield return CookAndServe(s, a);
            yield return CookAndServe(s, b);
            // 길찾기로 걷는 거리가 둘째 서빙 시간과 겹칠 수 있어 첫째가 방명록 앞에 설 때까지 기다린다(쓰는 시간 10초라 둘째는 계속 기다린다).
            yield return Until(() => a.Move == GuestAgent.Movement.Writing, "첫째가 방명록 앞에 섬");
            Assert.That((a.Move, b.Move), Is.EqualTo((GuestAgent.Movement.Writing, GuestAgent.Movement.Seated)), "첫째가 쓰고 둘째가 기다리는 중");

            s.Service.enabled = false;
            yield return Until(() => TodaysGuestbook().AllComplete, "영업을 내려도 두 글 모두 완성");
        }

        [UnityTest]
        public IEnumerator AManualSaveWhileTheGuestWalksToTheGuestbookLoadsWithoutThemAndTheLineCompletes()
        {
            TestGuestRoster.Use(guests: 1);
            yield return StartFromTitle();
            var s = FindScene();
            yield return SeatGuests(s, 1);
            var guest = s.Guests.Agents[0];
            yield return CookAndServe(s, guest);
            yield return Until(() => guest.Move == GuestAgent.Movement.ToGuestbook, "방명록으로 출발");
            string visit = guest.VisitId;
            BasementComposition.Current.Game.SaveManual();

            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(1) && TodaysGuestbook().Entries.Count == 1, "수동 저장의 방명록 복원");
            s = FindScene();
            Assert.That(s.Guests.Agents.All(a => !a.gameObject.activeSelf), Is.True, "걸어가던 손님은 다시 나타나지 않는다");
            Assert.That(LineComplete(visit), Is.False);
            yield return Until(() => LineComplete(visit), "남은 시간 뒤 글 완성");
            yield return Until(() => ClosingReached(), "마감");
        }

        [UnityTest]
        public IEnumerator AManualSaveWhileOneGuestWritesAndAnotherWaitsLoadsWithBothLinesFinishingAndTheSeatFree()
        {
            TestGuestRoster.Use(guests: 2);
            UseGuestbookSeconds(10f);
            yield return StartFromTitle();
            var s = FindScene();
            yield return SeatGuests(s, 2);
            var (a, b) = (s.Guests.Agents[0], s.Guests.Agents[1]);
            yield return CookAndServe(s, a);
            yield return CookAndServe(s, b);
            // 길찾기로 걷는 거리가 둘째 서빙 시간과 겹칠 수 있어 첫째가 방명록 앞에 설 때까지 기다린다(쓰는 시간 10초라 둘째는 계속 기다린다).
            yield return Until(() => a.Move == GuestAgent.Movement.Writing, "첫째가 방명록 앞에 섬");
            Assert.That((a.Move, b.Move), Is.EqualTo((GuestAgent.Movement.Writing, GuestAgent.Movement.Seated)), "첫째가 쓰고 둘째가 기다리는 중");
            var visits = new[] { a.VisitId, b.VisitId };
            BasementComposition.Current.Game.SaveManual();

            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(1) && TodaysGuestbook().Entries.Count == 2, "수동 저장의 방명록 복원");
            s = FindScene();
            Assert.That(s.Guests.Agents.All(g => !g.gameObject.activeSelf), Is.True, "쓰던·기다리던 손님은 다시 나타나지 않는다");
            Assert.That(s.Layout.IsOccupied(1), Is.False, "기다리던 손님의 좌석은 비어 있다");
            yield return Until(() => visits.All(LineComplete), "두 글 모두 완성");
            yield return Until(() => ClosingReached(), "마감");
        }
    }
}
#endif
