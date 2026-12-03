// =====================================================================
// GameManager — Gameplay 하루 진행의 진입점
// 역할   : 씬 조립이 끝난 뒤 하루를 연다. 하루 단계(DayCycle)·방명록(RelationshipManager)·하루 진행 화면(DayFlowPresenter)을
//          연결하고, 단계에 맞춰 응대·주방을 켜고, 마감 정산과 수동 저장을 처리한다.
//          금화·양념·던전 재료는 EconomyManager, 방문 결과·귀환 보고·층 진행은 SettlementManager, 마감 정산 저장은 SaveManager,
//          레시피 기준·열린 레시피는 KitchenManager, 하루 단계는 DayCycle이 소유하며 여기서 따로 보관하지 않는다.
// 호출자 : BasementComposition (Prepare → 로딩 화면 닫힘 → StartService)
// 호출   : DayCycle, DayFlowPresenter, RelationshipManager, SettlementManager, EconomyManager, FirstGuestService,
//          FirstGuestKitchen, GuestManager(명단), ServicePauseReasons, SaveManager, FirstServiceSaveStore, BasementPauseMenu,
//          BasementComposition.EnterDay, UIManager(ConnectEconomy·ConnectDay), SoundManager(단계 BGM·성공 효과음)
// 상태   : 현재 일차의 DayCycle, 일차 시작 스냅샷, 새 진행 여부, 영업 정지 사유 (정산 결과는 SaveManager가 보관)
// 의사코드:
//   Prepare  — 연결이 하나라도 없으면 아무것도 바꾸지 않고 실패. 주방·마감 버튼을 UI에 연결하고 시작 스냅샷으로 주방을 연다.
//              스냅샷의 금화·양념·던전 재료·어제 번 금화·얻은 적 있는 재료로 경제를(새 게임은 시장 기준의 시작 값), 미처리 귀환 보고·층 진행과
//              경제의 일차 시작 재료 기록으로 오늘 아침 보고를 연다(처음 얻는 재료 판별).
//              시장은 준비 단계에서만 열리게 연결한다.
//              (이슈 #64 3번) Restaurant 씬의 배치를 찾아 좌석 외형을 맞추고, 주방 기준에 이어 화구 외형·연출을 맞춘다.
//              (이슈 #82 PR 3b) 경제가 스냅샷의 좌석 수·소품으로 가진 좌석·소품을 열고, 배치에 SetOpenSeats(가진 좌석 수) → ApplySeats(가진 소품).
//              귀환 보고 화면의 Presenter가 있으면 보고 조회와 신규 재료 판별을 넘겨 준다.
//              호감·입소문 기준이 잘못돼도 실패한다. 스냅샷의 전날 방문 호감·입소문 추가 인원·손님 명부·찾은 단서(+수동 저장 진행의 그날 단서)를 관계 총괄에 넘긴다.
//              응대(FirstGuestDialogue)는 수첩을 비우고 관계 총괄의 단서로 다시 채우며, 새로 찾은 단서를 관계 총괄에 보관하게 잇는다.
//              관계 총괄이 판정한 「오늘 올 수 있는 손님」과 입소문 신규 인원, 그 일차의 난수 시드를 손님 총괄에 넘긴다.
//              (이슈 #82 PR 4) 정산 총괄의 열린 층 수를 읽는 함수도 넘긴다. 아직 보고를 확정하기 전이라 값이 아니라 함수로 넘긴다.
//              새 게임이면 여기서 새로 정한다. 이전 스키마(1~3) 저장은 DaySeed가 저장 안의 값으로 계산한 같은 시드를 준다.
//              DayCycle·방명록·Presenter를 만들어 구독한다. 자동 슬롯이 없으면 1일차 시작을 저장한다(파일 오류는 경고만).
//              모든 준비가 성공한 마지막에 UIManager에 경제·주방 규칙·정산·관계·손님을 잇는다. 준비·보고 화면은 이 연결로 실제 값을 읽는다.
//              준비가 중간에 실패하면 잇지 않는다. 꺼질 때(OnDisable) 자기가 이은 것만 푼다.
//   TryBuySeat·TryBuyProp — 준비 화면의 좌석·소품 구매 요청(화면 연결은 홍준우 인계). 경제에 맡기고 성공하면 바로 외형·열린 좌석을 갱신한다.
//              다음 좌석의 기준점이 식당 배치에 없으면 팔지 않고(NotForSale) 경고를 한 번 남긴다.
//   TryBuyHearth·TryBuyShelf — (김언호 2026-12-02) 준비 화면의 화덕 개량·양념 선반 구매 요청(상점 카드 연결은 홍준우 인계). KitchenManager에 맡긴다.
//              수동 저장은 일차 시작 스냅샷에 일차 시작의 화덕·칸 수를, 진행에 누른 시점의 값을 쓰고(화구와 같은 방식), 불러올 때 진행 값으로 바꾼다.
//   StartService — 로딩 화면이 닫히면 1일차는 준비, 이후는 아침보고부터 연다. 첫날 영업 중 저장과 첫날 엔딩 다시 하기는 영업부터 복원한다.
//              스냅샷에 수동 저장의 진행이 있으면 저장된 확정 보고를 다시 확정하고(전리품은 시작 재고에 한 번씩 더해진다) 저장된 단계까지 넘긴다.
//              진행 복원은 중간 단계의 BGM을 건너뛰고 도달한 단계의 곡만 한 번 요청한다.
//              영업 단계였으면 식당이 준비돼 명단이 열린 첫 Update에서 명단·좌석·주문·금화·마늘·방명록·방문 결과를 되살린다. 그 전에는 시계를 흘리지 않는다.
//   단계 변경 — 평소에는 새 단계의 BGM을 요청한다. 준비가 되면 남은 귀환 보고를 모두 확정해 전리품을 재고에 한 번씩 반영한다(화면이 일부를 먼저 확정했어도 안전).
//              준비가 되면 응대를 켜 식당을 걷고 준비 물건 E를 쓰게 한다(이슈 #64 2번). 명단은 영업 단계에서 연다.
//              영업이 되면 응대·주방을 켠다. 응대에는 하루 단계 조회와 방명록 열기(DayFlowPresenter.ShowGuestbook)를 넘긴다.
//   성공 알림 — 입장·조리 완성·서빙·금화를 효과음으로 잇는다. 보고 확정 뒤에는 KitchenManager가 새 재료로 레시피를 연다.
//              새 손님 보고나 최종 승인의 도장이 착지하면 도장음을 낸다. 저장을 복원하는 동안은 효과음을 생략한다.
//   서빙 알림 — 그 방문의 손님으로 방명록 글을 등록하고, 주방이 계산한 축별 부족으로 탐험 결과를 확정한다.
//              결과에는 방문의 종족·직업·초상 id·방문 시작 때 누적 호감을 보고 설명 값으로 함께 싣는다 (이슈 #64 11·12번).
//              손님 입맛과 접시(요리·양념)로 입맛 점수와 싫어하는 맛을 먹었는지를 정해 명단에 서빙(대기·입맛 점수·싫어하는 맛 기록)과 파견 종료를 요청한다.
//              손님은 명단의 종료 알림으로 계단을 향한다.
//              (김언호 2026-12-01, 이슈 #82 PR 5) 글 등록 → 방문 종료 순서를 지켜 파견 알림 때 글이 이미 있게 한다. 손님은 방명록 차례를 거쳐 계단으로 간다.
//   방명록 작성 연결 — 하루를 열 때 응대의 작성 시작 요청을 그날 방명록의 StartWriting에, 방명록의 완성 알림을 응대의 FinishWriting에 잇는다.
//              꺼질 때 응대를 끈 뒤 같은 방명록에서 푼다(끄는 동안 남은 손님의 작성 시작 요청이 닿도록).
//   Update   — 일시 정지·전환·응대 클로즈업(FirstGuestService.IsCloseUp: 맞이 줌인 시작 ~ 줌아웃 끝)·요리 화면(UIManager.IsKitchenOpen)으로
//              정지 사유를 갱신한다(김언호 제안, 송예찬 확인 2026-12-02, F2). 수첩·준비 화면·방명록 책은 정지 사유가 아니다. Time.timeScale은 건드리지 않는다.
//              같은 Δ(사유가 하나라도 있으면 0)로 방명록 작성·조리 시간과, 영업 중이면 명단의 입장·대기를 흘린다.
//              화구 불·냄비 연출도 같은 Δ로 돌린다(KitchenManager.TickBurnerEffects).
//              💡 영업 시간 제한은 없다.
//              마지막 방문·방명록·퇴장이 끝나면 마감한다. 엔딩 달성일은 방명록을 확인할 때까지 마감 시점을 자동 저장한다.
//              (김언호 2026-11-30) 마감 확인 버튼은 쓰지 않는다. 마감 단계에 플레이어가 방명록을 E로 열어 보고 닫으면 Settle로 하루를 마무리한다.
//              순서: 마지막 손님 나감 → 방명록 확인 → 다음 날 아침 귀환 보고(또는 데모 엔딩). 정산 저장이 실패하면 방명록을 다시 닫을 때 재시도한다.
//   SaveManual — 누른 시점을 고른 수동 슬롯(번호, 기본 1)에 쓴다(F13, 2026-11-25 · 여러 슬롯 2026-11-29). 일차 시작 스냅샷(금화·마늘·재료·미처리 보고·전날 호감·입소문 인원·명부·시드)에
//              지금 단계·확정한 보고·금화·마늘·그 시점까지의 그날 수입·그날 찾은 단서와, 영업 중이면 명단(좌석 포함)·주문·방명록·방문 결과를 진행으로 함께 넣는다.
//              (김언호 2026-12-02, #95) 좌석 수·소품도 화구와 같다: 스냅샷 칸에는 늘 일차 시작 값, 진행에는 누른 시점 값(스키마 13).
//              불러오면 금화·양념을 되살린 뒤 진행의 좌석 수·소품으로 경제를 되살리고(대금 없음) 식당 외형·열린 좌석을 맞춘다. 착석 복원보다 앞선다.
//              불러오면 그날 수입도 진행의 값에서 이어 센다(복원은 수입으로 세지 않는다).
//              엔딩 확인 전이면 당일 마감을, 일반 마감·엔딩 화면이면 다음 일차 시작을 쓴다. 복원 전에는 불러온 진행을 그대로 쓴다.
//   Settle   — 정산 저장이 아직이면 다시 시도한다. 마감한 순간에 적어 둔 그날 서빙 인원이 데모 엔딩 기준(08.Data/SO_DayCycle)
//              이상이면 DayCycle.TryEndDemo로 엔딩 단계에 들어가 임시 엔딩 창을 띄우고, 미달이면 저장한 정산으로 다음 일차에 진입한다.
//              돌려보낸 손님·대기 이탈은 명단이 서빙 인원에 넣지 않는다. 엔딩 창의 [타이틀로]는 타이틀 복귀만 요청한다.
//              엔딩에 들어가면 그 일차의 시작 스냅샷(진행 없음)을 데모 완료 슬롯에 쓴다. 정산은 평소처럼 다음 일차 시작을 자동 저장한다 (F13).
//              데모 완료 슬롯으로 연 하루(다시 플레이)는 첫 자동 저장·정산 저장·수동 저장을 하지 않고, 마감 확인에서 서빙 인원과 관계없이 엔딩으로 끝낸다.
//              수동 저장 요청은 IOException으로 거절한다(💡 전용 안내 문구는 홍준우 인계).
//              정산에는 지금의 금화·마늘·던전 재료와 오늘의 방문 결과(다음 아침의 미처리 보고)가 들어간다.
//              (스키마 11) 오늘 서빙 수입은 다음 일차의 어제 번 금화로, 좌석 수·소품은 지금 가진 값으로 들어간다.
//              스냅샷을 만들기 직전에 관계 총괄이 명단과 방문 결과로 방문 호감·다음 영업 추가 인원을 한 번 확정해 함께 넣는다.
//              같은 때 그날 손님 신원으로 명부(누적 호감·영구 거절·부상 휴식)를 한 번 확정하고, 다음 일차의 시드를 새로 정해 함께 넣는다.
//              명부를 확정한 뒤 SettlementManager가 그날 시드로 방문마다 전리품을 정해 미처리 보고로 넘긴다
//              (성공·대성공은 던전 재료, 누적 호감 9 이상·거절 아닌 손님은 희귀 재료를 더함).
//              정산 결과가 이미 있으면 재사용해 금화·전리품을 두 번 지급하지 않는다.
// 보고 도중에는 자동 저장하지 않는다. 자동 슬롯을 불러오면 일차 시작으로 돌아가 아침 보고를 처음부터 다시 받는다.
// 엔딩 달성일은 마감을 확인하면 자동 슬롯을 다음 일차 시작으로 갱신한다.
// 💡 저장하지 않는 것: 응대 대화·동행(입구 대기로 돌아간다), 들고 있던 접시(픽업대로 돌아간다), 손님 걷기 위치.
//   OnDisable — 구독을 풀고 응대·주방을 끈다.
// =====================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DOB.Define;
using DOB.Systems;
using UnityEngine;
using UnityEngine.UI;

namespace DOB.Manager
{
    /// <summary>게임 베이스에서 하루 한 판의 단계·저장·정산을 맡는다. 다른 Manager는 이 클래스를 참조하지 않는다.</summary>
    [DisallowMultipleComponent]
    public sealed class GameManager : MonoBehaviour
    {
        /// <summary>손님 입장·응대·착석을 진행하는 첫 손님 서비스.</summary>
        [SerializeField] private FirstGuestService service;
        /// <summary>주문·조리·서빙과 영업 중 금화·재고를 소유하는 첫 손님 주방.</summary>
        [SerializeField] private FirstGuestKitchen kitchen;
        /// <summary>그날 손님 명단을 소유하는 손님 총괄.</summary>
        [SerializeField] private GuestManager guests;
        /// <summary>방명록과 방문 호감·입소문을 소유하는 관계 총괄.</summary>
        [SerializeField] private RelationshipManager relationship;
        /// <summary>방문 결과 기록과 귀환 보고를 소유하는 정산 총괄.</summary>
        [SerializeField] private SettlementManager settlement;
        /// <summary>던전 재료 재고를 소유하는 경제 총괄.</summary>
        [SerializeField] private EconomyManager economy;
        /// <summary>방명록 작성 시간 기준값(08.Data/SO_DayCycle).</summary>
        [SerializeField] private DayCycleSettings settings;

        // 통합 테스트가 데모 엔딩 기준을 줄이려고 씬 기준값 대신 넣는다. 게임 코드는 쓰지 않는다.
        internal static DayCycleSettings SettingsOverride;
        private FirstServiceSaveStore saves;
        private BasementPauseMenu pauseMenu;
        private bool newTimeline;
        // 마감 정산 저장과 그 결과를 소유한다. 씬에 없으면 하루를 열 때 붙인다.
        private SaveManager saveManager;
        // 레시피 기준과 열린 레시피를 소유한다. 씬에 없으면 하루를 열 때 붙인다.
        private KitchenManager kitchenManager;
        // 일차 시작의 열린 레시피(수동 저장이 일차 시작 스냅샷에 함께 쓴다).
        private IReadOnlyList<string> dayStartRecipes;
        // 일차 시작의 화구 수(수동 저장의 일차 시작 스냅샷용). 준비 단계에서 산 화구는 진행(DayProgress)에 남는다.
        private int dayStartBurners;
        // 일차 시작의 화덕 단계·양념 칸 수(스키마 12, 화구와 같은 방식). 준비 단계에서 산 개량은 진행에 남는다.
        private int dayStartHearth;
        private int dayStartSpiceSlots;
        // 일차 시작의 좌석 수·소품(스키마 11, 경제가 보정한 값). 일차 시작 스냅샷 칸에는 늘 이 값을 쓴다. 준비 단계에서 산 것은 진행(스키마 13)에 남는다.
        private int dayStartSeats;
        private IReadOnlyList<string> dayStartProps = Array.Empty<string>();
        // 식당 배치. 좌석 구매 때 외형·열린 좌석을 갱신한다. 씬이 없으면 null.
        private RestaurantLayout restaurant;
        private bool warnedMissingSeat;
        // 수동 저장이 일차 시작 상태를 그대로 다시 쓰도록 보관한다. 새 게임이면 null.
        private FirstServiceSaveData dayStart;
        private DayCycle cycle;
        private TutorialManager tutorial;
        public bool IsTutorialDay => tutorial;
        private DayFlowPresenter dayFlow;
        // 완성 알림을 구독한 그날 방명록. 하루를 내릴 때 같은 객체에서 푼다.
        private GuestbookLog writingLog;
        // 귀환 보고 화면의 Presenter. 임시 보고 화면이 연결돼 있으면 null이다.
        private ReturnReportPresenter returnReport;
        private int startDay = 1;
        // 이 일차의 난수 시드. 같은 스냅샷으로 열면 같은 손님이 같은 순서로 온다.
        private int daySeed;
        // 다음 일차의 시드. 정산 저장을 다시 시도해도 같은 값을 쓴다.
        private int? nextDaySeed;
        // 마감한 순간의 서빙 인원. 명단은 식당 씬이 내려가면 비워지므로 따로 적어 둔다.
        private int servedToday;
        private BasementHud dayHud;
        // 데모 완료 슬롯으로 연 하루. 어떤 슬롯도 덮어쓰지 않고 다음 일차를 열지 않는다.
        private bool replayingDemo;
        // 영업 진행은 명단·좌석까지 되살린 뒤 비운다. 그때까지 복원 과정의 알림은 새 사건의 효과음을 내지 않는다.
        private DayProgress pendingProgress;
        private readonly ServicePauseReasons pauses = new ServicePauseReasons();

        /// <summary>현재 일차. 새 게임의 첫 연습은 0, 본영업은 1부터 시작한다.</summary>
        public int Day => cycle?.Day ?? startDay;
        /// <summary>현재 하루 단계. StartService 전에는 의미가 없다.</summary>
        public DayPhase Phase => cycle?.Phase ?? DayPhase.MorningReport;
        /// <summary>로딩 화면이 닫히고 하루가 시작된 상태.</summary>
        public bool IsReady { get; private set; }

        private DayCycleSettings Settings => SettingsOverride ? SettingsOverride : settings;
        private bool AwaitingDemoEnding => Phase == DayPhase.Closing && !IsTutorialDay && !replayingDemo &&
            Settings.DemoEndingServedGuests > 0 && servedToday >= Settings.DemoEndingServedGuests;
        private bool AllVisitsEnded => guests.Roster != null && guests.Roster.AllEnded && relationship.Guestbook.AllComplete && AllGuestsGone;
        // 마지막 손님이 계단·문에 닿아 사라진 뒤에야 마감한다.
        private bool AllGuestsGone
        {
            get
            {
                foreach (var agent in guests.Agents)
                    if (agent && agent.Move != GuestAgent.Movement.Gone) return false;
                return true;
            }
        }

        /// <summary>로딩 화면이 떠 있는 동안 하루를 준비한다. 연결이 빠졌으면 아무것도 바꾸지 않고 false.</summary>
        public bool Prepare(FirstServiceSaveStore store, FirstServiceSaveData start, bool startsNewTimeline, BasementHud hud, TutorialManager tutorialDay = null)
        {
            // 일시 정지 메뉴는 BasementUI 씬에서 BasementHud와 같은 Canvas에 붙어 있다.
            var menu = hud ? hud.GetComponent<BasementPauseMenu>() : null;
            if (!service || !kitchen || !guests || !relationship || !settlement || !economy || !Settings || store == null || !menu
                || !hud.HasDayFlowViews)
                return false;
            if (guests.SetupError is string error)
            {
                Debug.LogError("[DOB] 영업 손님 기준을 확인하세요. " + error, guests);
                return false;
            }
            if (relationship.SetupError is string affinityError)
            {
                Debug.LogError("[DOB] 호감·입소문 기준을 확인하세요. " + affinityError, relationship);
                return false;
            }
            if (economy.SetupError is string marketError)
            {
                Debug.LogError("[DOB] 시장 기준을 확인하세요. " + marketError, economy);
                return false;
            }
            // 재고를 먼저 열어야 귀환 보고가 전리품을 넣을 곳이 생긴다. 보상·층 기준이 빠졌으면 여기서 실패한다.
            economy.BeginDay(start?.Gold, start?.Spices, start?.Materials, start?.YesterdayIncome, start?.SeenMaterials, start?.Seats, start?.Props);
            if (!settlement.BeginDay(start?.PendingReports, economy.Materials, start?.Floors, economy.DayStartSeenMaterials))
                return false;
            kitchenManager = GetComponent<KitchenManager>();
            if (!kitchenManager) kitchenManager = gameObject.AddComponent<KitchenManager>();
            kitchenManager.BeginDay(start?.UnlockedRecipes, economy.Materials, start?.Burners, start?.Hearth, start?.SpiceSlots);
            if (kitchenManager.SetupError is string kitchenError)
            {
                Debug.LogError("[DOB] 주방 기준을 확인하세요. " + kitchenError, kitchenManager);
                return false;
            }
            tutorial = tutorialDay;
            daySeed = start?.DaySeed ?? Guid.NewGuid().GetHashCode();
            if (IsTutorialDay && !guests.PrepareTutorial(daySeed, kitchenManager.Rules, economy.Rules, relationship.HasLearnedCause))
                return false;
            // 식당 외형을 가진 화구 수·가진 좌석·소품에 맞춘다(이슈 #64 3번, 이슈 #82 PR 3b).
            restaurant = RestaurantLayoutInScene();
            ShowSeats();
            kitchenManager.ConnectRestaurant(restaurant);
            dayStartRecipes = kitchenManager.Unlocked;
            dayStartBurners = kitchenManager.OwnedBurners;
            dayStartHearth = kitchenManager.HearthLevel;
            dayStartSpiceSlots = kitchenManager.SpiceSlots;
            dayStartSeats = economy.OwnedSeats;
            dayStartProps = economy.OwnedProps.ToArray();
            saveManager = GetComponent<SaveManager>();
            if (!saveManager) saveManager = gameObject.AddComponent<SaveManager>();
            saveManager.Begin(store);

            saves = store;
            pauseMenu = menu;
            newTimeline = startsNewTimeline;
            dayStart = start;
            pendingProgress = start?.Progress;
            replayingDemo = start?.Slot == FirstServiceSaveSlot.DemoComplete;
            startDay = IsTutorialDay ? 0 : start?.Day ?? 1;

            service.ConnectHud(hud.Guidance, hud.Dialogue, startDay);
            // 왼쪽 「지금 할 일」 안내 메모는 0일차 튜토리얼에서만 보인다. 1일차부터는 숨기고 글자만 계속 채운다 (홍준우 2026-11-30)
            hud.Guidance.transform.parent.gameObject.SetActive(startDay <= 0);
            dayHud = hud;
            kitchen.ConnectHud(hud);
            hud.Guestbook.Closed += Settle;
            kitchen.StartDay(economy, kitchenManager);
            kitchen.Served += RecordMeal;
            ConnectSignals(true);

            // 영구 명부의 일차 규칙은 1부터다. 연습의 임시 명부만 첫날 규칙으로 마감하고 실제 1일차에 비운다.
            relationship.BeginDay(Settings.GuestbookWriteSeconds, start?.VisitAffinities, start?.WordOfMouthBonus ?? 0, start?.Guests, IsTutorialDay ? 1 : startDay, start?.Guestbook,
                start?.Clues, start?.Progress?.Clues, start?.TasteNotes);
            // 수첩은 화면 쪽 기록이라 비우고 보관소의 단서로 다시 채운다. 응대 화면이 열리기 전인 지금만 한다.
            hud.Dialogue.BeginDay(relationship.Clues, clue => relationship.RecordClue(clue), start?.Progress?.Clues);
            // 열린 층 수는 아침 보고를 확정한 뒤의 값을 손님이 입장할 때 읽도록 함수로 넘긴다.
            if (!IsTutorialDay)
                guests.PrepareDay(startDay, start?.WordOfMouthBonus ?? 0, relationship.GuestsComingToday, relationship.KnownGuestNames, daySeed,
                    () => settlement.OpenFloors, settlement.IsRiskRevealed, relationship.HasLearnedCause, pendingProgress?.ReadDungeonNews == true,
                    pendingProgress);
            // 보고 화면은 UI 씬에 있어 정산 총괄을 직접 참조할 수 없다. 화면과 같은 프리팹에 있는 Presenter에 조회 함수를 넘겨 준다.
            returnReport = hud.MorningReport.transform.root.GetComponentInChildren<ReturnReportPresenter>(true);
            if (returnReport)
            {
                returnReport.Bind(() => settlement.Reports, settlement.IsNewMaterial, restoring: () => pendingProgress != null);
                returnReport.StampLanded += OnReportStampLanded;
            }
            cycle = new DayCycle();
            cycle.PhaseChanged += OnPhaseChanged;
            // 시장은 준비 단계에서만 연다.
            economy.MarketOpen = () => cycle != null && cycle.Phase == DayPhase.Preparation;
            dayFlow = new DayFlowPresenter(cycle, relationship.Guestbook, hud.MorningReport, hud.Preparation, hud.Guestbook,
                () => (kitchen.Gold, kitchen.GarlicStock), IsTutorialDay ? tutorial.FinishReport : (Action)null,
                isFirstBusinessPreparation: !IsTutorialDay && start == null);
            service.CurrentPhase = () => Phase;
            service.OpenGuestbook = dayFlow.ShowGuestbook;
            ConnectGuestbookWriting(relationship.Guestbook);
            try
            {
                if (!IsTutorialDay && !replayingDemo && !saves.TryLoad(FirstServiceSaveSlot.Auto, out _))
                    SaveDayStart(FirstServiceSaveSlot.Auto);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("[DOB] 첫 자동 저장을 만들 수 없습니다. " + e.Message, this);
            }
            // 모든 Manager의 BeginDay·PrepareDay가 끝난 상태를 화면이 읽도록 마지막에 잇는다.
            UIManager.ConnectEconomy(economy, kitchenManager);
            UIManager.ConnectDay(settlement, relationship, guests);
            if (IsTutorialDay) tutorial.Connect(this, hud, service, kitchen);
            return true;
        }

        // 영업 조합의 Restaurant 씬 루트에 있는 배치. 씬이 없으면(씬만 따로 실행) null.
        private static RestaurantLayout RestaurantLayoutInScene()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByName(BasementComposition.RestaurantScene);
            if (!scene.IsValid() || !scene.isLoaded)
                return null;
            foreach (var root in scene.GetRootGameObjects())
                if (root.TryGetComponent<RestaurantLayout>(out var layout))
                    return layout;
            return null;
        }

        /// <summary>로딩 화면이 닫힌 뒤 하루를 시작한다.</summary>
        public void StartService()
        {
            // Begin 전에는 DayCycle.Day가 0이므로 일차를 정한 뒤 메뉴에 넘긴다.
            if (IsTutorialDay) cycle.BeginTutorial();
            else cycle.Begin(startDay, firstDayAlreadyOpen: replayingDemo || pendingProgress?.Phase is DayPhase.Service or DayPhase.Closing);
            if (pendingProgress is DayProgress progress)
            {
                ResumePhase(progress);
                // 마감은 Update가 방문과 장부를 복원한 뒤 마감 곡을 요청한다.
                if (progress.Phase != DayPhase.Closing)
                    SoundManager.PlayPhaseBgm(cycle.Phase);
            }
            pauseMenu.Initialize(saves, Day, () => Phase, replayingDemo, () => AwaitingDemoEnding);
            pauseMenu.SaveRequested += SaveManual;
            IsReady = true;
            if (IsTutorialDay) tutorial.MarkStarted(saves);
        }

        /// <summary>가진 화구 수. 하루를 열기 전이면 0.</summary>
        public int OwnedBurners => kitchenManager ? kitchenManager.OwnedBurners : 0;
        /// <summary>다음 화구 값. 다 샀으면 null.</summary>
        public int? NextBurnerPrice => kitchenManager ? kitchenManager.NextBurnerPrice : null;
        /// <summary>준비 화면의 화구 구매 요청(화면 연결은 홍준우 인계). 준비 단계에서만 금화를 쓰고 화구를 하나 늘린다.</summary>
        public PurchaseResult TryBuyBurner() => kitchenManager ? kitchenManager.TryBuyBurner(economy) : PurchaseResult.MarketClosed;
        /// <summary>화덕 개량 단계. 하루를 열기 전이면 0.</summary>
        public int HearthLevel => kitchenManager ? kitchenManager.HearthLevel : 0;
        /// <summary>다음 화덕 개량 값. 최대 단계면 null.</summary>
        public int? NextHearthPrice => kitchenManager ? kitchenManager.NextHearthPrice : null;
        /// <summary>요리 하나의 양념 칸 수. 하루를 열기 전이면 0.</summary>
        public int SpiceSlots => kitchenManager ? kitchenManager.SpiceSlots : 0;
        /// <summary>양념 선반 값. 이미 샀으면 null.</summary>
        public int? ShelfPrice => kitchenManager ? kitchenManager.ShelfPrice : null;
        /// <summary>준비 화면의 화덕 개량 요청(상점 카드 연결은 홍준우 인계). 준비 단계에서만 금화를 쓰고 한 단계 올린다.</summary>
        public PurchaseResult TryBuyHearth() => kitchenManager ? kitchenManager.TryBuyHearth(economy) : PurchaseResult.MarketClosed;
        /// <summary>준비 화면의 양념 선반 요청(상점 카드 연결은 홍준우 인계). 준비 단계에서만 금화를 쓰고 양념 칸을 늘린다.</summary>
        public PurchaseResult TryBuyShelf() => kitchenManager ? kitchenManager.TryBuyShelf(economy) : PurchaseResult.MarketClosed;

        /// <summary>준비 화면의 좌석 구매 요청(화면 연결은 홍준우 인계). 준비 단계에서만 다음 좌석을 열고 바로 식당에 보인다.
        /// 다음 좌석의 기준점이 식당 배치에 없으면 팔지 않는다.</summary>
        public PurchaseResult TryBuySeat()
        {
            if (!economy || economy.Seats == null)
                return PurchaseResult.MarketClosed;
            if (economy.NextSeatPrice != null && (!restaurant || restaurant.TotalSeats <= economy.OwnedSeats))
            {
                if (!warnedMissingSeat)
                    Debug.LogWarning($"[DOB] {economy.OwnedSeats + 1}번 좌석의 기준점(LayoutAnchors/Seat0{economy.OwnedSeats + 1})이 없어 좌석을 팔지 않습니다.", this);
                warnedMissingSeat = true;
                return PurchaseResult.NotForSale;
            }
            var result = economy.TryBuySeat();
            if (result == PurchaseResult.Purchased)
                ShowSeats();
            return result;
        }

        /// <summary>준비 화면의 자리 소품 구매 요청(화면 연결은 홍준우 인계). 준비 단계에서만 사고 바로 그 자리에 보인다.</summary>
        public PurchaseResult TryBuyProp(string id)
        {
            if (!economy)
                return PurchaseResult.MarketClosed;
            var result = economy.TryBuyProp(id);
            if (result == PurchaseResult.Purchased)
                ShowSeats();
            return result;
        }

        // 가진 좌석 수만큼 열고 그 좌석의 가구와 가진 소품만 보인다.
        private void ShowSeats()
        {
            if (!restaurant)
                return;
            restaurant.SetOpenSeats(economy.OwnedSeats);
            restaurant.ApplySeats(economy.OwnedProps);
        }

        /// <summary>현재 영업을 계속하면서 누른 시점의 진행을 manualIndex번 수동 슬롯(1부터)에 기록한다. 파일 오류는 호출자에게 전달한다.</summary>
        public void SaveManual(int manualIndex = 1)
        {
            if (IsTutorialDay) throw new IOException("연습 중에는 수동 저장을 할 수 없습니다.");
            if (replayingDemo)
                throw new IOException("데모 완료 슬롯으로 다시 플레이하는 하루는 저장하지 않습니다.");
            if (!AwaitingDemoEnding && cycle != null && (cycle.Phase == DayPhase.Closing || cycle.Phase == DayPhase.DemoEnding))
            {
                if (!SaveSettlement())
                    throw new IOException("영업 정산을 저장하지 못했습니다.");
                var next = saveManager.Settled;
                saves.SavePreparation(FirstServiceSaveSlot.Manual, next.Day, next.Gold, next.Spices, next.Materials, next.PendingReports,
                    next.VisitAffinities, next.WordOfMouthBonus, next.Guests, next.DaySeed, null, next.Floors, next.UnlockedRecipes, next.Burners, manualIndex, next.Guestbook,
                    next.YesterdayIncome, next.Clues, next.SeenMaterials, next.Seats, next.Props, next.Hearth, next.SpiceSlots, relationship.TasteNotes.Snapshot());
                return;
            }
            SaveDayStart(FirstServiceSaveSlot.Manual, CaptureProgress(), manualIndex);
        }

        // 금화·양념·재료·미처리 보고·전날 호감·입소문 인원·층 진행은 일차 시작 스냅샷의 값을 쓴다. 아침에 이미 받은 전리품은 진행의 확정 보고로 남겨,
        // 불러올 때 시작 재고에 한 번씩 다시 더한다. 지금 재고를 그대로 쓰면 미처리 보고와 겹쳐 두 번 받게 된다 (FeatureManagerMap A·B).
        // 어제 번 금화·찾은 단서·얻은 적 있는 재료도 일차 시작 값이다. 그날 수입·그날 쓴 금화·그날 찾은 단서는 진행에 따로 담는다.
        // 화구·화덕·양념 칸·좌석·소품도 일차 시작 값이다. 준비 단계에서 산 것은 진행에 누른 시점 값으로 따로 담긴다.
        // 입맛 짐작(스키마 16)만은 플레이어 메모라 저장한 순간의 값을 쓴다.
        private void SaveDayStart(FirstServiceSaveSlot slot, DayProgress progress = null, int manualIndex = 1) => saves.SavePreparation(slot, startDay, economy.DayStartGold,
            economy.DayStartSpices, dayStart?.Materials, dayStart?.PendingReports, dayStart?.VisitAffinities, dayStart?.WordOfMouthBonus ?? 0,
            dayStart?.Guests, daySeed, progress, dayStart?.Floors, dayStartRecipes, dayStartBurners, manualIndex, dayStart?.Guestbook,
            dayStart?.YesterdayIncome, dayStart?.Clues, economy.DayStartSeenMaterials, dayStartSeats, dayStartProps,
            dayStartHearth, dayStartSpiceSlots, relationship.TasteNotes.Snapshot());

        private DayProgress CaptureProgress()
        {
            if (pendingProgress != null)
                return pendingProgress;
            if (cycle == null)
                return null;
            var confirmed = settlement.ConfirmedReports;
            var roster = guests.Roster;
            if (cycle.Phase is not (DayPhase.Service or DayPhase.Closing) || roster == null)
                return new DayProgress(cycle.Phase, confirmed, economy.Gold, economy.Spices.All(), burners: kitchenManager.OwnedBurners,
                    income: economy.TodayIncome, clues: relationship.TodaysClues, hearth: kitchenManager.HearthLevel, spiceSlots: kitchenManager.SpiceSlots,
                    seats: economy.OwnedSeats, props: economy.OwnedProps, spent: economy.TodaySpent, readDungeonNews: guests.HasReadDungeonNews,
                    openingService: cycle.Phase == DayPhase.Service);
            var visits = roster.Visits.Select(v =>
            {
                var agent = guests.Find(v.VisitId);
                return new VisitProgress(v.VisitId, v.GuestId, v.Stage, v.End, v.FrontWaitSeconds, v.BackWaitSeconds, v.Followed, v.WaitScore,
                    v.TasteScore, agent ? agent.SeatIndex : -1, v.AteDisliked, agent ? agent.Visit.DiscoveredKeys : null);
            });
            var orders = kitchen.Orders.Select(o => new OrderProgress(o.VisitId, o.State, o.RemainingSeconds, o.RecipeId, o.Spice, o.BurnerIndex, o.Spices));
            return new DayProgress(cycle.Phase, confirmed, economy.Gold, economy.Spices.All(),
                new RosterProgress(roster.NextArrivalSeconds, roster.ArrivalDue, visits), orders, relationship.Guestbook.Snapshot(),
                settlement.TodayResults, kitchenManager.OwnedBurners, economy.TodayIncome, relationship.TodaysClues, kitchenManager.HearthLevel, kitchenManager.SpiceSlots,
                economy.OwnedSeats, economy.OwnedProps, economy.TodaySpent, readDungeonNews: guests.HasReadDungeonNews);
        }

        // 저장된 확정 보고를 다시 확정하고(전리품·층 진행이 한 번씩 반영된다) 누른 시점의 금화·양념·좌석·소품으로 바꾼 뒤 저장된 단계까지 넘긴다.
        // 영업 진행은 식당이 준비된 뒤 ResumeService가 되살린다. 착석 복원이 산 좌석을 열린 자리로 보도록 좌석 외형을 여기서 먼저 맞춘다.
        private void ResumePhase(DayProgress progress)
        {
            foreach (string visitId in progress.ConfirmedReports)
                settlement.ConfirmReport(visitId);
            // 영업 단계로 넘어가면 주방이 켜지며 양념 재고를 잡으므로, 그 전에 바꾼다.
            if (!economy.Restore(progress.Gold, progress.Spices, progress.Income, progress.Spent))
                Debug.LogError("[DOB] 수동 저장의 금화·양념·그날 수입·그날 쓴 금화를 되살리지 못했습니다.", this);
            // 스키마 12 이하 진행은 좌석 칸이 없어 일차 시작 칸의 좌석 그대로다.
            economy.RestoreSeats(progress.Seats, progress.Props);
            ShowSeats();
            kitchenManager.RestoreBurners(progress.Burners);
            kitchenManager.RestoreUpgrades(progress.Hearth, progress.SpiceSlots);
            // 마감도 영업 명단·장부를 먼저 복원한다. Update가 마지막 방문 종료를 확인해 마감 화면을 연다.
            var resumePhase = progress.Phase == DayPhase.Closing ? DayPhase.Service : progress.Phase;
            while (cycle.Phase != resumePhase && cycle.TryComplete(cycle.Phase, out _)) { }
            if (cycle.Phase != DayPhase.Service || progress.OpeningService)
                pendingProgress = null;
        }

        private void ResumeService(DayProgress progress)
        {
            bool restored = guests.RestoreProgress(progress.Roster, progress.Clues) && kitchen.RestoreProgress(progress.Orders);
            settlement.RestoreResults(progress.Results);
            foreach (var entry in progress.Guestbook)
                restored &= relationship.Guestbook.Restore(entry.GuestId, entry.VisitId, entry.GuestName, entry.Line, entry.RemainingSeconds);
            foreach (var visit in progress.Roster.Visits)
                if (visit.Stage == ServiceVisitStage.Seated)
                    restored &= service.RestoreSeated(visit.VisitId, visit.Seat);
            // 안내 중 방문은 앉은 방문의 좌석을 먼저 잡은 뒤 되살린다. 명단이 안내 단계로 되살린 방문만 대상이다(스키마 7 이하는 입구 대기).
            foreach (var visit in progress.Roster.Visits)
                if (guests.Roster.Find(visit.VisitId)?.Stage == ServiceVisitStage.Guided)
                    restored &= service.RestoreGuided(visit.VisitId, visit.Seat);
            if (!restored)
                Debug.LogError("[DOB] 수동 저장의 영업 진행을 모두 되살리지 못했습니다. 손님 후보·좌석 배치가 저장 때와 같은지 확인하세요.", this);
        }

        /// <summary>마감 확인(방명록을 닫을 때 불린다). 마감 단계에서만 정산을 저장(이미 했으면 재사용)하고, 서빙 인원이 기준 이상이면 데모 엔딩, 아니면 다음 일차로 진입한다.</summary>
        public void Settle()
        {
            if (!IsReady || BasementComposition.IsEntering || cycle.Phase != DayPhase.Closing)
                return;
            if (IsTutorialDay)
            {
                tutorial.OpenReports(cycle, guests, relationship, settlement, economy, daySeed, Settings.GuestbookWriteSeconds);
                return;
            }
            if (replayingDemo)
            {
                // 다시 플레이한 하루는 인원과 관계없이 끝낸다. 기준 1명으로 엔딩 단계에 넣는다.
                if (cycle.TryEndDemo(Math.Max(1, servedToday), 1, out _))
                    ShowDemoEnding();
                return;
            }
            // 완료 슬롯을 먼저 쓴다. 실패하면 자동 슬롯에 남은 마감에서 다시 확인할 수 있다.
            if (AwaitingDemoEnding && !SaveDemoComplete()) return;
            if (!SaveSettlement() || !SaveClosingTasteNotes())
                return;
            if (cycle.TryEndDemo(servedToday, Settings.DemoEndingServedGuests, out _))
            {
                ShowDemoEnding();
            }
            else
                BasementComposition.EnterDay(saveManager.Settled);
        }

        // 데모 엔딩 화면(PF_DemoEnding, 홍준우 2026-11-30)에 그날 값을 넘긴다. 화면이 연결되지 않았으면 바로 타이틀로 간다.
        private void ShowDemoEnding()
        {
            var view = dayHud.DemoEnding;
            if (!view)
            {
                Debug.LogWarning("[DOB] BasementHud에 데모 엔딩 화면이 연결되지 않아 타이틀로 갑니다.", this);
                BasementComposition.GoToTitle();
                return;
            }
            view.TitleRequested -= GoToTitle;
            view.TitleRequested += GoToTitle;
            view.Show(Day, servedToday, kitchen.Gold);
        }

        private static void GoToTitle() => BasementComposition.GoToTitle();

        // 정산 재시도나 같은 마감으로 이어하기를 해도 완료 슬롯을 중복 작성하지 않는다.
        private bool SaveDemoComplete()
        {
            try
            {
                if (!saves.TryLoad(FirstServiceSaveSlot.DemoComplete, out var prior) || prior.Day != Day || prior.DaySeed != daySeed)
                    SaveDayStart(FirstServiceSaveSlot.DemoComplete);
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("[DOB] 데모 완료 슬롯을 저장할 수 없습니다. 방명록 확인으로 다시 시도합니다. " + e.Message, this);
                return false;
            }
        }

        private void SaveEndingCheckpoint()
        {
            // 마감 장부의 손님 이름·호감은 지금 확정한다. 정산 때도 같은 명부를 재사용한다.
            relationship.SettleDay(guests.Roster.Visits, settlement.TodayResults, guests.TodaysGuests);
            if (dayStart?.Slot == FirstServiceSaveSlot.Auto && dayStart.Progress?.Phase == DayPhase.Closing) return;
            try { SaveDayStart(FirstServiceSaveSlot.Auto, CaptureProgress()); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("[DOB] 엔딩 확인 전의 마감을 자동 저장할 수 없습니다. " + e.Message, this);
            }
        }

        // 정산은 마감이 시작될 때 이미 썼다. 그 뒤 마감 단계에 수첩에서 바꾼 입맛 짐작을 다음 일차 자동 저장에 싣는다(바뀐 게 없으면 쓰지 않는다).
        // 실패하면 다음 일차로 넘어가지 않아 마감 확인(방명록 닫기)으로 다시 시도한다.
        private bool SaveClosingTasteNotes()
        {
            try
            {
                saveManager.UpdateTasteNotes(relationship.TasteNotes.Snapshot());
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("[DOB] 마감 중 적은 입맛 짐작을 저장할 수 없습니다. 마감 확인으로 다시 시도합니다. " + e.Message, this);
                return false;
            }
        }

        // 다음 씬을 열지 못하거나 저장이 실패해 다시 불려도, 이미 확정한 정산을 그대로 쓴다.
        private bool SaveSettlement()
        {
            if (saveManager.Settled != null)
                return true;
            try
            {
                // 새 게임 또는 수동 슬롯 선택 시, 첫 정산에 한해 이 플레이의 결과가 자동 슬롯을 이어받는다.
                var materials = economy.Materials.All();
                var visits = settlement.TodayResults;
                // 명단은 식당 씬이 내려갈 때 비워진다. 그 전에 한 번 확정하고, 저장 재시도는 보관한 값을 다시 받는다.
                var (affinities, bonus) = relationship.SettleDay(guests.Roster?.Visits ?? Array.Empty<ServiceVisit>(), visits, guests.TodaysGuests);
                var ledger = relationship.Guests;
                // 희귀 재료 자격은 그날 호감을 더한 누적 호감·거절로 정하므로 명부를 갱신한 뒤에 정한다.
                // 그날 시드로 뽑아 같은 저장의 같은 하루를 다시 마감해도 같은 전리품이 나온다.
                var reports = settlement.SettledResults(relationship.FindGuest, daySeed);
                nextDaySeed = nextDaySeed ?? Guid.NewGuid().GetHashCode();
                saveManager.Settle(newTimeline, Day, economy.Gold, economy.Spices.All(), materials, reports, affinities, bonus, ledger,
                    nextDaySeed, settlement.FloorSnapshot, kitchenManager.Unlocked, kitchenManager.OwnedBurners, relationship.Guestbook.Archive(),
                    economy.TodayIncome, relationship.Clues, economy.SeenMaterials, economy.OwnedSeats, economy.OwnedProps.ToArray(),
                    kitchenManager.HearthLevel, kitchenManager.SpiceSlots, relationship.TasteNotes.Snapshot());
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("[DOB] 영업 정산을 저장할 수 없습니다. 마감 확인으로 다시 시도합니다. " + e.Message, this);
                return false;
            }
        }

        // 보고 확정은 전리품 지급 뒤 레시피를 갱신한다. 보고 화면의 도장음은 별도로 착지 알림에 연결한다.
        private void ConnectSignals(bool on)
        {
            if (on)
            {
                guests.GuestEntered += OnGuestEntered;
                kitchen.CookFinished += OnCookFinished;
                kitchen.Served += OnServedSound;
                economy.GoldEarned += OnGoldEarned;
                settlement.ReportConfirmed += OnReportConfirmed;
                relationship.ClueRecorded += guests.RefreshFloorKnowledge;
                return;
            }
            if (guests) guests.GuestEntered -= OnGuestEntered;
            if (kitchen) { kitchen.CookFinished -= OnCookFinished; kitchen.Served -= OnServedSound; }
            if (economy) economy.GoldEarned -= OnGoldEarned;
            if (settlement) settlement.ReportConfirmed -= OnReportConfirmed;
            if (relationship && guests) relationship.ClueRecorded -= guests.RefreshFloorKnowledge;
        }

        // 손님이 방명록 앞에 도착하면 서비스가 그 글을 시작하고, 글이 완성되면 서비스가 그 손님을 계단으로 보낸다(이슈 #82 PR 5).
        // 서비스는 관계 총괄을 모르므로 여기서 잇는다. 하루를 열 때 그날 방명록에, 내릴 때(null) 끊는다.
        // 이전 방명록의 구독을 먼저 풀어 다시 열려도 완성 알림이 두 번 처리되지 않게 한다.
        private void ConnectGuestbookWriting(GuestbookLog log)
        {
            if (writingLog != null)
                writingLog.EntryCompleted -= OnGuestbookLineCompleted;
            writingLog = log;
            if (writingLog != null)
                writingLog.EntryCompleted += OnGuestbookLineCompleted;
            if (service)
                service.StartWriting = log != null ? log.StartWriting : (Func<string, bool>)null;
        }

        private void OnGuestbookLineCompleted(GuestbookEntry entry)
        {
            if (service)
                service.FinishWriting(entry.VisitId);
        }

        private void OnGuestEntered(string visitId) => PlayLiveCue(SoundCue.GuestEntered);
        private void OnCookFinished(string visitId) => PlayLiveCue(SoundCue.CookFinished);
        private void OnServedSound(FirstGuestKitchen.ServedMeal meal) => PlayLiveCue(SoundCue.Served);
        private void OnGoldEarned(int gold) => PlayLiveCue(SoundCue.GoldEarned);

        private void OnReportConfirmed(string visitId)
        {
            kitchenManager.Refresh(economy.Materials);
            guests.RefreshFloorKnowledge();
        }

        // 최종 결재는 클릭 즉시 준비 단계로 넘어가며, 도장은 아직 보이는 정산 종이에 뒤늦게 착지한다.
        private void OnReportStampLanded() => PlayLiveCue(SoundCue.ReportStamped);

        private void PlayLiveCue(SoundCue cue)
        {
            if (pendingProgress == null)
                SoundManager.Play(cue);
        }

        private void OnPhaseChanged(DayPhase phase)
        {
            if (pendingProgress == null)
                SoundManager.PlayPhaseBgm(phase);
            // 아침 보고가 끝나면 화면이 하나씩 확정하지 않은 보고도 여기서 한 번씩 처리한다.
            if (phase == DayPhase.Preparation)
            {
                settlement.ConfirmAllReports();
                service.enabled = true;
            }
            if (phase == DayPhase.Service)
            {
                service.enabled = true;
                kitchen.enabled = true;
            }
        }

        private void RecordMeal(FirstGuestKitchen.ServedMeal meal)
        {
            var agent = guests.Find(meal.VisitId);
            var visit = agent ? agent.Visit : null;
            // 방명록 글은 입맛별 대사표로 고른다 (#105). 고를 수 없으면 서빙 때 맛 소감 그대로
            string guestbookLine = visit != null ? guests.GuestbookLineFor(visit.GuestId, meal.Dish, meal.Seasonings) : null;
            relationship.RecordMeal(visit?.GuestId, meal.VisitId, meal.GuestName, guestbookLine ?? meal.Line);
            // 생성된 방문이 없으면 실제 위험을 알 수 없어 탐험 결과를 남기지 않는다.
            if (visit != null && meal.Shortfalls != null)
                settlement.RecordVisit(visit.GuestId, meal.VisitId, meal.GuestName, visit.Floor, meal.Dish, meal.UsedSeasoning,
                    meal.Shortfalls, meal.Risks, meal.Protections,
                    new VisitReportDetails { Race = visit.Race, Job = visit.Job, PortraitId = visit.PortraitId, AffinityBefore = visit.AffinityBefore });
            // 서빙한 순간의 대기·입맛 점수와 싫어하는 맛을 먹었는지를 남기고 파견으로 끝낸다. 손님 이동은 명단의 종료 알림을 받은 FirstGuestService가 한다.
            // 싫어하는 맛은 퇴장 표정에만 쓰고 입맛 점수(방문 호감)는 바꾸지 않는다(disliked-taste).
            int? taste = visit != null ? guests.TasteScoreFor(visit.GuestId, meal.Dish, meal.Seasonings) : null;
            bool disliked = visit != null && guests.AteDislikedFor(visit.GuestId, meal.Dish, meal.Seasonings);
            guests.Roster?.TryServe(meal.VisitId, taste, disliked);
            guests.Roster?.TryEnd(meal.VisitId, ServiceVisitEnd.Dispatched);
        }

        private void Update()
        {
            if (!IsReady)
                return;
            if (pendingProgress != null)
            {
                // 식당이 준비돼 명단이 열리기 전에는 아무 시계도 흘리지 않는다.
                if (guests.Roster == null || !kitchen.enabled)
                    return;
                ResumeService(pendingProgress);
                pendingProgress = null;
            }
            pauses.Set(ServicePauseReason.PauseMenu, BasementPauseMenu.IsPaused);
            pauses.Set(ServicePauseReason.Transition, BasementComposition.IsEntering || SceneLoadService.IsLoading);
            pauses.Set(ServicePauseReason.Greeting, !IsTutorialDay && service.IsCloseUp);
            pauses.Set(ServicePauseReason.Kitchen, UIManager.IsKitchenOpen);
            bool paused = pauses.IsStopped;
            // 본영업은 응대 중 시계도 멈춘다. 연습에서는 후속 손님과 대화하는 동안 먼저 올린 요리가 익는다.
            float clock = paused ? 0f : Time.deltaTime;
            relationship.Tick(clock);
            if (cycle.Phase == DayPhase.Service)
            {
                kitchen.Tick(clock);
                // 본영업 응대 중에는 미뤄 둔 입장도 들이지 않는다(연습은 Greeting 사유를 켜지 않아 그대로).
                guests.Tick(clock, admit: !pauses.IsOn(ServicePauseReason.Greeting));
            }
            kitchenManager.TickBurnerEffects(clock);

            // 마지막 방문이 끝난 순간 한 번 마감·정산한다.
            if (cycle.Phase == DayPhase.Service && cycle.TrySettle(AllVisitsEnded, out _))
            {
                servedToday = guests.Roster.ServedGuestCount;
                if (AwaitingDemoEnding)
                    SaveEndingCheckpoint();
                else if (!IsTutorialDay && !replayingDemo)
                    SaveSettlement();
            }

        }

        private void OnDisable()
        {
            IsReady = false;
            dayFlow?.Dispose();
            dayFlow = null;
            if (cycle != null) cycle.PhaseChanged -= OnPhaseChanged;
            if (kitchen) kitchen.Served -= RecordMeal;
            ConnectSignals(false);
            if (returnReport)
            {
                returnReport.StampLanded -= OnReportStampLanded;
                returnReport.Bind(null, null);
            }
            returnReport = null;
            UIManager.DisconnectEconomy(economy);
            UIManager.DisconnectDay(settlement);
            if (dayHud && dayHud.Guestbook) dayHud.Guestbook.Closed -= Settle;
            if (pauseMenu) pauseMenu.SaveRequested -= SaveManual;
            if (kitchen) kitchen.enabled = false;
            if (service)
            {
                service.enabled = false;
                service.CurrentPhase = null;
                service.OpenGuestbook = null;
            }
            // 서비스를 끈 뒤에 끊는다. 끄는 동안 남은 손님의 글 작성 시작 요청이 방명록에 닿아야 한다.
            ConnectGuestbookWriting(null);
        }
    }
}
