#if UNITY_EDITOR
// disliked-taste 명세 흐름: 싫어하는 맛이 든 접시의 예상 대금 = 받은 금화, 퇴장 표정 「싫음」, 방문 호감 입맛 점수 +2 유지,
// 수동 저장을 불러온 뒤에도 그 방문의 「싫어하는 맛을 먹었다」가 남는다.
// 의사코드: 명부에 좋아하는 맛 담백·향긋, 싫어하는 맛 고소인 단골 g1을 넣은 2일차 자동 저장으로 이어한다(입소문 0 → 그날 손님은 g1뿐).
//   마늘 구운 빵(고소·담백·향긋) = 좋아하는 맛 둘 + 싫어하는 맛 → 맛 점수 2+2−2 = 2, 대금 반올림(8 × 1.0) + 1 = 9.
//   양념 없는 구운 빵(고소·담백) = 2+1−2 = 1 → 6. 요리 화면 계약(IKitchenOrders)으로 미리보기·조리를 요청하고 실제 서빙으로 확인한다.
//   불러온 뒤에는 끝난 방문의 손님 오브젝트를 다시 두지 않으므로(GuestManager.RestoreProgress) 표정 대신 명단의 기록을 본다.
using System.Collections;
using System.Linq;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using DOB.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        [UnityTest]
        public IEnumerator ADislikedDishLowersThePriceShowsDislikeAndSurvivesAManualSave()
        {
            TestGuestRoster.Use(guests: 1, queue: 1);
            var regular = new GuestRecord("g1", "하루", "인간", "전사", null, 5, false, 2, new[] { "담백", "향긋" }, 1, new[] { "고소" });
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 100, Garlic(2), guests: new[] { regular });
            yield return ContinueToPreparation(2);
            yield return ConfirmMorningReport();
            yield return OpenDoorAndStartService();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "단골 입장");
            var guest = s.Guests.Agents[0];
            string visitId = guest.VisitId;
            Assert.That(s.Guests.Roster.Find(visitId).GuestId, Is.EqualTo("g1"));
            Assert.That(s.Guests.DislikesOf("g1"), Is.EqualTo(new[] { "고소" }), "명부의 싫어하는 맛");
            yield return GreetAndSeat(s, guest, 0);

            Place(s.Player, s.Layout.Kitchen.position);
            yield return Retry(s.Service.TryInteract, "주방 E");
            var orders = UIManager.KitchenOrders;
            var plain = orders.Preview(visitId, BreadFlour(), (string)null, null);
            var garlic = orders.Preview(visitId, BreadFlour(), "garlic", null);
            Assert.That((plain.Taste, plain.Price), Is.EqualTo((1, 6)), "구운 빵: 담백 +1, 고소 −2");
            Assert.That((garlic.Taste, garlic.Price), Is.EqualTo((2, 9)), "마늘 구운 빵: 담백·향긋 +2, 고소 −2, 양념 +1");
            Assert.That(orders.TryStartCooking(visitId, BreadFlour(), "garlic", null), Is.EqualTo(CookStartResult.Started));
            UIManager.CloseKitchen();

            var economy = Object.FindAnyObjectByType<EconomyManager>();
            int goldBefore = economy.Gold;
            yield return Until(() => s.Service.MealGuidance().Contains("접시 들기"), "조리 완료");
            Assert.That(s.Service.TryInteract(), Is.True, "접시 들기");
            Place(s.Player, s.Service.SeatOf(visitId).position);
            Assert.That(s.Service.TryInteract(), Is.True, "서빙");
            Assert.That(economy.Gold - goldBefore, Is.EqualTo(garlic.Price), "예상 대금 = 받은 금화");
            var visit = s.Guests.Roster.Find(visitId);
            Assert.That((visit.TasteScore, visit.AteDisliked), Is.EqualTo(((int?)2, true)), "방문 호감 입맛 +2는 그대로, 싫어하는 맛을 먹음");
            Assert.That(UIManager.GuestMoods.ReactionAt(0), Is.EqualTo(TasteReaction.Dislike), "싫어하는 맛을 먹은 손님은 싫은 표정");

            BasementComposition.Current.Game.SaveManual();
            yield return LoadTitle();
            yield return Click("ContinueButton");
            // 영업을 다시 열면 첫 손님이 먼저 입장하고, 그 뒤 저장된 진행이 덮어쓴다. 끝난 방문으로 돌아올 때까지 기다린다.
            yield return Until(() => ReadyDay(2) && FindScene().Guests.Roster?.Find(visitId)?.End == ServiceVisitEnd.Dispatched, "수동 저장의 영업 진행 복원");
            var restored = FindScene().Guests.Roster.Find(visitId);
            Assert.That((restored.TasteScore, restored.AteDisliked), Is.EqualTo(((int?)2, true)), "불러와도 같은 기록");
        }
    }
}
#endif
