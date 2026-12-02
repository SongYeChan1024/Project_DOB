// RestaurantLayout — 식당 씬의 배치 기준점과 좌석 상태를 Gameplay에 전달한다.
// 의사코드: 인스펙터의 좌석 순서로 좌석표를 만든다. 배치되지 않은 자리는 제외한다.
// 플레이어 위치에서 상호작용 반경 안에 있는 가장 가까운 좌석을 반환한다. 점유 여부는 별도로 확인한다.
// (김언호 2026-11-30, 이슈 #82 PR 3b) 전체 자리와 열린 좌석을 나눈다.
//   전체 자리 — 인스펙터 좌석 뒤로 Awake에서 자기 자식 Seat0{n+1}…을 이름으로 이어 찾는다(Dining 쪽 같은 이름은 보지 않는다).
//               점유표는 전체 자리 수로 만든다. TotalSeats가 좌석을 팔 수 있는 상한이다(기준점 없는 자리는 팔지 않는다).
//   열린 좌석 — SetOpenSeats(가진 좌석 수, 0 ~ 전체)로 받는다. 받기 전에는 인스펙터 좌석 수. GetSeat·HasFreeSeat·FindNearbySeat·
//               TryAssign·ApplySeats의 "영업 좌석"은 인덱스 < 열린 수다. GameManager가 하루를 열 때와 구매 성공 때 부른다.
// (김언호 2026-11-29, 이슈 #64 2번) 준비 물건(문패·주문 장부·방명록) 기준점을 낸다. 칸이 비어 있으면 Awake에서
//   같은 씬의 이름(NoticeBoard·OrderLedger·Guestbook)으로 한 번 찾는다. 못 찾으면 null이고 그 물건의 E만 없다.
// (이기혁 2026-12-01) 손님이 내려오는 입구 옆 영업 팻말(OpenSign)도 같은 방법으로 찾는다. 문패와 같은 화면을 여는 두 번째 자리다.
// (김언호 2026-11-29, 이슈 #64 3번) 화구·좌석 외형을 낸다. 덮어쓰기 칸이 비어 있으면 Awake에서 이름으로 한 번 찾는다:
//   화구는 Stove_01부터 이어지는 번호, 좌석 묶음은 Dining 아래 Seat01부터 이어지는 번호. 하나도 못 찾으면 경고 한 번.
//   ApplySeats(소유 소품) — 좌석 묶음 i의 EffectProp_{id}는 영업 좌석(열린 좌석 i)이고 소유한 id일 때만 켠다.
//   Furniture는 영업 좌석이고 켜진 소품이 없을 때만 켠다. 외형이 없는 자리는 건너뛴다.
// (이기혁 2026-12-01) 자리 소품은 업그레이드된 자리 한 세트(탁자·의자·장식)다. 소품을 사면 기본 가구 대신 그 세트가 보인다.
//   소파만 의자를 숨기던 예외를 없애고 모든 소품에 같은 규칙을 쓴다. 앉는 면 위치·높이는 기본 의자와 같게 만든다(착석 보정 그대로).
// (김언호 2026-11-29, 이슈 #64 6·7번) 픽업대(PickupCounter)도 같은 방법으로 찾고, 화구 i의 접시 자리 PlatePoint_0{i+1}을 낸다(한 자리 번호만).
// (김언호 2026-11-30) 바닥 월드 범위(FloorBounds)를 읽기만 하게 낸다. 카메라 이동 범위(CameraBoundsFitter)가 이 범위에서 정해진다.
// (김언호 2026-12-01, 이슈 #82 PR 5) 식사를 마친 손님이 방명록 앞에 서는 기준점(GuestbookStand)을 Awake에서 자기 직속 자식의 이름으로 한 번 찾는다.
//   없으면 null이고, FirstGuestService가 방명록 물건 앞 일정 거리에서 멈춘다.
// (이기혁 2026-12-02) 계단 내려가기: 떠나는 손님이 StairsExit(아치 앞)에서 바로 사라지지 않고 계단을 조금 내려간 뒤 사라진다.
//   Awake에서 자기 직속 자식 StairsDown01·StairsDown02…를 끊길 때까지 이름으로 찾아 순서대로 가진다(계단 꼭대기 → 계단 안쪽).
//   StairsDownCount·StairsDown(i)로 낸다. 하나도 없으면 0이고 손님은 지금처럼 StairsExit에서 사라진다.
using System;
using System.Collections.Generic;
using DOB.Systems;
using UnityEngine;

namespace DOB.Manager
{
    /// <summary>Restaurant의 LayoutAnchors 루트에 배치한다. 인덱스는 인스펙터의 좌석 순서다.</summary>
    public sealed class RestaurantLayout : MonoBehaviour
    {
        [SerializeField] private Transform playerSpawn;
        [SerializeField] private Transform guestEntrance;
        [SerializeField] private Transform greetingPoint;
        [SerializeField] private Transform kitchen;
        [SerializeField] private Transform stairsExit;
        [SerializeField] private Transform[] seats = Array.Empty<Transform>();
        [SerializeField] private Collider floor;
        /// <summary>준비 단계에 입구 문패 화면을 여는 물건. 비우면 이름 NoticeBoard로 찾는다.</summary>
        [Header("준비 물건 (비우면 이름으로 찾음)"), SerializeField] private Transform noticeBoard;
        /// <summary>손님이 내려오는 입구 옆의 영업 팻말. 문패와 같은 화면을 연다. 비우면 이름 OpenSign으로 찾는다. 없으면 문패만 쓴다.</summary>
        [SerializeField] private Transform openSign;
        /// <summary>준비 단계에 시장 화면을 여는 주문 장부. 비우면 이름 OrderLedger로 찾는다.</summary>
        [SerializeField] private Transform orderLedger;
        /// <summary>방명록 화면을 여는 물건. 비우면 이름 Guestbook으로 찾는다.</summary>
        [SerializeField] private Transform guestbook;
        /// <summary>완성 접시를 두는 픽업대(자식 PlatePoint_01·_02, InteractPoint). 비우면 이름 PickupCounter로 찾는다.</summary>
        [SerializeField] private Transform pickupCounter;
        /// <summary>화구 번호 순서의 화구 외형. 비우면 이름 Stove_01·Stove_02…로 찾는다.</summary>
        [Header("외형 (비우면 이름으로 찾음)"), SerializeField] private Transform[] burnerVisuals = Array.Empty<Transform>();
        /// <summary>좌석 순서의 좌석 묶음(Furniture·EffectProp_* 의 부모). 비우면 Dining 아래 Seat01·Seat02…로 찾는다.</summary>
        [SerializeField] private Transform[] seatGroups = Array.Empty<Transform>();

        private const string PropPrefix = "EffectProp_";
        private RestaurantSeating seating;
        private Transform guestbookStand;
        // 계단 꼭대기부터 안쪽까지 손님이 내려가며 지나는 점(LayoutAnchors/StairsDown0N). 없으면 빈 배열.
        private Transform[] stairsDown = Array.Empty<Transform>();
        // 열린 좌석 수(0 ~ seats.Length). SetOpenSeats 전에는 인스펙터 좌석 수.
        private int openSeats;

        /// <summary>찾은 화구 외형 수.</summary>
        public int BurnerVisualCount => burnerVisuals.Length;
        /// <summary>화구 i의 외형. 없으면 null.</summary>
        public Transform BurnerVisual(int index) => index >= 0 && index < burnerVisuals.Length ? burnerVisuals[index] : null;
        /// <summary>찾은 좌석 묶음 수.</summary>
        public int SeatGroupCount => seatGroups.Length;
        /// <summary>열린(영업) 좌석 수. SetOpenSeats 전에는 인스펙터 좌석 수.</summary>
        public int SeatCount => openSeats;
        /// <summary>기준점을 찾은 전체 자리 수(인스펙터 좌석 + 이름으로 이어 찾은 좌석). 좌석을 팔 수 있는 상한.</summary>
        public int TotalSeats => seats.Length;

        /// <summary>가진 좌석 수만큼 앞에서부터 연다. 0 ~ 전체 자리 수로 맞춘다.</summary>
        public void SetOpenSeats(int count) => openSeats = Mathf.Clamp(count, 0, seats.Length);

        /// <summary>입구 문패. 없으면 null.</summary>
        public Transform NoticeBoard => noticeBoard;
        /// <summary>입구 옆 영업 팻말(문패와 같은 상호작용). 없으면 null.</summary>
        public Transform OpenSign => openSign;
        /// <summary>주문 장부. 없으면 null.</summary>
        public Transform OrderLedger => orderLedger;
        /// <summary>방명록. 없으면 null.</summary>
        public Transform Guestbook => guestbook;
        /// <summary>식사를 마친 손님이 방명록을 쓸 때 서는 위치·방향(LayoutAnchors/GuestbookStand). 없으면 null.</summary>
        public Transform GuestbookStand => guestbookStand;
        /// <summary>픽업대. 없으면 null.</summary>
        public Transform PickupCounter => pickupCounter;
        /// <summary>픽업대의 화구 i 접시 자리(PlatePoint_0{i+1}). 없으면 null.</summary>
        public Transform PlatePoint(int index) => pickupCounter && index >= 0 ? pickupCounter.Find("PlatePoint_0" + (index + 1)) : null;

        /// <summary>손님과 플레이어의 입장 위치 및 응대 대기 위치.</summary>
        public Transform PlayerSpawn => playerSpawn;
        /// <summary>손님이 도착하거나 식당에서 떠나는 문.</summary>
        public Transform GuestEntrance => guestEntrance;
        /// <summary>손님이 입장 후 기다리는 위치.</summary>
        public Transform GreetingPoint => greetingPoint;
        /// <summary>주문을 조리하고 완성한 접시를 받는 위치.</summary>
        public Transform Kitchen => kitchen;
        /// <summary>식사를 마친 손님이 던전으로 내려가는 계단.</summary>
        public Transform StairsExit => stairsExit;
        /// <summary>StairsExit 다음에 손님이 내려가며 지나는 점의 수. 0이면 StairsExit에서 사라진다.</summary>
        public int StairsDownCount => stairsDown.Length;
        /// <summary>계단을 내려가는 i번째 점(0 = 계단 꼭대기). 범위 밖이면 null.</summary>
        public Transform StairsDown(int index) => index >= 0 && index < stairsDown.Length ? stairsDown[index] : null;

        /// <summary>플레이 가능한 배치가 연결되어 있는지 검사한다. 좌석이 없으면 안내 요청만 거절한다.</summary>
        public bool IsReady => playerSpawn && guestEntrance && greetingPoint && kitchen && stairsExit && floor;

        private void Awake()
        {
            openSeats = seats.Length;
            // shortcut: Restaurant 씬을 고치지 않으려고 이름으로 찾는다. 이기혁이 칸을 연결하면 이름을 보지 않는다.
            // 좌석 기준점은 자기(LayoutAnchors) 직속 자식만 본다. Dining 아래에도 같은 이름 Seat04~06이 있다.
            var extra = new List<Transform>(seats);
            for (int n = seats.Length + 1; n <= 9; n++)
            {
                var next = transform.Find("Seat0" + n);
                if (!next) break;
                extra.Add(next);
            }
            seats = extra.ToArray();
            seating = new RestaurantSeating(seats.Length);
            if (!noticeBoard) noticeBoard = Named("NoticeBoard");
            if (!openSign) openSign = Named("OpenSign");
            if (!orderLedger) orderLedger = Named("OrderLedger");
            if (!guestbook) guestbook = Named("Guestbook");
            // shortcut: Restaurant 씬에 GuestbookStand가 아직 없어 기준점이 없으면 손님은 방명록 물건의 앞면(회전) 쪽 거리(FirstGuestService)에서 멈춘다. 이기혁이 기준점을 두면 그 위치·방향을 쓴다.
            guestbookStand = transform.Find("GuestbookStand");
            stairsDown = Numbered(transform, "StairsDown0");
            if (!pickupCounter) pickupCounter = Named("PickupCounter");
            if (burnerVisuals.Length == 0) burnerVisuals = Numbered(null, "Stove_0");
            if (seatGroups.Length == 0)
            {
                var dining = Named("Dining");
                seatGroups = dining ? Numbered(dining, "Seat0") : Array.Empty<Transform>();
            }
            if (burnerVisuals.Length == 0 || seatGroups.Length == 0)
                Debug.LogWarning($"[DOB] 식당 외형을 찾지 못했습니다 (화구 {burnerVisuals.Length}·좌석 {seatGroups.Length}). 이름 Stove_0N·Dining/Seat0N 또는 RestaurantLayout 외형 칸을 확인하세요.", this);
        }

        // prefix + 1, 2, … 이 끊길 때까지. parent가 있으면 그 직속 자식, 없으면 씬 전체에서 찾는다.
        // shortcut: 한 자리 번호(1~9)만 찾는다. 열 자리 이상이 생기면 외형 칸을 직접 연결한다.
        private Transform[] Numbered(Transform parent, string prefix)
        {
            var found = new List<Transform>();
            for (int n = 1; n <= 9; n++)
            {
                var next = parent ? parent.Find(prefix + n) : Named(prefix + n);
                if (!next) break;
                found.Add(next);
            }
            return found.ToArray();
        }

        /// <summary>영업 좌석마다 소유한 소품의 업그레이드 자리를 보이고, 소품이 없으면 기본 가구(Furniture)를 보인다.</summary>
        public void ApplySeats(IEnumerable<string> ownedProps)
        {
            var owned = new HashSet<string>(ownedProps ?? Array.Empty<string>());
            for (int i = 0; i < seatGroups.Length; i++)
            {
                var group = seatGroups[i];
                if (!group) continue;
                bool active = i < openSeats && seats[i];
                bool upgraded = false;
                Transform furniture = null;
                foreach (Transform child in group)
                {
                    if (child.name == "Furniture") { furniture = child; continue; }
                    if (!child.name.StartsWith(PropPrefix)) continue;
                    bool shown = active && owned.Contains(child.name.Substring(PropPrefix.Length));
                    child.gameObject.SetActive(shown);
                    upgraded |= shown;
                }
                // 업그레이드 자리는 탁자·의자를 포함한 한 세트라 기본 가구와 겹쳐 보이지 않게 숨긴다.
                if (furniture) furniture.gameObject.SetActive(active && !upgraded);
            }
        }

        // 같은 씬에서 그 이름의 첫 오브젝트(부모가 자식보다 먼저).
        private Transform Named(string objectName)
        {
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var child in root.GetComponentsInChildren<Transform>(true))
                    if (child.name == objectName)
                        return child;
            return null;
        }

        /// <summary>바닥 충돌체의 월드 범위(m). 바닥 연결이 없으면 크기 0.</summary>
        public Bounds FloorBounds => floor ? floor.bounds : default;

        /// <summary>평면 바닥의 경계에서 캐릭터 반지름만큼 여유를 두고 XZ 이동을 제한하고, 높이는 바닥 위에 선 높이로 맞춘다.</summary>
        /// <param name="footOffset">캐릭터 기준점에서 발(컨트롤러 바닥)까지의 높이(m). 기준점이 발이면 0.</param>
        public Vector3 ClampToFloor(Vector3 position, float radius, float footOffset)
        {
            var bounds = floor.bounds;
            position.x = Mathf.Clamp(position.x, bounds.min.x + radius, bounds.max.x - radius);
            position.z = Mathf.Clamp(position.z, bounds.min.z + radius, bounds.max.z - radius);
            position.y = GroundedPivotY(footOffset);
            return position;
        }

        /// <summary>바닥 충돌체 윗면에 발을 둔 캐릭터의 기준점 높이(m). 평평한 바닥 전제(단차 없음).</summary>
        public float GroundedPivotY(float footOffset) => floor.bounds.max.y - footOffset;

        /// <summary>열린 좌석 중 지금 사용할 수 있는 빈 좌석이 하나라도 있는지 확인한다.</summary>
        public bool HasFreeSeat()
        {
            for (int i = 0; i < openSeats; i++)
                if (GetSeat(i) && !seating.IsOccupied(i))
                    return true;

            return false;
        }

        /// <summary>열려 있고 존재하며 활성인 좌석 기준점. 열리지 않은·제거된 자리와 잘못된 인덱스는 null이다.</summary>
        public Transform GetSeat(int index)
        {
            if (index < 0 || index >= openSeats || !seats[index])
                return null;
            return seats[index].gameObject.activeInHierarchy ? seats[index] : null;
        }

        /// <summary>범위 안 가장 가까운 자리. 점유석 앞에서 옆 자리로 잘못 배정되지 않도록 점유석도 포함한다.</summary>
        public int FindNearbySeat(Vector3 position, float range)
        {
            int nearest = -1;
            float nearestSquared = range * range;
            for (int i = 0; i < openSeats; i++)
            {
                var seat = GetSeat(i);
                if (!seat)
                    continue;
                var offset = seat.position - position;
                float squared = offset.x * offset.x + offset.z * offset.z;
                if (squared > nearestSquared || (nearest >= 0 && squared == nearestSquared))
                    continue;
                nearestSquared = squared;
                nearest = i;
            }
            return nearest;
        }

        /// <summary>다른 방문의 점유 또는 배정 중인 자리를 조회한다.</summary>
        public bool IsOccupied(int index) => seating.IsOccupied(index);

        /// <summary>빈 좌석을 이 방문에 배정한다. 손님이 의자까지 걷는 동안에도 이 자리를 확보한다.</summary>
        public bool TryAssign(int index, string visitId) => GetSeat(index) && seating.TryAssign(index, visitId);

        /// <summary>떠나거나 중단된 방문이 사용하던 자리만 해제한다.</summary>
        public void Release(int index, string visitId) => seating.Release(index, visitId);
    }
}
