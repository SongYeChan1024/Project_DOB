// =====================================================================
// ReturnReportPresenter — 아침 귀환 보고 화면에 그날 손님별 보고를 채운다
// 역할   : 보고 화면이 열리면(Opened) 어젯밤 던전에 간 손님들의 보고 데이터를 만들어 ShowReport로 넘긴다.
//          보고 화면 열기 · 닫기와 [준비하러 가기]는 DayFlowPresenter가 맡는다 (팀 교체 지점 규칙).
// 호출자 : ReturnReportView.Opened, GameManager (Bind — 하루를 준비할 때 보고 조회를 연결, 끝날 때 해제)
// 호출   : ReturnReportView.ShowReport
// 상태   : 연결된 보고 조회 함수와 신규 재료 판별 함수. 연결 전(단독 테스트 씬)에는 시안과 같은 더미 손님 3명을 매번 만든다.
// 비고   : TODO(계약) 표시된 곳이 백엔드 값으로 바뀔 자리 (Docs/개발/FeatureManagerMap.md F9 · F10).
//          결과 등급 · 축별 부족 · 전리품 · 층 위험 기록 · 그날 일러스트 등급 → SettlementManager (ReturnResolver · FloorProgress)
//          호감 변화 · 단골까지 남은 값 → RelationshipManager (Affinity)
//          🔴 그날 총합 점수 계산식과 일러스트 1~5 구간은 미정 (송예찬 · 김언호와 정하기)
//          연결됨 (2026-11-24 김언호): SettlementManager.Reports(VisitResult 목록)와 IsNewMaterial을 Bind로 받는다
//            VisitResult → 이 화면: GuestId·VisitId·GuestName 그대로 / Grade(ExpeditionGrade) → ReturnResult (이름 순서 같음)
//            Risks · Protections · Shortfalls(독·열·냉기·어둠·체력·함정 순서) → 위험이 있었거나 모자랐던 축의 줄과 칸
//            Loot(재료 이름) → 같은 재료는 한 칸으로 묶어 개수(×N) · 그림 · 신규 표시 (이름 → 그림은 PrepScreenPresenter.Ingredients 표)
//            아직 계약에 없는 것: 종족·직업, 층 이름, 한마디, 수첩 기록, 얼굴, 그날 일러스트 등급 → 비워 둔다
//          호감 (홍준우 2026-11-25): Bind 세 번째 인자로 RelationshipManager.YesterdayAffinities(VisitAffinity 목록)를 받으면
//            VisitId로 보고와 짝을 지어 Total → 변화량, Wait · Taste · Expedition → "대기 · 맛 · 던전" 내역을 채운다
//            단골까지 남은 값 · 막대는 단골 기준값이 계약에 없어 비워 둔다. 3단계 PR에서 GameManager가 세 번째 인자를 넘긴다 (김언호)
//            확정: 화면은 확정하지 않아도 된다 (준비로 넘어갈 때 백엔드가 남은 보고를 모두 한 번씩 확정)
//          층 공개 · 개방 (홍준우 2026-11-28, FeatureManagerMap F9 홍준우 인계): UIManager.ConnectDay로 정산 · 호감 Manager가 이어지면
//            손님 보고를 펼칠 때 그 보고의 확정을 요청하고(SettlementManager.ConfirmReport — 다시 요청해도 한 번만 처리),
//            FloorOutcomeOf의 공개 축 → 「수첩에 적은 층 위험」으로 옮긴다 (새로 연 층은 아침 귀환 보고에서만, 정산 창에는 없음).
//            호감은 Bind 세 번째 인자가 없으면 RelationshipManager.YesterdayAffinities를, 「오늘 새 손님」은 WordOfMouthBonus를 읽는다.
//
// 의사코드
// [켜질 때]   화면의 Opened · GuestShowing · SettlementOpening을 구독한다 / [꺼질 때] 구독을 푼다
// [연결]      보고 조회 함수와 신규 재료 판별 함수, (있으면) 방문 호감 조회 함수를 받아 둔다
// [호감]      보고마다 같은 VisitId의 호감을 찾아 합계와 내역만 옮긴다. 없으면 호감 칸을 비운다 (다시 계산하지 않는다)
//             호감 조회 함수가 없고 호감 Manager가 이어져 있으면 그 전날 방문 호감을 쓴다
// [열림]      연결 전이면 더미 보고를, 연결됐으면 전날 방문 결과를 화면 데이터로 옮겨 넘긴다 (판정은 다시 계산하지 않는다)
//             이미 확정된 보고(다시 연 화면 · 불러온 저장)는 층 공개 결과를 미리 채운다
// [손님 펼침] 정산 Manager가 없거나 방문 ID가 없으면 그대로 둔다
//             → 확정을 요청하고 층 공개 결과가 있으면 수첩 칸을 채운다. 복원 중이 아닌 새 확정만 이번 착지를 기다린다.
// [도장]      기다리던 손님이나 최종 승인 도장이 착지하면 GameManager에 알린다. 다른 장을 열면 이전 손님의 착지는 취소한다.
// [정산 창]   정산 Manager가 없으면 그대로 둔다 → 보고를 모두 확정 요청하고 수첩 칸을 채운다
//             → 정산 값을 다시 모은다: 어제 방문 기록(요리 · 대기 · 입맛 · 돌려보냄)만, 오늘 새 손님, 지금 · 어제 번 금화
//             (정산 창은 영업 중에 알게 된 것만 — 등급 · 위험 · 재료 · 층 · 던전 호감은 귀환 보고에서 먼저 보이지 않게, 홍준우 2026-12-02)
// =====================================================================
using System;
using System.Collections.Generic;
using System.Linq;
using DOB.Define;
using DOB.UI;
using UnityEngine;

namespace DOB.Manager
{
    /// <summary>귀환 보고 화면에 손님별 보고를 채운다. 판정 · 보상은 계산하지 않는다.</summary>
    public sealed class ReturnReportPresenter : MonoBehaviour
    {
        [SerializeField] private ReturnReportView view;
        /// <summary>재료 그림 (07.UI/Sprites/Items). 파일 이름으로 찾는다 (예: T_UI_IngSlimeJelly).</summary>
        [SerializeField] private Sprite[] itemIcons = Array.Empty<Sprite>();
        /// <summary>정산 창 호감 막대의 방문 최대 점수 · 입소문 눈금 (SO_AffinityRules). 비우면 막대를 숨긴다.</summary>
        [SerializeField] private AffinityRules affinityRules;
        /// <summary>손님 얼굴 (07.UI/Sprites/GuestDialogue의 T_UI_Portrait_○○). 보고의 portraitId로 찾는다.</summary>
        [SerializeField] private Sprite[] portraits = Array.Empty<Sprite>();

        /// <summary>새로 확정된 손님의 도장이나 최종 승인 도장이 종이에 닿았다.</summary>
        public event Action StampLanded;

        private void OnEnable()
        {
            if (!view) return;
            view.Opened += OnOpened;
            view.GuestShowing += OnGuestShowing;
            view.GuestStampLanded += OnGuestStampLanded;
            view.SettlementStampLanded += OnSettlementStampLanded;
            view.SettlementOpening += OnSettlementOpening;
        }

        private void OnDisable()
        {
            if (!view) return;
            view.Opened -= OnOpened;
            view.GuestShowing -= OnGuestShowing;
            view.GuestStampLanded -= OnGuestStampLanded;
            view.SettlementStampLanded -= OnSettlementStampLanded;
            view.SettlementOpening -= OnSettlementOpening;
            awaitingStamp = null;
        }

        // 지금 화면에 보낸 실제 보고 (손님 펼침 · 정산 창이 다시 쓴다). 더미이거나 열기 전이면 비어 있다
        private readonly Dictionary<string, VisitResult> shownVisits = new Dictionary<string, VisitResult>();
        private ReturnGuestData[] shownGuests = Array.Empty<ReturnGuestData>();
        private DaySettlementData shownSettlement;
        private int shownDay;

        // 보고 화면(BasementUI 씬)과 정산 총괄(Basement 씬)은 서로 다른 씬이라 참조를 직렬화할 수 없다.
        // GameManager가 하루를 준비할 때 조회 함수를 넘겨 준다 (2026-11-24 김언호, 실행 연결).
        private Func<IReadOnlyList<VisitResult>> readReports;
        private Func<string, bool> isNewMaterial;
        private Func<IReadOnlyList<VisitAffinity>> readAffinities;
        private Func<bool> isRestoring;
        private ReturnGuestData awaitingStamp;

        /// <summary>오늘 아침 보고 · 신규 재료 판별 · 전날 방문 호감을 읽을 곳을 연결한다. null을 넘기면 연결을 푼다.
        /// restoring은 새 확정 순간에 저장을 되살리는 중인지 판별한다. 착지는 복원이 끝난 뒤 도착할 수 있다.</summary>
        public void Bind(Func<IReadOnlyList<VisitResult>> reports, Func<string, bool> isNew,
            Func<IReadOnlyList<VisitAffinity>> affinities = null, Func<bool> restoring = null)
        {
            readReports = reports;
            isNewMaterial = isNew;
            readAffinities = affinities;
            isRestoring = restoring;
            awaitingStamp = null;
        }

        private void OnOpened(int day)
        {
            awaitingStamp = null;
            shownVisits.Clear();
            shownGuests = Array.Empty<ReturnGuestData>();
            shownSettlement = null;
            // 연결되지 않은 단독 테스트 씬에서는 시안과 같은 더미 손님을 보여 준다.
            if (readReports == null)
            {
                var dummy = new[] { Haru(), Bori(), Sol() };
                // 더미: 보고 손님 셋을 서빙한 손님으로, 하나는 돌려보낸 손님으로 (시안 「정산 · 영업만」)
                var dummySettle = new DaySettlementData
                {
                    day = Mathf.Max(1, day - 1), summary = "어제 영업을 정리했어요 · 손님 4명이 다녀갔어요",
                    guests = new[]
                    {
                        DummyServed(dummy[0], "구운 빵", "Bread", true, 2, 1),
                        DummyServed(dummy[1], "숲버섯 수프", "MushroomSoup", false, 1, -1),
                        DummyServed(dummy[2], "구운 빵", "Bread", false, 1, 0),
                        new SettleGuestData { name = "그렌", sub = "드워프 · 전사", notServed = "돌려보냈어요", wait = 0, service = -4 },
                    },
                    newGuests = 2, guestbookNew = 3, goldEarned = "+31", goldNow = "81",
                };
                view.ShowReport(new ReturnReportViewData
                {
                    illustrationTier = 2, // TODO(계약) 그날 총합 점수 등급 1~5
                    guests = dummy,
                    settlement = dummySettle,
                });
                return;
            }

            // 실제 게임: 전날 파견한 손님별 확정 결과를 그대로 옮긴다. 판정은 다시 계산하지 않는다.
            var affinities = readAffinities?.Invoke() ?? UIManager.Relationship?.YesterdayAffinities ?? Array.Empty<VisitAffinity>();
            var visits = (readReports() ?? Array.Empty<VisitResult>()).Where(v => v != null).ToArray();
            foreach (var visit in visits)
                if (!string.IsNullOrEmpty(visit.VisitId)) shownVisits[visit.VisitId] = visit;
            var guests = visits
                .Select(visit => WithAffinity(ToGuest(visit), affinities.FirstOrDefault(a => a != null && a.VisitId == visit.VisitId)))
                .ToArray();
            // 이미 확정된 보고(다시 연 화면 · 불러온 저장)는 확정 요청 없이 층 공개 결과만 채운다
            foreach (var guest in guests) FillNote(guest);
            shownGuests = guests;
            shownDay = day;
            shownSettlement = RealSettle();
            view.ShowReport(new ReturnReportViewData
            {
                illustrationTier = 0, // 🔴 그날 총합 점수 계산식이 정해지기 전에는 일러스트를 비운다
                guests = guests,
                settlement = shownSettlement,
            });
        }

        // ---------------- 손님 펼침 · 정산 창 (층 공개 · 개방, FeatureManagerMap F9 홍준우 인계) ----------------

        // 손님 보고를 펼칠 때: 확정을 요청하고(다시 요청해도 백엔드가 한 번만 처리) 공개된 층 위험을 수첩 칸에 채운다
        private void OnGuestShowing(ReturnGuestData guest)
        {
            awaitingStamp = null;
            if (guest == null || !shownVisits.ContainsKey(guest.visitId ?? string.Empty)) return;
            if (!(UIManager.Settlement is SettlementManager settlement)) return;
            if (settlement.ConfirmReport(guest.visitId) == ReportConfirmResult.Confirmed && isRestoring?.Invoke() != true)
                awaitingStamp = guest;
            FillNote(guest);
        }

        private void OnGuestStampLanded(ReturnGuestData guest)
        {
            if (guest == null || guest != awaitingStamp) return;
            awaitingStamp = null;
            StampLanded?.Invoke();
        }

        private void OnSettlementStampLanded()
        {
            if (shownSettlement != null)
                StampLanded?.Invoke();
        }

        // [최종 정산] 직전: 안 펼친 보고도 확정을 요청하고, 정산 값을 같은 객체에 다시 채운다 (화면이 이 객체를 그린다)
        private void OnSettlementOpening()
        {
            awaitingStamp = null;
            if (shownSettlement == null || !(UIManager.Settlement is SettlementManager settlement)) return;
            foreach (var guest in shownGuests)
            {
                settlement.ConfirmReport(guest.visitId);
                FillNote(guest);
            }
            var fresh = RealSettle();
            shownSettlement.summary = fresh.summary;
            shownSettlement.guests = fresh.guests;
            shownSettlement.newGuests = fresh.newGuests;
            shownSettlement.guestbookNew = fresh.guestbookNew;
            shownSettlement.goldNow = fresh.goldNow;
            shownSettlement.goldEarned = fresh.goldEarned;
        }

        // 실제 정산 창 값: 어제 방문 기록(영업 중에 본 것) + 오늘 새 손님 · 지금 금화 · 어제 번 금화
        private DaySettlementData RealSettle()
        {
            var affinities = readAffinities?.Invoke() ?? UIManager.Relationship?.YesterdayAffinities ?? Array.Empty<VisitAffinity>();
            var guests = affinities.Where(a => a != null).Select(ToSettleGuest).ToArray();
            var settle = new DaySettlementData
            {
                day = shownDay == 0 ? 0 : Mathf.Max(1, shownDay - 1),
                summary = guests.Length > 0 ? $"어제 영업을 정리했어요 · 손님 {guests.Length}명이 다녀갔어요" : "어제는 온 손님이 없었어요",
                guests = guests,
                // 서빙한 손님은 모두 방명록에 한 줄씩 남긴다
                guestbookNew = guests.Count(g => g.notServed == null),
            };
            if (UIManager.Economy is EconomyManager economy)
            {
                settle.goldNow = economy.Gold.ToString();
                // 어제 서빙 대금 합 (#92). 기록이 없는 저장(null)은 0과 구분해 「없음」
                settle.goldEarned = economy.YesterdayIncome is int income ? $"+{income}" : "없음";
            }
            if (UIManager.Relationship is RelationshipManager relationship) settle.newGuests = relationship.WordOfMouthBonus;
            return settle;
        }

        // 의사코드: 방문 하나(호감 기록) → 장부 한 줄. 이름 · 종족 · 직업 · 초상은 보고(서빙한 손님) 또는 손님 명부(돌려보낸 손님)에서,
        //   요리는 보고의 접시, 호감은 대기 + 입맛만 (던전 점수는 귀환 보고에서 알게 되는 것이라 뺀다)
        private SettleGuestData ToSettleGuest(VisitAffinity affinity)
        {
            shownVisits.TryGetValue(affinity.VisitId ?? string.Empty, out var visit);
            var record = UIManager.Relationship ? UIManager.Relationship.FindGuest(affinity.GuestId) : null;
            string name = visit?.GuestName ?? record?.Name ?? "손님";
            string race = visit?.Race ?? record?.Race, job = visit?.Job ?? record?.Job;
            string raceJob = string.Join(" · ", new[] { race, job }.Where(s => !string.IsNullOrEmpty(s)));
            bool served = affinity.End == ServiceVisitEnd.Dispatched;
            var row = new SettleGuestData
            {
                name = name,
                sub = served && visit != null ? (raceJob.Length > 0 ? $"{raceJob} · {visit.Floor}층으로 출발" : $"{visit.Floor}층으로 출발") : raceJob,
                face = visit != null ? Portrait(visit.PortraitId) : PortraitOf(name, race, job),
                notServed = affinity.End == ServiceVisitEnd.SentHome ? "돌려보냈어요" : affinity.End == ServiceVisitEnd.WaitedOut ? "기다리다 떠났어요" : null,
                wait = affinity.Wait,
                taste = served ? affinity.Taste : (int?)null,
                service = affinity.Total - affinity.Expedition,
            };
            if (served && visit != null)
            {
                row.dish = visit.Dish;
                row.seasoned = visit.UsedSeasoning;
                row.dishIcon = DishIcon(visit.Dish);
            }
            return row;
        }

        // 요리 이름 → 그림 T_UI_Dish{id} (id는 주방 기준 SO_Kitchen에서)
        private Sprite DishIcon(string dish)
        {
            var kitchen = KitchenRules.Load();
            var id = kitchen && kitchen.Recipes != null ? kitchen.Recipes.FirstOrDefault(r => r.name == dish).id : null;
            return id == null ? null : itemIcons.FirstOrDefault(sp => sp && sp.name == "T_UI_Dish" + id);
        }

        // 보고가 없는 손님(돌려보냄 · 기다리다 떠남)의 초상: 손님 외형 목록에서 이름 · 종족 · 직업으로
        private Sprite PortraitOf(string name, string race, string job)
        {
            if (!portraitCatalog) portraitCatalog = Resources.Load<GuestPortraitCatalog>(GuestPortraitCatalog.ResourceName);
            return portraitCatalog && portraitCatalog.Find(name, race, job, out var entry) ? entry.basePortrait : null;
        }

        private SettleGuestData DummyServed(ReturnGuestData g, string dish, string dishId, bool seasoned, int wait, int taste) => new SettleGuestData
        {
            name = g.name, sub = g.raceJob, face = g.face, dish = dish, seasoned = seasoned,
            dishIcon = itemIcons.FirstOrDefault(sp => sp && sp.name == "T_UI_Dish" + dishId),
            wait = wait, taste = taste, service = wait + taste,
        };

        // 그 보고가 공개한 층 위험을 수첩 칸으로 옮긴다. 확정 전 · 공개한 축이 없으면 칸을 비운다
        private void FillNote(ReturnGuestData guest)
        {
            if (!(UIManager.Settlement is SettlementManager settlement)) return;
            if (!shownVisits.TryGetValue(guest.visitId ?? string.Empty, out var visit)) return;
            var outcome = settlement.FloorOutcomeOf(guest.visitId);
            if (outcome == null || outcome.Revealed == null || outcome.Revealed.Count == 0)
            {
                guest.noteFloor = null;
                guest.noteAxes = Array.Empty<NoteAxisData>();
                return;
            }
            guest.noteFloor = FloorName(visit.Floor);
            var rules = Resources.Load<GuestDialogueRules>("SO_GuestDialogueRules");
            guest.noteAxes = rules
                ? outcome.Revealed.Select(axis => Note(axis, rules.BaseFloorRisk(visit.Floor, axis))).ToArray()
                : Array.Empty<NoteAxisData>();
        }

        // 1부터 센 층 → 「1층 슬라임 숲」 (이름은 SO_FloorProgress. 없으면 「1층」)
        private static string FloorName(int floor)
        {
            var rules = FloorProgressRules.Load();
            string name = rules && floor >= 1 && floor <= rules.FloorCount ? rules.NameOf(floor) : null;
            return string.IsNullOrEmpty(name) ? $"{floor}층" : $"{floor}층 {name}";
        }

        // 같은 방문의 호감 합계와 내역만 옮긴다. 기록이 없으면 호감 칸을 비운다 ("+0"으로 보이지 않게)
        private ReturnGuestData WithAffinity(ReturnGuestData guest, VisitAffinity affinity)
        {
            if (affinity == null) return guest;
            guest.affectionDelta = affinity.Total;
            if (guest.affectionBefore >= 0f && affinityRules && affinityRules.AffinityCap > 0)
                guest.affectionRatio = Mathf.Clamp01(guest.affectionBefore + affinity.Total / (float)affinityRules.AffinityCap);
            guest.affectionWhy = $"대기 {Signed(affinity.Wait)} · 맛 {Signed(affinity.Taste)} · 던전 {Signed(affinity.Expedition)}";
            return guest;
        }

        private static string Signed(int value) => value > 0 ? "+" + value : value.ToString();

        // ---------------- 실제 보고 (SettlementManager.Reports의 VisitResult → 화면 데이터) ----------------

        private ReturnGuestData ToGuest(VisitResult visit)
        {
            // 스키마 9의 종족·직업·층 이름. 이전 저장이면 비어 있으니 다녀온 층만 보인다 (화면은 trip이 비면 raceJob 칸만 쓴다)
            string trip = string.IsNullOrEmpty(visit.FloorName) ? FloorName(visit.Floor) : $"{visit.Floor}층 {visit.FloorName}";
            string raceJob = string.Join(" · ", new[] { visit.Race, visit.Job }.Where(s => !string.IsNullOrEmpty(s)));
            return new ReturnGuestData
            {
                guestId = visit.GuestId, visitId = visit.VisitId, name = visit.GuestName,
                raceJob = raceJob.Length > 0 ? raceJob : $"{trip}에 다녀왔어요",
                trip = raceJob.Length > 0 ? $"{trip}에 다녀왔어요" : null,
                face = Portrait(visit.PortraitId),
                line = visit.Remark,
                // ExpeditionGrade와 ReturnResult는 이름 순서가 같다 (ReturnReportData 참고).
                result = (ReturnResult)(int)visit.Grade,
                axes = ToAxes(visit),
                // 같은 재료는 한 칸에 ×N (대성공 3 + 희귀 3이어도 칸이 넘치지 않게)
                loot = (visit.Loot ?? Array.Empty<string>()).GroupBy(m => m).Select(g => ToLoot(g.Key, g.Count())).ToArray(),
                affectionBefore = AffinityRatio(visit.AffinityBefore),
            };
        }

        // 누적 호감 → 막대 비율. 🔴 단골 기준값이 정해지기 전까지 누적 호감 상한(SO_AffinityRules)을 막대 끝으로 쓴다. 모르면 -1
        private float AffinityRatio(int? points) =>
            points.HasValue && affinityRules && affinityRules.AffinityCap > 0 ? Mathf.Clamp01(points.Value / (float)affinityRules.AffinityCap) : -1f;

        private GuestPortraitCatalog portraitCatalog;

        // 인스펙터 목록(하루 · 보리 · 솔)에 없으면 손님 외형 목록의 기본 초상을 쓴다 (무작위 손님 27종, 주문표와 같은 방식)
        private Sprite Portrait(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            var listed = portraits.FirstOrDefault(sp => sp && sp.name == "T_UI_Portrait_" + id);
            if (listed) return listed;
            if (!portraitCatalog) portraitCatalog = Resources.Load<GuestPortraitCatalog>(GuestPortraitCatalog.ResourceName);
            return portraitCatalog && portraitCatalog.EntryOfPortrait(id, out var entry) ? entry.basePortrait : null;
        }

        // 위험이 있었거나 모자랐던 축만 줄로 만든다. 위험·효과 칸이 없는 예전 기록은 모자랐던 축만 칸 없이 보인다.
        private static AxisResultData[] ToAxes(VisitResult visit)
        {
            var rows = new List<AxisResultData>();
            for (int i = 0; i < RiskAxes.All.Count && i < visit.Shortfalls.Count; i++)
            {
                int need = visit.Risks != null ? visit.Risks[i] : -1;
                if (visit.Shortfalls[i] <= 0 && need <= 0)
                    continue;
                rows.Add(new AxisResultData
                {
                    risk = RiskAxes.All[i], shortfall = visit.Shortfalls[i], need = need,
                    have = visit.Protections != null ? visit.Protections[i] : -1,
                });
            }
            return rows.ToArray();
        }

        // 재료 이름(기획 데이터의 한글 이름) → 그림 T_UI_Ing○○. 준비 화면 재료 표에 없으면 그림 없이 이름만 (마우스를 올리면) 보인다.
        private LootData ToLoot(string material, int count)
        {
            string id = PrepScreenPresenter.Ingredients.FirstOrDefault(pair => pair.Value.name == material).Key;
            return new LootData
            {
                id = id ?? material, name = material, count = count, isNew = isNewMaterial != null && isNewMaterial(material),
                icon = id == null ? null : itemIcons.FirstOrDefault(sp => sp && sp.name == "T_UI_Ing" + id),
            };
        }

        // ---------------- 더미 (기획 4-3 판정 · 4-7 보고 · 4-8 호감 · 10장 값으로 맞춤) ----------------

        // 인간(약점 없음) · 마법사 → 1층 기본 위험 독1 · 체력1. 부족 합 1 = 성공 → 전리품 2개
        private ReturnGuestData Haru() => new ReturnGuestData
        {
            guestId = "test_haru", visitId = "visit_1", name = "하루",
            raceJob = "인간 · 마법사", trip = "1층 슬라임 숲에 다녀왔어요",
            result = ReturnResult.Success,
            line = "점액이 좀 따끔했지만, 덕분에 끄떡없었어요!",
            axes = new[]
            {
                new AxisResultData { risk = "독", need = 1, have = 2 },
                new AxisResultData { risk = "체력", shortfall = 1, need = 1, have = 0 },
                new AxisResultData { risk = "함정", need = 1, have = 0, surprise = "돌발 · 활력 여유로 버텼다", surpriseHeld = true },
            },
            loot = new[] { Loot("SlimeJelly", "슬라임 젤리", false), Loot("ForestMushroom", "숲버섯", true) },
            noteFloor = "1층 슬라임 숲",
            noteAxes = new[] { Note("체력", 1), Note("독", 1) },
            affectionDelta = 3, affectionWhy = "대기 +1 · 맛 +1 · 던전 +1",
            affectionNext = "단골까지 6", affectionRatio = 3f / 9f, affectionBefore = 0f,
        };

        // 수인(독 약함 +1) · 광부(어둠 강함 −1) → 2층 독3 · 어둠0 · 함정1. 부족 2+1=3 = 부상 → 전리품 없음
        private ReturnGuestData Bori() => new ReturnGuestData
        {
            guestId = "test_bori", visitId = "visit_2", name = "보리",
            raceJob = "수인 · 광부", trip = "2층 곰팡이 동굴에 다녀왔어요",
            result = ReturnResult.GreatFailure,
            line = "포자 때문에 숨이 막혀서… 이틀은 쉬어야겠어요.",
            axes = new[]
            {
                new AxisResultData { risk = "독", shortfall = 2, need = 3, have = 1 },
                new AxisResultData { risk = "함정", shortfall = 1, need = 1, have = 0 },
            },
            noteFloor = "2층 곰팡이 동굴",
            noteAxes = new[] { Note("독", 2), Note("함정", 1) },
            affectionDelta = 1, affectionWhy = "대기 +1 · 맛 0 · 던전 0",
            affectionNext = "단골까지 4", affectionRatio = 5f / 9f, affectionBefore = 4f / 9f,
        };

        // 하플링(체력 약함 +1) · 궁수 → 1층 독1 · 체력2. 모두 막음 = 대성공 → 전리품 3개
        private ReturnGuestData Sol() => new ReturnGuestData
        {
            guestId = "test_sol", visitId = "visit_3", name = "솔",
            raceJob = "하플링 · 궁수", trip = "1층 슬라임 숲에 다녀왔어요",
            result = ReturnResult.GreatSuccess,
            line = "배가 든든하니까 하나도 안 지치던걸요!",
            axes = new[]
            {
                new AxisResultData { risk = "독", need = 1, have = 1 },
                new AxisResultData { risk = "체력", need = 2, have = 2 },
            },
            loot = new[] { Loot("Herb", "들풀", true), Loot("SlimeJelly", "슬라임 젤리", false), Loot("ForestCarrot", "숲 당근", true) },
            affectionDelta = 4, affectionWhy = "대기 +1 · 맛 +1 · 던전 +2",
            affectionNext = "단골까지 1", affectionRatio = 8f / 9f, affectionBefore = 4f / 9f,
        };

        private LootData Loot(string id, string name, bool isNew) => new LootData
        {
            id = id, name = name, isNew = isNew,
            icon = itemIcons.FirstOrDefault(sp => sp && sp.name == "T_UI_Ing" + id),
        };

        private static NoteAxisData Note(string risk, int amount) => new NoteAxisData { risk = risk, amount = amount };
    }
}
