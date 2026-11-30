// 카메라 범위 테스트 — 추적 카메라의 이동 범위(CameraBounds)가 식당 바닥 범위(FloorBounds)에서 여백·중심 보정으로 정해지는지 확인한다.
// 의사코드: 계산은 CameraBoundsFitter.TryFit을 직접 부르고(정상·여백이 너무 큼·바닥 넓힘), 맞출 수 없을 때 콜라이더가 그대로이고
// 경고가 한 번만 남는지 본다. 영업 조합에서는 새 게임·이어하기 뒤 범위가 변경 전 실측값과 같은지, 식당 바닥을 넓혀 연결하면
// 카메라 범위도 같은 여백으로 넓어지는지(연결 지점이 실제로 맞춘다는 증거) 확인한다.
using System.Collections;
using System.Linq;
using System.Text.RegularExpressions;
using DOB.Manager;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DOB.Tests
{
    public sealed class CameraBoundsFitterTests
    {
        private const float Tolerance = 0.001f;
        // 지금 식당 바닥(Restaurant의 FloorBounds)과 Basement의 CameraBounds에 넣은 처음 값.
        private static readonly Bounds Floor = new Bounds(new Vector3(0f, -0.5f, 1f), new Vector3(12f, 1f, 10f));
        private static readonly Vector2 Margin = new Vector2(3f, 2.25f);
        private static readonly Vector2 Offset = new Vector2(-2.7580373f, -5.5270615f);

        [Test]
        public void TheFirstValuesReproduceTheRangeBeforeTheChange()
        {
            Assert.That(CameraBoundsFitter.TryFit(Floor, Margin, Offset, out var area), Is.True);
            AssertArea(area, BasementFirstDayTests.CameraBoundsBefore);
        }

        [Test]
        public void AMarginOfHalfTheFloorOrMoreCannotFit()
        {
            Assert.That(CameraBoundsFitter.TryFit(Floor, new Vector2(6f, Margin.y), Offset, out _), Is.False, "가로 여백 = 바닥 가로의 절반");
            Assert.That(CameraBoundsFitter.TryFit(Floor, new Vector2(Margin.x, 5.5f), Offset, out _), Is.False, "세로 여백 > 바닥 세로의 절반");
        }

        [Test]
        public void WideningTheFloorWidensTheRangeKeepingTheMargin()
        {
            var wide = Floor;
            wide.size += new Vector3(4f, 0f, 0f);
            Assert.That(CameraBoundsFitter.TryFit(wide, Margin, Offset, out var area), Is.True);
            var expected = BasementFirstDayTests.CameraBoundsBefore;
            expected.size += new Vector3(4f, 0f, 0f);
            AssertArea(area, expected);
        }

        [Test]
        public void AnUnreadableFloorKeepsTheSceneRangeAndWarnsOnce()
        {
            var obj = new GameObject("CameraBounds");
            try
            {
                var box = obj.AddComponent<BoxCollider>();
                box.size = new Vector3(6f, 2f, 5.5f);
                var fitter = obj.AddComponent<CameraBoundsFitter>();
                // 꺼진 바닥 콜라이더의 bounds처럼 크기가 0인 범위
                LogAssert.Expect(LogType.Warning, new Regex("카메라 범위를 식당 바닥"));
                Assert.That(fitter.Fit(default), Is.False);
                Assert.That(fitter.Fit(default), Is.False, "두 번째는 경고 없이 거절");
                Assert.That((box.center, box.size), Is.EqualTo((Vector3.zero, new Vector3(6f, 2f, 5.5f))), "씬 값 그대로");
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                Object.DestroyImmediate(obj);
            }
        }

        private static void AssertArea(Rect area, Bounds expected)
        {
            Assert.That(Vector2.Distance(area.center, new Vector2(expected.center.x, expected.center.z)), Is.LessThan(Tolerance), "중심 XZ");
            Assert.That(Vector2.Distance(area.size, new Vector2(expected.size.x, expected.size.z)), Is.LessThan(Tolerance), "크기 XZ");
        }
    }

    public sealed partial class BasementFirstDayTests
    {
        /// <summary>이 변경 전 Basement의 CameraBounds 월드 범위(2026-11-30 실측: 위치 (−2.758, 5.110, −4.527), 크기 6×2×5.5, 회전·스케일 없음).</summary>
        internal static readonly Bounds CameraBoundsBefore = new Bounds(new Vector3(-2.7580373f, 5.1096296f, -4.5270615f), new Vector3(6f, 2f, 5.5f));

        // camera-bounds: 식당 바닥을 넓혀 연결하면 카메라 범위도 같은 여백으로 넓어진다. 연결 지점이 실제로 맞춘다는 증거이기도 하다.
        [UnityTest]
        public IEnumerator WideningTheRestaurantFloorWidensTheCameraBoundsByTheSameMargin()
        {
            SceneManager.sceneLoaded += Widen;
            try
            {
                yield return StartFromTitle();
            }
            finally
            {
                SceneManager.sceneLoaded -= Widen;
            }
            var expected = CameraBoundsBefore;
            expected.size += new Vector3(2f, 0f, 0f);
            yield return AssertCameraBounds(expected, "넓힌 바닥");
        }

        // 식당이 로드되자마자(FirstGuestService가 연결하기 전) 바닥을 가로로 2m 넓힌다.
        private static void Widen(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != BasementComposition.RestaurantScene)
                return;
            var floor = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BoxCollider>(true))
                .Single(box => box.name == "FloorBounds");
            floor.size += new Vector3(2f, 0f, 0f);
        }

        // 식당이 연결된 뒤 Basement의 CameraBounds 월드 범위가 기대값과 같은지 본다(허용 오차 1mm).
        // 서비스는 준비·영업 단계에만 켜지고, 켜질 때(OnEnable) 이미 로드된 식당을 바로 연결한다. 이전 테스트의 남은 오브젝트를
        // 잡지 않도록 이번 Basement 씬 안의 서비스만 본다.
        private static IEnumerator AssertCameraBounds(Bounds expected, string step)
        {
            var basement = SceneManager.GetSceneByName(BasementComposition.BaseScene).GetRootGameObjects();
            var service = basement.SelectMany(root => root.GetComponentsInChildren<FirstGuestService>(true)).Single();
            yield return Until(() => service.isActiveAndEnabled, step + " 식당 연결");
            var box = basement.Single(obj => obj.name == "CameraBounds").GetComponent<BoxCollider>();
            Assert.That(Vector3.Distance(box.bounds.center, expected.center), Is.LessThan(0.001f), step + " 카메라 범위 중심");
            Assert.That(Vector3.Distance(box.bounds.size, expected.size), Is.LessThan(0.001f), step + " 카메라 범위 크기");
        }
    }
}
