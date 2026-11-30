// =====================================================================
// GuideNoteView — 화면 왼쪽 「지금 할 일」 종이 메모 (시안 30 B-2)
// 역할   : 안내 글자(백엔드 FirstGuestService가 쓰는 Text)를 그대로 보여 주는 메모의 겉. 글자는 쓰지 않는다.
//          글자가 비면 메모를 숨기고, 바뀌면 톡 커졌다 돌아온다.
// 호출자 : 없음 (매 프레임 글자만 읽는다)
// 상태   : 지난 글자, 톡 시간
//
// 의사코드
// [매 프레임 끝] 글자가 비면 투명 → 아니면 보임. 지난 글자와 다르면 톡 시간을 0부터
//               톡: 크기 1 → 1.06 → 1 (실제 시간, 일시 정지 중에도 같은 모습)
// =====================================================================
using UnityEngine;
using UnityEngine.UI;

namespace DOB.UI
{
    /// <summary>안내 글자를 담은 왼쪽 메모. 비면 숨고 바뀌면 톡 움직인다.</summary>
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class GuideNoteView : MonoBehaviour
    {
        /// <summary>안내 글자 (BasementHud.Guidance와 같은 Text).</summary>
        [SerializeField] private Text label;
        [SerializeField] private float popSeconds = 0.25f;

        private CanvasGroup group;
        private string last;
        private float popT = -1f;

        private void Awake() => group = GetComponent<CanvasGroup>();

        private void LateUpdate()
        {
            string text = label ? label.text : null;
            bool empty = string.IsNullOrEmpty(text);
            group.alpha = empty ? 0f : 1f;
            if (!empty && text != last) popT = 0f;
            last = text;
            if (popT < 0f) return;
            popT += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(popT / popSeconds);
            transform.localScale = Vector3.one * (1f + 0.06f * Mathf.Sin(Mathf.PI * k));
            if (k >= 1f) popT = -1f;
        }
    }
}
