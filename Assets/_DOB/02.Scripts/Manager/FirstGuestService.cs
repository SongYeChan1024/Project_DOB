// FirstGuestService — 공용 Gameplay의 입력·카메라·응대를 Restaurant의 자리와 그날 손님들(GuestManager)에 연결한다.
// 호출자: GameManager(ConnectHud, 영업 단계에서 켜고 끔, 방명록 작성 시작 연결·FinishWriting), FirstGuestKitchen(식사 상호작용·안내 위임, 좌석 조회).
// 호출  : GuestManager(명단 열기·닫기, 방문 단계 요청), FirstGuestDialogue(응대 화면), RestaurantLayout(좌석·기준점),
//         PlayerMovementController(이동 잠금), Cinemachine(클로즈업), CameraBoundsFitter(카메라 이동 범위).
// 상태  : 식당 배치, 응대 중인 손님, 따라오는 손님(한 번에 하나), 카메라 줌 타이머, 마지막 퇴장 안내, 방명록 차례(쓰는 방문·서는 위치·기다리는 방문 목록).
// 의사코드:
//   식당이 준비되면 GuestManager로 그날 명단을(GameManager가 GuestManager.PrepareDay로 넘긴 재방문 손님·입소문 신규 인원으로) 연다. 첫 손님은 로딩이 끝나 입장 시계가 흐른 뒤 첫 입장 대기가 지나면 입구에 선다.
//   이후 입장은 GameManager의 Tick이 만든다.
//   매 프레임 손님마다 목표를 정해 걷게 한다: 입구 대기는 줄 위치(GreetingPoint에서 입구 쪽으로 줄 간격씩 뒤),
//   따라오기는 플레이어 뒤, 좌석 안내는 의자, 끝난 방문은 문(돌려보냄·대기 이탈) 또는 방명록 앞을 거쳐 계단(파견).
//   E: ① 따라오는 손님이 빈 자리 가까이 있으면 자리를 선점하고 의자로 보낸다. ② 줄에 선 가장 가까운 손님을 명단에서
//   응대로 바꾸고, 그 얼굴 정면으로 줌인한 뒤 응대를 연다. ③ 그 밖은 주방(MealInteraction)에 맡긴다.
//   응대가 안내·돌려보냄 없이 닫히면 그 손님을 입구 대기로 되돌리고 전경으로 줌아웃한다. 줌·응대·전환 동안 이동과 E를 잠근다.
//   (홍준우 2026-11-28 입력 검수) 준비·요리·방명록 화면(UIManager.IsScreenOpen)이 덮고 있어도 이동과 E를 잠근다.
//   E 안내가 숨은 채 뒤에서 응대·서빙이 실행되지 않게 한다. 준비·방명록 화면 뒤에서는 손님 걸음·대기 시간이 그대로 흐른다.
//   (김언호 2026-11-29, PR #58) 서빙 기쁨 표정 시간은 일시 정지·로딩 검사 바로 뒤에서 줄인다(TickServedMood).
//   (김언호 제안, 송예찬 확인 2026-12-02, F2) 화면 정지: 응대 클로즈업(IsCloseUp = 줌인 시작 ~ 줌아웃 끝)이나 요리 화면이 열린 동안은
//   화면 밖 식당이 멈춘다. GameManager가 IsCloseUp·요리 화면으로 영업 시계(입장·대기·조리·방명록 쓰기)를 0으로 만들고,
//   여기서는 같은 조건으로 표정 시간을 0만큼 줄이고 맞이 중인 손님을 뺀 손님의 애니메이터를 멈춘다(GuestAgent.Animate).
//   손님 이동·먹는 시간은 원래 화면이 열린 동안 AdvanceGuests 전에 돌아가므로 함께 멈춘다. 닫히면 멈춘 자리에서 이어진다.
//   맞이 중인 손님의 말하는 자세, 카메라 줌, 응대 화면 조작은 이 정지와 무관하게 움직인다.
//   맞이 중에는 대기 시간이 흐르지 않으므로 맞이 중 대기 이탈은 일어나지 않는다(2026-11-27 「맞이 대화 중 30초면 떠남」을 대체).
//   (김언호 2026-11-29, 이슈 #64 2번) GameManager가 준비 단계부터 켜 식당을 걷게 한다. 그날 명단은 영업 단계가 된 뒤 처음 열린다(OpenRosterInService).
//   E의 맨 앞은 준비 물건이다: 준비 단계면 문패 → 입구 문패, 주문 장부 → 시장, 방명록 → 방명록, 마감 단계면 방명록만.
//   (이기혁 2026-12-01) 입구 옆 영업 팻말(RestaurantLayout.OpenSign)도 문패와 같은 물건으로 본다. 둘 중 더 가까운 쪽이 대상이고 같은 화면을 연다.
//   반경 안 가장 가까운 물건 하나를 고르고, 영업 단계에는 고르지 않는다.
//   식당 물건 E와 이동은 현재 단계·열린 화면을 확인한다. 귀환과 데모 엔딩에는 식당 조작이 닿지 않는다.
//   Tab 수첩은 플레이어 입력이 별도로 처리하므로 응대를 멈춘 동안에도 열고 닫을 수 있다.
//   동행은 다른 손님이 따라오는 중이면 거절한다. 착석하면 명단에 알리고 GuestSeated를 한 번 보낸다.
//   명단이 방문을 끝내면(서빙 후 파견·돌려보냄·대기 이탈) 좌석을 풀고 문으로 보낸다. 파견은 아래 방명록 차례를 거친다.
//   (이기혁 2026-11-30) 보낼 때 GuestAgent.Leave로 이동 단계를 바꾸고, 앉아 있던 손님은 IsStandingUp이 끝날 때까지
//   WalkTo를 부르지 않는다(일어나기 모션 중 미끄러짐 방지).
//   (김언호 2026-12-01, 이슈 #82 PR 5) 방명록 차례: 지금 방명록을 쓰는(가는 중 포함) 방문 하나와 차례를 기다리는 방문 목록(파견 순서)을 가진다.
//   파견 알림 — 방명록 물건이 있고 손님이 앉아 있으면 차례 목록에 넣는다(좌석은 출발할 때까지 차지). 아니면 지금처럼 바로 계단으로 보내고 작성 시작을 요청한다.
//   손님 이동 전 매번 — 쓰는 손님 오브젝트가 사라졌으면 작성 시작을 요청하고 자리를 비운다. 쓰는 손님이 없으면 목록 맨 앞을 꺼내 좌석을 풀고,
//     서는 위치를 한 번 정한 뒤 Leave(ToGuestbook)(일어나기 대기). 그 손님이 없거나 앉아 있지 않으면 작성 시작만 요청하고 다음 손님으로.
//   서는 위치 — 기준점(RestaurantLayout.GuestbookStand)이 있으면 그 위치. 없으면 수평으로 방명록 앞면(로컬 -Z)에서 멈춤 거리만큼 떨어진 점, 높이는 식당 바닥
//     (WalkTo는 목표와 정확히 같아져야 도착이라 물건 위치를 목표로 쓰지 않는다).
//   ToGuestbook — 일어난 뒤 서는 위치로 걷는다. 도착하면 방명록(기준점이면 기준점 방향)을 보고 Writing으로 바꾼 뒤 작성 시작을 요청한다.
//     시작할 글이 없으면(쓰는 시간 0이라 이미 완성, 등록 실패) 곧바로 다 쓴 것으로 처리한다. Writing — WalkTo를 부르지 않는다(서 있는 자세).
//   FinishWriting(방문) — GameManager가 방명록 완성 알림으로 부른다. 지금 쓰는 방문이면 자리를 비우고 Leave(ToStairs). 그 밖은 무시한다.
//   영업을 내리면(EndService — 화면 비활성·식당 씬 내림) 쓰는 방문과 차례 목록 모두 작성 시작을 요청하고 비운다(글이 시간만으로 완성돼 마감이 막히지 않게).
//   (이기혁 2026-12-01) 식사: 서빙 직후 바로 일어나지 않고 자리에서 먹는다.
//   파견 알림 — 앉아 있던 손님은 먹는 시간(GuestManager.EatingSeconds)을 시작하고(애니메이터 Drinking) 차례 목록에 넣는다.
//     방명록 물건이 없어도 차례 목록을 거치므로 먹은 뒤 계단으로 간다(차례 처리의 "방명록 없음" 갈래). 앉아 있지 않던 손님은 지금처럼 바로 보낸다.
//   손님 이동 전 매번 — 먹는 시간을 dt만큼 줄이고 다 먹으면 끝낸다. 차례 목록 맨 앞이 아직 먹는 중이면 그 뒤도 기다린다(서빙 순서 유지).
//   영업을 내리거나 하루를 내리면 먹는 중도 함께 비운다.
//   (이기혁 2026-12-02) 계단 내려가기: ToStairs — 일어난 뒤 StairsExit로 걷고, 도착하면 RestaurantLayout.StairsDown 점을 차례로 걷는다
//     (agent.StairsStep을 하나씩 올림). 마지막 점(점이 없으면 StairsExit)에 닿으면 사라진다. 이동 단계는 내내 ToStairs라 말풍선·마감 대기는 그대로다.
//   전경 카메라는 씬에 둔 추적 카메라(overview)를 쓴다. 연결이 없으면 메인 카메라 자리에 고정 전경 카메라를 만든다.
//   클로즈업 카메라는 응대 때만 켜고, 끄면 Brain이 전경 카메라로 되돌린다.
//   (김언호 2026-11-30) 식당을 연결할 때(TryBindRestaurant — 새 게임·이어하기·다음 날이 모두 지나는 곳) 플레이어 이동 범위와 함께
//   전경 카메라의 이동 범위(CameraBounds)를 그 식당 바닥에 맞춘다. 연결이 없거나 맞출 수 없으면 씬에 저장된 범위를 쓴다.
//   씬 종료 시 좌석·카메라·화면·손님 오브젝트를 정리한다.
//   (김언호 2026-11-29, 이슈 #64 6·7번) 착석은 GuestAgent.SitAt(의자 반대 방향·외형별 보정)으로 한다. 매 프레임(일시 정지·로딩 제외,
//   화면 잠금보다 먼저) 손님마다 착석·대화(응대 화면이 그 손님을 다루는 중) 값을 애니메이터에 넣는다.
//   E 대상 거리는 대상의 자식 InteractPoint가 있으면 그 위치로 잰다(IsNearPlayer·NearestToPlayer). 없으면 대상 위치.
//   (송예찬 2026-12-02) 0일차 연습의 단계 잠금·안내 조회는 FirstGuestService.Tutorial.cs에 있다. 여기서는 그 훅만 부른다.
// 단일 손님 조회(VisitId·CurrentVisit·IsSeated 등)는 아직 끝나지 않은 가장 먼저 입장한 손님 기준이다.
// 화면 약속(켜질 때 UIManager에 연결, 꺼질 때 해제):
//   IInteractionPrompt — E 처리(TryInteract)와 같은 순서·조건(준비 물건 → 좌석 안내 → 맞이 → 주방의 MealPrompt)으로 대상과 동작 이름을 낸다.
//                        응대·줌·관찰·요리 화면·일시 정지·로딩 중, 아침 보고·데모 엔딩 단계이면 대상이 없다.
//   IGuestMoods        — 손님 오브젝트마다: 대기 시간이 흐르는 단계(입구 대기·착석)면 기다림,
//                        파견 직후 기준 시간 동안은 서빙 받음(이 시간은 일시 정지·로딩·응대 클로즈업·요리 화면 중에 멈춘다),
//                        끝나 문·계단으로 걷는 중이면 떠남, 그 밖은 없음(방명록으로 가는·쓰는 중 포함). 남은 비율 = 남은 대기 / 대기 한도, 대기 점수는 명단이 낸다.
//                        떠날 때 표정은 싫어하는 맛을 먹었으면 싫음, 아니면 그 방문의 입맛 점수(+ 좋음, 0·없음 보통, − 싫음), 돌려보냄·대기 이탈은 싫음(💡).
//                        퇴장 사유는 명단이 확정한 그 방문의 종료 방식이고, 방문이 없거나 끝나지 않았으면 None.
using System;
using DOB.Define;
using DOB.Systems;
using DOB.UI;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DOB.Manager
{
    /// <summary>손님들의 공간 이동과 플레이어 입력을 담당한다. 방문 단계는 명단이, 손님 표시 데이터는 응대 Presenter가 소유한다.</summary>
    public sealed partial class FirstGuestService : MonoBehaviour, IInteractionPrompt, IGuestMoods
    {
        [Header("Gameplay 씬 연결")]
        [SerializeField] private Transform player;
        /// <summary>그날 명단과 손님 오브젝트를 소유하는 손님 총괄.</summary>
        [SerializeField] private GuestManager guests;
        [SerializeField] private Camera worldCamera;
        /// <summary>평소 화면을 잡는 전경 카메라(Basement의 FollowCamera). 비워 두면 메인 카메라 자리에 고정 전경 카메라를 만든다.</summary>
        [SerializeField] private CinemachineCamera overview;
        /// <summary>전경 카메라 Confiner의 이동 범위(Basement의 CameraBounds). 비워 두면 씬에 저장된 범위를 그대로 쓴다.</summary>
        [SerializeField] private CameraBoundsFitter cameraBounds;
        [SerializeField] private Text guidance;
        [SerializeField] private FirstGuestDialogue dialogue;

        [Header("그레이박스 이동 조정")]
        [Min(0.1f), SerializeField] private float guestSpeed = 3f;
        [Min(0.1f), SerializeField] private float interactionRange = 1.35f;
        [Min(0.1f), SerializeField] private float followDistance = 0.8f;
        /// <summary>식사를 마친 손님이 방명록 물건 앞에 멈추는 수평 거리(m). 서는 기준점(GuestbookStand)이 있으면 쓰지 않는다. 배치 설정이며 💡 가안(이기혁 확인 전).</summary>
        [Min(0f), SerializeField] private float guestbookStandDistance = 0.7f;

        /// <summary>응대 줌인의 시간과 클로즈업 크기·거리 기준값(08.Data).</summary>
        [Header("기획 데이터")]
        [SerializeField] private GuestCloseUpSettings zoom;

        private CharacterController controller;
        private FirstGuestControls controls;
        private PlayerMovementController movement;
        private CinemachineCamera closeUp;
        private float zoomTimer;
        private bool pendingOpen;
        private RestaurantLayout layout;
        private Scene restaurantScene;
        private Scene uiScene;
        private GuestAgent greeting;
        private GuestAgent following;
        private string notice;
        private bool observing;
        private int serviceDay;
        // 이 식당 입장에서 명단 열기를 시도했는지.
        private bool rosterTried;
        // 파견 직후 기쁨 표정을 보일 남은 시간(초). 방문 ID별.
        private readonly System.Collections.Generic.Dictionary<string, float> servedMood = new System.Collections.Generic.Dictionary<string, float>();
        // 방명록 차례: 지금 쓰는(가는 중 포함) 방문과 그 손님이 설 위치, 차례를 기다리는 방문(파견 순서).
        private string writingVisit;
        private Vector3 writingStand;
        private readonly System.Collections.Generic.List<string> writingQueue = new System.Collections.Generic.List<string>();
        // 서빙 뒤 자리에서 먹는 중인 방문과 남은 시간(초). 다 먹어야 방명록 차례에서 일어난다.
        private readonly System.Collections.Generic.Dictionary<string, float> eating = new System.Collections.Generic.Dictionary<string, float>();

        private bool CanSendHome => TutorialSendHome ?? (serviceDay > 1 || dialogue.FirstGuestCanSendHome);
        private ServiceRoster Roster => guests.Roster;
        /// <summary>그날 명단과 손님 오브젝트.</summary>
        public GuestManager Guests => guests;
        // 아직 끝나지 않은 가장 먼저 입장한 손님. 모두 끝났으면 마지막 손님.
        private GuestAgent Primary
        {
            get
            {
                if (!layout || Roster == null) return null;
                foreach (var agent in guests.Agents)
                    if (Roster.Find(agent.VisitId)?.Stage != ServiceVisitStage.Ended)
                        return agent;
                return guests.Agents.Count > 0 ? guests.Agents[guests.Agents.Count - 1] : null;
            }
        }
        /// <summary>단일 손님 조회: 기준 손님의 방문 원고.</summary>
        public GuestDialogueVisit CurrentVisit => Primary?.Visit;
        /// <summary>단일 손님 조회: 기준 손님의 방문 ID. 영업 전에는 null.</summary>
        public string VisitId => Primary?.VisitId;
        /// <summary>단일 손님 조회: 기준 손님의 고정 ID. 방명록·호감은 이 값으로 구분한다.</summary>
        public string GuestId => Primary?.GuestId;
        /// <summary>단일 손님 조회: 기준 손님이 줄에 서서 응대를 열 수 있다.</summary>
        public bool IsWaitingToGreet => Primary is GuestAgent a && a.Move == GuestAgent.Movement.Queued
            && Roster.Find(a.VisitId).Stage == ServiceVisitStage.AtEntrance;
        /// <summary>단일 손님 조회: 기준 손님이 배정된 의자에 도착했다.</summary>
        public bool IsSeated => Primary?.Move == GuestAgent.Movement.Seated;
        /// <summary>단일 손님 조회: 기준 손님의 좌석 기준점.</summary>
        public Transform SeatedAt => IsSeated ? layout.GetSeat(Primary.SeatIndex) : null;
        /// <summary>착석이 완료될 때 방문 ID와 실제 좌석을 한 번 전달한다.</summary>
        public event Action<string, Transform> GuestSeated;
        /// <summary>같은 Restaurant 씬의 주방 상호작용 기준점.</summary>
        public Transform Kitchen => layout ? layout.Kitchen : null;
        /// <summary>같은 Restaurant 씬의 픽업대. 없으면 null.</summary>
        public Transform PickupCounter => layout ? layout.PickupCounter : null;
        /// <summary>픽업대의 화구 i 접시 자리. 없으면 null.</summary>
        public Transform PlatePoint(int index) => layout ? layout.PlatePoint(index) : null;
        /// <summary>맞이·좌석 안내가 아닌 E 입력 처리. 주방·서빙 담당이 성공 여부를 반환한다.</summary>
        public Func<bool> MealInteraction { get; set; }
        /// <summary>현재 조리·서빙 단계에 맞는 안내 문구를 조회한다.</summary>
        public Func<string> MealGuidance { get; set; }
        /// <summary>주방·서빙에서 지금 E의 대상과 동작 이름([E] 표시용). 주방 담당이 연결한다.</summary>
        public Func<(Transform Target, string Action)> MealPrompt { get; set; }
        /// <summary>지금 일차.</summary>
        public int Day => serviceDay;
        /// <summary>주방 메뉴가 열려 있으면 플레이어와 손님 이동을 멈춘다.</summary>
        public Func<bool> KitchenIsOpen { get; set; }
        /// <summary>응대 클로즈업 중인지(맞이 줌인 시작부터 줌아웃이 끝날 때까지). GameManager가 영업 시계 정지 사유로 읽는다.</summary>
        public bool IsCloseUp => observing || zoomTimer > 0f;
        // 화면 밖 식당이 멈추는 동안(응대 클로즈업·요리 화면).
        private bool ScreenPaused => IsCloseUp || KitchenIsOpen?.Invoke() == true;
        /// <summary>지금 하루 단계. 준비 물건 E를 고를 때와 식당 입력을 받는 단계인지 볼 때 읽는다. GameManager가 연결하며, 없으면 준비 물건이 없고 입력은 받는다.</summary>
        public Func<DayPhase> CurrentPhase { get; set; }
        /// <summary>방명록 물건 E. GameManager가 하루 진행 화면의 방명록 열기를 연결한다.</summary>
        public Action OpenGuestbook { get; set; }
        /// <summary>그 방문의 방명록 작성 시작 요청. GameManager가 그날 방명록(GuestbookLog.StartWriting)에 잇는다. 시작했으면 true, 연결이 없으면 false.</summary>
        public Func<string, bool> StartWriting { get; set; }

        private enum PrepObject { None, NoticeBoard, OrderLedger, Guestbook }

        /// <summary>BasementUI가 준비되면 GameManager가 서비스 활성화 전에 HUD와 응대 Presenter, 일차, 그 일차의 입소문 추가 인원을 전달한다.</summary>
        public void ConnectHud(Text label, FirstGuestDialogue presenter, int day)
        {
            guidance = label;
            dialogue = presenter;
            serviceDay = day;
        }

        /// <summary>그 방문이 의자에 앉아 있으면 좌석 기준점, 아니면 null.</summary>
        public Transform SeatOf(string visitId) =>
            guests.Find(visitId) is GuestAgent a && a.Move == GuestAgent.Movement.Seated ? layout.GetSeat(a.SeatIndex) : null;

        /// <summary>플레이어 상호작용 반경 안의 가장 가까운 착석 손님의 방문 ID. 없으면 null.</summary>
        public string NearestSeatedVisit()
        {
            GuestAgent nearest = null;
            float best = float.MaxValue;
            foreach (var agent in guests.Agents)
            {
                var seat = SeatOf(agent.VisitId);
                if (!seat || !Near(player, seat, interactionRange)) continue;
                float distance = (seat.position - player.position).sqrMagnitude;
                if (distance < best) { best = distance; nearest = agent; }
            }
            return nearest ? nearest.VisitId : null;
        }

        private void OnEnable()
        {
            if (!player || !guests || !worldCamera || !guidance || !dialogue || !zoom)
            {
                Debug.LogError("[DOB] 손님 응대에 필요한 Gameplay 연결, 클로즈업 데이터 또는 프로젝트 입력이 없습니다.", this);
                enabled = false;
                return;
            }

            controller = player.GetComponent<CharacterController>();
            controls = player.GetComponent<FirstGuestControls>();
            movement = player.GetComponent<PlayerMovementController>();
            if (!controller || !controls || !movement)
            {
                Debug.LogError("[DOB] 플레이어 프리팹의 이동·입력 컴포넌트를 확인하세요.", this);
                enabled = false;
                return;
            }
            BuildCameraRig();

            dialogue.BindActions(RequestFollow, RequestSendHome);
            uiScene = dialogue.gameObject.scene;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            if (!TryBindRestaurant(gameObject.scene))
                TryBindRestaurant(SceneManager.GetSceneByName(BasementComposition.RestaurantScene));
            UIManager.ConnectInteractionPrompt(this);
            UIManager.ConnectGuestMoods(this);
        }

        private void OnDisable()
        {
            UIManager.DisconnectInteractionPrompt(this);
            UIManager.DisconnectGuestMoods(this);
            servedMood.Clear();
            eating.Clear();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            if (dialogue)
                dialogue.BindActions(null, null);
            EndService();
            uiScene = default;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene == gameObject.scene || scene.name == BasementComposition.RestaurantScene)
                TryBindRestaurant(scene);
        }

        private void OnSceneUnloaded(Scene scene)
        {
            if (scene == uiScene)
                enabled = false;
            else if (scene == restaurantScene)
                EndService();
        }

        private bool TryBindRestaurant(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded || layout)
                return false;

            // 씬을 가로지르는 참조는 직렬화할 수 없으므로 지정된 씬의 루트 계약만 한 번 해석한다.
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root.TryGetComponent<RestaurantLayout>(out var candidate))
                    continue;
                if (!candidate.IsReady)
                {
                    Debug.LogError("[DOB] RestaurantLayout의 배치 기준점·바닥 연결을 확인하세요.", candidate);
                    return false;
                }
                layout = candidate;
                restaurantScene = scene;
                notice = null;
                rosterTried = false;
                controller.enabled = false;
                player.SetPositionAndRotation(layout.PlayerSpawn.position, layout.PlayerSpawn.rotation);
                controller.enabled = true;
                movement.EnterRestaurant(worldCamera, layout, CanMovePlayer);
                if (cameraBounds)
                    cameraBounds.Fit(layout.FloorBounds);
                OpenRosterInService();
                return true;
            }
            return false;
        }

        // 명단은 영업 단계에서 한 번 연다. 준비 단계에는 식당만 걷는다(첫 입장 대기가 0이어도 손님이 미리 들어오지 않게).
        // 하루 단계 연결이 없으면(GameManager 없이 씬만 실행) 바로 연다. 실패하면 오류를 한 번만 남기고 다시 시도하지 않는다.
        private void OpenRosterInService()
        {
            if (!layout || rosterTried || (CurrentPhase != null && CurrentPhase() != DayPhase.Service))
                return;
            rosterTried = true;
            if (guests.BeginService(serviceDay, layout.GuestEntrance))
                guests.VisitEnded += OnVisitEnded;
        }

        private void EndService()
        {
            // 걸어가던·쓰던·기다리던 손님의 글은 시간만으로 완성되게 한다. 남겨 두면 글이 끝내 완성되지 않아 마감이 막힌다.
            if (writingVisit != null)
                RequestWriting(writingVisit);
            foreach (string visitId in writingQueue)
                RequestWriting(visitId);
            writingVisit = null;
            writingQueue.Clear();
            foreach (string visitId in eating.Keys)
                if (guests && guests.Find(visitId) is GuestAgent eater && eater) eater.Eating = false;
            eating.Clear();
            if (movement)
                movement.LeaveRestaurant();
            if (layout && dialogue)
                dialogue.CancelDialogue();
            if (guests)
            {
                guests.VisitEnded -= OnVisitEnded;
                if (layout)
                    foreach (var agent in guests.Agents)
                        if (agent) layout.Release(agent.SeatIndex, agent.VisitId);
                guests.EndService();
            }
            RestoreCamera();
            zoomTimer = 0f;
            UIManager.IsCloseUp = false;
            pendingOpen = false;
            if (guidance)
                guidance.text = string.Empty;
            layout = null;
            greeting = null;
            following = null;
            restaurantScene = default;
        }

        private void Update()
        {
            if (!layout || Time.timeScale <= 0f || SceneLoadService.IsLoading)
                return;
            // 줌인 · 응대 · 줌아웃 동안 화면 HUD를 숨긴다 (이슈 #76 홍준우 10)
            UIManager.IsCloseUp = IsCloseUp;
            OpenRosterInService();
            bool paused = ScreenPaused;
            // 표정 시간은 영업 시계처럼 응대·요리 화면 동안 멈춘다. 일시 정지·로딩 검사 뒤라는 순서는 그대로 둔다.
            TickServedMood(paused ? 0f : Time.deltaTime);
            // 대화 값은 응대 화면이 열린 동안 켜져야 하므로 화면 잠금보다 먼저 넣는다. 맞이 중인 손님은 응대 화면의 일부라 멈추지 않는다.
            bool talking = greeting && dialogue && dialogue.BlocksWorldInput;
            foreach (var agent in guests.Agents)
                if (agent) agent.Animate(talking && agent == greeting, paused && agent != greeting);
            if (zoomTimer > 0f)
            {
                zoomTimer -= Time.deltaTime;
                guidance.text = string.Empty;
                if (zoomTimer > 0f)
                    return;
                if (pendingOpen)
                {
                    pendingOpen = false;
                    // 줌인을 마친 뒤에야 응대 화면을 연다. 열 수 없으면 손님을 줄로 되돌리고 전경으로 돌아간다.
                    if (!dialogue.TryOpenVisit(greeting.Visit, CanSendHome))
                    {
                        EndGreeting();
                        RestoreCamera();
                    }
                    return;
                }
            }
            if (dialogue.BlocksWorldInput || KitchenIsOpen?.Invoke() == true)
            {
                guidance.text = string.Empty;
                return;
            }
            if (observing)
            {
                // 응대가 닫혔다. 줌아웃이 끝날 때까지 한 번 더 잠근다.
                EndGreeting();
                RestoreCamera();
                return;
            }
            AdvanceGuests(Time.deltaTime);
            RefreshGuidance();

            if (controls.InteractPressed && !UIManager.IsScreenOpen)
                TryInteract();
        }

        // 준비 단계의 문패·장부·방명록, 마감 단계의 방명록 중 반경 안 가장 가까운 물건. 영업 등 다른 단계는 없음.
        private PrepObject NearestPrepObject(out Transform target)
        {
            target = null;
            var phase = CurrentPhase?.Invoke();
            if (phase != DayPhase.Preparation && phase != DayPhase.Closing)
                return PrepObject.None;
            var found = PrepObject.None;
            float best = float.MaxValue;
            void Consider(Transform candidate, PrepObject kind, ref Transform chosen)
            {
                if (!candidate || !Near(player, candidate, interactionRange))
                    return;
                float distance = (candidate.position - player.position).sqrMagnitude;
                if (distance >= best)
                    return;
                best = distance;
                found = kind;
                chosen = candidate;
            }
            if (phase == DayPhase.Preparation)
            {
                Consider(layout.NoticeBoard, PrepObject.NoticeBoard, ref target);
                // 입구 옆 영업 팻말은 문패와 같은 물건으로 본다(더 가까운 쪽이 대상).
                Consider(layout.OpenSign, PrepObject.NoticeBoard, ref target);
                Consider(layout.OrderLedger, PrepObject.OrderLedger, ref target);
            }
            Consider(layout.Guestbook, PrepObject.Guestbook, ref target);
            return found;
        }

        // 💡 동작 이름 가안. 화면 문구는 홍준우 확인.
        private static string PrepAction(PrepObject kind) =>
            kind == PrepObject.NoticeBoard ? "문패 보기" : kind == PrepObject.OrderLedger ? "장부 보기" : "방명록 보기";

        private bool OpenPrepObject(PrepObject kind)
        {
            switch (kind)
            {
                case PrepObject.NoticeBoard: return UIManager.OpenPrepScreen(PrepScreen.DoorSign);
                case PrepObject.OrderLedger: return UIManager.OpenPrepScreen(PrepScreen.Market);
                case PrepObject.Guestbook when OpenGuestbook != null: OpenGuestbook(); return true;
                default: return false;
            }
        }

        // 안내·돌려보냄 없이 닫힌 응대면 명단이 그 손님을 입구 대기로 되돌린다. 이미 다른 단계면 거절되어 그대로다.
        private void EndGreeting()
        {
            if (greeting)
                Roster?.TryCancelGreeting(greeting.VisitId);
            greeting = null;
        }

        // 이동 방향이 카메라 정면 기준이라 카메라가 블렌드되는 동안에도 이동을 막는다.
        private bool CanMovePlayer() =>
            layout && !SceneLoadService.IsLoading && zoomTimer <= 0f && !observing && !dialogue.BlocksWorldInput
            && KitchenIsOpen?.Invoke() != true && !UIManager.IsScreenOpen && PhaseTakesInput;

        // 아침 보고·데모 엔딩 화면 뒤의 식당에는 입력이 닿지 않는다. 하루 단계 연결이 없으면(null) 받는다.
        private bool PhaseTakesInput => !UIManager.NotebookBlocksUnderlyingInput && CurrentPhase?.Invoke() is not (DayPhase.MorningReport or DayPhase.DemoEnding);

        private void TickServedMood(float dt)
        {
            if (servedMood.Count > 0)
                foreach (string id in new System.Collections.Generic.List<string>(servedMood.Keys))
                    if ((servedMood[id] -= dt) <= 0f) servedMood.Remove(id);
        }

        private void AdvanceGuests(float dt)
        {
            TickEating(dt);
            AdvanceGuestbookTurn();
            int queueIndex = 0;
            foreach (var agent in guests.Agents)
            {
                switch (agent.Move)
                {
                    case GuestAgent.Movement.Entering:
                    case GuestAgent.Movement.Queued:
                        bool arrived = agent.WalkTo(QueuePosition(queueIndex++), guestSpeed, dt);
                        agent.Move = arrived ? GuestAgent.Movement.Queued : GuestAgent.Movement.Entering;
                        break;
                    case GuestAgent.Movement.Following:
                        var offset = agent.transform.position - player.position;
                        offset.y = 0f;
                        if (offset.magnitude > followDistance)
                            agent.WalkTo(player.position + offset.normalized * followDistance, guestSpeed, dt);
                        break;
                    case GuestAgent.Movement.ToSeat:
                        var seat = layout.GetSeat(agent.SeatIndex);
                        if (!seat)
                        {
                            layout.Release(agent.SeatIndex, agent.VisitId);
                            agent.SeatIndex = -1;
                            agent.Move = GuestAgent.Movement.Following;
                            if (!following) following = agent;
                        }
                        else if (agent.WalkTo(seat.position, guestSpeed, dt))
                        {
                            agent.SitAt(seat);
                            Roster.TrySeat(agent.VisitId);
                            GuestSeated?.Invoke(agent.VisitId, seat);
                        }
                        break;
                    case GuestAgent.Movement.ToGuestbook:
                        if (!agent.IsStandingUp(dt) && agent.WalkTo(writingStand, guestSpeed, dt))
                            ArriveAtGuestbook(agent);
                        break;
                    case GuestAgent.Movement.Writing:
                        // 서 있는 자세로 쓰도록 WalkTo를 부르지 않는다(Speed 0).
                        break;
                    case GuestAgent.Movement.ToExit:
                        // 좌석에서 떠나면 일어나기 모션이 끝날 때까지 제자리에 둔다.
                        if (!agent.IsStandingUp(dt) && agent.WalkTo(layout.GuestEntrance.position, guestSpeed, dt))
                            Hide(agent);
                        break;
                    case GuestAgent.Movement.ToStairs:
                        if (agent.IsStandingUp(dt))
                            break;
                        var stairs = agent.StairsStep == 0 ? layout.StairsExit : layout.StairsDown(agent.StairsStep - 1);
                        // 계단 점이 사라졌으면(씬 편집 중) 더 내려가지 않고 그 자리에서 끝낸다.
                        if (!stairs || agent.WalkTo(stairs.position, guestSpeed, dt))
                        {
                            if (stairs && agent.StairsStep < layout.StairsDownCount)
                                agent.StairsStep++;
                            else
                                Hide(agent);
                        }
                        break;
                }
            }
        }

        private static void Hide(GuestAgent agent)
        {
            agent.Move = GuestAgent.Movement.Gone;
            agent.gameObject.SetActive(false);
        }

        // 쓰는 손님이 사라졌으면 글만 시작하고, 쓰는 손님이 없으면 차례 목록 맨 앞 손님을 방명록으로 보낸다.
        private void AdvanceGuestbookTurn()
        {
            if (writingVisit != null && !guests.Find(writingVisit))
            {
                RequestWriting(writingVisit);
                writingVisit = null;
            }
            while (writingVisit == null && writingQueue.Count > 0)
            {
                // 맨 앞 손님이 아직 먹는 중이면 그 뒤 손님도 기다린다(서빙한 순서대로 일어난다).
                if (eating.ContainsKey(writingQueue[0]))
                    break;
                string next = writingQueue[0];
                writingQueue.RemoveAt(0);
                var agent = guests.Find(next);
                if (!agent || agent.Move != GuestAgent.Movement.Seated || !layout.Guestbook)
                {
                    TryDepartForDungeon(next);
                    RequestWriting(next);
                    notice = DispatchedNotice;
                    continue;
                }
                layout.Release(agent.SeatIndex, next);
                agent.SeatIndex = -1;
                writingStand = GuestbookStandPoint(agent.transform.position);
                writingVisit = next;
                agent.Leave(GuestAgent.Movement.ToGuestbook);
            }
        }

        // 먹는 시간을 줄이고 다 먹은 손님은 먹는 동작을 끝낸다. 손님 오브젝트가 사라졌으면 기다리지 않는다.
        private void TickEating(float dt)
        {
            if (eating.Count == 0)
                return;
            foreach (string visitId in new System.Collections.Generic.List<string>(eating.Keys))
            {
                var agent = guests.Find(visitId);
                if (agent && (eating[visitId] -= dt) > 0f)
                    continue;
                eating.Remove(visitId);
                if (agent) agent.Eating = false;
            }
        }

        // 서빙받은 손님이 자리에서 먹기 시작한다. 먹는 시간이 0이면 바로 일어날 수 있다.
        private void StartEating(GuestAgent agent)
        {
            float seconds = guests.EatingSeconds;
            if (seconds <= 0f)
                return;
            eating[agent.VisitId] = seconds;
            agent.Eating = true;
        }

        // 방명록 앞에 설 위치. 기준점이 있으면 그 위치, 없으면 방명록 앞면(물건 회전)에서 멈춤 거리만큼 떨어진 바닥.
        // 손님 쪽 방향을 쓰면 좌석 위치에 따라 옆 물건(술통) 안에 서므로 물건이 놓인 방향을 따른다.
        // 식당 모델은 로컬 -Z가 앞면이다(바르코 → Blender +Y → Unity -Z 내보내기 규격). 앞면이 수평으로 0이면 손님 쪽으로 대신한다.
        // 물건 높이를 쓰면 손님이 떠오르므로 높이는 식당 바닥이다(Following의 플레이어 앞 지점과 같은 방식).
        private Vector3 GuestbookStandPoint(Vector3 from)
        {
            if (layout.GuestbookStand)
                return layout.GuestbookStand.position;
            var book = layout.Guestbook.position;
            var front = -layout.Guestbook.forward;
            front.y = 0f;
            if (front.sqrMagnitude < 0.0001f)
            {
                front = from - book;
                front.y = 0f;
            }
            var point = book + front.normalized * guestbookStandDistance;
            point.y = layout.GroundedPivotY(0f);
            return point;
        }

        // 방명록을 바라보고 쓰기 시작한다. 시작할 글이 없으면(이미 완성됐거나 등록되지 않음) 기다리지 않고 바로 다 쓴 것으로 본다.
        private void ArriveAtGuestbook(GuestAgent agent)
        {
            var look = layout.GuestbookStand ? layout.GuestbookStand.forward
                : layout.Guestbook ? layout.Guestbook.position - agent.transform.position : agent.transform.forward;
            look.y = 0f;
            if (look.sqrMagnitude > 0.0001f)
                agent.transform.rotation = Quaternion.LookRotation(look);
            agent.Move = GuestAgent.Movement.Writing;
            if (!RequestWriting(agent.VisitId))
                FinishWriting(agent.VisitId);
        }

        private bool RequestWriting(string visitId) => StartWriting?.Invoke(visitId) == true;

        /// <summary>그 방문의 방명록 글이 완성됐다(GameManager가 완성 알림으로 부른다). 지금 쓰는 손님이면 계단으로 보내 다음 차례를 연다. 그 밖은 무시한다.</summary>
        public void FinishWriting(string visitId)
        {
            if (visitId == null || visitId != writingVisit)
                return;
            writingVisit = null;
            var agent = guests ? guests.Find(visitId) : null;
            if (agent)
            {
                agent.Leave(GuestAgent.Movement.ToStairs);
                notice = DispatchedNotice;
            }
        }

        private const string DispatchedNotice = "식사를 마친 손님이 던전으로 내려갔어요.";

        // shortcut: 줄 위치를 GreetingPoint에서 입구 쪽으로 줄 간격씩 뒤로 계산한다. Restaurant에 줄 기준점이 생기면 그 Transform으로 바꾼다.
        private Vector3 QueuePosition(int index)
        {
            var front = layout.GreetingPoint.position;
            var back = layout.GuestEntrance.position - front;
            back.y = 0f;
            return index == 0 || back.sqrMagnitude < 0.0001f ? front : front + back.normalized * (guests.QueueSpacing * index);
        }

        // E 입력과 [E] 표시가 함께 쓰는 「지금 상호작용할 수 있는가」.
        private bool CanInteract => isActiveAndEnabled && layout && Time.timeScale > 0f && !SceneLoadService.IsLoading && !dialogue.BlocksWorldInput
            && zoomTimer <= 0f && !observing && KitchenIsOpen?.Invoke() != true && PhaseTakesInput;

        // 따라오는 손님을 앉힐 수 있는 빈 자리 번호. 없으면 -1.
        private int FollowingSeat()
        {
            if (!following)
                return -1;
            int nearest = layout.FindNearbySeat(player.position, interactionRange);
            var seat = layout.GetSeat(nearest);
            return seat && !layout.IsOccupied(nearest) && Near(following.transform, seat, interactionRange + followDistance) ? nearest : -1;
        }

        // ---- IInteractionPrompt ----
        Transform IInteractionPrompt.Target => Prompt().Target;
        string IInteractionPrompt.Action => Prompt().Action;

        private (Transform Target, string Action) Prompt()
        {
            if (!CanInteract)
                return (null, null);
            var prep = NearestPrepObject(out var prepTarget);
            if (prep != PrepObject.None)
                return (prepTarget, PrepAction(prep));
            if (Roster == null)
                return (null, null);
            int seat = FollowingSeat();
            if (seat >= 0)
                return (layout.GetSeat(seat), $"{seat + 1}번 자리 안내");
            if (NearestQueued() is GuestAgent waiting)
                return (waiting.transform, "맞이하기");
            return MealPrompt?.Invoke() ?? (null, null);
        }

        // ---- IGuestMoods ----
        int IGuestMoods.Count => layout && Roster != null ? guests.Agents.Count : 0;
        Transform IGuestMoods.GuestAt(int index) => MoodAgent(index) is GuestAgent agent && agent.gameObject.activeSelf ? agent.transform : null;
        GuestMoodState IGuestMoods.StateAt(int index)
        {
            var agent = MoodAgent(index);
            var visit = agent ? Roster.Find(agent.VisitId) : null;
            if (visit == null || agent.Move == GuestAgent.Movement.Gone)
                return GuestMoodState.None;
            if (servedMood.ContainsKey(visit.VisitId))
                return GuestMoodState.Served;
            // 응대 화면은 IsScreenOpen에 들지 않아 말풍선이 그 위에 그려지므로 맞이 중에는 띄우지 않는다(맞이 중에는 대기 시간도 멈춘다).
            if (visit.Stage == ServiceVisitStage.AtEntrance || visit.Stage == ServiceVisitStage.Guided || visit.Stage == ServiceVisitStage.Seated)
                return GuestMoodState.Waiting;
            // 맛 소감은 방명록으로 걸어갈 때부터 보인다. 쓰는 동안은 「쓰는 중」, 계단으로 갈 때 다시 맛 소감 (#102 어색한 곳 2)
            if (agent.Move == GuestAgent.Movement.Writing)
                return GuestMoodState.Writing;
            return agent.Move == GuestAgent.Movement.ToExit || agent.Move == GuestAgent.Movement.ToGuestbook || agent.Move == GuestAgent.Movement.ToStairs
                ? GuestMoodState.Leaving : GuestMoodState.None;
        }
        float IGuestMoods.PatienceLeftAt(int index) =>
            MoodVisit(index) is ServiceVisit visit ? Mathf.Clamp01(Roster.PatienceLeft(visit) / guests.LeaveAfterSeconds) : 0f;
        int IGuestMoods.WaitScoreAt(int index) => MoodVisit(index) is ServiceVisit visit ? Roster.WaitScoreNow(visit) : 0;
        TasteReaction IGuestMoods.ReactionAt(int index)
        {
            var visit = MoodVisit(index);
            if (visit == null || visit.End == ServiceVisitEnd.None)
                return TasteReaction.Neutral;
            if (visit.End != ServiceVisitEnd.Dispatched)
                return TasteReaction.Dislike;
            // 싫어하는 맛을 먹었으면 입맛 점수와 관계없이 싫음(disliked-taste).
            if (visit.AteDisliked)
                return TasteReaction.Dislike;
            int taste = visit.TasteScore ?? 0;
            return taste > 0 ? TasteReaction.Like : taste < 0 ? TasteReaction.Dislike : TasteReaction.Neutral;
        }

        ServiceVisitEnd IGuestMoods.EndAt(int index) => MoodVisit(index)?.End ?? ServiceVisitEnd.None;

        private GuestAgent MoodAgent(int index) =>
            layout && Roster != null && index >= 0 && index < guests.Agents.Count ? guests.Agents[index] : null;
        private ServiceVisit MoodVisit(int index) => MoodAgent(index) is GuestAgent agent ? Roster.Find(agent.VisitId) : null;

        /// <summary>E와 같은 진입점. 준비 물건·좌석 안내·손님 맞이·주방 상호작용 중 하나가 성공하면 true.</summary>
        public bool TryInteract()
        {
            if (!CanInteract)
                return false;

            var prep = NearestPrepObject(out _);
            if (prep != PrepObject.None)
                return OpenPrepObject(prep);
            if (Roster == null)
                return false;

            int nearest = FollowingSeat();
            if (nearest >= 0)
            {
                if (layout.TryAssign(nearest, following.VisitId))
                {
                    following.SeatIndex = nearest;
                    following.Move = GuestAgent.Movement.ToSeat;
                    following = null;
                    return true;
                }
            }

            var waiting = NearestQueued();
            if (waiting && Roster.TryBeginGreeting(waiting.VisitId))
            {
                greeting = waiting;
                ObserveGuest();
                guidance.text = string.Empty;
                return true;
            }
            return MealInteraction?.Invoke() == true;
        }

        // 줄 위치에 도착해 맞이를 기다리는 손님 중 플레이어에게 가장 가까운 손님.
        private GuestAgent NearestQueued()
        {
            GuestAgent nearest = null;
            float best = float.MaxValue;
            foreach (var agent in guests.Agents)
            {
                if (agent.Move != GuestAgent.Movement.Queued || Roster.Find(agent.VisitId).Stage != ServiceVisitStage.AtEntrance
                    || !Near(player, agent.transform, interactionRange) || TutorialBlocksGreeting(agent))
                    continue;
                float distance = (agent.transform.position - player.position).sqrMagnitude;
                if (distance < best) { best = distance; nearest = agent; }
            }
            return nearest;
        }

        private string RequestFollow(string id)
        {
            if (!CanRespond(id))
                return "지금은 이 손님을 안내할 수 없어요.";
            if (following)
                return "다른 손님을 먼저 자리로 안내하세요.";
            if (TutorialFollowBlock() is string wait)
                return wait;
            if (!layout.HasFreeSeat())
                return "지금은 빈 자리가 없어요.";
            if (!Roster.TryGuide(greeting.VisitId))
                return "지금은 이 손님을 안내할 수 없어요.";
            greeting.Move = GuestAgent.Movement.Following;
            following = greeting;
            return null;
        }

        private string RequestSendHome(string id)
        {
            if (!CanRespond(id) || !CanSendHome || !Roster.TryEnd(greeting.VisitId, ServiceVisitEnd.SentHome))
                return "지금은 이 손님을 돌려보낼 수 없어요.";
            return null;
        }

        private void OnVisitEnded(string visitId, ServiceVisitEnd end)
        {
            if (end == ServiceVisitEnd.Dispatched)
            {
                servedMood[visitId] = guests.ServedMoodSeconds;
                // 앉아 있던 손님은 자리에서 먹은 뒤 방명록 차례를 기다린다(좌석은 출발할 때 푼다).
                // 방명록 물건이 없으면 차례 처리에서 먹은 뒤 바로 계단으로 가고 글은 시간만 지나면 완성된다.
                // 「던전으로 내려갔어요」는 손님이 실제로 계단으로 갈 때 띄운다 (#102 어색한 곳 3).
                if (layout && guests.Find(visitId) is GuestAgent seated && seated && seated.Move == GuestAgent.Movement.Seated)
                {
                    StartEating(seated);
                    writingQueue.Add(visitId);
                }
                else
                {
                    TryDepartForDungeon(visitId);
                    RequestWriting(visitId);
                    notice = DispatchedNotice;
                }
                return;
            }
            notice = end == ServiceVisitEnd.SentHome ? "손님을 돌려보냈어요." : "기다리다 지친 손님이 떠났어요.";
            var agent = guests.Find(visitId);
            if (!agent || agent.Move >= GuestAgent.Movement.ToExit)
                return;
            layout.Release(agent.SeatIndex, visitId);
            agent.SeatIndex = -1;
            if (following == agent) following = null;
            agent.Leave(GuestAgent.Movement.ToExit);
        }

        /// <summary>착석한 그 방문의 좌석을 해제하고 계단으로 보낸다. 앉아 있지 않으면 false.</summary>
        public bool TryDepartForDungeon(string visitId)
        {
            var agent = guests.Find(visitId);
            if (!layout || !agent || agent.Move != GuestAgent.Movement.Seated || !layout.StairsExit)
                return false;
            layout.Release(agent.SeatIndex, visitId);
            agent.SeatIndex = -1;
            agent.Leave(GuestAgent.Movement.ToStairs);
            return true;
        }

        /// <summary>수동 저장을 불러올 때 앉아 있던 방문을 그 좌석에 바로 앉힌다. 좌석이 없거나 차 있으면 false. 착석 알림은 보내지 않는다.</summary>
        public bool RestoreSeated(string visitId, int seatIndex)
        {
            var agent = guests.Find(visitId);
            var seat = layout ? layout.GetSeat(seatIndex) : null;
            if (!agent || !seat || !layout.TryAssign(seatIndex, visitId))
                return false;
            agent.SeatIndex = seatIndex;
            agent.SitAt(seat);
            return true;
        }

        /// <summary>수동 저장을 불러올 때 안내 중이던 방문을 되살린다(데모 검수 4번). 좌석을 고른 뒤였으면 그 좌석으로 다시 걷게 하고,
        /// 아니면(또는 그 좌석이 없거나 찼으면) 플레이어를 따라오게 한다. 이미 따라오는 손님이 있으면 false. 착석 알림은 도착할 때 한 번 보낸다.</summary>
        public bool RestoreGuided(string visitId, int seatIndex)
        {
            var agent = guests.Find(visitId);
            if (!agent)
                return false;
            if (seatIndex >= 0 && layout && layout.GetSeat(seatIndex) && layout.TryAssign(seatIndex, visitId))
            {
                agent.SeatIndex = seatIndex;
                agent.Move = GuestAgent.Movement.ToSeat;
                return true;
            }
            if (following)
                return false;
            agent.SeatIndex = -1;
            agent.Move = GuestAgent.Movement.Following;
            following = agent;
            return true;
        }

        /// <summary>현재 플레이어가 지정된 주방·좌석의 월드 상호작용 반경에 있는지 검사한다.</summary>
        public bool IsNearPlayer(Transform target) => layout && target && Near(player, InteractPointOf(target), interactionRange);

        /// <summary>반경 안에 든 대상 중 플레이어와 가장 가까운 것(InteractPoint 기준). 없으면 null.</summary>
        public Transform NearestToPlayer(System.Collections.Generic.IEnumerable<Transform> targets)
        {
            Transform nearest = null;
            float best = float.MaxValue;
            foreach (var target in targets)
            {
                if (!IsNearPlayer(target))
                    continue;
                var offset = InteractPointOf(target).position - player.position;
                float distance = offset.x * offset.x + offset.z * offset.z;
                if (distance < best) { best = distance; nearest = target; }
            }
            return nearest;
        }

        // 기구 프리팹의 상호작용 지점. 없으면 대상 자신.
        private static Transform InteractPointOf(Transform target)
        {
            var point = target.Find("InteractPoint");
            return point ? point : target;
        }

        private bool CanRespond(string id) => layout && Time.timeScale > 0f && !SceneLoadService.IsLoading && greeting
            && Roster.Find(greeting.VisitId).Stage == ServiceVisitStage.Greeting && !string.IsNullOrEmpty(id)
            && id == greeting.GuestId && Near(player, greeting.transform, interactionRange);

        private static bool Near(Transform first, Transform second, float range)
        {
            var offset = first.position - second.position;
            return offset.x * offset.x + offset.z * offset.z <= range * range;
        }

        // shortcut: 클로즈업 카메라는 런타임에 만든다. 씬에서 클로즈업 샷도 직접 잡아야 하면 전경처럼 직렬화 참조로 받도록 바꾼다.
        private void BuildCameraRig()
        {
            if (closeUp)
                return;
            if (!worldCamera.TryGetComponent<CinemachineBrain>(out var brain))
                brain = worldCamera.gameObject.AddComponent<CinemachineBrain>();
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, zoom.ZoomSeconds);

            var lens = LensSettings.FromCamera(worldCamera);
            // 씬에 전경 카메라가 없으면 지금의 메인 카메라 그대로 고정 전경을 만든다. 평소 화면이 달라지지 않는다.
            if (!overview)
            {
                overview = NewCamera("OverviewCamera", lens);
                overview.transform.SetPositionAndRotation(worldCamera.transform.position, worldCamera.transform.rotation);
            }

            // 직교↔원근은 부드럽게 블렌드되지 않으므로 투영 방식은 전경과 같게 두고 크기·위치만 좁힌다.
            lens.OrthographicSize = zoom.OrthographicSize;
            // 얼굴 바로 앞에 서므로 기본 근평면이면 얼굴이 잘린다.
            lens.NearClipPlane = 0.01f;
            closeUp = NewCamera("GuestCloseUpCamera", lens);
            closeUp.gameObject.SetActive(false);
        }

        private CinemachineCamera NewCamera(string cameraName, LensSettings lens)
        {
            var shot = new GameObject(cameraName).AddComponent<CinemachineCamera>();
            shot.transform.SetParent(transform, false);
            shot.Lens = lens;
            return shot;
        }

        private void ObserveGuest()
        {
            // 플레이어가 선 곳과 무관하게 항상 손님 얼굴 정면에서 바라본다. 얼굴 기준점이 없으면 손님 루트를 쓴다.
            var body = greeting.transform;
            var face = greeting.Face ? greeting.Face : body;
            closeUp.transform.SetPositionAndRotation(face.position + body.forward * zoom.Distance, Quaternion.LookRotation(-body.forward));
            // 우선순위가 같으면 나중에 켜진 카메라가 선택되어 Brain이 전경에서 블렌드한다.
            closeUp.gameObject.SetActive(true);
            observing = true;
            pendingOpen = true;
            zoomTimer = zoom.ZoomSeconds;
        }

        private void RestoreCamera()
        {
            if (!observing)
                return;
            if (closeUp)
                closeUp.gameObject.SetActive(false);
            observing = false;
            pendingOpen = false;
            zoomTimer = zoom.ZoomSeconds;
        }

        private void RefreshGuidance()
        {
            if (following)
            {
                int nearest = layout.FindNearbySeat(player.position, interactionRange);
                var seat = layout.GetSeat(nearest);
                if (!seat)
                    guidance.text = "손님을 빈 자리로 안내하세요.";
                else if (layout.IsOccupied(nearest))
                    guidance.text = "이미 사용 중인 자리예요. 빈 자리로 안내하세요.";
                else if (!Near(following.transform, seat, interactionRange + followDistance))
                    guidance.text = "손님이 따라올 때까지 기다리세요.";
                else
                    guidance.text = $"E를 눌러 {nearest + 1}번 자리에 손님을 안내하세요.";
                return;
            }
            if (NearestQueued())
            {
                guidance.text = "E를 눌러 손님을 맞이하세요.";
                return;
            }
            string mealHint = MealGuidance?.Invoke();
            if (!string.IsNullOrEmpty(mealHint))
            {
                guidance.text = mealHint;
                return;
            }
            guidance.text = notice ?? string.Empty;
            foreach (var agent in guests.Agents)
            {
                if (agent.Move <= GuestAgent.Movement.Queued)
                {
                    guidance.text = "WASD로 움직여 입구의 손님에게 다가가세요.";
                    return;
                }
                if (agent.Move == GuestAgent.Movement.ToSeat)
                    guidance.text = "손님이 자리로 가고 있어요.";
                else if (agent.Move == GuestAgent.Movement.Seated)
                    guidance.text = $"손님이 {agent.SeatIndex + 1}번 자리에 앉았어요.";
            }
        }
    }
}
