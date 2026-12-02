// =====================================================================
// PriceJudge — 접시 맛 점수와 서빙 판매가 (순수 C#, 상태 없음)
// 호출자 : GuestManager.FlavorScoreFor(→ FirstGuestKitchen의 서빙 대금·요리 화면의 예상 대금), GuestManager.AteDislikedFor(서빙 기록)
// 의사코드:
//   FlavorScore(기준, 손님 입맛, 접시 맛, 싫어하는 맛) — 기본 맛 점수에서 시작해 접시에 든 입맛 태그 하나당 +1(최대 보너스까지).
//     싫어하는 맛이 접시에 하나라도 있으면 감점을 한 번 뺀다(여러 개여도 한 번). 0 아래로 내리지 않는다 → 0~기본+보너스.
//   HasDisliked(싫어하는 맛, 접시 맛) — 싫어하는 맛이 접시에 하나라도 있는지. 맛 점수 감점과 퇴장 표정이 같은 판정을 쓴다.
//   Payment(기준, 기본가, 맛 점수, 넣은 양념 수) — 반올림(기본가 × (기본 배율 + 맛 배율 × 맛 점수)) + 양념 수. 0.5는 올린다.
// 방문 호감의 입맛 점수(TasteJudge, −2~+2)와 다른 값이며, 싫어하는 맛은 입맛 점수를 바꾸지 않는다 (기획 4-6·4-8).
// 💡 반올림(0.5 올림)은 송예찬 확인 전 (기획 08-결정필요사항). 💡 싫어하는 맛 감점 2는 김언호 가안, 송예찬 확인 전 (disliked-taste 2026-12-02).
// =====================================================================
using System;
using System.Collections.Generic;
using DOB.Define;

namespace DOB.Systems
{
    /// <summary>금화에 쓰는 맛 점수와 판매가를 낸다.</summary>
    public static class PriceJudge
    {
        /// <summary>기본 맛 점수 + 접시에 든 손님 입맛 수(최대 보너스까지) − 싫어하는 맛이 들면 감점 한 번. 0 이상.</summary>
        public static int FlavorScore(MarketRules rules, IEnumerable<string> guestTastes, ICollection<string> dishFlavors,
            IEnumerable<string> guestDislikes = null)
        {
            if (!rules) throw new ArgumentNullException(nameof(rules));
            int matched = 0;
            if (guestTastes != null && dishFlavors != null)
                foreach (string taste in guestTastes)
                    if (dishFlavors.Contains(taste)) matched++;
            int score = rules.BaseTasteScore + Math.Min(rules.MaxTasteBonus, matched);
            if (HasDisliked(guestDislikes, dishFlavors))
                score -= rules.DislikePenalty;
            return Math.Max(0, score);
        }

        /// <summary>손님이 싫어하는 맛이 접시에 하나라도 들었는지.</summary>
        public static bool HasDisliked(IEnumerable<string> guestDislikes, ICollection<string> dishFlavors)
        {
            if (guestDislikes == null || dishFlavors == null)
                return false;
            foreach (string dislike in guestDislikes)
                if (dishFlavors.Contains(dislike)) return true;
            return false;
        }

        /// <summary>서빙 대금(금화). 배율을 곱한 값은 반올림(0.5 올림)하고 넣은 양념 수를 더한다.</summary>
        public static int Payment(MarketRules rules, int basePrice, int tasteScore, int spiceCount)
        {
            if (!rules) throw new ArgumentNullException(nameof(rules));
            if (basePrice < 0) throw new ArgumentOutOfRangeException(nameof(basePrice));
            if (spiceCount < 0) throw new ArgumentOutOfRangeException(nameof(spiceCount));
            // float 배율(0.6f = 0.6000000238…)을 decimal로 바꾸면 유효 7자리로 정리돼 0.6이 된다. 이진 오차 없이 0.5 경계를 판정한다.
            decimal rate = (decimal)rules.PriceBaseRate + (decimal)rules.PriceTasteRate * tasteScore;
            return Math.Max(0, (int)Math.Round(basePrice * rate, MidpointRounding.AwayFromZero)) + spiceCount;
        }
    }
}
