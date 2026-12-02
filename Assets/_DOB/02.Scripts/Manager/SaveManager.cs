// =====================================================================
// SaveManager — 마감 정산 저장의 총괄 (FeatureManagerMap F13)
// 역할   : 그날 정산 결과를 다음 일차 시작 스냅샷으로 자동 슬롯에 한 번 쓰고, 다시 불려도 처음 결과를 돌려준다.
// 호출자 : GameManager (하루를 열 때 Begin, 마감 때 Settle, 다음 일차·수동 저장 때 Settled)
// 호출   : FirstServiceSaveStore (SavePreparation·SettleDay)
// 상태   : 이 하루의 정산 결과(한 번 쓰면 바꾸지 않는다)
// 의사코드:
//   Begin(저장소)  — 하루를 열 때 정산 결과를 비운다.
//   Settle(값들)  — 이미 정산했으면 그 결과를 그대로 돌려준다. 새 흐름(새 게임·수동 슬롯으로 시작)이면 자동 슬롯에
//                   다음 일차를 바로 쓰고, 아니면 저장소의 멱등 SettleDay에 맡긴다(같은 날 두 번째 정산은 기존 저장본).
//                   파일 오류는 호출자에게 전달하고 결과를 남기지 않아 다음 마감 확인 때 다시 시도한다.
//                   스키마 11: 그날 수입을 다음 일차의 어제 번 금화로, 찾은 단서·얻은 적 있는 재료·좌석 수·소품을 그대로 싣는다.
//   UpdateTasteNotes(메모) — 정산은 마지막 방문이 끝난 순간(마감 시작) 쓰므로, 마감 단계에 수첩 「방문」에서 바꾼 입맛 짐작(스키마 16)은
//                   빠진다. 다음 일차로 넘어가기 직전에 정산 결과와 메모가 다르면 같은 값 + 지금 메모로 자동 슬롯을 다시 쓰고 결과를 바꾼다.
//                   같으면 쓰지 않는다. 파일 오류는 호출자에게 전달하고 결과는 그대로 둔다(다음 마감 확인 때 다시 시도).
// 일차 시작·수동 저장·데모 완료 슬롯 쓰기는 아직 GameManager가 저장소에 직접 요청한다.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Linq;
using DOB.Define;
using DOB.Systems;
using UnityEngine;

namespace DOB.Manager
{
    /// <summary>마감 정산 저장을 한 번만 쓰고 그 결과를 보관한다.</summary>
    [DisallowMultipleComponent]
    public sealed class SaveManager : MonoBehaviour
    {
        private FirstServiceSaveStore store;

        /// <summary>이 하루의 정산 결과(다음 일차 시작 스냅샷). 정산 전이면 null.</summary>
        public FirstServiceSaveData Settled { get; private set; }

        /// <summary>하루를 연다. 저장소가 없으면 예외.</summary>
        public void Begin(FirstServiceSaveStore saveStore)
        {
            store = saveStore ?? throw new ArgumentNullException(nameof(saveStore));
            Settled = null;
        }

        /// <summary>마감 정산을 자동 슬롯에 한 번 쓴다. 이미 썼으면 그 결과. 파일 오류는 그대로 던진다.</summary>
        /// <param name="todaysIncome">그날 서빙 수입(금). 다음 일차의 어제 번 금화가 된다.</param>
        /// <param name="seats">가진 좌석 수. 좌석 구매 전에는 호출자가 시작 좌석 수를 넘긴다.</param>
        /// <param name="props">가진 소품 id. 소품 구매 전에는 빈 목록.</param>
        /// <param name="hearth">화덕 개량 단계(스키마 12).</param>
        /// <param name="spiceSlots">요리 하나의 양념 칸 수(스키마 12).</param>
        /// <param name="tasteNotes">손님별 입맛 짐작(스키마 16). 다음 일차로 그대로 넘긴다.</param>
        public FirstServiceSaveData Settle(bool startsNewTimeline, int completedDay, int gold, IEnumerable<MaterialCount> spices,
            IEnumerable<MaterialCount> materials, IEnumerable<VisitResult> reports, IEnumerable<VisitAffinity> affinities,
            int wordOfMouthBonus, IEnumerable<GuestRecord> guests, int? nextDaySeed, FloorProgressState floors,
            IEnumerable<string> unlockedRecipes = null, int? burners = null, IEnumerable<GuestbookProgress> guestbook = null,
            int? todaysIncome = null, IEnumerable<ClueRecord> clues = null, IEnumerable<string> seenMaterials = null, int? seats = null,
            IEnumerable<string> props = null, int? hearth = null, int? spiceSlots = null, IEnumerable<TasteNote> tasteNotes = null)
        {
            if (Settled != null)
                return Settled;
            if (store == null)
                throw new InvalidOperationException("Begin 전에는 정산할 수 없습니다.");
            Settled = startsNewTimeline
                ? store.SavePreparation(FirstServiceSaveSlot.Auto, checked(completedDay + 1), gold, spices, materials, reports,
                    affinities, wordOfMouthBonus, guests, nextDaySeed, null, floors, unlockedRecipes, burners, guestbook: guestbook,
                    yesterdayIncome: todaysIncome, clues: clues, seenMaterials: seenMaterials, seats: seats, props: props, hearth: hearth, spiceSlots: spiceSlots, tasteNotes: tasteNotes)
                : store.SettleDay(completedDay, gold, spices, materials, reports, affinities, wordOfMouthBonus, guests, nextDaySeed, floors, unlockedRecipes, burners, guestbook,
                    todaysIncome, clues, seenMaterials, seats, props, hearth, spiceSlots, tasteNotes);
            return Settled;
        }

        /// <summary>정산 뒤(마감 단계)에 바뀐 입맛 짐작을 다음 일차 자동 저장에 반영한다. 정산 결과와 같으면 쓰지 않는다. 파일 오류는 그대로 던진다.</summary>
        public FirstServiceSaveData UpdateTasteNotes(IEnumerable<TasteNote> notes)
        {
            if (Settled == null)
                throw new InvalidOperationException("정산 전에는 입맛 짐작을 다음 일차에 쓸 수 없습니다.");
            var now = (notes ?? Enumerable.Empty<TasteNote>()).ToList();
            var s = Settled;
            if (SameNotes(s.TasteNotes, now))
                return s;
            Settled = store.SavePreparation(FirstServiceSaveSlot.Auto, s.Day, s.Gold, s.Spices, s.Materials, s.PendingReports, s.VisitAffinities,
                s.WordOfMouthBonus, s.Guests, s.DaySeed, null, s.Floors, s.UnlockedRecipes, s.Burners, 1, s.Guestbook,
                s.YesterdayIncome, s.Clues, s.SeenMaterials, s.Seats, s.Props, s.Hearth, s.SpiceSlots, now);
            return Settled;
        }

        private static bool SameNotes(IReadOnlyList<TasteNote> a, IReadOnlyList<TasteNote> b) =>
            a.Count == b.Count && a.Zip(b, (x, y) => x.GuestId == y.GuestId && x.Tastes.SequenceEqual(y.Tastes)).All(same => same);
    }
}
