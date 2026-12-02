// =====================================================================
// MarketView — 시장 (행상인에게 양념 사기)
// 역할   : 양념 목록을 보여 주고, 줄마다 살 개수를 고르게 한 뒤 [결제] 한 번으로 구매 요청을 알린다.
//          합계 · 남는 금화는 미리보기일 뿐이고, 실제 차감과 성공 여부는 Presenter(백엔드)가 정한다.
// 호출자 : PrepScreensView (Show), PrepScreenPresenter (이벤트 구독, ShowNotice)
// 호출   : MarketRowView, GoldCounter (결제 뒤 지갑 카운트다운)
// 상태   : 고른 개수(장바구니)만 가진다. 화면을 다시 열거나 결제가 끝나면 비운다.
//
// 의사코드
// [보이기]  양념마다 줄을 만들고 살 개수 0으로 시작한다. 오늘의 소식이 없으면 「오늘은 별다른 소식이 없어요」를 흐리게
// [-/+]     0 아래로 내려가지 않는다. 합계가 가진 금화를 넘는 [+]는 더하지 않고 「금화가 모자라요」와 함께 지갑 숫자를 흔든다
// [결제]    고른 게 있을 때만 누를 수 있다. 누르면 (양념 id → 개수) 목록을 알린다
// [결제 뒤]  (시안 16 ②) 다시 그려질 때 금화가 줄었으면 지갑 숫자가 하나씩 줄고 −N이 떠오르며, 보유가 늘어난 양념 숫자가 톡
// [닫기]    닫기 요청만 알린다
// =====================================================================
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DOB.UI
{
    /// <summary>시장 화면.</summary>
    public sealed class MarketView : MonoBehaviour
    {
        private const int MaxPerItem = 99;

        [SerializeField] private TMP_Text newsText;
        [SerializeField] private TMP_Text goldText;

        [Header("양념 목록"), SerializeField] private RectTransform rowList;
        /// <summary>줄 원본 (꺼 둔 채로 두고 복사해서 쓴다).</summary>
        [SerializeField] private MarketRowView rowTemplate;

        [Header("결제"), SerializeField] private TMP_Text totalText;
        [SerializeField] private TMP_Text remainText;
        [SerializeField] private Button payButton;
        [SerializeField] private Button closeButton;
        /// <summary>실패 사유 등 짧은 안내 (예: 금화가 모자라요).</summary>
        [SerializeField] private TMP_Text noticeText;
        /// <summary>결제 뒤 금화가 줄어드는 시간 (초).</summary>
        [SerializeField] private float paySeconds = 0.6f;

        private readonly List<MarketRowView> rows = new List<MarketRowView>();
        private readonly Dictionary<string, int> cart = new Dictionary<string, int>();
        private PrepViewData data;
        private Coroutine shaking;
        private Vector2 goldHome;
        private Color goldColor;

        /// <summary>[결제]를 눌렀다. 값은 양념 id → 살 개수.</summary>
        public event Action<IReadOnlyDictionary<string, int>> PurchaseRequested;
        public event Action CloseClicked;

        private void Awake()
        {
            rowTemplate.gameObject.SetActive(false);
            goldHome = goldText.rectTransform.anchoredPosition;
            goldColor = goldText.color;
            payButton.onClick.AddListener(() => PurchaseRequested?.Invoke(new Dictionary<string, int>(cart)));
            closeButton.onClick.AddListener(() => CloseClicked?.Invoke());
        }

        /// <summary>시장 목록을 새로 그린다. 고른 개수는 비운다.</summary>
        public void Show(PrepViewData viewData)
        {
            // 결제 뒤 다시 그려질 때: 금화가 줄었으면 줄어드는 카운트다운 + 보유가 늘어난 줄을 톡 (시안 16 ②)
            int paidFrom = data != null && viewData != null && viewData.gold < data.gold ? data.gold : -1;
            var ownedBefore = new Dictionary<string, int>();
            if (paidFrom >= 0) foreach (var s in data.spices) ownedBefore[s.id] = s.owned;
            data = viewData;
            cart.Clear();
            ShowNotice(null);
            // 이변이 없는 날(#114)도 소식 자리가 비지 않게 흐린 한 줄을 둔다 (💡 문구. 「오늘의 소식」 머리말은 이변 날에만)
            newsText.text = string.IsNullOrEmpty(data.news) ? "<color=#8A7055>오늘은 별다른 소식이 없어요</color>" : "오늘의 소식: " + data.news;
            if (!string.IsNullOrEmpty(data.news) && newsText.isActiveAndEnabled) data.newsShown?.Invoke();
            goldText.text = data.gold.ToString();

            foreach (var row in rows)
            {
                row.gameObject.SetActive(false); // 이번 프레임 배치에서도 빠지게
                Destroy(row.gameObject);
            }
            rows.Clear();

            for (int i = 0; i < data.spices.Length; i++)
            {
                var spice = data.spices[i];
                var row = Instantiate(rowTemplate, rowList);
                row.gameObject.SetActive(true);
                row.Bind(spice, i % 2 == 0);
                row.QuantityDelta += delta => ChangeQuantity(spice, delta);
                rows.Add(row);
                if (ownedBefore.TryGetValue(spice.id, out int before) && spice.owned > before) row.PopOwned();
            }
            RefreshTotals();
            if (paidFrom >= 0 && isActiveAndEnabled) StartCoroutine(GoldCounter.PayOut(goldText, paidFrom, data.gold, paySeconds));
        }

        /// <summary>짧은 안내를 띄운다. null이면 숨긴다.</summary>
        public void ShowNotice(string message)
        {
            noticeText.text = message ?? string.Empty;
            noticeText.gameObject.SetActive(!string.IsNullOrEmpty(message));
        }

        /// <summary>금화가 모자라다는 걸 지갑 숫자를 흔들어 보인다 (결제 거절 때도 Presenter가 부른다).</summary>
        public void ShakeGold()
        {
            if (!isActiveAndEnabled) return;
            RestoreGold(); // 연달아 눌러도 제자리 · 원래 색에서 다시 흔든다
            shaking = StartCoroutine(GoldCounter.Shake(goldText));
        }

        // 흔들던 중 멈추면(다시 누름 · 창 닫힘) 지갑 숫자를 제자리 · 원래 색으로
        private void RestoreGold()
        {
            if (shaking != null) StopCoroutine(shaking);
            shaking = null;
            goldText.rectTransform.anchoredPosition = goldHome;
            goldText.color = goldColor;
        }

        private void OnDisable() => RestoreGold();

        private void ChangeQuantity(SpiceItemData spice, int delta)
        {
            // [+]를 눌렀는데 금화가 모자라면 더하지 않고 지갑을 흔들어 알린다 (잠긴 단추를 소리 없이 두지 않게)
            if (delta > 0 && Total() + spice.price > data.gold)
            {
                ShowNotice("금화가 모자라요.");
                ShakeGold();
                return;
            }
            cart.TryGetValue(spice.id, out int quantity);
            quantity = Mathf.Clamp(quantity + delta, 0, MaxPerItem);
            if (quantity == 0) cart.Remove(spice.id);
            else cart[spice.id] = quantity;
            RefreshTotals();
        }

        // 합계 · 남는 금화 미리보기와 버튼 잠금을 갱신한다.
        private int Total()
        {
            int total = 0;
            foreach (var spice in data.spices)
                if (cart.TryGetValue(spice.id, out int q)) total += q * spice.price;
            return total;
        }

        private void RefreshTotals()
        {
            int total = Total();

            for (int i = 0; i < rows.Count; i++)
            {
                var spice = data.spices[i];
                cart.TryGetValue(spice.id, out int q);
                // 금화가 모자라도 [+]는 눌리게 두고, 누르면 지갑을 흔든다 (ChangeQuantity). 개수 한도만 잠근다
                rows[i].SetQuantity(q, spice.price, q < MaxPerItem);
            }

            totalText.text = $"금화 {total}개";
            remainText.text = $"결제 후 남는 금화 {data.gold - total}개";
            payButton.interactable = total > 0 && total <= data.gold;
        }
    }
}
