// GuestAgent — 식당 안 손님 오브젝트 하나. 방문 ID와 생성된 방문 원고, 지금의 이동 목표와 배정 좌석만 가진다.
// 호출자: GuestManager(입장 시 생성·초기화), FirstGuestService(매 프레임 목표 결정과 이동, 착석, 애니메이터 값).
// 상태  : 방문·손님 ID, 방문 원고, 이동 단계, 좌석 번호, 외형별 착석 보정. 방문 단계·대기 시간은 ServiceRoster가 소유한다.
// 의사코드: 입장하면 입구에 놓고 Entering. WalkTo는 수평으로 목표를 바라보며 직선으로 걷고 도착 여부를 돌려준다.
// (김언호 2026-11-29, 이슈 #64 6번)
//   SitAt(좌석) — 의자 반대 방향(카메라 쪽)을 보게 돌리고, 좌석 위치에서 외형별 보정만큼 위·앞(바라보는 쪽)으로 옮긴 뒤 Seated.
//     보정은 손님 프리팹의 이 컴포넌트 칸(외형 설정, 기획 수치 아님)이고 프리팹에 이 컴포넌트가 없으면 0이다.
//   Animate(대화 중) — 애니메이터에 Seated = 착석 상태, Talking = 응대 화면이 이 손님을 다루는 중을 넣는다. 파라미터가 없으면 건너뛴다.
using DOB.Systems;
using UnityEngine;

namespace DOB.Manager
{
    /// <summary>손님 한 명의 그레이박스 직선 이동. 길찾기·충돌 회피는 하지 않는다.</summary>
    public sealed class GuestAgent : MonoBehaviour
    {
        /// <summary>지금 걷고 있는 목표. 출구·계단에 도착하면 Gone이 되고 오브젝트를 끈다.</summary>
        public enum Movement { Entering, Queued, Following, ToSeat, Seated, ToExit, ToStairs, Gone }

        /// <summary>앉을 때 좌석 위치에서 올리는 높이(m). 외형(모델)마다 다르다. 💡 하루 0.095·보리 0.205·솔 0.065 (이기혁 확인 전).</summary>
        [SerializeField] private float seatHeight;
        /// <summary>앉을 때 바라보는 쪽으로 옮기는 거리(m). 💡 0.08 (이기혁 확인 전).</summary>
        [SerializeField] private float seatForward;

        private AnimatorParams pose;
        private static readonly int SeatedId = Animator.StringToHash("Seated");
        private static readonly int TalkingId = Animator.StringToHash("Talking");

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
            transform.SetPositionAndRotation(entrance.position, entrance.rotation);
            gameObject.SetActive(true);
        }

        /// <summary>목표를 향해 수평으로 돌아 speed × dt만큼 걷는다. 도착하면 true.</summary>
        internal bool WalkTo(Vector3 target, float speed, float dt)
        {
            var direction = target - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(direction);
            transform.position = Vector3.MoveTowards(transform.position, target, speed * dt);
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

        /// <summary>착석·대화 상태를 애니메이터에 넣는다. talking은 응대 화면이 이 손님을 다루는 중인지.</summary>
        internal void Animate(bool talking)
        {
            pose?.Set(SeatedId, Move == Movement.Seated);
            pose?.Set(TalkingId, talking);
        }
    }
}
