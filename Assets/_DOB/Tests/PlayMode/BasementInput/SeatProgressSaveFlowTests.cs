#if UNITY_EDITOR
// seat-progress-save 명세 (#95 좌석 저장 버그, 저장 스키마 13): 수동 저장의 일차 시작 칸에는 일차를 연 때의 좌석·소품만, 진행에는 누른 시점의 좌석·소품을 쓴다.
// 불러오면 금화를 다시 내지 않고 진행의 좌석·소품으로 되살려 식당을 맞추며, 그 하루의 진행 없는 저장(데모 완료 슬롯)도 일차 시작 금화와 사기 전 좌석을 함께 쓴다.
// 의사코드: 상점 카드 대신 화면이 부르는 GameManager.TryBuySeat·TryBuyProp을 직접 부르고, 저장은 실제 Title → 이어하기 경로로 연다.
//           값은 SO_SeatUpgrades(시작 3석, 4번 30금, 💡 소품 40금)를 따른다. 스키마 12 파일은 저장한 JSON에서 진행의 새 칸을 지우고 번호를 12로 바꿔 만든다.
using System.Collections;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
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
        // 재현(작업 1.4): 좌석을 산 수동 저장을 불러온 하루를 데모 엔딩까지 하면, 데모 완료 슬롯에 구매 전 금화와 산 좌석이 함께 들어가 좌석을 공짜로 가졌다.
        [UnityTest]
        public IEnumerator TheDemoCompleteSlotOfALoadedManualSaveHoldsTheSeatsFromBeforeThePurchase()
        {
            TestGuestRoster.UseDemoEnding(1);
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 150, Garlic(1));
            yield return ContinueToPreparation(2);
            var game = BasementComposition.Current.Game;
            yield return ConfirmMorningReport();
            Assert.That((game.TryBuySeat(), game.TryBuyProp("Curtain")), Is.EqualTo((PurchaseResult.Purchased, PurchaseResult.Purchased)));
            game.SaveManual();

            yield return ContinueToPreparation(2);
            Assert.That(Object.FindAnyObjectByType<EconomyManager>().OwnedSeats, Is.EqualTo(4), "불러온 하루에도 산 좌석");
            yield return OpenDoorAndStartService();
            yield return ServeTheOnlyGuestAndSettle();
            yield return Until(() => BasementComposition.Current.Game.Phase == DayPhase.DemoEnding, "데모 엔딩");

            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.DemoComplete, out var demo), Is.True);
            Assert.That((demo.Day, demo.Gold, demo.Seats), Is.EqualTo((2, 150, (int?)3)), "일차 시작 금화와 사기 전 좌석");
            Assert.That(demo.Props, Is.Empty, "사기 전 소품");
        }

        // 준비 단계 저장 왕복: 파일의 일차 시작 칸은 구매 전, 진행은 산 뒤다. 불러오면 좌석·소품·금화·식당 외형이 저장한 때와 같고,
        // 그날을 마감한 다음 일차에도 산 좌석·소품이 남고 대금은 한 번만 빠진다.
        [UnityTest]
        public IEnumerator APreparationManualSaveKeepsBoughtSeatsInItsProgressAndPaysOnceIntoTheNextDay()
        {
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 150, Garlic(1));
            yield return ContinueToPreparation(2);
            var game = BasementComposition.Current.Game;
            yield return ConfirmMorningReport();
            Assert.That((game.TryBuySeat(), game.TryBuyProp("Stove")), Is.EqualTo((PurchaseResult.Purchased, PurchaseResult.Purchased)));
            game.SaveManual();
            var saves = new FirstServiceSaveStore(directory);
            Assert.That(saves.TryLoad(FirstServiceSaveSlot.Manual, out var manual), Is.True);
            Assert.That((manual.Gold, manual.Seats, manual.Progress.Gold, manual.Progress.Seats), Is.EqualTo((150, (int?)3, 80, (int?)4)),
                "일차 시작 칸은 구매 전, 진행은 산 뒤");
            Assert.That(manual.Props, Is.Empty);
            Assert.That(manual.Progress.Props, Is.EqualTo(new[] { "Stove" }));

            yield return ContinueToPreparation(2);
            var economy = Object.FindAnyObjectByType<EconomyManager>();
            var layout = Object.FindAnyObjectByType<RestaurantLayout>();
            Assert.That((BasementComposition.Current.Game.Phase, economy.Gold, economy.OwnedSeats, layout.SeatCount, economy.NextSeatPrice),
                Is.EqualTo((DayPhase.Preparation, 80, 4, 4, (int?)70)), "수동 저장 왕복, 다음은 5번 좌석");
            Assert.That(economy.OwnedProps, Is.EqualTo(new[] { "Stove" }));
            Assert.That(!FurnitureShown(4) && PropsShown(4).SequenceEqual(new[] { "Stove" }), Is.True, "난로 업그레이드 자리가 보인다");

            yield return OpenDoorAndStartService();
            yield return ServeTheOnlyGuestAndSettle();
            yield return Until(() => ReadyDay(3), "다음 일차");
            Assert.That(saves.TryLoad(FirstServiceSaveSlot.Auto, out var next), Is.True);
            Assert.That(next.YesterdayIncome, Is.GreaterThan(0));
            Assert.That((next.Day, next.Seats, next.Gold), Is.EqualTo((3, (int?)4, 80 + next.YesterdayIncome.Value)), "산 좌석 유지, 대금은 한 번만");
            Assert.That(next.Props, Is.EqualTo(new[] { "Stove" }));
            economy = Object.FindAnyObjectByType<EconomyManager>();
            Assert.That((economy.Gold, economy.OwnedSeats), Is.EqualTo((next.Gold, 4)));
        }

        // 산 4번 자리에 앉아 조리를 기다리는 손님을 영업 중에 저장하고 불러오면 같은 자리·주문·대기 시간으로 이어진다.
        // 좌석을 되살린 뒤(ResumePhase) 착석을 되살려야(ResumeService) 4번 자리가 열려 있다.
        [UnityTest]
        public IEnumerator AGuestAtTheBoughtFourthSeatResumesThereAfterAServiceSave()
        {
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 150, Garlic(1));
            yield return ContinueToPreparation(2);
            yield return ConfirmMorningReport();
            Assert.That(BasementComposition.Current.Game.TryBuySeat(), Is.EqualTo(PurchaseResult.Purchased));
            yield return OpenDoorAndStartService();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "손님 입장");
            string visitId = s.Guests.Agents[0].VisitId;
            yield return GreetAndSeat(s, s.Guests.Agents[0], 3);
            yield return StartCooking(s);

            // 같은 프레임에서 저장하고 값을 적어 둔다(시계가 흐르기 전).
            BasementComposition.Current.Game.SaveManual();
            float remaining = s.Kitchen.Orders.Single(o => o.VisitId == visitId).RemainingSeconds;
            float backWait = s.Guests.Roster.Find(visitId).BackWaitSeconds;
            int gold = s.Kitchen.Gold;

            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(2) && FindScene().Kitchen.Orders.Count > 0, "수동 저장의 영업 진행 복원");
            s = FindScene();
            var seated = s.Guests.Find(visitId);
            Assert.That((seated.Move, seated.SeatIndex, s.Layout.SeatCount), Is.EqualTo((GuestAgent.Movement.Seated, 3, 4)), "산 4번 자리 그대로");
            var order = s.Kitchen.Orders.Single(o => o.VisitId == visitId);
            Assert.That(order.State, Is.EqualTo(FirstGuestOrderState.Cooking));
            Assert.That(order.RemainingSeconds, Is.LessThanOrEqualTo(remaining).And.GreaterThan(remaining - 1f), "조리 남은 시간 이어짐");
            Assert.That(s.Guests.Roster.Find(visitId).BackWaitSeconds, Is.GreaterThanOrEqualTo(backWait).And.LessThan(backWait + 1f), "대기 시간 이어짐");
            Assert.That(s.Kitchen.Gold, Is.EqualTo(gold), "불러와도 좌석 대금을 다시 내지 않는다");
        }

        // 좌석 구매 뒤 만든 스키마 12 수동 저장은 지금처럼 일차 시작 칸의 좌석으로 열리고 파일은 바뀌지 않는다(알려진 한계: 보정하지 않음).
        [UnityTest]
        public IEnumerator ASchemaTwelveManualSaveOpensWithItsSnapshotSeatsAsBefore()
        {
            var store = new FirstServiceSaveStore(directory);
            store.SavePreparation(FirstServiceSaveSlot.Auto, 2, 150, Garlic(1));
            store.SavePreparation(FirstServiceSaveSlot.Manual, 2, 150, Garlic(1), progress: new DayProgress(DayPhase.Preparation, null, 80, Garlic(1)),
                seats: 4, props: new[] { "Stove" });
            string path = Path.Combine(directory, "manual.json");
            string schemaTwelve = Regex.Replace(File.ReadAllText(path), ",?\"(seats|props)\":null", "").Replace("{,", "{")
                .Replace("\"schemaVersion\":" + FirstServiceSaveData.CurrentSchemaVersion, "\"schemaVersion\":12");
            Assert.That(schemaTwelve, Does.Contain("\"schemaVersion\":12").And.Not.Contain("\"seats\":null"));
            File.WriteAllText(path, schemaTwelve);
            File.Delete(path + ".bak");
            byte[] before = File.ReadAllBytes(path);

            yield return ContinueToPreparation(2);
            var economy = Object.FindAnyObjectByType<EconomyManager>();
            Assert.That((BasementComposition.Current.Game.Phase, economy.Gold, economy.OwnedSeats, Object.FindAnyObjectByType<RestaurantLayout>().SeatCount),
                Is.EqualTo((DayPhase.Preparation, 80, 4, 4)));
            Assert.That(economy.OwnedProps, Is.EqualTo(new[] { "Stove" }));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(before), "읽기만 한 옛 파일은 바뀌지 않는다");
        }
    }
}
#endif
