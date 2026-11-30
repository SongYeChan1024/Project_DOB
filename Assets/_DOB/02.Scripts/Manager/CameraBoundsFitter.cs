// CameraBoundsFitter — 추적 카메라의 이동 범위(CameraBounds의 BoxCollider)를 식당 바닥 범위에 맞춘다.
// 호출자: FirstGuestService(식당을 연결할 때 TryBindRestaurant에서 한 번. 새 게임·이어하기·다음 날 모두 이 경로를 지난다).
// 호출  : 없음. 같은 오브젝트의 BoxCollider 값만 바꾼다.
// 상태  : 가로·세로 여백과 중심 보정(인스펙터, 카메라 구도 설정 — 💡 이기혁 확인 전), 경고를 이미 남겼는지.
// 의사코드:
//   Fit(바닥 월드 범위):
//     XZ 크기 = 바닥 XZ 크기 − 2 × 여백. 가로·세로 중 하나라도 0 이하이면(여백이 너무 큼, 바닥 콜라이더가 꺼져 범위가 0)
//     콜라이더를 바꾸지 않고 경고를 한 번 남긴 뒤 false. 씬에 저장된 범위가 그대로 쓰이고 영업은 계속된다.
//     XZ 중심 = 바닥 XZ 중심 + 중심 보정. 카메라가 플레이어 뒤·위에 있어 카메라가 설 자리는 바닥보다 뒤쪽이다.
//     높이(Y)의 중심·크기는 씬 값 그대로 둔다. 월드 값을 콜라이더의 로컬 center·size로 바꿔 쓰고 true.
//   CinemachineConfiner3D(3.1.7)는 매 프레임 BoundingVolume.ClosestPoint로 카메라를 가두고 범위를 캐시하지 않으므로,
//   바꾼 값은 다음 프레임부터 바로 적용된다.
using UnityEngine;

namespace DOB.Manager
{
    /// <summary>Basement의 CameraBounds(추적 카메라 Confiner의 BoundingVolume)에 붙인다. 식당 바닥에서 여백만큼 줄인 범위로 콜라이더를 맞춘다.</summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class CameraBoundsFitter : MonoBehaviour
    {
        /// <summary>바닥 가로(X)·세로(Z) 가장자리에서 한쪽마다 줄일 거리(m).</summary>
        [SerializeField] private Vector2 margin;
        /// <summary>카메라 범위 중심을 바닥 중심에서 옮길 거리(m, x = 월드 X, y = 월드 Z).</summary>
        [SerializeField] private Vector2 centerOffset;
        private bool warned;

        /// <summary>바닥 월드 범위에서 한쪽마다 여백만큼 줄이고 중심 보정만큼 옮긴 XZ 범위(x = 월드 X, y = 월드 Z). 가로·세로 중 하나라도 0 이하이면 false.</summary>
        public static bool TryFit(Bounds floor, Vector2 margin, Vector2 centerOffset, out Rect area)
        {
            var size = new Vector2(floor.size.x, floor.size.z) - 2f * margin;
            var center = new Vector2(floor.center.x, floor.center.z) + centerOffset;
            area = new Rect(center - size / 2f, size);
            return size.x > 0f && size.y > 0f;
        }

        /// <summary>식당 바닥 월드 범위에 맞춰 콜라이더를 바꾼다. 맞출 수 없으면 바꾸지 않고 경고를 한 번 남긴 뒤 false.</summary>
        public bool Fit(Bounds floor)
        {
            if (!TryFit(floor, margin, centerOffset, out var area))
            {
                if (!warned)
                    Debug.LogWarning($"[DOB] 카메라 범위를 식당 바닥(크기 {floor.size})에 맞출 수 없어 씬에 저장된 범위를 씁니다. 여백 {margin}을 확인하세요.", this);
                warned = true;
                return false;
            }
            // shortcut: 회전 없는 CameraBounds 전제(지금 씬). 돌려 두게 되면 크기 환산을 회전까지 고려하도록 바꾼다.
            var box = GetComponent<BoxCollider>();
            float worldY = transform.TransformPoint(box.center).y;
            box.center = transform.InverseTransformPoint(new Vector3(area.center.x, worldY, area.center.y));
            var scale = transform.lossyScale;
            box.size = new Vector3(area.width / Mathf.Abs(scale.x), box.size.y, area.height / Mathf.Abs(scale.z));
            return true;
        }
    }
}
