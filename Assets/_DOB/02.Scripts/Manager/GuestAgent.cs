// GuestAgent — 식당 안 손님 오브젝트 하나. 방문 ID와 생성된 방문 원고, 지금의 이동 목표와 배정 좌석만 가진다.
// 호출자: GuestManager(입장 시 생성·초기화), FirstGuestService(매 프레임 목표 결정과 이동, 착석, 애니메이터 값).
// 상태  : 방문·손님 ID, 방문 원고, 이동 단계(방명록으로·쓰는 중 포함), 좌석 번호, 외형별 착석 보정, 지난 이동의 걷기 비율, 좌석을 떠날 때의 일어나기 대기. 방문 단계·대기 시간은 ServiceRoster가 소유한다.
// 의사코드: 입장하면 입구에 놓고 Entering. WalkTo는 수평으로 목표를 바라보며 직선으로 걷고 도착 여부를 돌려준다.
// (김언호 2026-11-29, 이슈 #64 6번)
//   SitAt(좌석) — 의자 반대 방향(카메라 쪽)을 보게 돌리고, 좌석 위치에서 외형별 보정만큼 위·앞(바라보는 쪽)으로 옮긴 뒤 Seated.
//     보정은 손님 프리팹의 이 컴포넌트 칸(외형 설정, 기획 수치 아님)이고 프리팹에 이 컴포넌트가 없으면 0이다.
//   Animate(대화 중) — 애니메이터에 Seated = 착석 상태, Talking = 응대 화면이 이 손님을 다루는 중을 넣는다. 파라미터가 없으면 건너뛴다.
// (이기혁 2026-11-30) 걷기 모션: 애니메이터 Locomotion은 Speed(0 = 서기, 1 = 걷기)로 섞는데 손님은 Speed를 넣지 않아 걸어도 서 있는 자세였다.
//   WalkTo — 이번 호출에서 실제로 움직인 수평 거리 / (걷기 속도 × dt)를 0~1로 기억한다. dt가 0이면 0.
//   Animate — 기억한 비율을 Speed로 넣고 0으로 되돌린다. 그 사이 WalkTo가 없으면(줄 끝 도착·따라가기 거리 안·화면 정지) 다음 Speed는 0.
//     FirstGuestService는 Animate를 이동보다 먼저 부르므로 Speed는 한 프레임 전 이동을 따른다. 순간 이동(Begin·SitAt)은 WalkTo가 아니라 걷기로 세지 않는다.
//   발 미끄러짐: 걷기 클립은 키 1 단위(humanScale 1)에서 walkClipSpeed(m/s)로 걸을 때 발이 맞는다. 휴머노이드 클립은 키에 비례해 보폭이 줄어든다.
//     WalkTo — 실제 수평 속도(m/s) = 이동 거리 / dt도 기억한다.
//     Animate — 걷는 중(비율 > 0)이면 WalkRate = 실제 속도 / (walkClipSpeed × 애니메이터 humanScale), 아니면 1(서기 클립은 원래 속도).
//       휴머노이드가 아니거나 walkClipSpeed가 0 이하면 1. WalkRate 파라미터가 없는 컨트롤러는 건너뛴다.
// (이기혁 2026-11-30) 떠날 때 일어나기: 좌석을 떠나는 순간 바로 걸으면 StandUp 모션이 재생되는 동안 몸이 미끄러졌다.
//   Leave(목표) — 앉아 있었으면 "일어나는 중"을 시작한다(남은 최대 시간 = standUpMaxSeconds, StandUp을 아직 못 봄). 이동 단계는 목표로 바꾼다.
//   IsStandingUp(dt) — 일어나는 중이 아니면 false. 남은 시간을 dt만큼 줄이고:
//     애니메이터가 없거나 꺼졌거나 StandUp 상태가 없는 컨트롤러면 기다리지 않고 끝낸다.
//     지금 StandUp이고 다음 상태로 넘어가는 중이 아니면, 또는 StandUp으로 넘어가는 중이면 → 본 것으로 기억하고 계속 기다린다.
//     StandUp을 이미 봤는데 지금 아니면(또는 StandUp에서 걷기로 넘어가기 시작하면) 끝낸다.
//     아직 StandUp에 들어가지 않았으면(Seated를 끈 다음 프레임 전) 남은 시간이 있는 동안 기다린다. 남은 시간이 다 되면 무조건 끝낸다.
//   호출자(FirstGuestService)는 일어나는 중이면 WalkTo를 부르지 않는다. 그동안 Speed는 0이라 걷기 모션이 섞이지 않는다.
// (김언호 2026-12-01, 이슈 #82 PR 5) 방명록: 이동 단계에 ToGuestbook(좌석 → 방명록 앞)·Writing(방명록 앞에 서서 쓰는 중)을 Seated 뒤, ToExit 앞에 둔다.
//   좌석에서 방명록으로 떠날 때도 Leave(ToGuestbook)로 일어나기를 기다린다. Writing에서는 WalkTo를 부르지 않아 Speed가 0(서 있는 자세)이다.
//   다 쓴 손님은 Leave(ToStairs)로 계단에 간다(앉아 있지 않으므로 일어나기 대기는 없다).
using DOB.Systems;
using UnityEngine;

namespace DOB.Manager
{
    /// <summary>손님 한 명의 그레이박스 직선 이동. 길찾기·충돌 회피는 하지 않는다.</summary>
    public sealed class GuestAgent : MonoBehaviour
    {
        /// <summary>지금 걷고 있는 목표. ToGuestbook은 방명록 앞으로 걷는 중, Writing은 방명록 앞에 서서 쓰는 중. 출구·계단에 도착하면 Gone이 되고 오브젝트를 끈다.
        /// 순서 비교(≥ ToExit = 떠나는 중)를 쓰는 곳이 있으므로 새 값은 그 뜻에 맞는 자리에 넣는다.</summary>
        public enum Movement { Entering, Queued, Following, ToSeat, Seated, ToGuestbook, Writing, ToExit, ToStairs, Gone }

        /// <summary>앉을 때 좌석 위치에서 올리는 높이(m). 외형(모델)마다 다르다. 💡 하루 0.095·보리 0.205·솔 0.065 (이기혁 확인 전).</summary>
        [SerializeField] private float seatHeight;
        /// <summary>앉을 때 바라보는 쪽으로 옮기는 거리(m). 💡 0.08 (이기혁 확인 전).</summary>
        [SerializeField] private float seatForward;
        /// <summary>걷기 클립의 발이 미끄러지지 않는 속도(m/s, 키 1 단위 기준). 클립을 바꾸면 다시 잰다. 💡 A_Player_Walk 측정값 (이기혁 2026-11-30).</summary>
        [SerializeField] private float walkClipSpeed = 0.79f;
        /// <summary>좌석을 떠날 때 일어나기 모션을 기다리는 최대 시간(초). 애니메이터가 StandUp을 끝내면 더 일찍 걷는다. 💡 3 (이기혁 2026-11-30).</summary>
        [SerializeField] private float standUpMaxSeconds = 3f;

        private AnimatorParams pose;
        private static readonly int SeatedId = Animator.StringToHash("Seated");
        private static readonly int TalkingId = Animator.StringToHash("Talking");
        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int WalkRateId = Animator.StringToHash("WalkRate");
        // 마지막 WalkTo의 실제 이동 / 걷기 속도 이동(0~1)과 실제 수평 속도(m/s). Animate가 넣고 0으로 되돌린다.
        private float walkRatio;
        private float walkMetersPerSecond;
        private static readonly int StandUpState = Animator.StringToHash("StandUp");
        private static readonly int StandUpPath = Animator.StringToHash("Base Layer.StandUp");
        // 좌석을 떠난 뒤 일어나기를 기다리는 남은 최대 시간(0이면 기다리지 않음)과 StandUp 상태를 본 적이 있는지.
        private float standUpLeft;
        private bool sawStandUp;

        public string VisitId { get; private set; }
        public string GuestId { get; private set; }
        /// <summary>대사·단서·실제 위험을 가진 방문 원고.</summary>
        public GuestDialogueVisit Visit { get; private set; }
        public Movement Move { get; internal set; }
        /// <summary>배정받은 좌석 번호. 없으면 -1.</summary>
        public int SeatIndex { get; internal set; } = -1;
        /// <summary>응대 클로즈업이 바라보는 얼굴 기준점(캐릭터 프리팹의 Anchors/FacePoint).</summary>
        public Transform Face { get; private set; }
        /// <summary>외형의 애니메이터. 없으면 null.</summary>
        public Animator Animator => pose?.Animator;

        internal void Begin(GuestDialogueVisit visit, Transform entrance)
        {
            Visit = visit;
            VisitId = visit.VisitId;
            GuestId = visit.GuestId;
            Face = transform.Find("Anchors/FacePoint");
            pose = new AnimatorParams(GetComponentInChildren<Animator>(true));
            Move = Movement.Entering;
            SeatIndex = -1;
            standUpLeft = 0f;
            transform.SetPositionAndRotation(entrance.position, entrance.rotation);
            gameObject.SetActive(true);
        }

        /// <summary>목표를 향해 수평으로 돌아 speed × dt만큼 걷는다. 도착하면 true. 실제 이동 비율은 다음 Animate의 Speed가 된다.</summary>
        internal bool WalkTo(Vector3 target, float speed, float dt)
        {
            var start = transform.position;
            var direction = target - start;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(direction);
            transform.position = Vector3.MoveTowards(start, target, speed * dt);
            var moved = transform.position - start;
            moved.y = 0f;
            float step = speed * dt;
            walkRatio = step > 0f ? Mathf.Clamp01(moved.magnitude / step) : 0f;
            walkMetersPerSecond = dt > 0f ? moved.magnitude / dt : 0f;
            return transform.position == target;
        }

        /// <summary>좌석에 앉힌다. 의자 반대 방향을 보고 외형별 보정만큼 위·앞으로 옮긴다.</summary>
        internal void SitAt(Transform seat)
        {
            var back = Vector3.ProjectOnPlane(-seat.forward, Vector3.up);
            var facing = back.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(back) : seat.rotation;
            transform.SetPositionAndRotation(seat.position + Vector3.up * seatHeight + facing * Vector3.forward * seatForward, facing);
            Move = Movement.Seated;
        }

        /// <summary>이동 단계를 좌석을 떠남(출구·계단·방명록)으로 바꾼다. 앉아 있었으면 일어나기를 먼저 기다린다(IsStandingUp).</summary>
        internal void Leave(Movement to)
        {
            if (Move == Movement.Seated)
            {
                standUpLeft = standUpMaxSeconds;
                sawStandUp = false;
            }
            Move = to;
        }

        /// <summary>좌석에서 일어나는 모션이 아직 재생 중이면 true. 이 동안은 걷지 않는다.</summary>
        internal bool IsStandingUp(float dt)
        {
            if (standUpLeft <= 0f)
                return false;
            standUpLeft -= dt;
            var animator = pose?.Animator;
            if (!animator || !animator.isActiveAndEnabled || !animator.isInitialized || !animator.HasState(0, StandUpPath))
                return StopStandingUp();
            var current = animator.GetCurrentAnimatorStateInfo(0);
            bool changing = animator.IsInTransition(0);
            int next = changing ? animator.GetNextAnimatorStateInfo(0).shortNameHash : 0;
            // StandUp 안에 있거나 StandUp으로 넘어가는 중이면 계속 기다린다. StandUp에서 다른 상태로 넘어가기 시작하면 걷는다.
            if (next == StandUpState || current.shortNameHash == StandUpState && !changing)
            {
                sawStandUp = true;
                return standUpLeft > 0f || StopStandingUp();
            }
            if (sawStandUp)
                return StopStandingUp();
            // Seated를 끈 직후에는 아직 StandUp으로 넘어가지 않았을 수 있다.
            return standUpLeft > 0f || StopStandingUp();
        }

        private bool StopStandingUp()
        {
            standUpLeft = 0f;
            return false;
        }

        /// <summary>걷기·착석·대화 상태를 애니메이터에 넣는다. talking은 응대 화면이 이 손님을 다루는 중인지. 매 프레임 한 번 부른다.</summary>
        internal void Animate(bool talking)
        {
            pose?.Set(SpeedId, walkRatio);
            pose?.Set(WalkRateId, WalkRate());
            walkRatio = 0f;
            walkMetersPerSecond = 0f;
            pose?.Set(SeatedId, Move == Movement.Seated);
            pose?.Set(TalkingId, talking);
        }

        // 걷기 클립 재생 배율. 걷지 않거나 계산할 수 없으면 원래 속도(1).
        private float WalkRate()
        {
            var animator = pose?.Animator;
            if (walkRatio <= 0f || walkClipSpeed <= 0f || !animator || !animator.isHuman)
                return 1f;
            return walkMetersPerSecond / (walkClipSpeed * animator.humanScale);
        }
    }
}
