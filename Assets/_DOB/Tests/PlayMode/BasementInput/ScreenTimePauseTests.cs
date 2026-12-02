#if UNITY_EDITOR
// 화면 정지 통합 테스트(screen-time-pause, F2 2026-12-02) — 응대 클로즈업(맞이 줌인 시작 ~ 줌아웃 끝)과 요리 화면이 열린 동안
// 화면 밖 식당이 Esc처럼 멈추고, 닫으면 멈춘 값에서 이어지는지 확인한다.
// 의사코드: 실제 Title → 새 게임 경로로 영업을 연다.
//   응대: 첫 손님을 앉혀 조리를 걸어 두고 둘째 손님을 맞이한다. 클로즈업 동안 조리·대기·입장·표정·애니메이터가 멈추고
//     맞이 중인 손님만 말하는 자세로 움직이며, Time.timeScale·BGM 음량은 그대로다. 그 위에서 Esc 메뉴를 열었다 닫아도 멈춘 채다.
//     줌아웃이 끝나면 조리가 이어지고 애니메이터가 다시 돈다.
//   요리 화면: 화면 안에서 시작한 조리는 받아들여지고 남은 시간은 화면을 닫을 때까지 전체 조리 시간이다. 화구 불·김 입자도 멈춘다.
//     자리로 걷던 손님은 그 자리에서 멈췄다가 닫으면 이어 걷는다.
//   먹기·방명록: 먹는 중인 손님은 응대 동안 일어나지 않고, 방명록을 쓰는 중인 손님의 남은 쓰기 시간도 응대 동안 줄지 않는다.
//   수첩(Tab)은 정지 사유가 아니라 지금처럼 시간이 흐른다.
using System.Collections;
using System.Collections.Generic;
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
        private static OrderBook BookOf(Dining s) =>
            (OrderBook)typeof(FirstGuestKitchen).GetField("book", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(s.Kitchen);

        [UnityTest]
        public IEnumerator TheGreetingCloseUpStopsEveryServiceClockAndOtherGuestsUntilTheZoomOutEnds()
        {
            TestGuestRoster.Use(guests: 3, arrivalSeconds: 1f);
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count >= 2 && s.Guests.Agents.Take(2).All(a => a.Move == GuestAgent.Movement.Queued), "두 손님 줄 섬");
            var first = s.Guests.Agents[0];
            var second = s.Guests.Agents[1];
            yield return GreetAndSeat(s, first, 0);
            yield return StartCooking(s);
            var book = BookOf(s);
            var seated = s.Guests.Roster.Find(first.VisitId);
            var greeted = s.Guests.Roster.Find(second.VisitId);
            float bgm = SoundManager.BgmVolume;

            yield return Greet(s, second);
            Assert.That(s.Service.IsCloseUp, Is.True);
            float cooking = book.Cooking.RemainingSeconds, seatedWait = seated.WaitSeconds, greetedWait = greeted.FrontWaitSeconds;
            float arrival = s.Guests.Roster.NextArrivalSeconds;
            yield return new WaitForSeconds(0.5f);
            Assert.That(book.Cooking.RemainingSeconds, Is.EqualTo(cooking), "응대 중 조리 정지");
            Assert.That(seated.WaitSeconds, Is.EqualTo(seatedWait), "응대 중 앉은 손님 대기 정지");
            Assert.That(greeted.FrontWaitSeconds, Is.EqualTo(greetedWait), "맞이 중인 손님 대기 정지");
            Assert.That(s.Guests.Roster.NextArrivalSeconds, Is.EqualTo(arrival), "응대 중 입장 정지");
            Assert.That((first.Animator.speed, second.Animator.speed), Is.EqualTo((0f, 1f)), "맞이 중인 손님만 움직인다");
            Assert.That(second.Animator.GetBool("Talking"), Is.True, "맞이 중인 손님은 말하는 자세");
            Assert.That(Time.timeScale, Is.EqualTo(1f), "게임 시간 배율은 그대로");
            Assert.That(SoundManager.BgmVolume, Is.EqualTo(bgm), "BGM 음량은 그대로");

            // 응대 위에서 Esc 메뉴를 열었다 닫아도 응대가 열려 있는 동안은 멈춘 채다.
            yield return Press(Key.Escape);
            Assert.That(Time.timeScale, Is.Zero);
            yield return Press(Key.Escape);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            for (int i = 0; i < 10; i++)
                yield return null;
            Assert.That(s.Hud.Dialogue.BlocksWorldInput, Is.True, "응대는 열린 채");
            Assert.That(book.Cooking.RemainingSeconds, Is.EqualTo(cooking), "Esc 메뉴를 닫아도 응대 중이면 조리 정지");

            yield return Click("FollowButton");
            yield return Until(() => !s.Service.IsCloseUp, "줌아웃 끝");
            yield return Until(() => book.Cooking == null || book.Cooking.RemainingSeconds < cooking, "줌아웃 뒤 조리가 이어진다");
            Assert.That(first.Animator.speed, Is.EqualTo(1f), "줌아웃 뒤 애니메이터가 다시 돈다");
        }

        [UnityTest]
        public IEnumerator CookingStartedInTheKitchenScreenCountsDownOnlyAfterItClosesAndTheBurnerEffectsWait()
        {
            TestGuestRoster.Use(guests: 1);
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "손님 줄 섬");
            yield return GreetAndSeat(s, s.Guests.Agents[0], 0);

            Place(s.Player, s.Layout.Kitchen.position);
            yield return Retry(s.Service.TryInteract, "주방 E");
            Assert.That(UIManager.IsKitchenOpen, Is.True);
            var orders = UIManager.KitchenOrders;
            Assert.That(orders.TryStartCooking(orders.OrderId, BreadFlour(), GarlicIfStocked(orders), null), Is.EqualTo(CookStartResult.Started),
                "요리 화면 안에서 조리 시작은 받아들여진다");
            var book = BookOf(s);
            float full = Object.FindAnyObjectByType<KitchenManager>().Rules.CookSeconds;
            yield return new WaitForSeconds(0.5f);
            Assert.That(book.Cooking.RemainingSeconds, Is.EqualTo(full), "화면이 열린 동안 남은 시간은 전체 조리 시간");
            var fire = s.Layout.BurnerVisual(0).GetComponentInChildren<StoveFire>(true);
            var level = typeof(StoveFire).GetField("level", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(fire.enabled, Is.False, "불 연출은 스스로 게임 시간으로 돌지 않는다");
            Assert.That((float)level.GetValue(fire), Is.Zero, "조리 시계가 0이면 불이 피어오르지 않는다");
            Assert.That(s.Layout.BurnerVisual(0).GetComponentsInChildren<ParticleSystem>().Any(p => p.isPlaying), Is.False, "화구 입자도 멈춘다");

            UIManager.CloseKitchen();
            yield return null;
            Assert.That(book.Cooking.RemainingSeconds, Is.LessThan(full).And.GreaterThan(full - 0.2f), "닫은 뒤부터 줄어든다");
            yield return Until(() => (float)level.GetValue(fire) > 0f, "닫으면 불이 피어오른다");
        }

        [UnityTest]
        public IEnumerator AWalkingGuestStopsBehindTheKitchenScreenAndWalksOnAfterIt()
        {
            TestGuestRoster.Use(guests: 1);
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "손님 줄 섬");
            var guest = s.Guests.Agents[0];
            yield return Greet(s, guest);
            yield return Click("FollowButton");
            yield return Until(() => !s.Hud.Dialogue.BlocksWorldInput, "동행 시작");
            var seat = s.Layout.GetSeat(0);
            Place(s.Player, seat.position + Vector3.back * .6f);
            yield return Until(() => Vector3.Distance(guest.transform.position, seat.position) < 1.6f, "손님이 자리 근처에 도착");
            yield return Retry(s.Service.TryInteract, "자리 안내 E");
            Assert.That(guest.Move, Is.EqualTo(GuestAgent.Movement.ToSeat));

            Assert.That(UIManager.OpenKitchen(0), Is.True);
            yield return null;
            var at = guest.transform.position;
            yield return new WaitForSeconds(0.5f);
            Assert.That((guest.Move, Vector3.Distance(guest.transform.position, at)), Is.EqualTo((GuestAgent.Movement.ToSeat, 0f)), "걷던 손님이 그 자리에서 멈춘다");
            Assert.That(guest.Animator.speed, Is.Zero, "걷는 동작도 멈춘다");
            UIManager.CloseKitchen();
            yield return Until(() => guest.Move == GuestAgent.Movement.Seated, "닫으면 이어 걸어 앉는다");
            Assert.That(guest.Animator.speed, Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator EatingAndGuestbookWritingWaitWhileAnotherGuestIsGreeted()
        {
            TestGuestRoster.Use(guests: 3, arrivalSeconds: 1f);
            UseGuestbookSeconds(30f);
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 3 && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued), "세 손님 줄 섬");
            var first = s.Guests.Agents[0];
            yield return GreetAndSeat(s, first, 0);
            yield return CookAndServe(s, first);
            Assert.That(first.Eating, Is.True, "서빙 직후 먹는다");

            // 식사가 조금만 남은 손님도 다른 손님을 응대하는 동안에는 일어나지 않는다.
            var eating = (Dictionary<string, float>)typeof(FirstGuestService).GetField("eating", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(s.Service);
            eating[first.VisitId] = 0.3f;
            yield return Greet(s, s.Guests.Agents[1]);
            yield return new WaitForSeconds(1f);
            Assert.That((first.Move, first.Eating), Is.EqualTo((GuestAgent.Movement.Seated, true)), "응대 중에는 먹는 시간이 멈춘다");
            yield return Click("SendHomeButton");
            yield return Click("YesButton");
            yield return Until(() => first.Move == GuestAgent.Movement.Writing, "응대 뒤 다 먹고 방명록 앞에 섬");

            // 방명록을 쓰는 중에도 응대 동안은 쓰기가 멈춘다.
            yield return Greet(s, s.Guests.Agents[2]);
            float write = RemainingWrite(first.VisitId);
            yield return new WaitForSeconds(0.5f);
            Assert.That(RemainingWrite(first.VisitId), Is.EqualTo(write), "응대 중 방명록 쓰기 정지");
            yield return Click("SendHomeButton");
            yield return Click("YesButton");
            yield return Until(() => !s.Service.IsCloseUp, "줌아웃 끝");
            yield return Until(() => RemainingWrite(first.VisitId) < write, "응대가 끝나면 쓰기가 이어진다");
        }

        [UnityTest]
        public IEnumerator TheNotebookKeepsTheServiceClockRunning()
        {
            TestGuestRoster.Use(guests: 2, arrivalSeconds: 100f);
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "손님 줄 섬");
            var visit = s.Guests.Roster.Find(s.Guests.Agents[0].VisitId);
            Assert.That(UIManager.OpenPrepScreen(PrepScreen.Notebook), Is.True);
            yield return null;
            float wait = visit.WaitSeconds, arrival = s.Guests.Roster.NextArrivalSeconds;
            yield return new WaitForSeconds(0.5f);
            Assert.That(visit.WaitSeconds, Is.GreaterThan(wait), "수첩을 연 동안에도 대기가 흐른다");
            Assert.That(s.Guests.Roster.NextArrivalSeconds, Is.LessThan(arrival), "수첩을 연 동안에도 입장 간격이 흐른다");
            UIManager.ClosePrepScreen();
        }
    }
}
#endif
