// =====================================================================
// ClueTagView — 단서 태그 하나  예) [슬라임 점액](독)
// 역할   : 단서 이름과 위험 이름을 태그 모양으로 보여 준다. 테두리는 위험 색.
//          단서 이름이 길면 앞부분 + '…'로 줄이고, 마우스를 올리면 전체 이름을 보여 준다.
//          맨 앞에 위험 아이콘을 둔다 (모르면 (?) 동그라미).
//          같은 원인을 가리키는 다른 표현은 위험 수치 없이 「└ [표현] 같은 원인」으로 작게 매단다 (SetSameCause).
//          첫 표현이 다른 줄에 있으면 들여쓰기 없이 「[표현] 같은 원인 · [첫 표현]」으로 적는다.
// 호출자 : GuestDialogueView (단서 사전 · 도감에 태그를 만들 때)
// 호출   : HoverInfo (줄였을 때만 전체 이름 상자)
// 상태   : 없음
// =====================================================================
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DOB.UI
{
    /// <summary>[단서](위험) 태그 하나.</summary>
    public sealed class ClueTagView : MonoBehaviour
    {
        [SerializeField] private TMP_Text label;
        /// <summary>태그 테두리. 위험 색으로 칠한다.</summary>
        [SerializeField] private Image outline;
        /// <summary>단서 이름을 보여 줄 최대 글자 수(공백 포함). 넘으면 앞부분 + '…'로 줄인다.</summary>
        [SerializeField] private int maxTagChars = 9;
        /// <summary>줄인 태그에 마우스를 올리면 전체 이름을 띄운다. 없으면 줄이기만 한다.</summary>
        [SerializeField] private HoverInfo hover;
        /// <summary>태그 맨 앞 위험 아이콘 (시안 11 ⑧). 비워 두면 아이콘 없이 글자만.</summary>
        [SerializeField] private Image icon;
        /// <summary>위험을 모를 때 아이콘 자리에 보이는 (?) 동그라미.</summary>
        [SerializeField] private GameObject unknownIcon;

        // 의사코드: 단서 이름이 maxTagChars보다 길면 앞부분만 남기고 '…'를 붙인다.
        //           위험 이름은 판단에 필요하므로 줄이지 않는다.
        //           줄였으면 마우스 상자에 전체 이름 · 위험을 넣고, 안 줄였으면 상자를 띄우지 않는다.
        //           맨 앞에는 위험 아이콘, 모르면 (?) 동그라미를 둔다.
        /// <summary>태그 글자 · 색 · 아이콘을 정한다. 위험을 모르면 (?)로 보인다. 긴 단서 이름은 줄여 보인다.</summary>
        /// <param name="tintName">단서 이름까지 color로 칠한다 (위험을 낮추는 단서, 시안 낮춤단서 A안).</param>
        public void Set(string tag, string risk, Color color, Sprite riskIcon = null, bool tintName = false, string origin = null)
        {
            string riskText = string.IsNullOrEmpty(risk) ? "?" : risk;
            string hex = ColorUtility.ToHtmlStringRGB(color);
            string shown = Shorten(tag, maxTagChars);
            string name = tintName ? $"<color=#{hex}>[{shown}]</color>" : $"[{shown}]";
            label.text = $"{name}<color=#{hex}>({riskText})</color>";
            outline.color = color;
            if (hover) hover.Set(shown != tag || origin != null ? tag : null, origin != null ? $"{origin} · {riskText}" : riskText);
            if (icon)
            {
                icon.sprite = riskIcon;
                icon.gameObject.SetActive(riskIcon);
            }
            if (unknownIcon) unknownIcon.SetActive(icon && !riskIcon);
        }

        // 의사코드 (시안 15 A안): 앞서 찾은 같은 원인 단서 아래에 매다는 작은 태그.
        //   위험 칸이 다시 오르지 않으므로 위험 수치 · 아이콘 · 테두리를 빼고, 들여 쓴 「└ [표현] 같은 원인」만 보인다.
        //   첫 단서가 다른 줄(대사 ↔ 초상화)에 있으면 바로 위 태그에 매단 것처럼 보이지 않게 └ · 들여쓰기 없이
        //   「[표현] 같은 원인 · [첫 단서]」로 어느 단서와 같은지 적는다.
        /// <summary>같은 원인을 가리키는 다른 표현으로 그린다 (위험 수치 없음). color는 표현 글자색.
        /// anchor는 다른 줄에 있는 같은 원인의 첫 단서 이름. 비우면 바로 위 첫 단서에 매단다.</summary>
        public void SetSameCause(string tag, Color color, string anchor = null, string origin = null)
        {
            string shown = Shorten(tag, maxTagChars);
            string hex = ColorUtility.ToHtmlStringRGB(color);
            bool elsewhere = !string.IsNullOrEmpty(anchor);
            string anchorShown = elsewhere ? Shorten(anchor, maxTagChars) : null;
            label.text = elsewhere
                ? $"<color=#{hex}>[{shown}]</color> <size=80%><color=#8A7A66>같은 원인 · [{anchorShown}]</color></size>"
                : $"<space=14><color=#8A7A66>└</color> <color=#{hex}>[{shown}]</color> <size=80%><color=#8A7A66>같은 원인</color></size>";
            outline.enabled = false;
            if (icon) icon.gameObject.SetActive(false);
            if (unknownIcon) unknownIcon.SetActive(false);
            bool cut = shown != tag || (elsewhere && anchorShown != anchor);
            string relation = elsewhere ? $"같은 원인 · {anchor}" : "같은 원인";
            if (hover) hover.Set(cut || origin != null ? tag : null, origin != null ? $"{origin} · {relation}" : relation);
        }

        // 글자를 너무 줄이면 수첩에서 안 읽혀서, 크기 대신 길이를 줄인다
        private static string Shorten(string text, int max)
        {
            if (string.IsNullOrEmpty(text) || max < 2 || text.Length <= max) return text;
            return text.Substring(0, max - 1).TrimEnd() + "…";
        }
    }
}
