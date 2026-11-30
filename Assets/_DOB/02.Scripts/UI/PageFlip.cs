// =====================================================================
// PageFlip — 내용이 바뀌는 책의 쪽 넘김 연출 (방명록 · 준비 수첩 · 레시피 목록)
// 역할   : 앞 · 뒤 쪽 버튼을 누르면 응대 수첩과 같은 휘어지는 종이(PageCurlGraphic)가 한 장 넘어가고,
//          종이가 책등을 지날 때 화면이 받은 내용 바꾸기(swap)를 부른다. 내용은 그사이 흐려졌다 다시 보인다.
// 호출자 : GuestbookBookView (Prev · Next), PrepNotebookView (TurnPage), RecipeBookView (ShowPage)
// 호출   : PageCurlGraphic (SetAngle)
// 상태   : 넘기는 중인지만.
//
// 의사코드
// [넘기기]  Play(앞으로?, 바꾸기)
//           넘기는 중이면 무시(false) → 두 번 눌러도 한 장만 넘어간다
//           꺼져 있거나 종이가 없으면 바로 바꾸고 끝 (연출 없이도 쪽은 넘어간다)
//           종이를 켜고 각도 0 → π(뒤로면 π → 0)로 움직인다 (실제 시간, ESC 메뉴와 무관)
//           처음 1/4 동안 내용을 흐리게 → 절반에서 바꾸기 → 마지막 2/5 동안 다시 보이게 → 종이를 끈다
// [꺼짐]    넘기는 중에 꺼지면 내용을 다시 보이게 하고 종이를 끈다 (다음에 열 때 반쯤 흐린 채로 남지 않게)
// =====================================================================
using System;
using System.Collections;
using UnityEngine;

namespace DOB.UI
{
    /// <summary>쪽 넘김 연출. 내용을 바꾸는 일은 부르는 화면이 맡는다.</summary>
    public sealed class PageFlip : MonoBehaviour
    {
        /// <summary>넘어가는 종이. 두 쪽 너비에 맞춰 두고 평소 비활성.</summary>
        [SerializeField] private PageCurlGraphic leaf;
        /// <summary>넘길 때 흐렸다 다시 보일 쪽 내용 (왼쪽 · 오른쪽 쪽이 따로면 둘 다).</summary>
        [SerializeField] private CanvasGroup[] content = Array.Empty<CanvasGroup>();
        /// <summary>한 장 넘기는 시간 (초).</summary>
        [SerializeField, Min(0.1f)] private float seconds = 0.5f;

        private Coroutine flipping;

        /// <summary>한 장 넘기며 swap을 부른다. 이미 넘기는 중이면 아무것도 하지 않고 false.</summary>
        public bool Play(bool forward, Action swap)
        {
            if (flipping != null) return false;
            if (!leaf || !isActiveAndEnabled)
            {
                swap?.Invoke();
                return true;
            }
            flipping = StartCoroutine(Flip(forward, swap));
            return true;
        }

        private void OnDisable()
        {
            if (flipping != null) StopCoroutine(flipping);
            flipping = null;
            SetAlpha(1f);
            if (leaf) leaf.gameObject.SetActive(false);
        }

        private void SetAlpha(float alpha)
        {
            foreach (var group in content) if (group) group.alpha = alpha;
        }

        private IEnumerator Flip(bool forward, Action swap)
        {
            float dir = forward ? 1f : -1f;
            leaf.gameObject.SetActive(true);
            leaf.transform.SetAsLastSibling();
            bool swapped = false;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                float k = t / seconds;
                float a = Mathf.SmoothStep(0f, 1f, k) * Mathf.PI;
                leaf.SetAngle(forward ? a : Mathf.PI - a, dir);
                if (!swapped && k >= 0.5f) { swapped = true; swap?.Invoke(); }
                SetAlpha(k < 0.5f ? Mathf.Clamp01(1f - k * 4f) : Mathf.Clamp01((k - 0.6f) / 0.4f));
                yield return null;
            }
            if (!swapped) swap?.Invoke();
            SetAlpha(1f);
            leaf.gameObject.SetActive(false);
            flipping = null;
        }
    }
}
