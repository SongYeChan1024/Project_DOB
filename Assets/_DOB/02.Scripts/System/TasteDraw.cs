// =====================================================================
// TasteDraw — 손님 입맛 태그 두 개와 싫어하는 맛을 정한다 (순수 C#, 상태 없음)
// 호출자 : DailyRoster(신규 손님 신원을 뽑을 때), GuestLedger(입맛·싫어하는 맛이 없는 이전 저장의 손님을 읽을 때)
// 의사코드:
//   Draw(기준, 손님 ID, 종족)
//     — 손님 ID 문자열의 FNV-1a 해시를 시드로 난수를 만든다. 같은 ID·종족이면 언제 뽑아도 같다.
//     — 종족 대표 맛이 있으면 첫 칸은 대표 맛, 없으면 후보에서 하나 뽑는다.
//     — 둘째 칸은 첫 칸을 뺀 후보에서 뽑는다(겹침 없음).
//   DrawDislikes(기준, 손님 ID, 좋아하는 맛) (disliked-taste, 김언호 2026-12-02)
//     — 손님 ID + "#dislike"의 해시를 시드로 따로 난수를 만든다. Draw의 난수 순서와 섞이지 않아 좋아하는 맛 결과가 그대로다.
//     — 후보에서 좋아하는 맛을 빼고 기준의 개수(💡 1)만큼 겹치지 않게 뽑는다. 후보가 모자라면 남은 만큼만(기준 검사가 먼저 막는다).
//   Fill(기준, 기록) — 입맛이 없으면 Draw로, 싫어하는 맛이 없으면 (채운) 입맛을 빼고 DrawDislikes로 채운 사본. 둘 다 있으면 그대로.
// string.GetHashCode는 실행마다 달라질 수 있어 쓰지 않는다. 그날 시드에서 순서대로 뽑으면 손님 순서가 바뀔 때 결과가 달라진다.
// =====================================================================
using System;
using System.Collections.Generic;
using DOB.Define;

namespace DOB.Systems
{
    /// <summary>손님 ID에 고정되는 입맛 태그 두 개를 정한다.</summary>
    public static class TasteDraw
    {
        /// <summary>그 손님의 입맛 태그 두 개. 같은 ID·종족이면 같은 결과다.</summary>
        public static string[] Draw(TasteRules rules, string guestId, string race)
        {
            if (!rules) throw new ArgumentNullException(nameof(rules));
            if (string.IsNullOrEmpty(guestId)) throw new ArgumentException("손님 ID가 비었습니다.", nameof(guestId));
            var random = new Random(Seed(guestId));
            var candidates = new List<string>(rules.Flavors);
            string first = rules.Signature(race) ?? candidates[random.Next(candidates.Count)];
            candidates.Remove(first);
            return new[] { first, candidates[random.Next(candidates.Count)] };
        }

        /// <summary>그 손님의 싫어하는 맛. 좋아하는 맛과 겹치지 않고, 같은 ID·좋아하는 맛이면 같은 결과다.</summary>
        public static string[] DrawDislikes(TasteRules rules, string guestId, IEnumerable<string> likes)
        {
            if (!rules) throw new ArgumentNullException(nameof(rules));
            if (string.IsNullOrEmpty(guestId)) throw new ArgumentException("손님 ID가 비었습니다.", nameof(guestId));
            var random = new Random(Seed(guestId + DislikeSalt));
            var candidates = new List<string>(rules.Flavors);
            if (likes != null)
                foreach (string like in likes)
                    candidates.Remove(like);
            var picked = new string[Math.Min(rules.DislikeCount, candidates.Count)];
            for (int i = 0; i < picked.Length; i++)
            {
                int index = random.Next(candidates.Count);
                picked[i] = candidates[index];
                candidates.RemoveAt(index);
            }
            return picked;
        }

        /// <summary>입맛·싫어하는 맛이 없으면 채운 사본, 둘 다 있으면 그대로.</summary>
        public static GuestRecord Fill(TasteRules rules, GuestRecord guest)
        {
            if (guest == null)
                return null;
            var filled = guest.Tastes.Count > 0 ? guest : guest.WithTastes(Draw(rules, guest.GuestId, guest.Race));
            return filled.HasDislikes ? filled : filled.WithDislikes(DrawDislikes(rules, filled.GuestId, filled.Tastes));
        }

        // 좋아하는 맛과 다른 시드를 쓰려고 붙인다. 바꾸면 저장되지 않은 손님의 싫어하는 맛이 달라진다.
        private const string DislikeSalt = "#dislike";

        // FNV-1a 32비트. 실행·플랫폼과 관계없이 같은 값이 나온다.
        internal static int Seed(string text)
        {
            unchecked
            {
                uint hash = 2166136261;
                foreach (char c in text)
                {
                    hash ^= c;
                    hash *= 16777619;
                }
                return (int)hash;
            }
        }
    }
}
