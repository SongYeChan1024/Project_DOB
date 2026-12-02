#if UNITY_EDITOR
// daily-spending-total 명세 (저장 스키마 15): 준비 단계의 시설(화구·화덕·양념 선반·좌석)·시장 구매가 오늘 쓴 금화에 쌓이고,
// 수동 저장을 불러오면 그 값에서 이어 세며, 영업 중 저장도 같은 값으로 돌아온다. 다음 일차는 0에서 시작한다.
// 의사코드: 상점 카드 대신 화면이 부르는 GameManager.TryBuy*·EconomyManager.Buy를 직접 부르고, 저장은 실제 Title → 이어하기 경로로 연다.
//           가격은 기준 에셋에서 읽은 값(다음 화구·화덕·선반·좌석 가격)과 실제로 빠진 금화로 확인한다.
using System.Collections;
using System.Collections.Generic;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using NUnit.Framework;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        [UnityTest]
        public IEnumerator TheDaysSpendingCountsEveryPurchaseSurvivesAPreparationSaveAndResetsNextDay()
        {
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 1000, Garlic(1));
            yield return ContinueToPreparation(2);
            var game = BasementComposition.Current.Game;
            var economy = Object.FindAnyObjectByType<EconomyManager>();
            Assert.That(economy.TodaySpent, Is.EqualTo(0), "하루를 열 때");
            Assert.That(game.TryBuyBurner(), Is.EqualTo(PurchaseResult.MarketClosed), "아침 보고 중");

            yield return ConfirmMorningReport();
            int burner = game.NextBurnerPrice.Value, hearth = game.NextHearthPrice.Value, shelf = game.ShelfPrice.Value;
            Assert.That((game.TryBuyBurner(), game.TryBuyHearth(), game.TryBuyShelf()),
                Is.EqualTo((PurchaseResult.Purchased, PurchaseResult.Purchased, PurchaseResult.Purchased)));
            int beforeMarket = economy.Gold;
            Assert.That(economy.Buy(new Dictionary<string, int> { ["salt"] = 1 }).Result, Is.EqualTo(PurchaseResult.Purchased));
            int spent = burner + hearth + shelf + beforeMarket - economy.Gold;
            Assert.That((economy.TodaySpent, economy.Gold, economy.TodayIncome), Is.EqualTo((spent, 1000 - spent, 0)), "화구·화덕·선반·시장의 합, 수입은 그대로");
            Assert.That(game.TryBuyShelf(), Is.EqualTo(PurchaseResult.NotForSale));
            Assert.That(economy.TodaySpent, Is.EqualTo(spent), "거절은 그대로");
            game.SaveManual();

            yield return ContinueToPreparation(2);
            game = BasementComposition.Current.Game;
            economy = Object.FindAnyObjectByType<EconomyManager>();
            Assert.That((game.Phase, economy.TodaySpent, economy.Gold), Is.EqualTo((DayPhase.Preparation, spent, 1000 - spent)), "준비 단계 저장 왕복");
            int seat = economy.NextSeatPrice.Value;
            Assert.That(game.TryBuySeat(), Is.EqualTo(PurchaseResult.Purchased));
            Assert.That(economy.TodaySpent, Is.EqualTo(spent + seat), "불러온 뒤 더 쓰면 이어 센다");

            yield return OpenDoorAndStartService();
            yield return ServeTheOnlyGuestAndSettle();
            yield return Until(() => ReadyDay(3), "다음 일차");
            economy = Object.FindAnyObjectByType<EconomyManager>();
            Assert.That((economy.TodaySpent, economy.YesterdayIncome > 0), Is.EqualTo((0, true)), "다음 날은 0에서 시작하고 넘기지 않는다");
        }

        [UnityTest]
        public IEnumerator TheDaysSpendingComesBackFromAServiceSave()
        {
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 150, Garlic(1));
            yield return ContinueToPreparation(2);
            var economy = Object.FindAnyObjectByType<EconomyManager>();
            yield return ConfirmMorningReport();
            Assert.That(BasementComposition.Current.Game.TryBuySeat(), Is.EqualTo(PurchaseResult.Purchased));
            int spent = economy.TodaySpent;
            Assert.That(spent, Is.EqualTo(150 - economy.Gold).And.GreaterThan(0));
            yield return OpenDoorAndStartService();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1, "손님 입장");

            BasementComposition.Current.Game.SaveManual();
            int income = economy.TodayIncome;

            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(2) && BasementComposition.Current.Game.Phase == DayPhase.Service && FindScene().Guests.Agents.Count == 1,
                "수동 저장의 영업 진행 복원");
            economy = Object.FindAnyObjectByType<EconomyManager>();
            Assert.That((economy.TodaySpent, economy.TodayIncome), Is.EqualTo((spent, income)), "영업 단계 저장 왕복");
        }
    }
}
#endif
