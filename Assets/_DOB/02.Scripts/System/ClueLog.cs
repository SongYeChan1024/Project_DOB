// =====================================================================
// ClueLog — 찾은 단서의 보관소 (순수 C#, 스키마 11, 김언호 2026-11-30)
// 호출자 : RelationshipManager (하루를 열 때 저장된 단서로 생성, 응대 화면의 단서 발견을 Add, 저장·수첩 복원 때 조회)
// 상태   : 일차 시작까지 찾은 단서와 오늘 찾은 단서(각각 찾은 순서), 이미 보관한 (손님 ID, 단서 구분 이름)
// 의사코드:
//   생성(저장된 단서) — 일차 시작까지의 단서로 채운다. 손님 ID·단서 구분 이름이 비었거나 이미 있는 단서는 건너뛴다(손상된 저장으로 멈추지 않는다).
//   Add(단서)          — 손님 ID·단서 구분 이름이 비었거나, 같은 손님의 같은 단서를 이미 보관했으면 바꾸지 않고 false.
//                        아니면 오늘 찾은 단서 끝에 붙이고 true. 화면 재열기·중복 알림이 와도 한 번만 남는다.
//   DayStart / Today / All — 조회만 한다. All은 일차 시작까지 + 오늘 순서다.
// 마감 정산은 All을 다음 일차의 스냅샷에, 수동 저장은 DayStart를 스냅샷에·Today를 진행에 싣는다.
// =====================================================================
using System.Collections.Generic;
using DOB.Define;

namespace DOB.Systems
{
    /// <summary>찾은 단서를 찾은 순서대로 보관하고 같은 손님의 같은 단서는 한 번만 남긴다. 화면은 모른다.</summary>
    public sealed class ClueLog
    {
        private readonly List<ClueRecord> dayStart = new List<ClueRecord>();
        private readonly List<ClueRecord> today = new List<ClueRecord>();
        private readonly HashSet<(string GuestId, string Key)> kept = new HashSet<(string, string)>();
        private readonly HashSet<string> learnedCauses = new HashSet<string>();

        /// <summary>일차 시작까지 찾은 단서로 연다.</summary>
        public ClueLog(IEnumerable<ClueRecord> saved = null)
        {
            if (saved == null)
                return;
            foreach (var clue in saved)
                if (Keep(clue))
                    dayStart.Add(clue);
        }

        /// <summary>일차 시작까지 찾은 단서(찾은 순서).</summary>
        public IReadOnlyList<ClueRecord> DayStart => dayStart;
        /// <summary>오늘 찾은 단서(찾은 순서).</summary>
        public IReadOnlyList<ClueRecord> Today => today;
        /// <summary>지금까지 찾은 모든 단서. 일차 시작까지의 단서 뒤에 오늘 단서가 온다.</summary>
        public IReadOnlyList<ClueRecord> All
        {
            get
            {
                var all = new List<ClueRecord>(dayStart);
                all.AddRange(today);
                return all;
            }
        }

        /// <summary>오늘 찾은 단서를 보관한다. 잘못됐거나 이미 보관한 단서면 바꾸지 않고 false.</summary>
        public bool Add(ClueRecord clue)
        {
            if (!Keep(clue))
                return false;
            today.Add(clue);
            return true;
        }

        /// <summary>어느 손님에게서든 그 원인의 단서를 찾았는지. 표현이나 표시 이름이 달라도 같은 원인이다.</summary>
        public bool HasLearnedCause(string causeId) => learnedCauses.Contains(causeId);

        private bool Keep(ClueRecord clue)
        {
            if (clue == null || string.IsNullOrEmpty(clue.GuestId) || string.IsNullOrEmpty(clue.Key) || !kept.Add((clue.GuestId, clue.Key)))
                return false;
            if (!string.IsNullOrEmpty(clue.Cause))
                learnedCauses.Add(clue.Cause);
            return true;
        }
    }
}
