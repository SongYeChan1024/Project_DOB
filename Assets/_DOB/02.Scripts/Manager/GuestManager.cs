// GuestManager — 하루 영업의 손님 명단(ServiceRoster)과 그날 올 손님 목록, 식당 안 손님 오브젝트를 소유한다.
// 호출자: GameManager(PrepareDay로 그날 입력 전달, 입장·대기 Δ로 Tick, 마감 판정, 정산 때 TodaysGuests),
//         FirstGuestService(식당이 준비되면 BeginService, 끝나면 EndService), FirstGuestKitchen(VisitEnded로 주문 취소).
// 호출  : DailyRoster(그날 명단 구성), ServiceRoster, GuestArrivalPool·GuestDialogueGenerator(Resources의 손님 후보·대사 규칙),
//         FloorDraw(목적지 층), FloorEventDraw(오늘의 이변), GuestPortraitCatalog(Resources의 외형 목록 — 손님 초상 id·3D 모델의 유일한 출처), GuestAgent.
// 상태  : 기준값·기본 외형 템플릿(직렬화), 외형이 없다고 알린 종족·직업 조합,
//         그날 입력(일차·입소문 신규 인원·올 수 있는 손님·쓰는 이름·시드·열린 층 수를 읽는 함수), 그날의 이변(없으면 null),
//         그날 난수, 그날 열린 층 수 읽기(준비된 입력이 없으면 없음),
//         입장 순서대로의 그날 손님 신원, 입구 위치, 명단, 입장한 손님 에이전트 목록.
// 의사코드:
//   PrepareDay  — GameManager가 일차 시작 스냅샷에서 읽은 그날 입력을 보관한다. 명부(누가 올 수 있는지)는 RelationshipManager가 소유한다.
//                 열린 층 수는 값이 아니라 읽는 함수로 받는다. PrepareDay는 아침 보고 확정 전에 불려 그 시점의 값에는 그날 새로 열린 층이 빠진다.
//                 이때 열린 층 수를 한 번 읽어 FloorEventDraw로 그날의 이변을 정해 둔다(그날 아침 시작 때 열려 있던 층에서만).
//                 그 뒤 아침 보고로 층이 더 열려도 이변은 바꾸지 않는다. 층 기준·대사 규칙이 없거나 기준이 잘못됐으면 이변 없음.
//   BeginService — 이미 열렸거나 기준값·후보가 없으면 거절. 준비된 입력이 그 일차 것이 아니면 재방문 없음·새 시드·모두 1층·이변 없음으로 연다.
//                  그날 시드로 난수를 만들고 DailyRoster로 재방문 + 신규 손님의 신원과 입장 순서를 한 번에 정한다.
//                  예정 수(= 그날 손님 수)로 새 명단을 열고 Tick(0)을 한 번 돌린다. 첫 손님은 첫 입장 대기 뒤 들어온다.
//                  외형 목록을 찾을 수 없으면 여기서 오류를 한 번 남기고 모든 손님을 기본 외형으로 연다(거절하지 않는다).
//   Tick(Δ)     — 명단에 입장·대기 Δ를 넘긴다(대기 이탈은 명단이 확정하고 VisitEnded로 알린다).
//                  명단이 입장을 허락하는 동안 그날 손님 목록의 다음 신원으로 방문 원고를 만들어 등록하고 에이전트를 입구에 세운다.
//                  재방문 손님은 명부의 신원과 누적 호감을, 처음 온 손님은 호감 0을 대사 생성기에 넘긴다. 피로는 방문마다 뽑는다.
//                  목적지 층은 방문을 만드는 순간의 열린 층 수(1 ~ 층 기준의 층 수로 맞춤)로 FloorDraw가 정한다(이슈 #82 PR 4).
//                  준비된 입력이 없거나 층 기준이 없으면 1층. 💡 재방문 손님도 올 때마다 새로 뽑는다(김언호 가안).
//                  그날의 이변이 있으면 이변 층·축을 방문 입력에 넣는다. 대사 생성기가 목적지가 이변 층인 방문만 그 축 위험을 +1 한다.
//   Spawn       — 외형 목록이 방문의 이름·종족·직업으로 고른 모델을 쓴다(종족·직업별 외형 표는 두지 않는다 — 김언호 2026-12-02).
//                  첫 손님도 프리팹을 복제한다. 찾지 못했거나 모델이 비어 있으면 기본 템플릿을 복제하고 그 종족·직업 조합마다 한 번 알린다.
//   EndService  — 구독을 풀고 생성한 손님을 모두 파괴하고 템플릿은 꺼 둔 채 남긴다. 명단을 비운다. 그날 손님 목록은 정산이 읽도록 남긴다.
// 손님·방문 ID, 입장 간격, 대사 추첨이 모두 그날 난수를 쓰므로 같은 일차 시작 스냅샷으로 열면 같은 손님이 같은 순서로 온다.
// 목적지 층은 그날 난수를 쓰지 않고 (그날 시드, 손님 ID)로 따로 뽑는다. 그날 난수의 소비 순서가 바뀌면 방문 ID가 밀려 영업 중 저장 복원이 깨진다.
// 오늘의 이변도 같은 이유로 그날 난수를 쓰지 않고 그날 시드로 따로 정한다. 그날 시드와 일차 시작의 열린 층 수만으로 정해지므로 저장하지 않는다.
// 영업 중 저장을 불러올 때는 확정 보고를 다시 확정한 뒤 영업을 되살리므로 열린 층 수가 저장 전과 같고, 같은 방문이 같은 층으로 다시 만들어진다.
// 방문 원고를 만들 수 없으면(Resources 누락) 오류를 남기고 그 입장을 미룬 채 둔다.
// 소식·층 지식 — 하루를 열 때 그날의 열람 기록을 새로 만든다. 방문을 배치할 때와 새 정보를 얻을 때 같은 규칙으로 수첩을 갱신한다.
using System;
using System.Collections.Generic;
using System.Linq;
using DOB.Define;
using DOB.Systems;
using UnityEngine;

namespace DOB.Manager
{
    /// <summary>그날 손님 명단과 손님 오브젝트. 방문 단계는 명단이, 걷기는 FirstGuestService가 맡는다.</summary>
    public sealed class GuestManager : MonoBehaviour
    {
        /// <summary>손님 수·입장 간격·대기 기준값(08.Data/SO_ServiceRoster).</summary>
        [SerializeField] private ServiceRosterSettings settings;
        /// <summary>대응 외형이 없을 때 복제할 기본 외형이자 손님을 생성할 부모의 기준(Basement의 꺼 둔 PF_Guest). 손님으로 직접 쓰지 않는다.</summary>
        [SerializeField] private Transform template;

        // 통합 테스트가 손님 수·간격을 줄이려고 씬 기준값 대신 넣는다. 게임 코드는 쓰지 않는다.
        internal static ServiceRosterSettings SettingsOverride;
        // 통합 테스트가 외형 목록을 이름 없이 종족·직업으로만 찾게 한다(옛 종족·직업 외형 표와 같은 결과). 게임 코드는 쓰지 않는다.
        internal static bool TemplateOnlyOverride;
        // 통합 테스트가 외형이 없는 경우를 보려고 Resources의 외형 목록 대신 넣는다. 3D 모델 고르기에만 쓴다(초상 id는 실제 목록). 게임 코드는 쓰지 않는다.
        internal static GuestPortraitCatalog PortraitsOverride;
        // 2일차 이후를 다루는 기존 통합 테스트가 기대값을 이변 없이 유지하려고 켠다(TestGuestRoster). 게임 코드는 쓰지 않는다.
        internal static bool NoFloorEventOverride;
        // 같은 손님이 매일 와도 로그가 쌓이지 않게, 외형이 없다고 알린 「종족/직업」을 기억한다.
        private readonly HashSet<string> reportedMissingBodies = new HashSet<string>();
        private readonly List<GuestAgent> agents = new List<GuestAgent>();
        private List<GuestRecord> todaysGuests = new List<GuestRecord>();
        private System.Random random;
        private int day;
        private Transform entrance;
        // PrepareDay가 넘긴 그날 입력. 그 일차의 것이 아니면 쓰지 않는다.
        private int preparedDay;
        private List<(GuestRecord Guest, GuestDialogueVisit Visit)> tutorialGuests;
        private int wordOfMouthBonus;
        private IReadOnlyList<GuestRecord> returning;
        private DayProgress savedDay;
        private IEnumerable<string> takenNames;
        private int daySeed;
        private Func<int> openFloors;
        // BeginService가 정한 그날의 열린 층 수 읽기. 준비된 입력이 없으면 null(모두 1층).
        private Func<int> openFloorsToday;
        private DungeonFloorKnowledge floorKnowledge;

        private ServiceRosterSettings Settings => SettingsOverride ? SettingsOverride : settings;
        private GuestPortraitCatalog Portraits => PortraitsOverride ? PortraitsOverride : Resources.Load<GuestPortraitCatalog>(GuestPortraitCatalog.ResourceName);
        /// <summary>오늘 명단. 영업 전·후에는 null.</summary>
        public ServiceRoster Roster { get; private set; }
        /// <summary>입장한 순서의 손님 오브젝트.</summary>
        public IReadOnlyList<GuestAgent> Agents => agents;
        /// <summary>입장 순서대로의 그날 손님 신원(재방문은 명부 기록, 신규는 그날 뽑은 신원). 마감 정산이 명부 등록에 쓴다.</summary>
        public IReadOnlyList<GuestRecord> TodaysGuests => todaysGuests;
        /// <summary>그날의 이변(층·축·소식 문장). PrepareDay가 그날 아침 시작 때 열린 층으로 한 번 정한다. 이변이 없는 날·준비된 입력이 없으면 null.</summary>
        public FloorEvent TodaysEvent { get; private set; }
        /// <summary>오늘의 이변을 실제 준비 화면에서 읽었는지. 일차 진행 저장에 사용한다.</summary>
        public bool HasReadDungeonNews => floorKnowledge?.HasReadNews == true;

        /// <summary>수첩에 표시할 수 있는 층 기본 위험인지.</summary>
        public bool IsFloorRiskKnown(int floor, string axis) => floorKnowledge?.IsFloorRiskKnown(floor, axis) == true;

        /// <summary>시장·문패가 실제로 표시한 이변을 받는다. 같은 날 이미 입장한 방문에도 적용한다.</summary>
        internal void ReadDungeonNews(FloorEvent shown)
        {
            if (floorKnowledge?.Read(shown) == true)
                RefreshFloorKnowledge();
        }

        /// <summary>새 단서 발견·보고 공개 뒤 이미 만들어진 방문의 수첩도 바로 갱신한다.</summary>
        internal void RefreshFloorKnowledge()
        {
            foreach (var agent in agents)
                floorKnowledge?.ApplyTo(agent.Visit);
        }
        /// <summary>그날 올 손님 수(명). 영업 중이면 명단 수, 영업 전(준비 단계)이면 PrepareDay 입력을 명단과 같은 규칙으로 센다. 준비된 입력이 없으면 0.</summary>
        public int ExpectedGuests
        {
            get
            {
                if (Roster != null) return todaysGuests.Count;
                if (tutorialGuests != null) return tutorialGuests.Count;
                if (preparedDay < 1 || !Settings) return 0;
                var back = new HashSet<string>();
                if (returning != null)
                    foreach (var guest in returning)
                        if (guest != null) back.Add(guest.GuestId);
                return back.Count + DailyRoster.NewGuestCount(Settings, preparedDay, back.Count, wordOfMouthBonus);
            }
        }
        /// <summary>서빙을 받지 못하고 기다릴 수 있는 한도(초). 말풍선의 남은 비율에 쓴다.</summary>
        public float LeaveAfterSeconds => Settings.LeaveAfterSeconds;
        /// <summary>서빙 직후 기쁨 표정을 보이는 시간(초).</summary>
        public float ServedMoodSeconds => Settings.ServedMoodSeconds;
        /// <summary>서빙 뒤 자리에 앉아 먹는 시간(초). 0이면 바로 일어난다.</summary>
        public float EatingSeconds => Settings.EatingSeconds;
        /// <summary>입구 줄 간격(m).</summary>
        public float QueueSpacing => Settings.QueueSpacing;
        /// <summary>기준값·템플릿 연결 오류. 문제가 없으면 null.</summary>
        public string SetupError => !template ? "손님 템플릿이 없습니다." : !Settings ? "영업 손님 기준값이 없습니다." : Settings.Validate();
        /// <summary>방문 ID, 종료 방식. 명단이 방문을 끝낸 순간 한 번 알린다.</summary>
        public event Action<string, ServiceVisitEnd> VisitEnded;
        /// <summary>새 손님이 입장했을 때 한 번 알린다(효과음). 불러오기 복원은 알리지 않는다.</summary>
        public event Action<string> GuestEntered;

        /// <summary>오늘 손님의 입맛 태그. 오늘 손님이 아니거나 입맛 기준이 없어 정하지 못했으면 빈 목록.</summary>
        public IReadOnlyList<string> TastesOf(string guestId) =>
            todaysGuests.Find(g => g.GuestId == guestId)?.Tastes ?? (IReadOnlyList<string>)Array.Empty<string>();

        /// <summary>서빙한 접시로 그 손님의 입맛 점수(−2·0·+2)를 낸다. 입맛 기준이나 손님 입맛이 없으면 null.</summary>
        public int? TasteScoreFor(string guestId, string dish, IEnumerable<string> seasonings)
        {
            var rules = Resources.Load<TasteRules>(TasteRules.ResourceName);
            var tastes = TastesOf(guestId);
            if (!rules || tastes.Count == 0)
                return null;
            return TasteJudge.Score(tastes, TasteJudge.DishFlavors(rules, dish, seasonings));
        }

        /// <summary>서빙한 접시에 대해 그 손님이 방명록에 남길 한 줄 (#105 입맛별 대사표). 대사표 · 입맛 기준 · 손님 입맛이 없으면 null.</summary>
        public string GuestbookLineFor(string guestId, string dish, IEnumerable<string> seasonings)
        {
            var rules = Resources.Load<TasteRules>(TasteRules.ResourceName);
            return rules ? GuestbookLineJudge.Line(GuestbookLines.Load(), TastesOf(guestId), TasteJudge.DishFlavors(rules, dish, seasonings)) : null;
        }

        /// <summary>오늘 손님의 싫어하는 맛. 오늘 손님이 아니거나 입맛 기준이 없어 정하지 못했으면 빈 목록.</summary>
        public IReadOnlyList<string> DislikesOf(string guestId) =>
            todaysGuests.Find(g => g.GuestId == guestId)?.Dislikes ?? (IReadOnlyList<string>)Array.Empty<string>();

        /// <summary>금화에 쓰는 접시 맛 점수(기본 + 입맛 일치 수 − 싫어하는 맛이 들면 감점, 0 이상). 입맛 기준이 없거나 손님 입맛이 없으면 기본 점수.
        /// 요리 화면의 예상 대금과 서빙 대금이 함께 쓴다.</summary>
        public int FlavorScoreFor(MarketRules market, string guestId, string dish, IEnumerable<string> seasonings)
        {
            var rules = Resources.Load<TasteRules>(TasteRules.ResourceName);
            return PriceJudge.FlavorScore(market, TastesOf(guestId), rules ? TasteJudge.DishFlavors(rules, dish, seasonings) : new HashSet<string>(),
                DislikesOf(guestId));
        }

        /// <summary>서빙한 접시에 그 손님이 싫어하는 맛이 들었는지. 입맛 기준이 없으면 거짓.</summary>
        public bool AteDislikedFor(string guestId, string dish, IEnumerable<string> seasonings)
        {
            var rules = Resources.Load<TasteRules>(TasteRules.ResourceName);
            return rules && PriceJudge.HasDisliked(DislikesOf(guestId), TasteJudge.DishFlavors(rules, dish, seasonings));
        }

        /// <summary>그 방문의 손님 오브젝트. 없으면 null.</summary>
        public GuestAgent Find(string visitId) => agents.Find(a => a.VisitId == visitId);

        /// <summary>그 일차 영업의 입력을 받는다. 명단은 BeginService에서 만든다.</summary>
        /// <param name="comingToday">명부에서 그 일차에 올 수 있는 손님.</param>
        /// <param name="knownNames">신규 손님 이름에서 뺄 이름(영구 거절되지 않은 명부 손님).</param>
        /// <param name="seed">그 일차의 난수 시드. 같은 시드면 같은 손님이 같은 순서로 같은 층으로 간다.</param>
        /// <param name="openFloorsSource">손님이 입장하는 순간의 열린 층 수를 읽는다. null이면 모두 1층.
        /// 그날의 이변은 이 함수를 여기서 한 번 읽은 값(그날 아침 시작 때 열린 층)으로 정한다.</param>
        public void PrepareDay(int serviceDay, int wordOfMouthNewGuests, IReadOnlyList<GuestRecord> comingToday,
            IEnumerable<string> knownNames, int seed, Func<int> openFloorsSource, Func<int, string, bool> isRiskRevealed = null,
            Func<string, bool> isCauseLearned = null, bool readDungeonNews = false, DayProgress savedProgress = null)
        {
            tutorialGuests = null;
            preparedDay = serviceDay;
            wordOfMouthBonus = Mathf.Max(0, wordOfMouthNewGuests);
            returning = comingToday;
            savedDay = savedProgress;
            takenNames = knownNames;
            daySeed = seed;
            openFloors = openFloorsSource;
            TodaysEvent = DrawEvent(serviceDay, seed, openFloorsSource?.Invoke() ?? 1);
            var rules = Resources.Load<GuestDialogueRules>("SO_GuestDialogueRules");
            floorKnowledge = new DungeonFloorKnowledge(rules ? rules.Causes : null, TodaysEvent, isRiskRevealed, isCauseLearned, readDungeonNews);
        }

        /// <summary>연습은 첫 접시를 만들 수 있는 세 방문을 미리 뽑고 입장까지 같은 대사와 위험을 보관한다.</summary>
        public bool PrepareTutorial(int seed, KitchenRules kitchen, MarketRules market, Func<string, bool> isCauseLearned = null)
        {
            var pool = Resources.Load<GuestArrivalPool>(GuestArrivalPool.ResourceName);
            var rules = Resources.Load<GuestDialogueRules>("SO_GuestDialogueRules");
            if (!pool || !rules || !kitchen || !market) return false;
            var catalog = Portraits;
            try
            {
                tutorialGuests = TutorialGuestRoster.Draw(pool, rules, kitchen, market, new System.Random(seed),
                    Resources.Load<TasteRules>(TasteRules.ResourceName), (name, race, job) => catalog ? catalog.PortraitIdOf(name, race, job) : null);
            }
            catch (InvalidOperationException e)
            {
                Debug.LogError("[DOB] 연습 손님 준비 실패. " + e.Message, this);
                return false;
            }
            preparedDay = 0;
            savedDay = null;
            daySeed = seed;
            openFloors = null;
            TodaysEvent = null;
            floorKnowledge = new DungeonFloorKnowledge(rules.Causes, null, null, isCauseLearned, false);
            return true;
        }

        // 층 기준·대사 규칙이 없거나 층 기준이 잘못됐으면 이변 없음(잘못된 층 기준은 정산 총괄이 하루를 열 때 거절한다).
        private static FloorEvent DrawEvent(int serviceDay, int seed, int openFloorsAtStart)
        {
            if (NoFloorEventOverride)
                return null;
            var floors = FloorProgressRules.Load();
            var rules = Resources.Load<GuestDialogueRules>("SO_GuestDialogueRules");
            if (!floors || !rules || floors.Validate() != null)
                return null;
            return FloorEventDraw.Pick(serviceDay, openFloorsAtStart, floors, rules, seed);
        }

        /// <summary>식당이 준비되면 그날 손님 목록과 명단을 연다. 첫 손님은 첫 입장 대기 뒤 Tick에서 입구에 선다.</summary>
        public bool BeginService(int serviceDay, Transform guestEntrance)
        {
            string error = SetupError;
            var pool = Resources.Load<GuestArrivalPool>(GuestArrivalPool.ResourceName);
            if (error == null && !pool) error = "Resources에서 손님 후보를 찾을 수 없습니다.";
            if (Roster != null || !guestEntrance || error != null)
            {
                if (error != null) Debug.LogError("[DOB] " + error, this);
                return false;
            }
            day = serviceDay;
            entrance = guestEntrance;
            bool prepared = preparedDay == serviceDay;
            // 준비된 입력이 없으면(씬만 따로 실행) 재방문 없이 새 시드로 연다.
            random = new System.Random(prepared ? daySeed : Guid.NewGuid().GetHashCode());
            openFloorsToday = prepared ? openFloors : null;
            if (!prepared)
            {
                savedDay = null;
                TodaysEvent = null;
                floorKnowledge = null;
            }
            bool tutorial = prepared && tutorialGuests != null;
            todaysGuests = tutorial ? tutorialGuests.ConvertAll(entry => entry.Guest)
                : DailyRoster.Compose(Settings, pool, day, prepared ? returning : null, prepared ? takenNames : null,
                    prepared ? wordOfMouthBonus : 0, random, Resources.Load<TasteRules>(TasteRules.ResourceName));
            Roster = new ServiceRoster(Settings, random, todaysGuests.Count, tutorial);
            Roster.VisitEnded += OnVisitEnded;
            template.gameObject.SetActive(false);
            // 외형 목록이 없어도 영업이 열리도록 SetupError에 넣지 않고 알리기만 한다.
            if (!Portraits)
                Debug.LogError("[DOB] 손님 외형 목록을 찾을 수 없어 모든 손님이 기본 외형으로 입장합니다.", this);
            Tick(0f);
            return true;
        }

        /// <summary>입장·대기 시계가 허용한 경과 시간을 명단에 넘기고, 허락된 입장을 처리한다.
        /// admit이 거짓이면(본영업 응대 중) 미뤄 둔 입장은 그대로 두고 들이지 않는다(데모 검수 5번).</summary>
        public void Tick(float arrivalAndWaitDelta, bool admit = true)
        {
            if (Roster == null)
                return;
            Roster.Tick(arrivalAndWaitDelta);
            while (admit && Roster.CanAdmit)
            {
                var guest = todaysGuests[Roster.Entered];
                var visit = day == 0 && tutorialGuests != null ? tutorialGuests[Roster.Entered].Visit : CreateVisit(guest);
                if (visit == null || !Roster.Admit(visit.VisitId, visit.GuestId))
                    return;
                Spawn(visit);
                GuestEntered?.Invoke(visit.VisitId);
            }
        }

        /// <summary>수동 저장을 불러올 때 저장된 입장 수만큼 같은 난수 순서로 방문을 다시 만들고 단계·대기·점수를 덮어쓴다.
        /// 끝난 방문은 손님 오브젝트를 두지 않는다. 방문 ID가 저장과 다르면 false(그때까지 만든 방문은 남는다).
        /// todaysClues가 있으면 남은 방문마다 같은 손님의 그날 단서 키를 다시 발견해 대사·초상 표시와 방문 위험 칸을 되살린다.
        /// 예전 원고의 대사 키는 이번 방문에 해당하는 위험만 복원한다(장기 수첩은 RelationshipManager가 따로 되살린다).</summary>
        public bool RestoreProgress(RosterProgress saved, IReadOnlyList<ClueRecord> todaysClues = null)
        {
            if (Roster == null || saved == null || saved.Visits.Count > todaysGuests.Count || Roster.Entered > saved.Visits.Count)
                return false;
            var created = new List<GuestDialogueVisit>();
            // 첫 입장 대기가 0이면 BeginService가 이미 앞 손님을 들였으므로 그 다음부터 만든다.
            for (int i = Roster.Entered; i < saved.Visits.Count; i++)
            {
                var visit = CreateVisit(todaysGuests[i]);
                if (visit == null || visit.VisitId != saved.Visits[i].VisitId || !Roster.AdmitRestored(visit.VisitId, visit.GuestId))
                    return false;
                created.Add(visit);
            }
            if (!Roster.Restore(saved))
                return false;
            foreach (var agent in agents)
                if (Roster.Find(agent.VisitId).Stage == ServiceVisitStage.Ended)
                {
                    agent.Move = GuestAgent.Movement.Gone;
                    agent.gameObject.SetActive(false);
                }
            foreach (var visit in created)
                if (Roster.Find(visit.VisitId).Stage != ServiceVisitStage.Ended)
                    Spawn(visit);
            foreach (var progress in saved.Visits)
            {
                if (progress.Stage == ServiceVisitStage.Ended) continue;
                var agent = Find(progress.VisitId);
                if (!agent || agent.Visit == null) continue;
                if (progress.DiscoveredKeys != null)
                    foreach (var key in progress.DiscoveredKeys)
                        agent.Visit.RestoreDiscoveredKey(key);
                else if (todaysClues != null && saved.Visits.Count(v => v.GuestId == progress.GuestId) == 1)
                    foreach (var clue in todaysClues)
                        agent.Visit.RestoreTodaysClue(clue);
            }
            return true;
        }

        private void Spawn(GuestDialogueVisit visit)
        {
            floorKnowledge?.ApplyTo(visit);
            FirstGuestDialogue.RestorePortraitTraits(visit);
            var prefab = BodyOf(visit);
            var source = prefab ? prefab : template.gameObject;
            var body = Instantiate(source, template.parent);
            body.name = source.name + "_" + (agents.Count + 1);
            // 캐릭터 프리팹을 고치지 않도록 이동 컴포넌트가 없으면 실행 중에 붙인다.
            var agent = body.TryGetComponent<GuestAgent>(out var found) ? found : body.AddComponent<GuestAgent>();
            agent.Begin(visit, entrance);
            agents.Add(agent);
        }

        // 외형 목록에서 모델을 고른다. 테스트가 바꿔 끼운 목록은 빈 목록도 그대로 검증한다.
        private GameObject BodyOf(GuestDialogueVisit visit)
        {
            var portraits = Portraits;
            if (!portraits)
                return null; // 목록이 없다는 오류는 BeginService에서 한 번 남겼다.
            string name = TemplateOnlyOverride ? null : visit.GuestName;
            if (portraits.Find(name, visit.Race, visit.Job, out var entry) && entry.model)
                return entry.model;
            if (reportedMissingBodies.Add(visit.Race + "/" + visit.Job))
                Debug.LogError($"[DOB] 손님 외형 목록에 「{visit.Race} {visit.Job}」 외형이 없어 기본 외형으로 입장합니다.", this);
            return null;
        }

        /// <summary>영업이 끝나거나 식당이 내려가면 손님 오브젝트를 정리한다.</summary>
        public void EndService()
        {
            if (Roster != null)
                Roster.VisitEnded -= OnVisitEnded;
            Roster = null;
            foreach (var agent in agents)
                if (agent)
                    Destroy(agent.gameObject);
            agents.Clear();
            if (template)
                template.gameObject.SetActive(false);
        }

        private void OnDestroy() => EndService();

        private void OnVisitEnded(string visitId, ServiceVisitEnd end) => VisitEnded?.Invoke(visitId, end);

        private GuestDialogueVisit CreateVisit(GuestRecord guest)
        {
            var pool = Resources.Load<GuestArrivalPool>(GuestArrivalPool.ResourceName);
            var rules = Resources.Load<GuestDialogueRules>("SO_GuestDialogueRules");
            if (!pool || !rules)
            {
                Debug.LogError("[DOB] Resources에서 손님 후보 또는 대사 규칙을 찾을 수 없습니다.");
                return null;
            }

            var input = new GuestVisitInput
            {
                GuestId = guest.GuestId,
                VisitId = DailyRoster.NewId(random),
                GuestName = guest.Name,
                Race = guest.Race,
                Job = guest.Job,
                Day = day,
                Floor = DestinationOf(guest),
                // 이변이 없으면 0층·null이라 어느 목적지와도 맞지 않는다.
                EventFloor = TodaysEvent?.Floor ?? 0,
                EventAxis = TodaysEvent?.Axis,
                Affinity = guest.Affinity,
                PreviousVisits = guest.Visits,
                IsTired = pool.DrawTired(day, random),
                PersonalWeakness = guest.Weakness,
                PortraitId = Resources.Load<GuestPortraitCatalog>(GuestPortraitCatalog.ResourceName)?.PortraitIdOf(guest.Name, guest.Race, guest.Job)
            };
            return GuestDialogueGenerator.Generate(rules, input, random, SavedDialogueKeys(input));
        }

        private IReadOnlyList<string> SavedDialogueKeys(GuestVisitInput input)
        {
            var visits = savedDay?.Roster?.Visits;
            var saved = visits?.FirstOrDefault(v => v.VisitId == input.VisitId && v.GuestId == input.GuestId);
            if (saved == null || saved.DiscoveredKeys != null) return saved?.DiscoveredKeys;
            // 스키마 11~17에는 그날의 수첩만 있다. 어느 방문에서 클릭했는지 식별할 수 있을 때만 원고를 되살린다.
            if (visits.Count(v => v.GuestId == input.GuestId) != 1) return null;
            return savedDay.Clues.Where(c => c != null && c.MatchesVisit(input.GuestId, input.Floor) && c.IsDialogueExpression)
                .Select(c => c.Key).ToArray();
        }

        // 그날 난수(random)를 쓰지 않는다. 준비된 입력·층 기준이 없거나 기준이 잘못됐으면 1층(잘못된 기준은 정산 총괄이 하루를 열 때 거절한다).
        private int DestinationOf(GuestRecord guest)
        {
            var rules = openFloorsToday != null ? FloorProgressRules.Load() : null;
            if (!rules || rules.Validate() != null)
                return 1;
            return FloorDraw.Pick(Mathf.Clamp(openFloorsToday(), 1, rules.FloorCount), rules.DeepestFloorWeight, daySeed, guest.GuestId);
        }
    }
}
