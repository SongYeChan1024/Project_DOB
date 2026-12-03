// =====================================================================
// PrepGuideView — 준비 단계 안내 (PreparationView의 실제 구현, 계약 초안 2-2)
// 역할   : 준비 · 마감 단계에 「다음에 갈 곳」 하나의 바닥(카엘이 서서 E를 누르는 자리)에 물결 고리를 보인다.
//          화면 위 안내 띠는 평소 쓰지 않는다 (홍준우 2026-11-30, 시안 바닥원 ②). 끝나면 고리를 끄고 열린 준비 화면을 닫는다.
//          예외: 첫 본영업 준비(PreparationData.IsFirstBusinessPreparation, 0일차 연습 뒤 1일차)에는 띠로 「첫 본영업 날」과
//          지금 단계(장부: 장보기는 선택 / 문패: [문 열기])를 보인다. 준비 화면이 열려 있는 동안은 띠를 비킨다. 새 소리는 없다
// 호출자 : DayFlowPresenter (Show · ShowClosing · Hide). 단계 판단은 하지 않는다.
// 호출   : UIManager.OpenPrepScreen · ClosePrepScreen · PrepScreenOpened, RestaurantLayout(물건 위치), FloorRingView
//          — 그래서 Presenter 폴더(DOB.Manager)에 둔다 (김언호 합의)
// 영업 시작: 입구 문패 [문 열기](OpenButton) → UIManager.StartBusinessRequested 한 경로만 쓴다. 이 화면에는 시작 버튼이 없다.
//
// 의사코드
// [Show]        준비 단계: 장부를 아직 안 열었으면 주문 장부 앞, 열었으면 입구 문패 앞에 고리 (💡 순서 가안)
// [시장 열림]   UIManager.PrepScreenOpened(Market) → 장부를 본 것으로 치고 고리를 문패 앞으로 옮긴다
//               첫 본영업 날은 시장이 선택이라 문패(DoorSign)를 먼저 열어도 같다
// [ShowClosing] 마감 단계: 방명록 앞에 고리
// [Hide]        고리를 끄고 띠도 끈 채로 두며 열린 준비 화면을 닫는다. 이미 숨었거나 씬 종료 중이어도 오류 없이 지나간다
// [서는 자리]   물건 겉모양 가장자리에서 standDistance만큼 나온 바닥. 장부는 책이 바라보는 쪽(-forward), 나머지는 방 안쪽(플레이어 시작점 쪽). 판정 거리 안이라 원 위에서 [E]가 뜬다
// =====================================================================
using DOB.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DOB.Manager
{
    /// <summary>준비 · 마감 단계에 다음 갈 곳의 바닥에 고리를 보인다.</summary>
    public sealed class PrepGuideView : PreparationView
    {
        /// <summary>화면 위 안내 띠. 첫 본영업 준비(새 게임 첫날)에만 보이고, 다른 날은 끈다.</summary>
        [SerializeField] private PrepGuideBannerView banner;
        /// <summary>첫 본영업 띠 문구: 장부 단계(시장은 선택) · 문패 단계(문 열기).</summary>
        private const string FirstDayHeading = "<size=125%><color=#FAD797>1일차 · 첫 영업</color></size>\n";
        [SerializeField] private string firstLedgerText = "주문 장부 [E]에서 장을 보거나, 입구 문패 [E]에서 바로 문을 여세요.";
        [SerializeField] private string firstDoorText = "준비가 끝났다면 입구 문패 [E]에서 ‘문 열기’를 누르세요.";
        /// <summary>물건 겉모양 가장자리에서 고리 중심까지 거리 (m). 가장자리 + 이 거리가 상호작용 판정 거리보다 짧아야 한다.</summary>
        [SerializeField, Min(0f)] private float standDistance = 0.15f;

        private enum Goal { None, Ledger, NoticeBoard, Guestbook }

        private Goal goal;
        private bool ledgerSeen;
        private bool firstBusiness;
        private FloorRingView ring;

        private void OnEnable() => UIManager.PrepScreenOpened += OnPrepScreenOpened;
        private void OnDisable() => UIManager.PrepScreenOpened -= OnPrepScreenOpened;

        private void OnDestroy()
        {
            if (ring) Destroy(ring.gameObject);
        }

        public override void Show(PreparationData data)
        {
            firstBusiness = data.IsFirstBusinessPreparation;
            ledgerSeen = false;
            Point(Goal.Ledger);
        }

        public override void ShowClosing(int day)
        {
            firstBusiness = false;
            Point(Goal.Guestbook);
        }

        public override void Hide()
        {
            firstBusiness = false;
            Point(Goal.None);
            UIManager.ClosePrepScreen();
        }

        // 첫 본영업 띠는 준비 화면(시장 · 문패 등)이 열려 있는 동안 비켜 준다. 닫힘 알림이 없어 매 프레임 본다
        private void Update()
        {
            if (!firstBusiness || !banner) return;
            if (CanShowBanner == banner.IsVisible) return;
            RefreshBanner();
        }

        private void OnPrepScreenOpened(PrepScreen screen)
        {
            // 첫 본영업 날은 시장이 선택이라, 장부를 건너뛰고 문패를 열어도 고리를 문패로 옮긴다
            bool next = screen == PrepScreen.Market || (firstBusiness && screen == PrepScreen.DoorSign);
            if (!next || goal != Goal.Ledger) return;
            ledgerSeen = true;
            Point(Goal.NoticeBoard);
        }

        private bool CanShowBanner => firstBusiness && !BasementPauseMenu.IsPaused
            && !UIManager.IsLoadingOpen && !UIManager.IsScreenOpen;

        private void RefreshBanner()
        {
            if (!banner) return;
            if (CanShowBanner) banner.Show(FirstDayHeading + (goal == Goal.NoticeBoard ? firstDoorText : firstLedgerText));
            else banner.Hide();
        }

        private void Point(Goal next)
        {
            goal = next == Goal.Ledger && ledgerSeen ? Goal.NoticeBoard : next;
            RefreshBanner();
            var target = Target(goal, out var room);
            if (!target)
            {
                if (ring) ring.Hide();
                return;
            }
            if (!ring) ring = new GameObject("PrepFloorRing").AddComponent<FloorRingView>();
            // 장부는 펼친 책이 바라보는 쪽(책상 앞 = -forward, 고리 후보 A 2026-11-30), 나머지는 방 안쪽
            ring.ShowAt(StandPoint(target, room, goal == Goal.Ledger ? -target.forward : (Vector3?)null));
        }

        // 물건 겉모양(렌더러 범위)에서 방 안쪽을 향한 가장자리를 찾아 standDistance만큼 바깥 바닥에 선다.
        // 중심에서 재면 책상처럼 넓은 물건은 고리가 물건 밑으로 들어가므로 겉 범위를 쓴다. 렌더러가 없으면 중심에서 잰다
        private Vector3 StandPoint(Transform target, Vector3 room, Vector3? facing)
        {
            var renderers = target.GetComponentsInChildren<Renderer>();
            var bounds = new Bounds(target.position, Vector3.zero);
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            var center = new Vector3(bounds.center.x, room.y, bounds.center.z);
            var toRoom = facing.HasValue ? new Vector3(facing.Value.x, 0f, facing.Value.z) : new Vector3(room.x - center.x, 0f, room.z - center.z);
            if (toRoom.sqrMagnitude < 0.0001f) return center;
            var dir = toRoom.normalized;
            // 방향 dir로 나가며 범위(가로·세로 반폭) 밖으로 나오는 거리
            float ex = Mathf.Abs(dir.x) > 0.0001f ? bounds.extents.x / Mathf.Abs(dir.x) : float.MaxValue;
            float ez = Mathf.Abs(dir.z) > 0.0001f ? bounds.extents.z / Mathf.Abs(dir.z) : float.MaxValue;
            return center + dir * (Mathf.Min(ex, ez) + standDistance);
        }

        // 식당 씬의 배치 계약에서 물건을 찾는다 (씬을 가로지르는 참조는 직렬화할 수 없어 루트만 훑는다)
        private static Transform Target(Goal goal, out Vector3 room)
        {
            room = Vector3.zero;
            if (goal == Goal.None) return null;
            var scene = SceneManager.GetSceneByName(SceneComposition.Restaurant);
            if (!scene.IsValid() || !scene.isLoaded) return null;
            foreach (var root in scene.GetRootGameObjects())
            {
                var layout = root.GetComponentInChildren<RestaurantLayout>(true);
                if (!layout) continue;
                room = layout.PlayerSpawn ? layout.PlayerSpawn.position : Vector3.zero;
                return goal == Goal.Ledger ? layout.OrderLedger : goal == Goal.NoticeBoard ? layout.NoticeBoard : layout.Guestbook;
            }
            return null;
        }
    }
}
