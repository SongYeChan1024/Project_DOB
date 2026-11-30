// =====================================================================
// DemoEndingView — 데모 엔딩 화면 (타이틀 로고 + 정산 창과 같은 종이 · 이름판 · 단추, 손님 대성공 그림을 쓴 PF_DemoEnding)
// 역할   : 엔딩에 들어오면 일차 · 그날 서빙 인원 · 금고를 받은 그대로 적고 [타이틀로]를 보인다. 계산하지 않는다.
// 호출자 : GameManager (Show, TitleRequested 구독)
// 상태   : 없음 (창이 켜졌는지만)
//
// 의사코드
// [Awake] 창을 끄고 [타이틀로] 누름을 TitleRequested로 알린다
// [Show]  제목 · 요약 · 금고 글자를 채우고 창을 켠 뒤 [타이틀로]에 포커스를 준다 (키보드 · 패드로 바로 누를 수 있게)
//         창이 떠오르는 동안(ScreenRise) 손님 그림을 왼쪽부터 하나씩 살짝 커지며 나타나게 한다 (실제 시간)
// =====================================================================
using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DOB.UI
{
    /// <summary>데모 엔딩 화면.</summary>
    public sealed class DemoEndingView : MonoBehaviour
    {
        /// <summary>보이고 숨길 창 루트. 평소 비활성.</summary>
        [SerializeField] private GameObject panel;
        [SerializeField] private TMP_Text title;
        [SerializeField] private TMP_Text summary;
        [SerializeField] private TMP_Text gold;
        [SerializeField] private Button titleButton;

        /// <summary>차례로 나타날 손님 그림 (왼쪽부터, 각자 CanvasGroup).</summary>
        [Header("등장"), SerializeField] private CanvasGroup[] guests = Array.Empty<CanvasGroup>();
        /// <summary>첫 그림이 나타나기 전 기다림 (초).</summary>
        [SerializeField, Min(0f)] private float guestDelay = 0.25f;
        /// <summary>그림 사이 간격 · 한 그림이 다 나타나는 시간 (초).</summary>
        [SerializeField, Min(0.05f)] private float guestStep = 0.18f, guestSeconds = 0.3f;

        /// <summary>[타이틀로]를 눌렀다.</summary>
        public event Action TitleRequested;

        /// <summary>엔딩 창이 켜져 있는지.</summary>
        public bool IsOpen => panel && panel.activeInHierarchy;

        private void Awake()
        {
            if (panel) panel.SetActive(false);
            if (titleButton) titleButton.onClick.AddListener(() => TitleRequested?.Invoke());
        }

        /// <summary>엔딩을 보인다. 값은 받은 그대로 적는다 (💡 문구 가안).</summary>
        public void Show(int day, int servedToday, int goldNow)
        {
            if (title) title.text = "데모 끝";
            if (summary) summary.text = $"여기까지 식당을 지켜 주셔서 고마워요.\n{day}일차까지 영업했고, 오늘 손님 {servedToday}명에게 서빙했어요.";
            if (gold) gold.text = $"{goldNow}금";
            if (panel) panel.SetActive(true);
            if (titleButton && EventSystem.current) EventSystem.current.SetSelectedGameObject(titleButton.gameObject);
            if (isActiveAndEnabled && guests.Length > 0) StartCoroutine(RevealGuests());
        }

        private IEnumerator RevealGuests()
        {
            foreach (var g in guests) if (g) { g.alpha = 0f; g.transform.localScale = Vector3.one * 0.85f; }
            for (float t = 0f; ; t += Time.unscaledDeltaTime)
            {
                bool done = true;
                for (int i = 0; i < guests.Length; i++)
                {
                    if (!guests[i]) continue;
                    float k = Mathf.Clamp01((t - guestDelay - i * guestStep) / guestSeconds);
                    float e = 1f - (1f - k) * (1f - k);
                    guests[i].alpha = e;
                    guests[i].transform.localScale = Vector3.one * Mathf.Lerp(0.85f, 1f, e);
                    if (k < 1f) done = false;
                }
                if (done) yield break;
                yield return null;
            }
        }
    }
}
