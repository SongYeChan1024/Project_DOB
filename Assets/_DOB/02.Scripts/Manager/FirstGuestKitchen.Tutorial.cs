// FirstGuestKitchen.Tutorial — 0일차 튜토리얼 T05~T09를 실제 주방(OrderBook·KitchenView·식당 상호작용)에 얹는다.
// 호출자: 튜토리얼 총괄(TryGetTutorialGuide 매 프레임), FirstGuestKitchen.CheckCooking(TutorialLocks).
// 호출  : FirstGuestService(연습 모드·첫 방문 id·주방/자리 위치), KitchenPresenter.Active(열린 요리 화면의 강조 대상), KitchenManager(화구 위치).
// 상태  : 없음. 연습 모드와 첫 방문은 FirstGuestService가 소유하고, 주문·재고·금화는 기존 주방·경제가 그대로 소유한다.
// 의사코드:
//   TutorialLocks       — 연습 첫 방문 주문이면, 수첩에서 찾아낸 위험 축마다 보호 칸(미리보기·판정과 같은 Protection)이 모자라면 잠근다.
//                         연습 모드가 아니면 첫 방문 id가 null이라 본영업과 같다.
//   TryGetTutorialGuide — 첫 방문 주문만 단계별로 안내한다. 둘째·셋째 방문, 서빙·취소 뒤에는 false.
//     요리 화면이 열려 있으면(접시를 든 뒤 제외) KitchenPresenter.TutorialTarget이 고른 화면 안 부분과 문구:
//       빈 냄비 → 재료 상자, 레시피 일부 → 재료 상자(남은 재료·개수), 남는 재료 → 그 냄비 칸, 위험 칸 남음 → 결과 카드
//       + 처음 부족한 보호 칸, 조리 가능 → 조리 시작, 조리 중 → 시계, 완성 → 접시 들기
//     화면이 닫혀 있으면: 대기 → 주방 / 조리 중 → 그 화구 / 완성 → 접시 자리 / 들고 있음 → 그 손님 자리
using System.Collections.Generic;
using DOB.Define;
using DOB.Systems;
using UnityEngine;

namespace DOB.Manager
{
    public sealed partial class FirstGuestKitchen
    {
        // 첫 방문만: 수첩에서 찾아낸 축(값 없음은 0)마다 보호 칸이 모자라면 true.
        private bool TutorialLocks(string orderId, RecipeEntry recipe, IReadOnlyList<string> spiceIds)
        {
            if (orderId == null || orderId != service.TutorialFirstVisitId) return false;
            var visit = VisitOf(orderId);
            if (visit == null) return false;
            foreach (string axis in RiskAxes.All)
                if (Protection(orderId, recipe, spiceIds, axis) < (visit.NotebookRisk(axis) ?? 0))
                    return true;
            return false;
        }

        // 결과 카드와 같은 미리보기로 아직 모자란 첫 위험 한 가지만 짚는다.
        internal string TutorialShortfall(string visitId, DishPreview preview)
        {
            var visit = VisitOf(visitId);
            for (int i = 0; visit != null && i < preview.Protections.Count; i++)
            {
                string axis = RiskAxes.All[i];
                int missing = (visit.NotebookRisk(axis) ?? 0) - preview.Protections[i];
                if (missing <= 0) continue;
                foreach (var spice in economy.Rules.Spices)
                    if (economy.SpiceCount(spice.id) > 0 && RiskAxes.AxisOfEffect(spice.effect) == axis)
                        return $"{axis} 보호가 {missing}칸 부족해요. {spice.name}의 {spice.effect} 효과를 비교해 보세요.";
                return $"{axis} 보호가 {missing}칸 부족해요. 레시피에서 이 위험을 막는 효과를 찾아보세요.";
            }
            return "결과 카드에서 손님의 위험과 요리의 보호 칸을 비교해 보세요.";
        }

        /// <summary>연습 첫 방문의 주방·서빙 안내. world는 식당 안 대상, ui는 열린 요리 화면 안 대상(둘 중 하나만 채운다).
        /// 연습 모드가 아니거나 첫 방문이 아니거나 서빙·취소로 끝났으면 false.</summary>
        public bool TryGetTutorialGuide(out Transform world, out RectTransform ui, out string text)
        {
            world = null;
            ui = null;
            text = null;
            string id = service ? service.TutorialFirstVisitId : null;
            var order = id != null && book != null ? book.Find(id) : null;
            if (order == null) return false;
            // 요리 화면이 열려 있으면 월드 대상이 가려지므로, 대기·조리 중·완성 단계는 화면 상태를 아는 Presenter가 화면 안 대상과 문구를 고른다.
            // 서빙·취소 뒤(둘째·셋째 손님 주방)에는 화면 안내를 내지 않는다.
            bool inKitchen = order.State == FirstGuestOrderState.Waiting || order.State == FirstGuestOrderState.Cooking
                || order.State == FirstGuestOrderState.Ready;
            if (ScreenOpen && inKitchen)
            {
                var screen = KitchenPresenter.Active;
                ui = screen ? screen.TutorialTarget(this, out text) : null;
                return ui;
            }
            switch (order.State)
            {
                case FirstGuestOrderState.Waiting:
                    world = service.Kitchen;
                    text = $"{NameOf(id)}의 주문이 들어왔어요. 주방에서 E를 누르면 요리 화면이 열려요.";
                    return world;
                case FirstGuestOrderState.Cooking:
                    world = order.BurnerIndex >= 0 && kitchenManager ? kitchenManager.BurnerAt(order.BurnerIndex, service.Kitchen) : service.Kitchen;
                    text = "요리는 저절로 익어요. 기다리는 동안 손님과 이야기하거나 수첩을 봐도 돼요.";
                    return world;
                case FirstGuestOrderState.Ready:
                    world = order.BurnerIndex >= 0 ? PlateSpotAt(order.BurnerIndex) : service.Kitchen;
                    text = $"다 익었어요. 주방에서 E를 눌러 {NameOf(id)}의 접시를 드세요.";
                    return world;
                case FirstGuestOrderState.Carrying:
                    world = service.SeatOf(id);
                    text = $"접시 주인 {NameOf(id)}의 자리로 가서 E를 눌러 내 주세요. 다른 손님에게는 낼 수 없어요.";
                    return world;
                default:
                    return false;
            }
        }
    }
}
