// =====================================================================
// GuestbookLineJudge — 손님 입맛과 접시 맛으로 방명록 한 줄을 고른다 (순수 C#, 상태 없음)
// 호출자 : GuestManager.GuestbookLineFor (서빙한 접시를 방명록에 넘길 때)
// 의사코드 (#105 대사표 규칙):
//   손님 입맛을 순서대로 보며 접시에 있으면 「맞음」, 없으면 「빠짐」으로 나눈다 (TasteJudge와 같은 기준: 그 맛이 접시에 들어 있다).
//   하나라도 맞았으면 → 맞은 맛의 「맞았을 때」들 + 빠진 맛의 「더 원할 때」들을 띄어 쓰기로 잇는다.
//   하나도 안 맞았으면 → 첫 입맛(가장 먹고 싶은 맛)의 「모두 안 맞았을 때」 한 줄.
//   표가 없거나 입맛이 없거나 표에 없는 입맛이 있으면 null (호출자가 기존 맛 소감을 쓴다).
// =====================================================================
using System.Collections.Generic;
using System.Linq;
using DOB.Define;

namespace DOB.Systems
{
    public static class GuestbookLineJudge
    {
        /// <summary>방명록 한 줄. 고를 수 없으면 null.</summary>
        public static string Line(GuestbookLines lines, IReadOnlyList<string> guestTastes, ICollection<string> dishFlavors)
        {
            if (!lines || guestTastes == null || guestTastes.Count == 0 || dishFlavors == null)
                return null;
            var entries = guestTastes.Select(lines.Find).ToArray();
            if (entries.Any(e => e == null))
                return null;
            var liked = entries.Where(e => dishFlavors.Contains(e.taste)).ToArray();
            if (liked.Length == 0)
                return entries[0].missed;
            var wanted = entries.Where(e => !dishFlavors.Contains(e.taste));
            return string.Join(" ", liked.Select(e => e.liked).Concat(wanted.Select(e => e.wantMore)));
        }
    }
}
