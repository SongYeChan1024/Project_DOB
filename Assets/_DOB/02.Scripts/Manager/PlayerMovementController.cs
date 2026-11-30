// PlayerMovementController — 플레이어의 이동 입력을 카메라 기준 평면 이동·회전으로 바꾸고, 영업 중 바닥 높이를 지킨다.
// 호출자: FirstGuestService(EnterRestaurant·LeaveRestaurant). 호출: RestaurantLayout(바닥 범위·높이), CharacterController.
// 상태  : 이동 카메라, 식당 배치, 이동 허용 조건.
// 의사코드 (김언호 2026-11-29, PR #51 버그 — 손님 캡슐 머리를 타고 y 1.88에 뜬 채 내려오지 않음):
//   매 프레임 시간이 흐르고 컨트롤러가 켜져 있으면, 이동 허용·입력과 상관없이 먼저 높이를 바닥 높이로 맞춘다.
//     바닥 높이 = 바닥 충돌체 윗면 − (컨트롤러 center.y − height/2). 기준점이 발이 아니어도 맞는다.
//     차이가 작은 여유보다 크면 Move가 아니라 위치를 바로 바꾼다(손님 머리 위에서 아래로 Move하면 손님에게 막힌다).
//   이동이 막혔거나 입력이 없으면 여기서 끝낸다. 있으면 수평 목표를 바닥 범위(x·z)와 바닥 높이(y)로 자르고 Move한 뒤,
//   밀려 올라갔으면 한 번 더 바닥으로 맞춘다. 수평으로 겹친 손님은 다음 Move에서 컨트롤러가 밀어낸다.
// (김언호 2026-11-29, 이슈 #64 6번) 매 프레임 애니메이터 Speed = 이번 프레임 실제 수평 이동 거리 / (걷기 속도 × dt), 0~1.
//   이동이 막혔거나 입력이 없으면 0. 벽·손님에 막혀 제자리면 입력이 있어도 0에 가깝다. 애니메이터나 Speed가 없으면 건너뛴다.
// (이기혁 2026-11-30) Speed를 0~1 비율 대신 실제 수평 속도(m/s) = 이번 프레임 이동 거리 / dt로 넣는다.
//   AC_Player의 Locomotion은 m/s 기준(걷기 클립 약 0.6 · 달리기 클립 약 3.4m/s에서 발이 미끄러지지 않음)이라,
//   비율을 넣으면 전속력에서도 걷기가 섞여 발이 미끄러졌다. 막히거나 입력이 없으면 그대로 0.
using System;
using UnityEngine;

namespace DOB.Manager
{
    /// <summary>플레이어 프리팹의 이동 입력을 카메라 기준 평면 이동과 회전으로 적용한다.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(CharacterController))]
    [DefaultExecutionOrder(10)]
    public sealed class PlayerMovementController : MonoBehaviour
    {
        [Min(0.1f), SerializeField] private float moveSpeed = 3.5f;

        private CharacterController body;
        private FirstGuestControls controls;
        private Camera movementCamera;
        private RestaurantLayout floor;
        private Func<bool> canMove;
        private AnimatorParams pose;
        private static readonly int SpeedId = Animator.StringToHash("Speed");

        private void Awake()
        {
            body = GetComponent<CharacterController>();
            controls = GetComponent<FirstGuestControls>();
            pose = new AnimatorParams(GetComponentInChildren<Animator>(true));
            if (!controls)
            {
                Debug.LogError("[DOB] 플레이어 루트에 이동 입력을 연결하세요.", this);
                enabled = false;
            }
        }

        public void EnterRestaurant(Camera camera, RestaurantLayout layout, Func<bool> allowMovement)
        {
            movementCamera = camera;
            floor = layout;
            canMove = allowMovement;
            enabled = true;
        }

        public void LeaveRestaurant()
        {
            enabled = false;
            movementCamera = null;
            floor = null;
            canMove = null;
        }

        private void Update()
        {
            if (Time.deltaTime <= 0f || !body.enabled)
                return;
            // 응대·주방 화면으로 이동이 막혀 있어도 손님이 밀어 올릴 수 있으므로 높이는 먼저 맞춘다.
            KeepOnFloor();
            var input = controls.Move;
            if (canMove != null && !canMove() || input.sqrMagnitude == 0f)
            {
                pose.Set(SpeedId, 0f);
                return;
            }

            var camera = movementCamera ? movementCamera : Camera.main;
            var forward = camera ? Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up) : Vector3.forward;
            if (forward.sqrMagnitude < 0.0001f)
                forward = Vector3.ProjectOnPlane(camera.transform.up, Vector3.up);
            forward.Normalize();
            var right = Vector3.Cross(Vector3.up, forward);
            var direction = Vector3.ClampMagnitude(right * input.x + forward * input.y, 1f);
            var start = transform.position;
            var target = start + direction * (moveSpeed * Time.deltaTime);
            if (floor)
                target = floor.ClampToFloor(target, body.radius, FootOffset);
            body.Move(target - start);
            KeepOnFloor();
            transform.rotation = Quaternion.LookRotation(direction);
            var moved = transform.position - start;
            moved.y = 0f;
            pose.Set(SpeedId, moved.magnitude / Time.deltaTime);
        }

        // 기준점에서 컨트롤러 바닥(발)까지의 높이.
        private float FootOffset => body.center.y - body.height / 2f;

        // shortcut: 평평한 바닥 전제, 단차·계단이 생기면 중력과 접지 검사로 바꾼다.
        private void KeepOnFloor()
        {
            if (!floor)
                return;
            var position = transform.position;
            float grounded = floor.GroundedPivotY(FootOffset);
            // 부동소수 오차로 매 프레임 위치를 다시 쓰지 않게 하는 여유(💡 1cm).
            if (Mathf.Abs(position.y - grounded) <= 0.01f)
                return;
            position.y = grounded;
            transform.position = position;
            // 컨트롤러가 바뀐 위치를 바로 쓰게 한다(자동 동기화가 꺼져 있어도 다음 Move가 옛 높이에서 시작하지 않게).
            Physics.SyncTransforms();
        }
    }
}
