using System;
using System.Collections.Generic;
using DOB.Define;

namespace DOB.Systems
{
    /// <summary>방문 소유자가 정한 손님 정보. 축·종족·직업은 규칙 자산의 한글 이름과 대응한다.</summary>
    public sealed class GuestVisitInput
    {
        public string GuestId, VisitId, GuestName, Race, Job;
        public int Day, Floor, Affinity, EventFloor;
        /// <summary>이번 방문 전까지 마감한 방문 수. 같은 원인을 연속해서 말할 때 다음 표현을 쓴다.</summary>
        public int PreviousVisits;
        public bool IsTired;
        public string PersonalWeakness, EventAxis;
        /// <summary>초상 id (초상 목록의 값). 정해지지 않은 손님은 null.</summary>
        public string PortraitId;
    }

    public sealed class GuestVisitClue
    {
        public string Key { get; }
        public string CauseId { get; }
        /// <summary>원인 항목의 이름. 같은 원인이 어떤 표현으로 드러나도 일정하다.</summary>
        public string ItemName { get; }
        /// <summary>원인 데이터의 짧은 이름. 비어 있을 수 있고 발견 키·판정에는 쓰지 않는다.</summary>
        public string TagName { get; }
        public DialogueCondition Condition { get; }
        public string Axis { get; }
        public int Delta { get; }
        public string Text { get; }
        public DialogueClueChannel Channel { get; }

        internal GuestVisitClue(DialogueCauseRule cause, int floor, DialogueClueChannel channel = DialogueClueChannel.Remembered, string text = null)
        {
            CauseId = cause.causeId;
            TagName = cause.tagName;
            Condition = cause.condition;
            Axis = cause.axis;
            Delta = cause.delta;
            Channel = channel;
            Text = text;
            Key = channel switch
            {
                DialogueClueChannel.Remembered => null,
                DialogueClueChannel.Observation => cause.causeId + "/" + channel,
                _ => cause.causeId + "/" + channel + "/" + text
            };
            switch (Condition)
            {
                case DialogueCondition.Floor:
                case DialogueCondition.Event: ItemName = $"{floor}층 {Axis}"; break;
                case DialogueCondition.Race:
                case DialogueCondition.Job: ItemName = cause.qualifier; break;
                case DialogueCondition.Fatigue: ItemName = GuestPortraitCatalog.TiredCondition; break;
                case DialogueCondition.PersonalWeakness: ItemName = Axis + " 취약"; break;
                default: throw new ArgumentOutOfRangeException(nameof(cause.condition));
            }
        }
    }

    /// <summary>한 방문에서 고른 원고와 발견 기록. UI를 다시 열 때 같은 인스턴스를 읽는다.</summary>
    public sealed class GuestDialogueVisit
    {
        public string GuestId { get; }
        public string VisitId { get; }
        public string GuestName { get; }
        public string Race { get; }
        public string Job { get; }
        public int Floor { get; }
        /// <summary>이번 방문의 피로 여부 (입력값 그대로).</summary>
        public bool IsTired { get; }
        /// <summary>손님의 개인 취약점 축 이름. 없으면 null (입력값 그대로).</summary>
        public string PersonalWeakness { get; }
        /// <summary>초상 id. 정해지지 않은 손님은 null (입력값 그대로).</summary>
        public string PortraitId { get; }
        /// <summary>방문을 만들 때의 누적 호감(점). 그날 정산 전 값이라 귀환 보고의 「어제까지 호감」이 된다.</summary>
        public int AffinityBefore { get; }
        public string Line { get; }
        public IReadOnlyList<GuestVisitClue> Clues { get; }
        private readonly List<string> discoveredKeys = new List<string>();
        /// <summary>이 방문에서 실제로 찾은 저장용 키. 원고가 교체된 구 저장의 키도 재저장을 위해 보관한다.</summary>
        public IReadOnlyList<string> DiscoveredKeys => discoveredKeys;
        /// <summary>이번 방문에 적용되는 확인된 원인. 발견 순서로 원인마다 한 건만 담는다.</summary>
        public IReadOnlyList<GuestVisitClue> KnownCauses { get; }

        private readonly Dictionary<string, int> actualRisk;
        private readonly BreadDialogueLines breadLines;
        private readonly Dictionary<string, GuestVisitClue> cluesByKey = new Dictionary<string, GuestVisitClue>();
        private readonly HashSet<string> foundKeys = new HashSet<string>();
        private readonly HashSet<string> foundCauses = new HashSet<string>();
        private readonly List<GuestVisitClue> knownCauses = new List<GuestVisitClue>();
        private readonly Dictionary<string, GuestVisitClue> activeCauses = new Dictionary<string, GuestVisitClue>();
        private readonly Dictionary<string, int> knownRisk = new Dictionary<string, int>();

        internal GuestDialogueVisit(GuestVisitInput input, string line, List<GuestVisitClue> clues,
            IReadOnlyList<DialogueCauseRule> active, Dictionary<string, int> actualRisk, BreadDialogueLines breadLines)
        {
            GuestId = input.GuestId;
            VisitId = input.VisitId;
            GuestName = input.GuestName;
            Race = input.Race;
            Job = input.Job;
            Floor = input.Floor;
            IsTired = input.IsTired;
            PersonalWeakness = input.PersonalWeakness;
            PortraitId = input.PortraitId;
            AffinityBefore = input.Affinity;
            Line = line;
            Clues = clues.AsReadOnly();
            KnownCauses = knownCauses.AsReadOnly();
            this.actualRisk = actualRisk;
            this.breadLines = breadLines;
            foreach (var clue in clues) cluesByKey.Add(clue.Key, clue);
            // 기억으로 확인할 원인에는 이번 방문의 표현 키를 부여하지 않는다.
            foreach (var cause in active) activeCauses.Add(cause.causeId, new GuestVisitClue(cause, Floor));
        }

        public int ActualRisk(string axis) => actualRisk.TryGetValue(axis, out int n) ? Math.Max(0, n) : 0;
        public bool IsDiscovered(string key) => foundKeys.Contains(ClueRecord.NormalizeKey(key));
        public string TasteLine(bool hasGarlic) => hasGarlic ? breadLines.garlicTaste : breadLines.plainTaste;

        public string DepartureLine(int shortfall)
        {
            if (shortfall < 0) throw new ArgumentOutOfRangeException(nameof(shortfall));
            if (shortfall == 0) return breadLines.fullyPrepared;
            return shortfall == 1 ? breadLines.oneShort : breadLines.severalShort;
        }

        /// <summary>미발견은 null. 성표를 먼저 찾은 음수 보정은 내부에 남기고 표시만 0으로 제한한다.</summary>
        public int? NotebookRisk(string axis) =>
            knownRisk.TryGetValue(axis, out int n) ? Math.Max(0, n) : (int?)null;

        /// <summary>새 표현·관찰이면 true. 같은 원인을 다른 표현으로 찾아도 위험 증감은 한 번뿐이다.</summary>
        public bool Discover(string key)
        {
            key = ClueRecord.NormalizeKey(key);
            if (key == null || !cluesByKey.TryGetValue(key, out var clue) || !foundKeys.Add(key))
                return false;
            discoveredKeys.Add(key);
            ApplyCause(clue);
            return true;
        }

        /// <summary>같은 방문 ID에 저장된 발견을 복원한다. 교체된 옛 대사는 실제 원인만 기억하고 오늘 표현에 밑줄을 긋지 않는다.</summary>
        public void RestoreDiscoveredKey(string key)
        {
            key = ClueRecord.NormalizeKey(key);
            if (string.IsNullOrEmpty(key)) return;
            if (cluesByKey.ContainsKey(key))
            {
                Discover(key);
                return;
            }

            const string channel = "/Dialogue/";
            int split = key.IndexOf(channel, StringComparison.Ordinal);
            if (split <= 0 || split + channel.Length == key.Length || !activeCauses.TryGetValue(key.Substring(0, split), out var cause)
                || discoveredKeys.Contains(key)) return;
            discoveredKeys.Add(key);
            ApplyCause(cause);
        }

        /// <summary>방문 ID별 키가 없던 저장에서 그날 이 손님에게서 찾은 기록을 복원한다.</summary>
        public void RestoreTodaysClue(ClueRecord clue)
        {
            if (clue == null || !clue.MatchesVisit(GuestId, Floor) || string.IsNullOrEmpty(clue.Key)) return;
            if (clue.IsDialogueExpression) RestoreDiscoveredKey(clue.Key);
            else if (!clue.Key.Contains("/Dialogue/")) Discover(clue.Key);
        }

        /// <summary>알고 있는 원인이 이번 방문에 활성이고 처음 반영됐으면 true. 표현의 발견 여부는 바꾸지 않는다.</summary>
        public bool RememberCause(string causeId) =>
            causeId != null && activeCauses.TryGetValue(causeId, out var clue) && ApplyCause(clue);

        /// <summary>이미 배운 종족·직업이 이번 방문에 해당하면 true. 보정은 최초 한 번만 적용한다.</summary>
        public bool RememberTrait(string cause)
        {
            if (cause == null || !activeCauses.TryGetValue(cause, out var clue) ||
                (clue.Condition != DialogueCondition.Race && clue.Condition != DialogueCondition.Job)) return false;
            ApplyCause(clue);
            return true;
        }

        private bool ApplyCause(GuestVisitClue clue)
        {
            if (!foundCauses.Add(clue.CauseId)) return false;
            knownCauses.Add(clue);
            knownRisk.TryGetValue(clue.Axis, out int n);
            knownRisk[clue.Axis] = n + clue.Delta;
            return true;
        }
    }
}
