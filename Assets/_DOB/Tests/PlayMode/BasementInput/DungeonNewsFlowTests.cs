#if UNITY_EDITOR
// 실제 준비 화면에서 소식을 표시하고 저장한 뒤 같은 일차를 다시 연다. 옛 저장은 열람 전으로 읽는다.
// 착석 뒤 다른 손님에게서 배운 층 기본 위험이 이미 만든 방문과 그 주문의 주방 조회 양쪽에 반영되는지 확인한다.
using System.Collections;
using System.IO;
using System.Linq;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using DOB.UI;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        [UnityTest]
        public IEnumerator OpeningTheMarketTabRecordsNewsAndRestoresItInPreparation()
        {
            GuestManager.NoFloorEventOverride = false;
            int seed = FloorEventManagerTests.SeedWhere(1, e => e != null);
            var saves = new FirstServiceSaveStore(directory);
            saves.SavePreparation(FirstServiceSaveSlot.Auto, 2, 50, Garlic(1), daySeed: seed);
            yield return ContinueToMorning(2);
            yield return ConfirmMorningReport();
            var guests = FindScene().Guests;
            Assert.That(UIManager.OpenPrepScreen(PrepScreen.Upgrade), Is.True);
            Assert.That(guests.HasReadDungeonNews, Is.False, "개량 화면도 소식 데이터를 받지만 표시하지 않는다");
            yield return Click("MarketTab");
            Assert.That(guests.HasReadDungeonNews, Is.True);
            BasementComposition.Current.Game.SaveManual();
            Assert.That(saves.TryLoad(FirstServiceSaveSlot.Manual, out var manual), Is.True);
            Assert.That(manual.Progress.ReadDungeonNews, Is.True);
            yield return ContinueToPreparation(2);
            Assert.That(BasementComposition.Current.Game.Phase, Is.EqualTo(DayPhase.Preparation));
            Assert.That(FindScene().Guests.HasReadDungeonNews, Is.True, "복원 뒤에 시장을 다시 열 필요가 없다");
        }

        [UnityTest]
        public IEnumerator ASeatedGuestUsesNewFloorKnowledgeInTheKitchen()
        {
            TestGuestRoster.Use(guests: 2);
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 50, Garlic(1), wordOfMouthBonus: 2, daySeed: 123);
            yield return ContinueToService(2);
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 2 && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued), "두 손님 입장");
            var seated = s.Guests.Agents[0];
            yield return GreetAndSeat(s, seated, 0);
            var orders = UIManager.KitchenOrders;
            Assert.That(orders.OrderId, Is.EqualTo(seated.VisitId));
            Assert.That(orders.KnownRisk("체력"), Is.Null);
            // 두 번째 손님의 응대에서 찾은 단서를 응대 화면과 같은 보관소에 전달한다.
            var found = FloorKnowledgeTestClue(s.Guests.Agents[1].Visit.GuestId);
            Assert.That(UIManager.Relationship.RecordClue(found), Is.True);
            Assert.That(seated.Visit.NotebookRisk("체력"), Is.EqualTo(1));
            Assert.That(orders.KnownRisk("체력"), Is.EqualTo(1));
            Assert.That(orders.KnownRisk("독"), Is.Null, "같은 층의 미발견 축은 여전히 숨는다");
        }

        [UnityTest]
        public IEnumerator SchemaSixteenKeepsKnownCausesButStartsWithUnreadDungeonNews()
        {
            GuestManager.NoFloorEventOverride = false;
            int seed = FloorEventManagerTests.SeedWhere(1, e => e?.Axis == "독");
            var saves = new FirstServiceSaveStore(directory);
            saves.SavePreparation(FirstServiceSaveSlot.Manual, 2, 50, Garlic(1), wordOfMouthBonus: 1, daySeed: seed,
                progress: new DayProgress(DayPhase.Service, null, 45, Garlic(1),
                    new RosterProgress(1f, false, null), clues: new[] { FloorKnowledgeTestClue("지난 손님") }));
            // 첫 입장까지 시간이 남아 있던 옛 영업 저장을 재현한다.
            UnityEngine.JsonUtility.FromJsonOverwrite("{\"firstArrivalSeconds\":1}", GuestManager.SettingsOverride);
            var path = Path.Combine(directory, "manual.json");
            string current = File.ReadAllText(path);
            Assert.That(current, Does.Not.Contain("readDungeonNews"));
            string old = current.Replace("\"schemaVersion\":" + FirstServiceSaveData.CurrentSchemaVersion, "\"schemaVersion\":16");
            Assert.That(old, Does.Contain("\"schemaVersion\":16"));
            File.WriteAllText(path, old);
            yield return ContinueToPreparation(2);
            var guests = FindScene().Guests;
            yield return Until(() => guests.Agents.Count == 1, "옛 영업 저장에서 다음 손님 입장");
            Assert.That(guests.HasReadDungeonNews, Is.False);
            Assert.That(guests.Agents[0].Visit.NotebookRisk("독"), Is.Null);
            Assert.That(guests.Agents[0].Visit.NotebookRisk("체력"), Is.EqualTo(1), "옛 단서는 원인 ID로 복원한다");
        }

        private static ClueRecord FloorKnowledgeTestClue(string guestId) => new ClueRecord(guestId, "인간", "전사", "1층 슬라임 숲",
            "floor.1.stamina/Dialogue/길도 멀고", "길도 멀고", "체력", 1, "floor.1.stamina", (int)ClueSource.Line, (int)ClueRecordTarget.Floor);
    }
}
#endif
