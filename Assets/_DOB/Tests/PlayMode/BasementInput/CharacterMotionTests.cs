#if UNITY_EDITOR
// restaurant-visual-state 명세 (이슈 #64 6·7번): 캐릭터 애니메이터 값은 실제 이동·접시·착석·응대 상태에서 나오고,
// 앉은 손님은 의자 반대 방향으로 외형 보정만큼 옮겨지며, 접시는 요리 id의 외형(없으면 기본 도형)으로 픽업대와 손에 보인다.
// E 대상 거리는 기구의 InteractPoint로 잰다. 실제 Title → 새 게임 경로와 PlayMode 키보드를 쓴다.
using System;
using System.Collections;
using System.Linq;
using DOB.Manager;
using DOB.Systems;
using DOB.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        [UnityTest]
        public IEnumerator CharactersAnimateFromRealStateAndPlatesShowTheDishVisual()
        {
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            TestGuestRoster.Use(guests: 2);
            yield return StartFromTitle();
            var s = FindScene();
            var kael = s.Player.GetComponentInChildren<Animator>();
            var plates = s.Player.GetComponent<FirstGuestPlateView>();
            Assert.That(kael, Is.Not.Null, "카엘 애니메이터");
            yield return Until(() => s.Guests.Agents.Count == 2 && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued), "두 손님 입장");
            var first = s.Guests.Agents[0];
            var second = s.Guests.Agents[1];
            // 지금 식당 손님 템플릿은 그레이박스 도형이라 애니메이터가 없다(모델 연결은 이기혁). 시험용 모델에 AC_Guest를 붙여 값을 읽는다.
            var guestController = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/_DOB/05.Animations/Guest/AC_Guest.controller");
            foreach (var agent in new[] { first, second })
            {
                Assert.That(agent.Animator, Is.Null, "템플릿에는 애니메이터가 없다(없어도 이동·응대는 그대로)");
                var model = new GameObject("TestModel");
                model.transform.SetParent(agent.transform, false);
                var animator = model.AddComponent<Animator>();
                animator.runtimeAnimatorController = guestController;
                typeof(GuestAgent).GetField("pose", flags).SetValue(agent, new AnimatorParams(animator));
            }
            yield return null;

            // 첫 손님: 응대 중 Talking, 착석 뒤 Seated. 💡 보정 0.2·0.08로 의자 반대 방향·위·앞에 앉는다.
            typeof(GuestAgent).GetField("seatHeight", flags).SetValue(first, 0.2f);
            typeof(GuestAgent).GetField("seatForward", flags).SetValue(first, 0.08f);
            yield return Greet(s, first);
            yield return null;
            Assert.That((first.Animator.GetBool("Talking"), second.Animator.GetBool("Talking")), Is.EqualTo((true, false)), "응대 화면이 다루는 손님만 대화");
            yield return Click("FollowButton");
            yield return Until(() => !s.Hud.Dialogue.BlocksWorldInput, "동행 시작");
            var seat = s.Layout.GetSeat(0);
            Place(s.Player, seat.position + Vector3.back * .6f);
            yield return Until(() => Vector3.Distance(first.transform.position, seat.position) < 1.6f, "손님이 자리 근처에 도착");
            yield return Retry(s.Service.TryInteract, "자리 안내 E");
            yield return Until(() => first.Move == GuestAgent.Movement.Seated, "착석");
            yield return null;
            Assert.That((first.Animator.GetBool("Seated"), first.Animator.GetBool("Talking")), Is.EqualTo((true, false)));
            var back = Vector3.ProjectOnPlane(-seat.forward, Vector3.up).normalized;
            Assert.That(Vector3.Distance(first.transform.position, seat.position + Vector3.up * 0.2f + back * 0.08f), Is.LessThan(0.001f), "의자 + 보정");
            Assert.That(Vector3.Angle(first.transform.forward, back), Is.LessThan(0.5f), "의자 반대 방향");

            // 화구 기준점(주방 기준점)에서는 멀지만 화구 InteractPoint 반경 안이면 E 대상은 그 화구다.
            var stove = s.Layout.BurnerVisual(0);
            Place(s.Player, stove.Find("InteractPoint").position);
            yield return null;
            Assert.That(s.Service.IsNearPlayer(s.Layout.Kitchen), Is.False, "주방 기준점에서는 멂");
            Assert.That(UIManager.InteractionPrompt.Target, Is.SameAs(stove), "E 대상은 화구");
            Assert.That(UIManager.InteractionPrompt.Action, Is.EqualTo("재료 확인"));

            // 외형이 없는 요리: 표를 비우고 구운 빵을 만들면 기본 도형 접시로 보이고 서빙된다.
            var field = typeof(FirstGuestPlateView).GetField("dishes", flags);
            var table = field.GetValue(plates);
            field.SetValue(plates, Array.Empty<FirstGuestPlateView.DishVisual>());
            yield return StartCooking(s);
            yield return Until(() => UIManager.KitchenBurners.StateAt(0) == BurnerState.Done, "첫 접시 완성");
            yield return null;
            var counter = s.Layout.PlatePoint(0).Find("ReadyPlate_1");
            Assert.That(counter.gameObject.activeSelf && counter.Find("Plate"), Is.True, "외형 없는 요리는 픽업대에 기본 도형");
            Assert.That(UIManager.KitchenOrders.TryPickUp(first.VisitId), Is.EqualTo(PickUpResult.PickedUp));
            yield return null;
            var hand = s.Player.transform.Find("Anchors/PlatePoint/FirstGuestPlateVisual");
            Assert.That(hand.gameObject.activeSelf && hand.Find("Plate"), Is.True, "기본 도형 접시를 손에 든다");
            Assert.That(counter.gameObject.activeSelf, Is.False, "든 접시는 픽업대에서 사라진다");
            Place(s.Player, seat.position + Vector3.back * .6f);
            Assert.That(s.Service.TryInteract(), Is.True, "기본 도형 접시도 서빙");
            yield return Until(() => first.Move == GuestAgent.Movement.ToStairs, "첫 손님 파견");
            yield return null;
            Assert.That(first.Animator.GetBool("Seated"), Is.False, "떠날 때 앉음 값이 꺼진다");

            // 둘째 손님: 표를 되돌리면 구운 빵 접시 외형이 픽업대 → 손으로 옮겨지고, 들고 걸으면 Speed·Carrying이 켜진다.
            field.SetValue(plates, table);
            yield return GreetAndSeat(s, second, 1);
            yield return StartCooking(s);
            yield return Until(() => UIManager.KitchenBurners.StateAt(0) == BurnerState.Done, "둘째 접시 완성");
            yield return null;
            yield return null; // 표가 바뀌어 다시 만든 외형만 남도록 한 프레임 더(Destroy는 프레임 끝).
            counter = s.Layout.PlatePoint(0).Find("ReadyPlate_1");
            Assert.That(counter.gameObject.activeSelf && counter.Find("PF_Dish_Bread(Clone)"), Is.True, "픽업대에 구운 빵 접시 외형");
            Assert.That(kael.GetBool("Carrying"), Is.False);
            Place(s.Player, s.Layout.Kitchen.position);
            Assert.That(s.Service.TryInteract(), Is.True, "접시 들기");
            yield return null;
            yield return null;
            hand = s.Player.transform.Find("Anchors/PlatePoint/FirstGuestPlateVisual");
            Assert.That(hand.gameObject.activeSelf && hand.Find("PF_Dish_Bread(Clone)"), Is.True, "손에 구운 빵 접시 외형");
            Assert.That(kael.GetBool("Carrying"), Is.True);
            InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.A));
            yield return Until(() => kael.GetFloat("Speed") > 0f, "접시를 들고 걸으면 Speed > 0");
            InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState());
            yield return Until(() => kael.GetFloat("Speed") == 0f, "멈추면 Speed 0");
            var secondSeat = s.Layout.GetSeat(1);
            Place(s.Player, secondSeat.position + Vector3.back * .6f);
            Assert.That(s.Service.TryInteract(), Is.True, "서빙");
            yield return null;
            Assert.That((kael.GetBool("Carrying"), hand.gameObject.activeSelf), Is.EqualTo((false, false)), "서빙하면 접시 든 값이 꺼진다");
            yield return Until(() => s.Hud.Settle.IsInteractable(), "마감");
            Assert.That(Object.FindAnyObjectByType<SettlementManager>().TodayResults.Count, Is.EqualTo(2), "두 접시 모두 정산");
        }
    }
}
#endif
