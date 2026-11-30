// 스키마 11 기록을 소유하는 Manager의 단위 검증 (이슈 #82 PR 3a).
// 의사코드: 씬 없이 Manager 컴포넌트 하나를 빈 오브젝트에 붙여 하루를 열고, 명세 시나리오의 요청을 직접 넣은 뒤 읽기 값을 확인한다.
using System.Collections.Generic;
using DOB.Manager;
using DOB.Systems;
using NUnit.Framework;
using UnityEngine;

namespace DOB.Tests
{
    public sealed class SaveRecordsManagerTests
    {
        private GameObject host;

        [SetUp]
        public void SetUp() => host = new GameObject("SaveRecordsManagerTest");

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(host);

        // daily-income 명세: 그날 수입은 서빙 대금(Earn)만 센다. 구매는 빼지 않고 불러오기 복원은 수입이 아니다. 어제 번 금화는 없음과 0을 구분한다.
        [Test]
        public void TodayIncomeCountsOnlyServingAndYesterdayIncomeKeepsNoneApartFromZero()
        {
            var economy = host.AddComponent<EconomyManager>();
            economy.MarketOpen = () => true;
            economy.BeginDay(null, null, null);
            Assert.That((economy.TodayIncome, economy.YesterdayIncome), Is.EqualTo((0, (int?)null)), "새 게임 1일차는 어제 번 금화 없음");
            Assert.That(economy.Buy(new Dictionary<string, int> { ["salt"] = 1 }).Result, Is.EqualTo(PurchaseResult.Purchased), "준비 단계에 양념을 산다");
            Assert.That(economy.Spend(1), Is.EqualTo(PurchaseResult.Purchased));
            Assert.That(economy.TodayIncome, Is.EqualTo(0), "구매로 쓴 금화는 빼지 않는다");
            economy.Earn(10);
            economy.Earn(12);
            Assert.That(economy.Earn(-1), Is.False);
            Assert.That(economy.TodayIncome, Is.EqualTo(22), "두 번 서빙한 합");

            int earnedEvents = 0;
            economy.GoldEarned += _ => earnedEvents++;
            Assert.That(economy.Restore(30, null, 10), Is.True);
            Assert.That((economy.TodayIncome, earnedEvents), Is.EqualTo((10, 0)), "불러오기 복원은 수입으로 세지 않고 저장 시점 값에서 잇는다");
            economy.Earn(12);
            Assert.That(economy.TodayIncome, Is.EqualTo(22), "불러와 이어 번 합");
            Assert.That(economy.Restore(30, null, -1), Is.False);

            economy.BeginDay(50, null, null, 22);
            Assert.That((economy.TodayIncome, economy.YesterdayIncome), Is.EqualTo((0, (int?)22)), "다음 날 아침");
            economy.BeginDay(50, null, null, 0);
            Assert.That(economy.YesterdayIncome, Is.EqualTo(0), "서빙 없는 날은 0(없음과 다르다)");
        }
    }
}
