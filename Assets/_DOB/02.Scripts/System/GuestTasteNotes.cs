// =====================================================================
// GuestTasteNotes — 플레이어가 수첩 「방문」 책갈피에 적어 둔 손님별 입맛 짐작 (순수 C#)
// 호출자 : RelationshipManager (BeginDay에서 저장값으로 연다), PrepScreenPresenter (Of·Toggle), GameManager (Snapshot을 저장에 넘긴다)
// 상태   : 손님 ID → 적어 둔 맛 이름(적은 순서). 손님의 실제 입맛은 갖지 않는다(플레이어 메모일 뿐 판정에 쓰지 않는다).
// 의사코드:
//   생성(저장값) — 손님 ID가 비었거나 맛이 빈 줄은 건너뛰고, 같은 손님·같은 맛은 한 번만 담는다. 없으면 빈 메모.
//   Toggle(손님, 맛) — 적혀 있으면 지우고, 없으면 적는다. 손님 ID·맛이 비었으면 아무것도 바꾸지 않고 false.
//   Of(손님) — 그 손님의 메모. 없으면 빈 목록. 같은 이름의 다른 손님과 섞이지 않게 ID로만 찾는다.
//   Snapshot — 메모가 하나라도 있는 손님만, 처음 적은 손님 순서로 저장용 줄을 만든다.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace DOB.Systems
{
    /// <summary>손님 한 명의 입맛 짐작 저장 줄 (스키마 16).</summary>
    [DataContract]
    public sealed class TasteNote
    {
        [DataMember(Name = "guestId")] public string GuestId { get; private set; }
        [DataMember(Name = "tastes")] private string[] tastes;

        /// <summary>적어 둔 맛 이름(적은 순서). 없으면 빈 목록.</summary>
        public IReadOnlyList<string> Tastes => tastes ?? Array.Empty<string>();

        public TasteNote(string guestId, IEnumerable<string> tastes)
        {
            GuestId = guestId;
            this.tastes = tastes == null ? null : new List<string>(tastes).ToArray();
        }
    }

    /// <summary>손님별 입맛 짐작 메모. 손님 ID로만 구분한다.</summary>
    public sealed class GuestTasteNotes
    {
        private readonly List<string> order = new List<string>();
        private readonly Dictionary<string, List<string>> notes = new Dictionary<string, List<string>>();

        public GuestTasteNotes(IEnumerable<TasteNote> saved = null)
        {
            if (saved == null)
                return;
            foreach (var note in saved)
            {
                if (note == null || string.IsNullOrEmpty(note.GuestId))
                    continue;
                foreach (string taste in note.Tastes)
                    if (!string.IsNullOrEmpty(taste) && !Has(note.GuestId, taste))
                        Add(note.GuestId, taste);
            }
        }

        /// <summary>그 손님의 메모(적은 순서). 없으면 빈 목록.</summary>
        public IReadOnlyList<string> Of(string guestId) =>
            guestId != null && notes.TryGetValue(guestId, out var list) ? list : (IReadOnlyList<string>)Array.Empty<string>();

        /// <summary>적혀 있으면 지우고 없으면 적는다. 손님 ID나 맛이 비었으면 false.</summary>
        public bool Toggle(string guestId, string taste)
        {
            if (string.IsNullOrEmpty(guestId) || string.IsNullOrEmpty(taste))
                return false;
            if (Has(guestId, taste))
            {
                var list = notes[guestId];
                list.Remove(taste);
                if (list.Count == 0)
                {
                    notes.Remove(guestId);
                    order.Remove(guestId);
                }
            }
            else
                Add(guestId, taste);
            return true;
        }

        /// <summary>저장용. 메모가 있는 손님만, 처음 적은 손님 순서.</summary>
        public List<TasteNote> Snapshot() => order.ConvertAll(id => new TasteNote(id, notes[id]));

        private bool Has(string guestId, string taste) => notes.TryGetValue(guestId, out var list) && list.Contains(taste);

        private void Add(string guestId, string taste)
        {
            if (!notes.TryGetValue(guestId, out var list))
            {
                notes[guestId] = list = new List<string>();
                order.Add(guestId);
            }
            list.Add(taste);
        }
    }
}
