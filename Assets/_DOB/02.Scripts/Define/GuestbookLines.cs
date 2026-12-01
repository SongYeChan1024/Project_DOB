// 입맛별 방명록 대사표 (Resources/SO_GuestbookLines). GuestbookLineJudge가 읽는다.
// 의사코드: 값은 인스펙터에서만 정한다. 입맛 하나마다 「맞았을 때」 · 「더 원할 때」 · 「모두 안 맞았을 때」 세 문장.
//   Find(입맛) — 그 입맛의 줄. 없으면 null.
//   Validate — 입맛 이름이 비었거나 겹치거나, 세 문장 중 빈 칸이 있으면 첫 오류를 돌려준다.
// 💡 문장은 기획 Docs/기획/05-데이터/입맛별_방명록_대사표.xlsx(#105, 송예찬)를 옮긴 것이며 확정 전이다.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DOB.Define
{
    /// <summary>입맛 하나의 방명록 문장.</summary>
    [Serializable]
    public sealed class GuestbookLineEntry
    {
        /// <summary>입맛 이름 (SO_TasteRules의 맛 표현과 같다).</summary>
        public string taste;
        /// <summary>이 맛이 접시에 있었을 때.</summary>
        public string liked;
        /// <summary>이 맛이 빠져서 다음에 더 원할 때.</summary>
        public string wantMore;
        /// <summary>손님 입맛이 하나도 맞지 않았을 때 남기는 한 줄 (가장 먹고 싶은 맛).</summary>
        public string missed;
    }

    /// <summary>입맛별 방명록 대사표.</summary>
    [CreateAssetMenu(menuName = "DOB/방명록 대사표", fileName = ResourceName)]
    public sealed class GuestbookLines : ScriptableObject
    {
        public const string ResourceName = "SO_GuestbookLines";

        [SerializeField] private GuestbookLineEntry[] entries = Array.Empty<GuestbookLineEntry>();

        public IReadOnlyList<GuestbookLineEntry> Entries => entries;

        public static GuestbookLines Load() => Resources.Load<GuestbookLines>(ResourceName);

        /// <summary>그 입맛의 줄. 없으면 null.</summary>
        public GuestbookLineEntry Find(string taste) => Array.Find(entries, e => e != null && e.taste == taste);

        /// <summary>첫 오류. 문제가 없으면 null.</summary>
        public string Validate()
        {
            var seen = new HashSet<string>();
            foreach (var e in entries)
            {
                if (e == null || string.IsNullOrWhiteSpace(e.taste)) return "입맛 이름이 빈 줄이 있습니다.";
                if (!seen.Add(e.taste)) return $"입맛 {e.taste} 줄이 두 번 있습니다.";
                if (string.IsNullOrWhiteSpace(e.liked) || string.IsNullOrWhiteSpace(e.wantMore) || string.IsNullOrWhiteSpace(e.missed))
                    return $"입맛 {e.taste} 줄에 빈 문장이 있습니다.";
            }
            return null;
        }
    }
}
