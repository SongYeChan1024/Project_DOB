#if UNITY_EDITOR
// restaurant-visuals 명세 (이슈 #64 3·4번): 식당은 가진 화구 수만큼 화구 외형을, 영업 좌석의 가구만 보이고,
// 화구의 불·냄비 연출은 실제 조리 상태와 조리 시계 진행도를 따른다. 실제 Title → 새 게임 경로를 쓴다.
using System.Collections;
using System.Linq;
using DOB.Define;
using DOB.Manager;
using DOB.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        [UnityTest]
        public IEnumerator TheRestaurantShowsOwnedBurnersAndServiceSeatsAndTheStoveFollowsCooking()
        {
            TestGuestRoster.Use(guests: 1);
            yield return StartFromTitle();
            var s = FindScene();
            var layout = s.Layout;
            var kitchen = Object.FindAnyObjectByType<KitchenManager>();

            // 새 게임: 화구 외형 2개 중 시작 1칸만, 좌석 묶음 6개 중 영업 좌석 3개의 가구만, 효과 소품은 하나도 없다.
            Assert.That((layout.BurnerVisualCount, layout.SeatGroupCount), Is.EqualTo((2, 6)), "이름으로 외형을 찾음");
            Assert.That((layout.BurnerVisual(0).gameObject.activeSelf, layout.BurnerVisual(1).gameObject.activeSelf), Is.EqualTo((true, false)));
            var dining = layout.BurnerVisual(0).root.gameObject.scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<Transform>(true)).First(t => t.name == "Dining");
            for (int i = 0; i < layout.SeatGroupCount; i++)
            {
                var group = dining.Find("Seat0" + (i + 1));
                Assert.That(group.Find("Furniture").gameObject.activeSelf, Is.EqualTo(i < layout.SeatCount), $"좌석 {i + 1} 가구");
                Assert.That(group.Cast<Transform>().Where(c => c.name.StartsWith("EffectProp_")).Any(c => c.gameObject.activeSelf), Is.False, $"좌석 {i + 1} 소품 없음");
            }
            Assert.That(UIManager.KitchenBurners.BurnerAt(0), Is.SameAs(layout.BurnerVisual(0)), "화구 배지는 화구 외형 위치");
            Assert.That(kitchen.ShownCooking(0), Is.EqualTo((BurnerState.Empty, 0f)));

            // 조리를 시작하면 불·냄비가 켜지고 진행도가 조리 시계를 따라 오른다.
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "손님 입장");
            var guest = s.Guests.Agents[0];
            yield return GreetAndSeat(s, guest, 0);
            yield return StartCooking(s);
            yield return null;
            Assert.That(kitchen.ShownCooking(0).State, Is.EqualTo(BurnerState.Cooking));
            yield return Until(() => kitchen.ShownCooking(0).Progress > 0.3f, "진행도가 오름");

            // ESC 일시 정지 중에는 조리 시계가 멈추므로 진행도도 그대로다.
            yield return Press(Key.Escape);
            Assert.That(Time.timeScale, Is.Zero);
            float paused = kitchen.ShownCooking(0).Progress;
            for (int i = 0; i < 10; i++)
                yield return null;
            Assert.That(kitchen.ShownCooking(0).Progress, Is.EqualTo(paused), "ESC 중 진행도 멈춤");
            yield return Click("Resume");

            // 완성되면 진행도 1, 접시를 들면 화구가 비고 불이 꺼진다.
            yield return Until(() => kitchen.ShownCooking(0).State == BurnerState.Done, "완성 연출");
            Assert.That(kitchen.ShownCooking(0).Progress, Is.EqualTo(1f));
            Assert.That(UIManager.KitchenOrders.TryPickUp(guest.VisitId), Is.EqualTo(PickUpResult.PickedUp));
            yield return null;
            Assert.That(kitchen.ShownCooking(0), Is.EqualTo((BurnerState.Empty, 0f)), "접시를 들면 화구가 빈다");
        }
    }
}
#endif
