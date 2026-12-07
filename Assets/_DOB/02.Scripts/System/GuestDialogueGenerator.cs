using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using DOB.Define;

namespace DOB.Systems
{
    /// <summary>방문의 실제 위험을 계산하고, 오늘 목적지의 기본 위험과 이변 중 큰 양수 축의 원고를 고른다.</summary>
    public static class GuestDialogueGenerator
    {
        private static readonly Regex Phrase = new Regex(@"\[\[([^\[\]]+)\]\]");

        /// <param name="savedVisitKeys">같은 방문 ID의 수동 저장에서 실제로 누른 키. 새 방문에서는 비워 둔다.</param>
        public static GuestDialogueVisit Generate(GuestDialogueRules rules, GuestVisitInput input, Random random,
            IReadOnlyList<string> savedVisitKeys = null)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (random == null) throw new ArgumentNullException(nameof(random));
            if (string.IsNullOrWhiteSpace(input.GuestId) || string.IsNullOrWhiteSpace(input.VisitId))
                throw new ArgumentException("손님 ID와 방문 ID가 필요합니다.", nameof(input));
            if (input.Day < 1 || !rules.Causes.Any(r => r.condition == DialogueCondition.Floor && r.floor == input.Floor))
                throw new ArgumentException("일차와 목적지 층을 확인하세요.", nameof(input));
            if (input.PreviousVisits < 0) throw new ArgumentOutOfRangeException(nameof(input.PreviousVisits));

            var active = rules.Causes.Where(rule => input.Day >= rule.firstDay && Applies(rule, input)).ToList();
            var risk = active.GroupBy(rule => rule.axis).ToDictionary(g => g.Key, g => g.Sum(rule => rule.delta));
            var clues = new List<GuestVisitClue>();
            foreach (var cause in active)
            {
                if (!string.IsNullOrEmpty(cause.observation))
                    clues.Add(new GuestVisitClue(cause, input.Floor, DialogueClueChannel.Observation, cause.observation));
                if (!string.IsNullOrEmpty(cause.news))
                    clues.Add(new GuestVisitClue(cause, input.Floor, DialogueClueChannel.News, cause.news));
            }

            var positive = active.Where(r => r.delta > 0 && risk[r.axis] > 0).ToList();
            var candidates = positive.Where(r => r.condition == DialogueCondition.Floor || r.condition == DialogueCondition.Event).ToList();
            var savedLines = FindSavedLines(candidates, savedVisitKeys);
            var lines = new List<string>();
            string firstAxis = null;
            int limit = input.Affinity >= rules.SecondClueAffinity ? 2 : 1;
            while (lines.Count < limit && candidates.Count > 0)
            {
                // 두 번째 단서는 다른 양수 축이 있으면 그중 큰 축을 먼저 고른다.
                var axes = candidates.Select(r => r.axis).Distinct().ToList();
                if (axes.Count > 1 && firstAxis != null) axes.Remove(firstAxis);
                int highest = axes.Max(a => risk[a]);
                var tiedAxes = axes.Where(a => risk[a] == highest).ToList();
                string axis = tiedAxes[random.Next(tiedAxes.Count)];
                var onAxis = candidates.Where(r => r.axis == axis).ToList();
                var chosen = onAxis[random.Next(onAxis.Count)];
                // 확인된 원고가 남은 자리를 모두 차지해야 할 때만 추첨 결과를 바꾼다.
                // 현재 방식의 저장에서 두 번째 대사만 눌렀어도 첫 번째 대사와 순서는 유지된다.
                if (savedLines != null && savedLines.Count >= limit - lines.Count && !savedLines.ContainsKey(chosen))
                    chosen = candidates.First(r => savedLines.ContainsKey(r));
                candidates.Remove(chosen);
                firstAxis = chosen.axis;
                int variantCount = 1 + (chosen.alternateLines?.Length ?? 0);
                random.Next(variantCount); // 다음 입장 난수는 이전 저장의 표현 추첨 한 번까지 포함한다.
                int start = TasteDraw.Seed(input.GuestId) & int.MaxValue;
                int variant = (int)(((long)start + input.PreviousVisits) % variantCount);
                string lineVariant = variant == 0 ? chosen.line : chosen.alternateLines[variant - 1];
                if (savedLines != null && savedLines.TryGetValue(chosen, out var savedLine))
                {
                    lineVariant = savedLine;
                    savedLines.Remove(chosen);
                }
                if (string.IsNullOrWhiteSpace(lineVariant) || !Phrase.IsMatch(lineVariant))
                    throw new InvalidOperationException(chosen.causeId + "에 클릭할 표현을 넣은 대사가 필요합니다.");
                lines.Add(lineVariant);
                foreach (string word in Phrase.Matches(lineVariant).Cast<Match>().Select(m => m.Groups[1].Value).Distinct())
                    clues.Add(new GuestVisitClue(chosen, input.Floor, DialogueClueChannel.Dialogue, word));
            }

            // 구 저장은 같은 난수로 다음 손님의 방문 ID·피로·입장 간격까지 재생한다.
            // 예전에는 개인 원인도 한 문장(축·원인·표현 3회)을 뽑았으므로 빠진 문장만큼 같은 횟수를 소비한다.
            for (int i = lines.Count; i < Math.Min(limit, positive.Count); i++)
            {
                random.Next(1);
                random.Next(1);
                random.Next(1);
            }

            string line = lines.Count == 0 ? rules.CalmLine : string.Join(" ", lines);
            return new GuestDialogueVisit(input, line, clues, active, risk, rules.BreadLines);
        }

        private static Dictionary<DialogueCauseRule, string> FindSavedLines(List<DialogueCauseRule> candidates, IReadOnlyList<string> keys)
        {
            if (keys == null || keys.Count == 0) return null;
            var result = new Dictionary<DialogueCauseRule, string>();
            foreach (var rule in candidates)
            {
                string prefix = rule.causeId + "/Dialogue/";
                foreach (string key in keys)
                {
                    if (key == null || !key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    string word = "[[" + key.Substring(prefix.Length) + "]]";
                    string line = rule.line?.Contains(word) == true ? rule.line :
                        Array.Find(rule.alternateLines ?? Array.Empty<string>(), text => text?.Contains(word) == true);
                    if (line == null) continue;
                    result.Add(rule, line);
                    break;
                }
            }
            return result;
        }

        private static bool Applies(DialogueCauseRule rule, GuestVisitInput input)
        {
            switch (rule.condition)
            {
                case DialogueCondition.Floor: return input.Floor == rule.floor;
                case DialogueCondition.Event:
                    return input.EventFloor == input.Floor && input.EventAxis == rule.axis;
                case DialogueCondition.Race: return input.Race == rule.qualifier;
                case DialogueCondition.Job: return input.Job == rule.qualifier;
                case DialogueCondition.Fatigue: return input.IsTired;
                case DialogueCondition.PersonalWeakness: return input.PersonalWeakness == rule.axis;
                default: throw new ArgumentOutOfRangeException(nameof(rule.condition));
            }
        }
    }
}
