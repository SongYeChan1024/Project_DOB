// 한 일차의 던전 소식 열람을 보관한다. GuestManager가 입장·소식 열람·단서 발견·보고 확정 때 방문에 적용한다.
// 의사코드: 오늘 표시한 소식만 읽음으로 바꾼다. 목적지의 층 기본 원인 중 공개되거나 배운 원인과
//           그 층에서 오늘 읽은 이변 원인을 방문에 전달한다. 수첩과 귀환 보고의 영구 기록은 각각의 소유자에게 조회한다.
using System;
using System.Collections.Generic;
using DOB.Define;

namespace DOB.Systems
{
    public sealed class DungeonFloorKnowledge
    {
        private readonly IReadOnlyList<DialogueCauseRule> causes;
        private readonly FloorEvent todaysEvent;
        private readonly Func<int, string, bool> isRevealed;
        private readonly Func<string, bool> isLearned;

        /// <summary>이 일차의 시장이나 문패에서 이변 문구를 읽었는지.</summary>
        public bool HasReadNews { get; private set; }

        public DungeonFloorKnowledge(IReadOnlyList<DialogueCauseRule> causes, FloorEvent todaysEvent,
            Func<int, string, bool> isRevealed, Func<string, bool> isLearned, bool readNews)
        {
            this.causes = causes ?? Array.Empty<DialogueCauseRule>();
            this.todaysEvent = todaysEvent;
            this.isRevealed = isRevealed;
            this.isLearned = isLearned;
            if (readNews) Read(todaysEvent);
        }

        /// <summary>준비 화면이 실제 표시한 이변을 받는다. 지난 화면의 알림과 반복 표시는 무시한다.</summary>
        public bool Read(FloorEvent shown)
        {
            if (HasReadNews || shown == null || shown != todaysEvent || string.IsNullOrWhiteSpace(shown.News)) return false;
            HasReadNews = true;
            return true;
        }

        /// <summary>목적지의 기본 위험 축을 귀환 보고 또는 응대로 알게 되었는지.</summary>
        public bool IsFloorRiskKnown(int floor, string axis)
        {
            foreach (var cause in causes)
                if (cause.condition == DialogueCondition.Floor && cause.floor == floor && cause.axis == axis && IsKnown(cause))
                    return true;
            return false;
        }

        /// <summary>공개된 원인을 방문 수첩에 반영한다. 발견한 표현과 실제 위험은 방문이 따로 관리한다.</summary>
        public void ApplyTo(GuestDialogueVisit visit)
        {
            foreach (var cause in causes)
                if (cause.condition == DialogueCondition.Floor && cause.floor == visit.Floor && IsKnown(cause))
                    visit.RememberCause(cause.causeId);
            if (HasReadNews && todaysEvent.Floor == visit.Floor)
                visit.RememberCause(todaysEvent.CauseId);
        }

        private bool IsKnown(DialogueCauseRule cause) =>
            isRevealed?.Invoke(cause.floor, cause.axis) == true || isLearned?.Invoke(cause.causeId) == true;
    }
}
