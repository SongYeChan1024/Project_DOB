// =====================================================================
// RecipeBookView — 수첩의 레시피 면
// 역할   : 왼쪽 쪽에 레시피 목록(한 쪽에 7개), 오른쪽 쪽에 고른 레시피의 재료 · 효과 · 맛 · 기본가를 보여 준다.
//          아래 모서리를 누르면 목록의 앞 · 뒤 쪽으로 넘긴다.
// 호출자 : PrepNotebookView (Show)
// 호출   : RecipeRowView, EffectChipView
// 상태   : 지금 목록 쪽 번호, 고른 레시피 번호.
//
// 의사코드
// [보이기]  첫 쪽, 첫 번째 열린 레시피를 고른 상태로 시작
// [목록]    열린 레시피는 누를 수 있고, 안 열린 레시피는 ??? (누를 수 없음)
//           플레이 중 알아낸 레시피(learned) 중 아직 안 열어 본 것에 「신규」 딱지. 자세히 보면 뗀다 (이번 실행 동안 기억)
// [자세히]  재료(기본 재료만이면 '∞ 무제한'), 효과 칩, 맛, 기본가
// [쪽]      첫 쪽이면 앞 모서리, 마지막 쪽이면 뒤 모서리를 숨긴다. 모서리를 누르면 PageFlip 종이가 넘어가며 쪽을 바꾼다
// =====================================================================
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DOB.UI
{
    /// <summary>레시피 책 화면.</summary>
    public sealed class RecipeBookView : MonoBehaviour
    {
        private const int RowsPerPage = 7;

        /// <summary>금화 (수첩 안에서는 비워 둠).</summary>
        [SerializeField] private TMP_Text goldText;

        [Header("왼쪽 쪽: 목록"), SerializeField] private RectTransform rowList;
        [SerializeField] private RecipeRowView rowTemplate;
        /// <summary>열린 수 / 전체 (예: 4 / 22).</summary>
        [SerializeField] private TMP_Text countText;
        [SerializeField] private Button prevPageButton;
        [SerializeField] private Button nextPageButton;
        /// <summary>목록 쪽을 넘길 때 종이가 넘어가는 연출 (수첩과 같은 것). 비어 있으면 바로 바뀐다.</summary>
        [SerializeField] private PageFlip flip;

        [Header("오른쪽 쪽: 자세히"), SerializeField] private GameObject detailRoot;
        /// <summary>요리 그림 (오른쪽 쪽 위). 그림이 없으면 숨긴다.</summary>
        [SerializeField] private Image detailPicture;
        [SerializeField] private TMP_Text detailName;
        [SerializeField] private TMP_Text detailSub;
        [SerializeField] private TMP_Text ingredientsText;
        [SerializeField] private TMP_Text unlimitedText;
        [SerializeField] private RectTransform effectList;
        [SerializeField] private EffectChipView chipTemplate;
        [SerializeField] private TMP_Text flavorText;

        /// <summary>닫기 (수첩 안에서는 수첩의 닫기를 쓰므로 비워 둠).</summary>
        [SerializeField] private Button closeButton;

        private readonly List<RecipeRowView> rows = new List<RecipeRowView>();
        private readonly List<GameObject> chips = new List<GameObject>();
        private PrepViewData data;
        private int page;
        private int selected;

        // shortcut: 열어 본 레시피는 이번 실행 동안만 기억한다 (다시 켜면 알아낸 레시피에 「신규」가 다시 붙음), 저장이 필요해지면 저장 계약에 넣는다
        private static readonly HashSet<string> seenRecipes = new HashSet<string>();

        private static bool IsNew(RecipeItemData recipe) =>
            recipe.unlocked && recipe.learned && !string.IsNullOrEmpty(recipe.id) && !seenRecipes.Contains(recipe.id);

        public event Action CloseClicked;

        private void Awake()
        {
            rowTemplate.gameObject.SetActive(false);
            chipTemplate.gameObject.SetActive(false);
            prevPageButton.onClick.AddListener(() => Turn(page - 1));
            nextPageButton.onClick.AddListener(() => Turn(page + 1));
            if (closeButton) closeButton.onClick.AddListener(() => CloseClicked?.Invoke());
        }

        public void Show(PrepViewData viewData)
        {
            data = viewData;
            if (goldText) goldText.text = data.gold.ToString();

            int opened = 0;
            foreach (var r in data.recipes) if (r.unlocked) opened++;
            countText.text = $"{Mathf.Max(data.recipeTotal, data.recipes.Length)}개 중 {opened}개 알아냄";

            selected = Array.FindIndex(data.recipes, r => r.unlocked);
            ShowPage(0);
            ShowDetail(selected);
        }

        // 모서리를 눌렀을 때: 종이가 넘어가며 목록 쪽을 바꾼다 (연출이 없으면 바로)
        private void Turn(int index)
        {
            if (flip) flip.Play(index > page, () => ShowPage(index));
            else ShowPage(index);
        }

        // 목록의 몇 번째 쪽(0부터)을 보여 준다.
        private void ShowPage(int index)
        {
            int pageCount = Mathf.Max(1, Mathf.CeilToInt(data.recipes.Length / (float)RowsPerPage));
            page = Mathf.Clamp(index, 0, pageCount - 1);
            prevPageButton.gameObject.SetActive(page > 0);
            nextPageButton.gameObject.SetActive(page < pageCount - 1);

            foreach (var row in rows) { row.gameObject.SetActive(false); Destroy(row.gameObject); }
            rows.Clear();

            int start = page * RowsPerPage;
            for (int i = start; i < Mathf.Min(start + RowsPerPage, data.recipes.Length); i++)
            {
                int recipeIndex = i; // 람다가 반복 변수 대신 고정된 번호를 쓰도록 복사
                var row = Instantiate(rowTemplate, rowList);
                row.gameObject.SetActive(true);
                row.Bind(data.recipes[i]);
                row.SetSelected(i == selected);
                row.SetNew(IsNew(data.recipes[i]));
                row.Clicked += () => ShowDetail(recipeIndex);
                rows.Add(row);
            }
        }

        // 오른쪽 쪽에 레시피 하나를 자세히 보여 준다.
        private void ShowDetail(int index)
        {
            selected = index;
            int start = page * RowsPerPage;
            for (int i = 0; i < rows.Count; i++)
                rows[i].SetSelected(start + i == selected);

            bool valid = index >= 0 && index < data.recipes.Length && data.recipes[index].unlocked;
            detailRoot.SetActive(valid);
            if (!valid) return;

            var recipe = data.recipes[index];
            // 열어 본 레시피는 「신규」를 뗀다
            if (!string.IsNullOrEmpty(recipe.id) && seenRecipes.Add(recipe.id) && index - start >= 0 && index - start < rows.Count)
                rows[index - start].SetNew(false);
            detailName.text = recipe.name;
            if (detailPicture)
            {
                detailPicture.sprite = recipe.picture;
                detailPicture.gameObject.SetActive(recipe.picture);
            }
            detailSub.text = $"기본 금화 {recipe.basePrice}개";
            ingredientsText.text = recipe.ingredients;
            unlimitedText.gameObject.SetActive(recipe.basicOnly);
            flavorText.text = recipe.flavor;

            foreach (var chip in chips) { chip.SetActive(false); Destroy(chip); }
            chips.Clear();
            foreach (var effect in recipe.effects)
            {
                var chip = Instantiate(chipTemplate, effectList);
                chip.gameObject.SetActive(true);
                chip.Set(effect.name, effect.value);
                chips.Add(chip.gameObject);
            }
        }
    }
}
