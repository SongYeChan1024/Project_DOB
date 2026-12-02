using System.Collections.Generic;
using System.Linq;
using DOB.UI;
using UnityEngine;

namespace DOB.Manager
{
    public sealed partial class KitchenPresenter
    {
        private RectTransform tutorialTarget;
        private string tutorialHint;

        // BuildData가 재료·양념·화구 상태를 다시 그렸을 때만 실제 미리보기로 안내를 갱신한다.
        internal RectTransform TutorialTarget(FirstGuestKitchen kitchen, out string text)
        {
            if (!tutorialTarget) tutorialTarget = ChooseTutorialTarget(kitchen, out tutorialHint);
            text = tutorialHint;
            return tutorialTarget;
        }

        private RectTransform ChooseTutorialTarget(FirstGuestKitchen kitchen, out string text)
        {
            text = null;
            if (Real == null || !IsOpen || current < 0) return null;
            var b = burners[current];
            if (b.state == BurnerState.Cooking)
            {
                text = "요리는 저절로 익어요. 화면을 닫고 손님과 이야기해도 돼요.";
                return view.GuideArea(KitchenGuidePart.Timer);
            }
            if (b.state == BurnerState.Done)
            {
                text = "다 익었어요. ‘접시 들기’를 누르세요.";
                return view.GuideArea(KitchenGuidePart.Cook);
            }
            var pot = PotByName(b);
            if (pot.Count == 0)
            {
                text = "냄비가 비었어요. 재료를 눌러 넣고, 조합은 ‘레시피’에서 확인하세요.";
                return view.GuideArea(KitchenGuidePart.Pantry);
            }
            var p = Real.Preview(Real.OrderId, pot, b.spice, null);
            if (p.RecipeId == null)
                return PartialRecipeTarget(b, pot, out text);
            switch (p.Check)
            {
                case CookStartResult.Started:
                    text = b.spice == null
                        ? "찾아낸 위험 칸을 모두 채웠어요. 양념으로 맛과 보호 효과를 바꾸거나, 지금 ‘조리 시작’을 누르세요."
                        : $"이 양념을 넣은 {p.RecipeName} 조합이면 찾아낸 위험을 모두 막아요. ‘조리 시작’을 누르면 양념을 사용해요.";
                    return view.GuideArea(KitchenGuidePart.Cook);
                case CookStartResult.RisksNotCovered:
                    text = kitchen.TutorialShortfall(Real.OrderId, p);
                    return view.GuideArea(KitchenGuidePart.Card);
                default:
                    text = CookLine(p.Check) ?? "재료나 양념을 바꿔 보세요.";
                    return view.GuideArea(KitchenGuidePart.Pantry);
            }
        }

        // 냄비가 어떤 레시피와도 같지 않을 때: 열린 레시피 중 남는 재료가 가장 적고(같으면 모자란 개수가 적은) 것을 목표로 잡는다.
        // 남는 재료가 없으면(그 레시피로 가는 중) 모자란 재료·개수를 알리고 재료 상자를, 남으면 그 재료가 든 마지막 냄비 칸을 가리킨다.
        private RectTransform PartialRecipeTarget(Burner b, Dictionary<string, int> pot, out string text)
        {
            var rules = UIManager.KitchenRules ? UIManager.KitchenRules.Rules : null;
            DOB.Define.RecipeEntry best = default;
            int bestExtra = int.MaxValue, bestMissing = int.MaxValue;
            foreach (string id in Real.UnlockedRecipes)
            {
                if (!rules || !rules.TryGet(id, out var recipe) || recipe.ingredients == null) continue;
                int extra = 0, missing = 0;
                foreach (var kv in pot)
                {
                    int need = recipe.ingredients.Where(i => i.id == kv.Key).Sum(i => i.count);
                    extra += Mathf.Max(0, kv.Value - need);
                }
                foreach (var item in recipe.ingredients)
                    missing += Mathf.Max(0, item.count - (pot.TryGetValue(item.id, out int have) ? have : 0));
                if (extra < bestExtra || (extra == bestExtra && missing < bestMissing))
                {
                    best = recipe;
                    bestExtra = extra;
                    bestMissing = missing;
                }
            }
            if (best.id == null)
            {
                text = "‘레시피’에서 조합을 확인하세요.";
                return view.GuideArea(KitchenGuidePart.Pantry);
            }
            if (bestExtra == 0)
            {
                var left = best.ingredients.Where(i => i.count > (pot.TryGetValue(i.id, out int h) ? h : 0))
                    .Select(i => $"{i.id} {i.count - (pot.TryGetValue(i.id, out int h) ? h : 0)}개");
                text = $"{best.name}에 더 필요한 재료는 {string.Join(", ", left)}예요. 재료 상자에서 눌러 넣으세요.";
                return view.GuideArea(KitchenGuidePart.Pantry);
            }
            // 목표 레시피보다 많이 든 재료가 있는 마지막 냄비 칸. 칸을 누르면 그 재료가 빠진다.
            int slot = -1;
            string extraName = null;
            for (int i = b.pot.Length - 1; i >= 0 && slot < 0; i--)
            {
                if (b.pot[i] == null) continue;
                string name = Name(b.pot[i]);
                int need = best.ingredients.Where(x => x.id == name).Sum(x => x.count);
                if (pot[name] > need) { slot = i; extraName = name; }
            }
            text = $"{best.name} 조합에 남는 재료가 있어요. 표시된 칸을 눌러 {extraName} 하나를 빼세요.";
            return view.GuideArea(KitchenGuidePart.PotSlot, slot);
        }
    }
}
