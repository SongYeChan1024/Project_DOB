// =====================================================================
// GuestbookLog — 그날의 방명록 글과 지난 날의 완성된 글 (순수 C#)
// 호출자 : RelationshipManager (TryBegin, Tick), GameManager·DayFlowPresenter (AllComplete, Entries, EntryCompleted)
// 상태   : 방문별 글(손님 ID·방문 ID·이름·소감·남은 작성 시간·완성 여부), 지난 날의 완성된 글(Past, 읽기 전용)
// 의사코드:
//   TryBegin — 서빙이 끝난 방문의 글을 '작성 중'으로 등록한다. 같은 방문은 두 번 등록하지 않는다.
//   Tick(초) — 작성 중인 글의 남은 시간을 줄이고, 0이 되면 완성으로 바꿔 한 번 알린다.
//   AllComplete — 등록된 글이 모두 완성됐는지. 돌려보낸 손님은 글이 없으므로 막지 않는다.
//   (김언호 2026-11-30) Past — 일차 시작 저장에서 받은 지난 날의 글. 작성 시간·완성 판정·수동 저장 진행에 들지 않는다.
//   Archive — 지난 글 뒤에 오늘 완성된 글을 붙인 목록. 마감 정산이 다음 일차 시작 저장에 넘긴다. 💡 보관 일수 제한은 없다(송예찬 확정 전).
// =====================================================================
using System;
using System.Collections.Generic;

namespace DOB.Systems
{
    /// <summary>방명록 글 한 건. 같은 이름이어도 GuestId로 구분한다.</summary>
    public sealed class GuestbookEntry
    {
        public string GuestId { get; }
        public string VisitId { get; }
        public string GuestName { get; }
        /// <summary>그 식사의 맛 소감 한 줄.</summary>
        public string Line { get; }
        public bool IsComplete => RemainingSeconds <= 0f;
        internal float RemainingSeconds { get; set; }

        internal GuestbookEntry(string guestId, string visitId, string guestName, string line, float writeSeconds)
        {
            GuestId = guestId;
            VisitId = visitId;
            GuestName = guestName;
            Line = line;
            RemainingSeconds = writeSeconds;
        }
    }

    /// <summary>방명록 작성과 완성 여부를 관리한다.</summary>
    public sealed class GuestbookLog
    {
        private readonly float writeSeconds;
        // 오늘 일차. Archive가 오늘 글에 적어 다음 날 방명록이 일차별로 묶을 수 있게 한다. 0이면 적지 않는다
        private readonly int day;
        private readonly List<GuestbookEntry> entries = new List<GuestbookEntry>();
        private readonly List<GuestbookProgress> past = new List<GuestbookProgress>();

        /// <summary>지난 날에 완성된 글(오래된 방문부터).</summary>
        public IReadOnlyList<GuestbookProgress> Past => past;

        /// <summary>방문 순서대로 등록된 글.</summary>
        public IReadOnlyList<GuestbookEntry> Entries => entries;
        /// <summary>글이 완성될 때 한 번 알린다.</summary>
        public event Action<GuestbookEntry> EntryCompleted;

        public bool AllComplete
        {
            get
            {
                foreach (var entry in entries)
                    if (!entry.IsComplete) return false;
                return true;
            }
        }

        public GuestbookLog(float writeSeconds, IEnumerable<GuestbookProgress> pastEntries = null, int day = 0)
        {
            if (writeSeconds < 0f)
                throw new ArgumentOutOfRangeException(nameof(writeSeconds));
            this.writeSeconds = writeSeconds;
            this.day = day;
            if (pastEntries != null)
                past.AddRange(pastEntries);
        }

        /// <summary>다음 일차로 넘길 글. 지난 글 뒤에 오늘 완성된 글을 방문 순서대로 붙인다.</summary>
        public List<GuestbookProgress> Archive()
        {
            var all = new List<GuestbookProgress>(past);
            foreach (var entry in entries)
                if (entry.IsComplete)
                    all.Add(new GuestbookProgress(entry.GuestId, entry.VisitId, entry.GuestName, entry.Line, 0f, day > 0 ? day : (int?)null));
            return all;
        }

        /// <summary>서빙이 끝난 방문의 글을 등록한다. ID가 비었거나 이미 등록한 방문이면 false.</summary>
        public bool TryBegin(string guestId, string visitId, string guestName, string line)
        {
            if (string.IsNullOrEmpty(guestId) || string.IsNullOrEmpty(visitId))
                return false;
            foreach (var entry in entries)
                if (entry.VisitId == visitId) return false;
            var added = new GuestbookEntry(guestId, visitId, guestName, line, writeSeconds);
            entries.Add(added);
            // 작성 시간이 0이면 등록과 동시에 완성된다.
            if (added.IsComplete)
                EntryCompleted?.Invoke(added);
            return true;
        }

        /// <summary>수동 저장용. 등록 순서의 글과 남은 작성 시간.</summary>
        public List<GuestbookProgress> Snapshot() =>
            entries.ConvertAll(e => new GuestbookProgress(e.GuestId, e.VisitId, e.GuestName, e.Line, e.RemainingSeconds));

        /// <summary>저장 복원용. 남은 작성 시간까지 그대로 글을 다시 등록한다. 완성 알림은 보내지 않는다. 빈 ID·중복이면 false.</summary>
        public bool Restore(string guestId, string visitId, string guestName, string line, float remainingSeconds)
        {
            if (string.IsNullOrEmpty(guestId) || string.IsNullOrEmpty(visitId) || entries.Exists(e => e.VisitId == visitId))
                return false;
            entries.Add(new GuestbookEntry(guestId, visitId, guestName, line, remainingSeconds));
            return true;
        }

        /// <summary>작성 중인 글의 시간을 흘린다. 정지 중이면 0을 넘긴다.</summary>
        public void Tick(float deltaSeconds)
        {
            if (deltaSeconds <= 0f)
                return;
            foreach (var entry in entries)
            {
                if (entry.IsComplete)
                    continue;
                entry.RemainingSeconds -= deltaSeconds;
                if (entry.IsComplete)
                    EntryCompleted?.Invoke(entry);
            }
        }
    }
}
