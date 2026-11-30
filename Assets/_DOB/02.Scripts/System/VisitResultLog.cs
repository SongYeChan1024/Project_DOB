// =====================================================================
// VisitResultLog — 오늘 서빙한 방문의 탐험 결과 기록 (순수 C#)
// 호출자 : SettlementManager (RecordVisit → TryRecord, 정산 때 WithGifts의 결과를 저장에 넘김)
// 상태   : 오늘 확정된 방문 결과 목록(확정 순서)
// 의사코드:
//   TryRecord — 방문·손님 ID가 비었거나 축별 부족이 여섯 칸이 아니거나 음수가 있으면 거절한다.
//               같은 방문 ID가 이미 있으면 거절한다 (중복 서빙 입력 방지).
//               부족 합으로 등급을 정해 기록한다. 전리품은 비워 둔다(마감 정산 때 등급·그날 시드·정산 뒤 누적 호감으로 정한다).
//               보고 설명 값(종족·직업·층 이름·초상·정산 전 누적 호감)이 있으면 그대로 싣는다 (이슈 #64 11·12번).
//   WithGifts — 마감 정산이 명부를 갱신한 뒤 부른다. 결과마다 (그날 시드 XOR 방문 ID의 FNV-1a 해시)로 난수를 따로 만들어
//               1. 던전 재료: 등급의 개수만큼 그 층 일반 재료에서 하나씩 뽑는다(💡 중복 허용 무작위). 누적 호감·영구 거절과 무관하다.
//               2. 희귀 재료: 명부에 있고 영구 거절이 아니고 누적 호감이 기준 이상이며 층에 희귀 재료가 있으면,
//                  등급의 최소~최대에서 개수를 같은 확률로 뽑아(💡 두 값이면 각 50%) 더한다.
//               전리품은 던전 재료 → 희귀 재료 순서인 사본에 담는다. 기록 자체는 바꾸지 않는다.
//   등급별 개수는 보상 기준(SO_ExpeditionRewards)에 있다. #81 시험안: 성공 2 · 희귀 0~1, 대성공 3 · 희귀 2~3, 간신히 돌아옴(실패)·부상(대실패) 0.
//   💡 영구 거절된 손님도 던전 재료는 받고 희귀 재료만 받지 않는다(김언호 가안, 송예찬 확인 전).
//   방문마다 난수가 따로라 그날 다른 방문의 수·순서가 바뀌어도 그 방문의 전리품은 같고, 같은 저장의 같은 하루를 다시 마감해도 같다.
//   난수 소비 순서는 던전 재료 → 희귀 개수로 고정한다. 정산 결과는 GameManager가 한 번 저장해 재사용한다.
// =====================================================================
using System;
using System.Collections.Generic;
using DOB.Define;

namespace DOB.Systems
{
    /// <summary>서빙 시점에 방문 결과를 한 번 확정해 보관한다. 금화·재고는 바꾸지 않는다.</summary>
    public sealed class VisitResultLog
    {
        private readonly List<VisitResult> results = new List<VisitResult>();
        private readonly HashSet<string> visitIds = new HashSet<string>();

        /// <summary>오늘 확정된 방문 결과. 확정한 순서. 전리품은 비어 있다.</summary>
        public IReadOnlyList<VisitResult> Results => results;

        /// <summary>서빙이 성공한 방문의 결과를 확정한다. 잘못된 입력과 중복 방문은 아무것도 바꾸지 않고 false.</summary>
        public bool TryRecord(string guestId, string visitId, string guestName, int floor, string dish, bool usedSeasoning,
            IReadOnlyList<int> shortfalls, out VisitResult result) =>
            TryRecord(guestId, visitId, guestName, floor, dish, usedSeasoning, shortfalls, null, null, out result);

        /// <summary>축별 실제 위험과 요리가 막은 칸을 함께 남긴다 (보고 화면의 "막아냈다" 줄에 쓴다). 둘은 함께 주거나 함께 생략한다.
        /// 부족과 맞지 않는 위험·효과(부족 ≠ 위험 − 효과)는 거절한다.</summary>
        public bool TryRecord(string guestId, string visitId, string guestName, int floor, string dish, bool usedSeasoning,
            IReadOnlyList<int> shortfalls, IReadOnlyList<int> risks, IReadOnlyList<int> protections, out VisitResult result,
            VisitReportDetails details = null)
        {
            result = null;
            if (string.IsNullOrEmpty(guestId) || string.IsNullOrEmpty(visitId) || shortfalls == null
                || shortfalls.Count != RiskAxes.All.Count || visitIds.Contains(visitId))
                return false;
            if ((risks == null) != (protections == null)
                || (risks != null && (risks.Count != shortfalls.Count || protections.Count != shortfalls.Count)))
                return false;
            var copy = new int[shortfalls.Count];
            for (int i = 0; i < copy.Length; i++)
            {
                if (shortfalls[i] < 0)
                    return false;
                if (risks != null && (risks[i] < 0 || protections[i] < 0 || shortfalls[i] != Math.Max(0, risks[i] - protections[i])))
                    return false;
                copy[i] = shortfalls[i];
            }

            var grade = ExpeditionJudge.Grade(ExpeditionJudge.Total(copy));
            result = new VisitResult(guestId, visitId, guestName, floor, dish, usedSeasoning, copy, grade, Array.Empty<string>(),
                risks == null ? null : new List<int>(risks).ToArray(), protections == null ? null : new List<int>(protections).ToArray(), details);
            visitIds.Add(visitId);
            results.Add(result);
            return true;
        }

        /// <summary>저장 복원용. 저장된 오늘의 결과를 그대로 다시 넣는다. 이미 있는 방문은 건너뛴다.</summary>
        public void Restore(IEnumerable<VisitResult> saved)
        {
            if (saved == null)
                return;
            foreach (var result in saved)
                if (result != null && !string.IsNullOrEmpty(result.VisitId) && visitIds.Add(result.VisitId))
                    results.Add(result);
        }

        /// <summary>정산 뒤 명부와 탐험 등급으로 전리품(던전 재료 → 희귀 재료)을 정한 사본 목록. 기록은 바꾸지 않는다.</summary>
        /// <param name="findGuest">손님 ID로 정산 뒤 명부 기록을 찾는다. 없으면 null.</param>
        /// <param name="rewards">등급별 수량·층별 재료·희귀 재료 자격 호감(08.Data/SO_ExpeditionRewards). 검증을 통과한 기준.</param>
        /// <param name="daySeed">그날의 시드(GameManager.daySeed). 같은 시드·같은 방문이면 같은 전리품.</param>
        public IReadOnlyList<VisitResult> WithGifts(Func<string, GuestRecord> findGuest, ExpeditionRewards rewards, int daySeed)
        {
            if (findGuest == null) throw new ArgumentNullException(nameof(findGuest));
            if (!rewards) throw new ArgumentNullException(nameof(rewards));
            var gifted = new List<VisitResult>(results.Count);
            foreach (var result in results)
            {
                var amounts = rewards.AmountsOf(result.Grade);
                var random = new Random(daySeed ^ TasteDraw.Seed(result.VisitId));
                var loot = new List<string>();
                var common = rewards.Materials(result.Floor);
                if (common.Count > 0)
                    for (int i = 0; i < amounts.materials; i++)
                        loot.Add(common[random.Next(common.Count)]);

                var guest = findGuest(result.GuestId);
                string rare = rewards.RareMaterial(result.Floor);
                if (guest != null && !guest.Rejected && guest.Affinity >= rewards.GiftAffinityMin && !string.IsNullOrEmpty(rare))
                {
                    int count = random.Next(amounts.rareMin, amounts.rareMax + 1);
                    for (int i = 0; i < count; i++)
                        loot.Add(rare);
                }
                gifted.Add(result.WithLoot(loot.ToArray()));
            }
            return gifted;
        }
    }
}
