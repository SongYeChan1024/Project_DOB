// =====================================================================
// UpgradeView — 가게 개량 (가게 장부)
// 역할   : 개량 카드들을 보여 주고, [개량]을 누르면 어떤 개량인지 알린다. seatProps를 켜면 같은 카드로 자리 소품(data.seatProps)을 그린다.
//          개량 뒤 다시 그려질 때 단계가 오른 카드는 뒤집히며 「완료」 도장, 지갑은 카운트다운 (시안 21 ②)
// 호출자 : PrepScreensView (Show)
// 호출   : UpgradeCardView, GoldCounter
// 상태   : 없음
// =====================================================================
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DOB.UI
{
    /// <summary>가게 개량 화면.</summary>
    public sealed class UpgradeView : MonoBehaviour
    {
        [SerializeField] private TMP_Text goldText;
        /// <summary>카드 자리 (데이터보다 많으면 남는 카드는 숨김).</summary>
        [SerializeField] private UpgradeCardView[] cards;
        [SerializeField] private Button closeButton;
        /// <summary>개량 뒤 금화가 줄어드는 시간 (초).</summary>
        [SerializeField] private float paySeconds = 0.6f;
        /// <summary>켜면 가게 개량 대신 자리 소품 카드(data.seatProps)를 그린다 (상점 「자리 소품」 탭).</summary>
        [SerializeField] private bool seatProps;

        private PrepViewData data;

        private UpgradeItemData[] Items => data == null ? Array.Empty<UpgradeItemData>() : seatProps ? data.seatProps : data.upgrades;

        /// <summary>[개량]을 눌렀다. 값은 개량 id.</summary>
        public event Action<string> UpgradeRequested;
        public event Action CloseClicked;

        private void Awake()
        {
            for (int i = 0; i < cards.Length; i++)
            {
                int index = i; // 람다가 반복 변수 대신 고정된 번호를 쓰도록 복사
                cards[i].Clicked += () =>
                {
                    if (index < Items.Length)
                        UpgradeRequested?.Invoke(Items[index].id);
                };
            }
            closeButton.onClick.AddListener(() => CloseClicked?.Invoke());
        }

        public void Show(PrepViewData viewData)
        {
            // 개량 뒤 다시 그려질 때: 단계가 오른 카드는 뒤집히며 「완료」 도장, 금화가 줄었으면 지갑 카운트다운 (시안 21 ②)
            var before = new System.Collections.Generic.Dictionary<string, int>();
            foreach (var u in Items) before[u.id] = u.level;
            int paidFrom = data != null && viewData != null && viewData.gold < data.gold ? data.gold : -1;

            data = viewData;
            goldText.text = data.gold.ToString();
            for (int i = 0; i < cards.Length; i++)
            {
                bool has = i < Items.Length;
                cards[i].gameObject.SetActive(has);
                if (!has) continue;
                cards[i].Bind(Items[i]);
                if (before.TryGetValue(Items[i].id, out int level) && Items[i].level > level) cards[i].PlayUpgraded(level);
            }
            if (paidFrom >= 0 && isActiveAndEnabled) StartCoroutine(GoldCounter.PayOut(goldText, paidFrom, data.gold, paySeconds));
        }
    }
}
