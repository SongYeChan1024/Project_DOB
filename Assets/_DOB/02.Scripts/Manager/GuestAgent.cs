// GuestAgent — 식당 안 손님 오브젝트 하나. 방문 ID와 생성된 방문 원고, 지금의 이동 목표와 배정 좌석만 가진다.
// 호출자: GuestManager(입장 시 생성·초기화), FirstGuestService(매 프레임 목표 결정과 이동, 착석, 애니메이터 값).
// 상태  : 방문·손님 ID, 방문 원고, 이동 단계(방명록으로·쓰는 중 포함), 좌석 번호, 외형별 착석 보정, 지난 이동의 걷기 비율, 좌석을 떠날 때의 일어나기 대기. 방문 단계·대기 시간은 ServiceRoster가 소유한다.
// 의사코드: 입장하면 입구에 놓고 Entering. WalkTo는 수평으로 목표를 바라보며 직선으로 걷고 도착 여부를 돌려준다.
// (김언호 2026-11-29, 이슈 #64 6번)
//   SitAt(좌석) — 의자 반대 방향(카메라 쪽)을 보게 돌리고, 좌석 위치에서 외형별 보정만큼 위·앞(바라보는 쪽)으로 옮긴 뒤 Seated.
//     보정은 손님 프리팹의 이 컴포넌트 칸(외형 설정, 기획 수치 아님)이고 프리팹에 이 컴포넌트가 없으면 0이다.
//   Animate(대화 중, 멈춤) — 애니메이터에 Seated = 착석 상태, Talking = 응대 화면이 이 손님을 다루는 중을 넣는다. 파라미터가 없으면 건너뛴다.
//   (김언호 2026-12-02, F2 화면 정지) 멈춤이면 애니메이터 속도를 0으로 하고 값은 그대로 둔다(풀린 순간 걷던 동작에서 이어지게). 풀리면 속도 1.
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
// (이기혁 2026-12-01) 식사: Eating(FirstGuestService가 서빙 뒤 먹는 시간 동안 켬)이고 앉아 있으면 Animate가 Drinking을 켠다.
//   상체 레이어(머리·팔 마스크)의 Drink 동작이 앉은 자세 위에 겹친다. 입장(Begin)할 때 끈다.
// (이기혁 2026-12-01) 길찾기: 직선 이동이 탁자·칸막이·벽 장식을 그대로 통과했다. Restaurant의 내비메시(바닥·벽·주방·장식)와
//   켜진 자리의 장애물(탁자·의자·칸막이 NavMeshObstacle carve)을 피해 걷는다. 앉은 손님의 의자도 장애물이라 그 손님을 통과하지 않는다.
//   호출 방식(WalkTo)은 그대로다.
// (이기혁 2026-12-02) 계단 내려가기: StairsStep = ToStairs에서 지금 향하는 점 번호(0 = StairsExit, k = 계단 점 k-1).
//   Begin에서 0으로 되돌린다. 단계 진행과 사라지기는 FirstGuestService가 정한다. 계단 점은 내비메시 밖이라 WalkTo가 직선으로 걷는다.
//   WalkTo — 목표가 repathDistance 이상 바뀌었거나 repathSeconds가 지났으면 경로를 다시 구한다. 단 마지막 직선 구간이면 목표가 그대로인 한 다시 구하지 않는다
//     (내비메시 밖 목표에서 가장자리와 목표 사이를 오가지 않게):
//     현재 위치와 목표를 내비메시에 투영(SamplePosition)하고 CalculatePath. 투영·경로 실패(내비메시 없음 포함)면 경로 없음 = 직선.
//   시작 — 현재 위치가 내비메시 투영점(경로 0번)에서 5cm 넘게 떨어져 있으면(의자 장애물 안에서 일어남) 0번부터, 아니면 1번부터 향한다.
//   걷기 — 경로의 꺾이는 점을 차례로 향해 speed × dt만큼 걷고, 한 점에 닿고 남은 이동량은 다음 점으로 이어서 쓴다.
//     마지막 점 다음은 목표 자체(의자처럼 내비메시 가장자리 바로 옆 목표까지 직선). 꺾이는 점의 높이는 목표 높이로 맞춘다(평평한 바닥).
//   도착 — 지금처럼 위치가 목표와 정확히 같을 때 true. 회전은 다음에 향할 점 방향, 그 점에 닿았으면 이번에 움직인 방향.
//     (한 프레임 이동량만으로 방향을 정하면 프레임이 높을 때 이동량이 판단 기준보다 작아 회전하지 않았다.)
using DOB.Systems;
using UnityEngine;
using UnityEngine.AI;

namespace DOB.Manager
{
    /// <summary>손님 한 명의 이동. 내비메시가 있으면 탁자·벽 같은 장애물을 피해 걷고, 없으면 직선으로 걷는다. 손님끼리 비켜 가지는 않는다.</summary>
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
        /// <summary>목표가 이만큼(m) 바뀌면 경로를 다시 구한다. 따라오기처럼 목표가 계속 움직일 때의 재계산 기준. 💡 0.2 (이기혁 2026-12-01).</summary>
        [SerializeField, Min(0.01f)] private float repathDistance = 0.2f;
        /// <summary>목표가 그대로여도 이 시간(초)마다 경로를 다시 구한다. 자리가 새로 열려 장애물이 바뀐 경우를 반영한다. 💡 0.4 (이기혁 2026-12-01).</summary>
        [SerializeField, Min(0.05f)] private float repathSeconds = 0.4f;
        /// <summary>위치·목표를 내비메시에 투영할 때 찾는 최대 거리(m). 이보다 멀면 경로 없이 직선으로 걷는다. 💡 1.0 (이기혁 2026-12-01).</summary>
        [SerializeField, Min(0.1f)] private float navSampleDistance = 1f;

        // 길찾기 경로: 꺾이는 점(시작점 포함)과 다음에 향할 점 번호. 경로가 없으면 cornerCount 0 → 목표로 직선.
        private NavMeshPath navPath;
        private readonly Vector3[] corners = new Vector3[32];
        private int cornerCount;
        private int cornerIndex;
        private Vector3 pathTarget;
        private float repathLeft;
        private bool hasPathTarget;

        private AnimatorParams pose;
        private static readonly int SeatedId = Animator.StringToHash("Seated");
        private static readonly int TalkingId = Animator.StringToHash("Talking");
        private static readonly int DrinkingId = Animator.StringToHash("Drinking");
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
        /// <summary>서빙받은 음식을 자리에서 먹는 중인지. FirstGuestService가 먹는 시간 동안 켠다. 앉아 있을 때만 먹는 동작을 한다.</summary>
        public bool Eating { get; internal set; }
        /// <summary>배정받은 좌석 번호. 없으면 -1.</summary>
        public int SeatIndex { get; internal set; } = -1;
        /// <summary>계단으로 떠나는 중(ToStairs) 지금 향하는 점. 0 = StairsExit, k = RestaurantLayout.StairsDown(k - 1).</summary>
        public int StairsStep { get; internal set; }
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
            StairsStep = 0;
            standUpLeft = 0f;
            Eating = false;
            ClearPath();
            transform.SetPositionAndRotation(entrance.position, entrance.rotation);
            gameObject.SetActive(true);
        }

        /// <summary>목표를 향해 speed × dt만큼 걷는다. 내비메시가 있으면 장애물을 돌아가는 경로를 따른다. 도착하면 true.
        /// 실제 이동 비율은 다음 Animate의 Speed가 된다.</summary>
        internal bool WalkTo(Vector3 target, float speed, float dt)
        {
            var start = transform.position;
            UpdatePath(start, target, dt);
            float step = speed * dt;
            float budget = step;
            var position = start;
            var waypoint = CurrentWaypoint(target);
            // 한 프레임에 여러 꺾이는 점을 지날 수 있다(느린 프레임). 점 개수만큼만 돈다.
            for (int guard = 0; guard <= corners.Length && budget > 0f; guard++)
            {
                var next = Vector3.MoveTowards(position, waypoint, budget);
                budget -= Vector3.Distance(position, next);
                position = next;
                if (position != waypoint || waypoint == target)
                    break;
                cornerIndex++;
                waypoint = CurrentWaypoint(target);
            }
            transform.position = position;
            var moved = position - start;
            moved.y = 0f;
            // 다음에 향할 점 쪽을 본다(한 프레임 이동량은 프레임이 높으면 아주 작아 방향 판단에 쓰지 않는다).
            // 그 점에 이미 닿았으면(목표 도착) 이번에 움직인 방향을 본다.
            var facing = waypoint - position;
            facing.y = 0f;
            if (facing.sqrMagnitude < 0.0001f)
                facing = moved;
            if (facing.sqrMagnitude > 0.00000001f)
                transform.rotation = Quaternion.LookRotation(facing);
            walkRatio = step > 0f ? Mathf.Clamp01(moved.magnitude / step) : 0f;
            walkMetersPerSecond = dt > 0f ? moved.magnitude / dt : 0f;
            return position == target;
        }

        // 목표가 바뀌었거나 재계산 시간이 지났으면 경로를 다시 구한다. 실패하면 경로 없음(직선).
        private void UpdatePath(Vector3 start, Vector3 target, float dt)
        {
            repathLeft -= dt;
            bool sameTarget = hasPathTarget && (target - pathTarget).sqrMagnitude < repathDistance * repathDistance;
            // 마지막 직선 구간(꺾이는 점을 다 지남)에서는 목표가 그대로면 다시 구하지 않는다.
            // 목표가 내비메시 밖(예: 물건 옆 서는 자리)이면 다시 구한 경로가 내비메시 가장자리로 되돌아가 제자리를 오가기 때문이다.
            bool onFinalLeg = cornerIndex >= cornerCount;
            if (sameTarget && (repathLeft > 0f || onFinalLeg))
                return;
            hasPathTarget = true;
            pathTarget = target;
            repathLeft = repathSeconds;
            cornerCount = 0;
            cornerIndex = 0;
            if (!NavMesh.SamplePosition(start, out var from, navSampleDistance, NavMesh.AllAreas) ||
                !NavMesh.SamplePosition(target, out var to, navSampleDistance, NavMesh.AllAreas))
                return;
            navPath ??= new NavMeshPath();
            if (!NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, navPath) || navPath.status == NavMeshPathStatus.PathInvalid)
                return;
            cornerCount = navPath.GetCornersNonAlloc(corners);
            // 0번은 시작점을 내비메시에 투영한 점이다. 지금 위치가 거기서 떨어져 있으면(의자 같은 장애물 안에서 일어남)
            // 먼저 그 점으로 나간 뒤 경로를 따른다. 같은 자리면 1번부터 향한다.
            var first = corners[0];
            first.y = start.y;
            cornerIndex = cornerCount > 1 && (first - start).sqrMagnitude < 0.0025f ? 1 : 0;
        }

        // 다음에 향할 점. 경로의 꺾이는 점을 다 지났거나 경로가 없으면 목표.
        private Vector3 CurrentWaypoint(Vector3 target)
        {
            if (cornerIndex >= cornerCount)
                return target;
            var corner = corners[cornerIndex];
            corner.y = target.y;
            return corner;
        }

        // 순간 이동(입장·착석) 뒤에는 이전 경로를 버린다.
        private void ClearPath()
        {
            hasPathTarget = false;
            cornerCount = 0;
            cornerIndex = 0;
        }

        /// <summary>좌석에 앉힌다. 의자 반대 방향을 보고 외형별 보정만큼 위·앞으로 옮긴다.</summary>
        internal void SitAt(Transform seat)
        {
            var back = Vector3.ProjectOnPlane(-seat.forward, Vector3.up);
            var facing = back.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(back) : seat.rotation;
            transform.SetPositionAndRotation(seat.position + Vector3.up * seatHeight + facing * Vector3.forward * seatForward, facing);
            ClearPath();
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

        /// <summary>걷기·착석·대화 상태를 애니메이터에 넣는다. talking은 응대 화면이 이 손님을 다루는 중인지,
        /// frozen은 응대·요리 화면이 열려 화면 밖 식당이 멈춘 동안인지. 매 프레임 한 번 부른다.</summary>
        internal void Animate(bool talking, bool frozen = false)
        {
            var animator = pose?.Animator;
            if (animator)
                animator.speed = frozen ? 0f : 1f;
            // 멈춘 동안은 값을 바꾸지 않아 풀린 순간 멈춘 동작(걷기 포함)에서 이어진다.
            if (frozen)
                return;
            pose?.Set(SpeedId, walkRatio);
            pose?.Set(WalkRateId, WalkRate());
            walkRatio = 0f;
            walkMetersPerSecond = 0f;
            pose?.Set(SeatedId, Move == Movement.Seated);
            pose?.Set(TalkingId, talking);
            // 앉아서 먹는 동안 상체 레이어의 마시기 동작(Drink)을 재생한다. 일어나면 끈다.
            pose?.Set(DrinkingId, Eating && Move == Movement.Seated);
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
