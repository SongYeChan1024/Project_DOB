#if UNITY_EDITOR
// 0.5.2 서빙 직전 분홍 접시 회귀. 실제 플레이어의 FirstGuestPlateView가 손(Anchors/PlatePoint)과 픽업대(PlatePoint_0{i+1})에
// 만드는 접시 외형이 모든 요리 종류에서 메쉬가 있고, 재질이 비어 있지 않으며, URP에서 그려지는 셰이더를 쓰는지 본다.
// 분홍(마젠타)은 오류 셰이더, URP 패스가 없는 셰이더(내장 Standard 등), 빠진 재질, 또는 빌드에 없는 에디터 전용 기본 재질
// (CreatePrimitive가 에디터에서만 받는 파이프라인 기본 재질 — 플레이어에서는 내장 Default-Material로 바뀌어 분홍)에서 나온다.
// 의사코드: 실제 Title → 새 게임 → 문 열기. (1) 레시피 전부에 대해 뷰 자신의 외형 생성(Build)을 손·픽업대 아래에 불러 검사한다.
//           (2) 실제 조리 → 픽업대 → 손에 든 서빙 직전 외형을 기본 도형(표 비움)과 구운 빵 프리팹 두 경우 모두 검사하고 서빙한다.
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using DOB.Define;
using DOB.Manager;
using DOB.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        private const BindingFlags PlateFlags = BindingFlags.NonPublic | BindingFlags.Instance;

        [UnityTest]
        public IEnumerator EveryDishVisualInTheHandAndOnTheCounterHasAMeshAndAUrpMaterial()
        {
            yield return StartFromTitle();
            var s = FindScene();
            var view = s.Player.GetComponent<FirstGuestPlateView>();
            Assert.That(view, Is.Not.Null, "플레이어의 실제 접시 외형 뷰");
            var build = typeof(FirstGuestPlateView).GetMethod("Build", PlateFlags);
            var prefabOf = typeof(FirstGuestPlateView).GetMethod("PrefabOf", PlateFlags);
            Assert.That(build != null && prefabOf != null, Is.True, "뷰의 외형 생성 경로");
            var hand = s.Player.transform.Find("Anchors/PlatePoint");
            var counter = s.Layout.PlatePoint(0);
            Assert.That(hand && counter, Is.True, "손·픽업대 접시 자리");

            var recipes = KitchenRules.Load().Recipes.Select(r => r.id).ToArray();
            Assert.That(recipes, Is.Not.Empty);
            foreach (string dishId in recipes)
                foreach (var spot in new[] { hand, counter })
                {
                    var prefab = (GameObject)prefabOf.Invoke(view, new object[] { dishId });
                    Assert.That(prefab, Is.Not.Null, $"{dishId}: 등록 레시피의 전용 접시 프리팹");
                    Assert.That(prefab.name, Is.EqualTo("PF_Dish_" + dishId), $"{dishId}: 다른 요리 프리팹 연결");
                    var root = (GameObject)build.Invoke(view, new object[] { prefab, spot, "MaterialCheck_" + dishId });
                    root.SetActive(true);
                    yield return null;
                    AssertPlateRenders(root, $"{dishId} @ {spot.name} ({(prefab ? prefab.name : "기본 도형")})", procedural: !prefab);
                    Object.Destroy(root);
                }
        }

        [UnityTest]
        public IEnumerator ThePlateHeldRightBeforeServingRendersForBothTheFallbackAndTheBreadPrefab()
        {
            TestGuestRoster.Use(guests: 2);
            yield return StartFromTitle();
            var s = FindScene();
            var view = s.Player.GetComponent<FirstGuestPlateView>();
            yield return Until(() => s.Guests.Agents.Count == 2 && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued), "두 손님 입장");
            var first = s.Guests.Agents[0];
            var second = s.Guests.Agents[1];
            var field = typeof(FirstGuestPlateView).GetField("dishes", PlateFlags);
            var table = field.GetValue(view);

            // 외형 표가 없는 요리(기본 도형)
            yield return GreetAndSeat(s, first, 0);
            field.SetValue(view, Array.Empty<FirstGuestPlateView.DishVisual>());
            yield return ServeChecked(s, first, s.Layout.GetSeat(0), "기본 도형", procedural: true);

            // 표의 구운 빵 프리팹
            field.SetValue(view, table);
            yield return GreetAndSeat(s, second, 1);
            yield return ServeChecked(s, second, s.Layout.GetSeat(1), "구운 빵 프리팹", procedural: false);
        }

        private IEnumerator ServeChecked(Dining s, GuestAgent guest, Transform seat, string label, bool procedural)
        {
            yield return StartCooking(s);
            yield return Until(() => UIManager.KitchenBurners.StateAt(0) == BurnerState.Done, label + " 접시 완성");
            yield return null;
            yield return null; // 표가 바뀌어 다시 만든 외형만 남도록(Destroy는 프레임 끝).
            var counter = s.Layout.PlatePoint(0).Find("ReadyPlate_1");
            Assert.That(counter && counter.gameObject.activeSelf, Is.True, label + ": 픽업대 접시");
            AssertPlateRenders(counter.gameObject, label + " 픽업대", procedural);
            Assert.That(UIManager.KitchenOrders.TryPickUp(guest.VisitId), Is.EqualTo(PickUpResult.PickedUp));
            yield return null;
            yield return null;
            Place(s.Player, seat.position + Vector3.back * .6f);
            yield return null;
            // 서빙 직전: 손님 자리 앞에서 들고 있는 접시.
            var hand = s.Player.transform.Find("Anchors/PlatePoint/FirstGuestPlateVisual");
            Assert.That(hand && hand.gameObject.activeSelf, Is.True, label + ": 손에 든 접시");
            AssertPlateRenders(hand.gameObject, label + " 서빙 직전 손", procedural);
            Assert.That(s.Service.TryInteract(), Is.True, label + " 서빙");
            yield return Until(() => !hand.gameObject.activeSelf, label + " 서빙 뒤 손이 빈다");
        }

        private static void AssertPlateRenders(GameObject root, string label, bool procedural)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            Assert.That(renderers, Is.Not.Empty, label + ": 보이는 렌더러");
            var pipeline = GraphicsSettings.currentRenderPipeline;
            Assert.That(pipeline, Is.Not.Null, "URP 프로젝트");
            var editorOnlyDefault = pipeline.defaultMaterial;
            foreach (var renderer in renderers)
            {
                string where = label + " / " + renderer.name;
                Mesh mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh
                    : renderer.GetComponent<MeshFilter>() is MeshFilter filter ? filter.sharedMesh : null;
                Assert.That(mesh, Is.Not.Null, where + ": 메쉬");
                Assert.That(mesh.vertexCount, Is.GreaterThan(0), where + ": 빈 메쉬");
                var materials = renderer.sharedMaterials;
                Assert.That(materials.Length, Is.GreaterThanOrEqualTo(mesh.subMeshCount), where + ": 서브메쉬마다 재질");
                foreach (var material in materials)
                {
                    Assert.That(material, Is.Not.Null, where + ": 빠진 재질");
                    string what = where + " / " + material.name;
                    var shader = material.shader;
                    Assert.That(shader, Is.Not.Null, what + ": 셰이더");
                    Assert.That(shader.name, Is.Not.EqualTo("Hidden/InternalErrorShader"), what + ": 오류 셰이더");
                    Assert.That(shader.isSupported, Is.True, what + ": 지원되지 않는 셰이더 " + shader.name);
                    Assert.That(material.GetTag("RenderPipeline", true), Is.EqualTo("UniversalPipeline"), what + ": URP 셰이더가 아님(" + shader.name + ")");
                    if (procedural)
                        Assert.That(material, Is.Not.SameAs(editorOnlyDefault),
                            what + ": 에디터 전용 파이프라인 기본 재질은 빌드에서 내장 기본 재질로 바뀌어 분홍이 된다. 직렬화한 재질을 써야 한다");
                }
            }
        }
    }
}
#endif
