// PrepGuideBannerView — 준비 단계 안내 띠의 겉. 받은 문구만 보이고 계산하지 않는다.
// 호출자 : PrepGuideView (DOB.Manager)
// 의사코드: [Show] 띠가 꺼져 있었거나 문구가 바뀌면(준비 → 마감 안내) 위에서 살짝 내려오며 나타난다 (실제 시간).
//           같은 문구를 다시 받으면 움직이지 않는다. [Hide] 바로 끈다.
using System.Collections;
using TMPro;
using UnityEngine;

namespace DOB.UI
{
    /// <summary>화면 위 안내 띠.</summary>
    public sealed class PrepGuideBannerView : MonoBehaviour
    {
        /// <summary>보이고 숨길 띠 루트. 평소 비활성.</summary>
        [SerializeField] private GameObject banner;
        /// <summary>안내 문구.</summary>
        [SerializeField] private TMP_Text label;
        /// <summary>나타날 때 위에서 내려오는 거리 (캔버스 단위) · 걸리는 시간 (초).</summary>
        [SerializeField] private float dropFrom = 30f, dropSeconds = 0.35f;

        private Coroutine dropping;
        private Vector2? home;

        public bool IsVisible => banner && banner.activeSelf;

        public void Show(string text)
        {
            bool changed = banner && (!banner.activeSelf || (label && label.text != text));
            if (label) label.text = text;
            if (banner) banner.SetActive(true);
            if (changed && isActiveAndEnabled) Drop();
        }

        public void Hide()
        {
            if (banner) banner.SetActive(false);
        }

        private void Drop()
        {
            var rect = (RectTransform)banner.transform;
            home ??= rect.anchoredPosition;
            if (dropping != null) StopCoroutine(dropping);
            if (!banner.TryGetComponent(out CanvasGroup group)) group = banner.AddComponent<CanvasGroup>();
            dropping = StartCoroutine(DropIn(rect, group));
        }

        private IEnumerator DropIn(RectTransform rect, CanvasGroup group)
        {
            for (float t = 0f; t < dropSeconds; t += Time.unscaledDeltaTime)
            {
                float e = 1f - Mathf.Pow(1f - t / dropSeconds, 3f);
                rect.anchoredPosition = home.Value + new Vector2(0f, dropFrom * (1f - e));
                group.alpha = e;
                yield return null;
            }
            rect.anchoredPosition = home.Value;
            group.alpha = 1f;
            dropping = null;
        }

        private void OnDisable()
        {
            // 내려오던 중 꺼지면 제자리 · 다 보이게 해 둔다
            if (dropping != null) StopCoroutine(dropping);
            dropping = null;
            if (banner && home.HasValue) ((RectTransform)banner.transform).anchoredPosition = home.Value;
            if (banner && banner.TryGetComponent(out CanvasGroup group)) group.alpha = 1f;
        }
    }
}
