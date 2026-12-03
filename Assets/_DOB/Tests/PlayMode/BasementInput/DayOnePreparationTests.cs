#if UNITY_EDITOR
// 하루 영업 순서(Docs/기획/04-핵심플레이/02-하루영업순서.md): 본영업 1일차는 귀환 보고 없이 영업 준비(시장)부터 시작한다.
// 시장은 사지 않고 닫아도 문을 열 수 있고, 문을 열기 전에는 손님이 없으며, 연 뒤에 손님이 들어온다.
// 준비·영업 중 수동 저장과 옛 1일차 저장(자동 저장·영업 진행)은 이어하기에서 같은 단계로 돌아오고 손님이 두 번 들어오지 않는다.
// 첫 영업 배너는 연습 끝 도장 뒤에만 뜨고(DayZeroUsesTheRealRestaurantThroughTheReportAndLoadsDayOne), 1일차 이어하기에는 뜨지 않는다.
// 2일차 순서는 NewGameServesTheGeneratedGuestAndOpensTheAutosavedSecondDay, 데모 완료 슬롯 다시 하기(영업 직행)는
// TheDemoEndingKeepsTheDayStartAndReplayingItOverwritesNoSlot이 본다.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using DOB.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        [UnityTest]
        public IEnumerator DayOneOpensAtTheMarketAndGuestsComeOnlyAfterTheDoorOpensWithoutBuying()
        {
            var played = new List<SoundCue>();
            SoundManager.Played += played.Add;
            try
            {
                BasementComposition.OpenSaves().MarkTutorialSeen();
                yield return LoadTitle();
                yield return Click("NewGameButton");
                yield return Until(() => ReadyDay(1), "새 게임 1일차");
                AssertCheckpoint("autosave", 1, 50, 2);
                yield return AssertDayOnePreparationWithoutGuests("새 게임");

                // 시장을 열어 보기만 하고 닫는다. 사지 않아도 문을 열 수 있다.
                Assert.That(UIManager.OpenPrepScreen(PrepScreen.Market), Is.True, "1일차 준비에서 시장이 열린다");
                yield return null;
                UIManager.ClosePrepScreen();
                yield return null;
                var economy = Object.FindAnyObjectByType<EconomyManager>();
                Assert.That((economy.Gold, economy.TodaySpent), Is.EqualTo((50, 0)));
                Assert.That(played.Count(c => c == SoundCue.GuestEntered), Is.Zero, "문을 열기 전 입장음 없음");

                yield return OpenDoorAndStartService();
                var s = FindScene();
                yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "문을 연 뒤 손님 입장");
                yield return new WaitForSeconds(1f);
                Assert.That((s.Guests.Roster.Entered, s.Guests.Agents.Count, played.Count(c => c == SoundCue.GuestEntered)), Is.EqualTo((1, 1, 1)),
                    "한 손님이 한 번 들어온다");
            }
            finally
            {
                SoundManager.Played -= played.Add;
            }
        }

        [UnityTest]
        public IEnumerator ADayOnePreparationSaveKeepsAMarketPurchaseAndContinuesBeforeTheDoorOpens()
        {
            BasementComposition.OpenSaves().MarkTutorialSeen();
            yield return LoadTitle();
            yield return Click("NewGameButton");
            yield return Until(() => ReadyDay(1), "새 게임 1일차");
            var economy = Object.FindAnyObjectByType<EconomyManager>();
            int stock = SpiceTotal(economy);

            // 실제 시장 화면: 첫 줄의 + 를 누르고 결제를 누른다(포인터 레이캐스트 최상단일 때만).
            Assert.That(UIManager.OpenPrepScreen(PrepScreen.Market), Is.True, "1일차 준비에서 시장이 열린다");
            yield return Click(() => Object.FindAnyObjectByType<MarketView>()?.GetComponentsInChildren<Button>()
                .FirstOrDefault(b => b.name == "Plus" && b.IsInteractable()), "시장 첫 양념 +");
            yield return Click("PayButton");
            yield return Until(() => economy.TodaySpent > 0, "결제");
            int gold = economy.Gold, spent = economy.TodaySpent;
            Assert.That((spent, SpiceTotal(economy)), Is.EqualTo((50 - gold, stock + 1)), "산 양념 하나만큼 금화가 빠지고 재고가 는다");
            Assert.That(BasementComposition.Current.Game.Phase, Is.EqualTo(DayPhase.Preparation), "사도 문을 열기 전까지 준비");
            UIManager.ClosePrepScreen();
            var spices = economy.Spices.All().Select(m => (m.Id, m.Count)).ToArray();

            BasementComposition.Current.Game.SaveManual();
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Manual, out var manual), Is.True);
            Assert.That((manual.Day, manual.Progress?.Phase), Is.EqualTo((1, (DayPhase?)DayPhase.Preparation)), "문을 열기 전 저장은 준비 단계");

            yield return ContinueWithoutFirstServiceBanner(() => ReadyDay(1), "준비 단계 저장 이어하기");
            economy = Object.FindAnyObjectByType<EconomyManager>();
            Assert.That((economy.Gold, economy.TodaySpent), Is.EqualTo((gold, spent)), "금화·오늘 쓴 금화 그대로");
            CollectionAssert.AreEquivalent(spices, economy.Spices.All().Select(m => (m.Id, m.Count)), "산 양념 그대로");
            yield return AssertDayOnePreparationWithoutGuests("준비 저장 이어하기");
            Assert.That(ShowsFirstService(), Is.False, "이어하기에는 첫 영업 배너가 없다");
            yield return OpenDoorAndStartService();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1, "문을 연 뒤 손님 입장");
            Assert.That(s.Guests.Roster.Entered, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator ADayOneServiceSaveContinuesInServiceWithoutASecondEntry()
        {
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "손님 줄 섬");
            string visitId = s.Guests.Agents[0].VisitId;
            BasementComposition.Current.Game.SaveManual();
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Manual, out var manual), Is.True);
            Assert.That(manual.Progress?.Phase, Is.EqualTo((DayPhase?)DayPhase.Service), "문을 연 뒤 저장은 영업 진행");

            yield return LoadTitle();
            bool banner = false;
            yield return ContinueWithoutReplayingCues(() => (banner |= ShowsFirstService()) | (ReadyDay(1) && FindScene().Guests.Find(visitId)),
                "영업 저장 이어하기", SoundCue.GuestEntered);
            s = FindScene();
            Assert.That(BasementComposition.Current.Game.Phase, Is.EqualTo(DayPhase.Service), "영업 저장은 준비로 되돌아가지 않는다");
            yield return new WaitForSeconds(1.5f);
            Assert.That(banner || ShowsFirstService(), Is.False, "이어하기에는 첫 영업 배너가 없다");
            Assert.That((s.Guests.Roster.Entered, s.Guests.Agents.Count), Is.EqualTo((1, 1)), "저장된 손님만 있고 다시 들어오지 않는다");
            Assert.That(s.Guests.Agents[0].VisitId, Is.EqualTo(visitId));
        }

        [UnityTest]
        public IEnumerator AnOldDayOneAutosaveOpensAtPreparation()
        {
            BasementComposition.OpenSaves().MarkTutorialSeen();
            SeedAutosave(1, 50, 2);
            yield return ContinueWithoutFirstServiceBanner(() => ReadyDay(1), "옛 1일차 자동 저장");
            yield return AssertDayOnePreparationWithoutGuests("옛 1일차 자동 저장");
            Assert.That(ShowsFirstService(), Is.False, "이어하기에는 첫 영업 배너가 없다");
            yield return OpenDoorAndStartService();
            yield return Until(() => FindScene().Guests.Agents.Count == 1, "문을 연 뒤 손님 입장");
        }

        [UnityTest]
        public IEnumerator AnOldDayOneServiceSaveBeforeTheFirstArrivalStillResumesTheService()
        {
            // 1일차가 영업부터 열리던 때, 첫 입장 대기 안에 누른 수동 저장. 손으로 명단을 짓지 않고 실제 게임이 만든 저장을 스키마 17로 되돌린다.
            // 테스트 명단의 첫 입장 0초로는 첫 손님 전에 저장할 수 없으므로 대기를 10초로 둔다.
            JsonUtility.FromJsonOverwrite("{\"firstArrivalSeconds\":10}", GuestManager.SettingsOverride);
            yield return StartFromTitle();
            var guests = FindScene().Guests;
            yield return Until(() => guests.Roster != null, "문이 열린 뒤 첫 갱신에서 영업 명단 생성");
            Assert.That((guests.Roster.Entered, guests.Agents.Count), Is.EqualTo((0, 0)), "첫 손님 입장 전");
            BasementComposition.Current.Game.SaveManual();
            DowngradeManualSaveToSchemaSeventeen();
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Manual, out var old), Is.True, "스키마 17 영업 저장으로 읽힌다");
            Assert.That((old.Progress.Phase, old.Progress.OpeningService, old.Progress.Roster != null), Is.EqualTo((DayPhase.Service, false, true)));

            yield return ContinueWithoutFirstServiceBanner(() => ReadyDay(1) && FindScene().Guests.Roster != null, "옛 1일차 첫 손님 전 영업 저장 이어하기");
            Assert.That(BasementComposition.Current.Game.Phase, Is.EqualTo(DayPhase.Service), "준비로 되돌리거나 문을 다시 열게 하지 않는다");
            Assert.That(FindScene().Guests.Roster.Entered, Is.Zero, "불러온 직후에는 아직 입장 전");
            yield return Until(() => FindScene().Guests.Agents.Count == 1, "남은 첫 입장 대기 뒤 손님 입장");
            yield return new WaitForSeconds(1f);
            Assert.That(ShowsFirstService(), Is.False, "이어하기에는 첫 영업 배너가 없다");
            Assert.That(FindScene().Guests.Roster.Entered, Is.EqualTo(1), "한 번만 들어온다");
        }

        [UnityTest]
        public IEnumerator AnOldDayOneServiceSaveWithAQueuedGuestResumesThatGuestOnce()
        {
            // 실제 게임이 만든 1일차 영업 저장(입구에 선 손님 1명)을 스키마 17 형식으로 되돌려 옛 저장을 만든다.
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "손님 줄 섬");
            string visitId = s.Guests.Agents[0].VisitId;
            BasementComposition.Current.Game.SaveManual();
            DowngradeManualSaveToSchemaSeventeen();
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Manual, out var old), Is.True, "스키마 17 영업 저장으로 읽힌다");
            Assert.That((old.Progress.Phase, old.Progress.Roster.Visits.Count), Is.EqualTo((DayPhase.Service, 1)));

            yield return ContinueWithoutFirstServiceBanner(() => ReadyDay(1) && FindScene().Guests.Find(visitId), "옛 1일차 영업 저장에서 같은 손님 복원");
            s = FindScene();
            Assert.That(BasementComposition.Current.Game.Phase, Is.EqualTo(DayPhase.Service));
            yield return new WaitForSeconds(1.5f);
            Assert.That(ShowsFirstService(), Is.False, "이어하기에는 첫 영업 배너가 없다");
            Assert.That((s.Guests.Roster.Entered, s.Guests.Agents.Count, s.Guests.Agents[0].VisitId), Is.EqualTo((1, 1, visitId)), "다시 들어오지 않는다");
        }

        // 스키마 18(엔딩날 마감 진행)·방문별 발견 키가 생기기 전 형식으로 수동 저장을 되돌린다.
        private void DowngradeManualSaveToSchemaSeventeen()
        {
            var path = Path.Combine(directory, "manual.json");
            string current = File.ReadAllText(path);
            string old = System.Text.RegularExpressions.Regex.Replace(current, @",""discoveredKeys"":\[[^\]]*\]|""discoveredKeys"":\[[^\]]*\],?", "")
                .Replace("\"schemaVersion\":" + FirstServiceSaveData.CurrentSchemaVersion, "\"schemaVersion\":17");
            Assert.That(old, Does.Contain("\"schemaVersion\":17").And.Not.Contain("discoveredKeys"));
            File.WriteAllText(path, old);
        }

        // Title → 이어하기. 불러오는 내내 매 프레임 첫 영업 배너가 뜨지 않는지 본다(첫 영업 배너는 연습 끝 도장 뒤에만).
        private IEnumerator ContinueWithoutFirstServiceBanner(System.Func<bool> ready, string step)
        {
            bool banner = false;
            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => (banner |= ShowsFirstService()) | ready(), step);
            Assert.That(banner, Is.False, step + ": 이어하기에는 첫 영업 배너가 없다");
        }

        private static int SpiceTotal(EconomyManager economy) => economy.Spices.All().Sum(m => m.Count);

        // 화면 문구로만 찾는다(표시 방식·오브젝트 이름은 구현에 맡긴다).
        private static bool ShowsFirstService() =>
            Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Any(t => t.isActiveAndEnabled && t.text != null && t.text.Contains("첫 영업")) ||
            Object.FindObjectsByType<UnityEngine.UI.Text>(FindObjectsSortMode.None).Any(t => t.isActiveAndEnabled && t.text != null && t.text.Contains("첫 영업"));
    }
}
#endif
