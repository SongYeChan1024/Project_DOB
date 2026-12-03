#if UNITY_EDITOR
// 같은 페리가 1·2일차에 오도록 하루 난수만 고정한다. 실제 응대 클릭 → 서빙 → 방명록 마감 → 다음 날 개점 → 수동 저장·이어하기.
using System;
using System.Collections;
using System.Linq;
using System.IO;
using System.Reflection;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using DOB.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        private static string[] DialogueTagRows(GuestDialogueView view, string listName)
        {
            var list = view.GetComponentsInChildren<RectTransform>(true).Single(node => node.name == listName);
            return list.GetComponentsInChildren<ClueTagView>(true).Where(tag => tag.gameObject.activeSelf)
                .Select(tag => string.Join(" ", tag.GetComponentsInChildren<TMP_Text>(true).Select(text => text.text))).ToArray();
        }

        private static ClueTooltip ObservationMarker(GuestDialogueView view, GuestDialogueVisit visit, GuestVisitClue clue)
        {
            var observations = visit.Clues.Where(c => c.Channel == DialogueClueChannel.Observation).ToArray();
            return view.GetComponentsInChildren<ClueTooltip>()[Array.IndexOf(observations, clue)];
        }

        private static bool HasPortraitCircle(GuestDialogueView view, GuestDialogueVisit visit, GuestVisitClue clue) =>
            ObservationMarker(view, visit, clue).transform.Find("FoundMark").gameObject.activeSelf;

        [UnityTest]
        public IEnumerator RevisitAfterClosingShowsTodaysDungeonWordsAndOnlyPreviouslyObservedFixedPortraitMarks()
        {
            var saves = new FirstServiceSaveStore(directory);
            saves.MarkTutorialSeen();
            saves.SavePreparation(FirstServiceSaveSlot.Auto, 1, 50, Garlic(2), daySeed: 0);
            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(1), "1일차 준비");
            yield return OpenDoorAndStartService();

            var dining = FindScene();
            yield return Until(() => dining.Guests.Agents.Count == 1 && dining.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "첫 방문");
            var guest = dining.Guests.Agents[0];
            var first = guest.Visit;
            yield return Greet(dining, guest);
            var view = Object.FindAnyObjectByType<GuestDialogueView>();
            var yesterday = first.Clues.First(c => c.Channel == DialogueClueChannel.Dialogue);
            var seen = first.Clues.Single(c => c.Channel == DialogueClueChannel.Observation && c.Condition == DialogueCondition.Race);
            var unseen = first.Clues.Single(c => c.Channel == DialogueClueChannel.Observation && c.Condition == DialogueCondition.Job);
            yield return ClickPhrase(view.GetComponentInChildren<TextLinkClick>().GetComponent<TMP_Text>(), yesterday.Text);
            yield return ClickClue(ObservationMarker(view, first, seen));

            // 방명록 정산에서 생성할 난수만 지정한다. 명부·호감·단서·보고는 제품의 저장과 전환을 그대로 통과한다.
            typeof(GameManager).GetField("nextDaySeed", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(BasementComposition.Current.Game, (int?)13);
            yield return Click("FollowButton");
            yield return Until(() => !dining.Hud.Dialogue.BlocksWorldInput, "동행");
            var seat = dining.Layout.GetSeat(0);
            Place(dining.Player, seat.position + Vector3.back * .6f);
            yield return Until(() => Vector3.Distance(guest.transform.position, seat.position) < 1.6f, "자리 도착");
            yield return Retry(dining.Service.TryInteract, "자리 안내");
            yield return Until(() => guest.Move == GuestAgent.Movement.Seated, "착석");
            yield return CookAndServe(dining, guest);
            yield return Until(ClosingReached, "방명록 완성");
            yield return EndDayByGuestbook();
            yield return Until(() => ReadyDay(2), "2일차");
            Assert.That(saves.TryLoad(FirstServiceSaveSlot.Auto, out var dayTwoSave), Is.True);
            Assert.That(dayTwoSave.DaySeed, Is.EqualTo(13));
            yield return ConfirmMorningReport();
            yield return OpenDoorAndStartService();
            dining = FindScene();
            yield return Until(() => dining.Guests.Agents.Any(a => a.GuestId == first.GuestId && a.Move == GuestAgent.Movement.Queued), "같은 손님 재방문");
            guest = dining.Guests.Agents.Single(a => a.GuestId == first.GuestId);
            var today = guest.Visit;
            Assert.That(today.VisitId, Is.Not.EqualTo(first.VisitId));
            yield return Greet(dining, guest);
            view = Object.FindAnyObjectByType<GuestDialogueView>();
            var todayWords = today.Clues.Where(c => c.Channel == DialogueClueChannel.Dialogue).ToArray();
            Assert.That(todayWords, Is.Not.Empty);
            Assert.That(todayWords.All(c => c.Condition == DialogueCondition.Floor || c.Condition == DialogueCondition.Event), Is.True);
            Assert.That(today.Line, Is.Not.EqualTo(first.Line));
            Assert.That(todayWords.Select(c => c.Text).Intersect(first.Clues.Where(c => c.Channel == DialogueClueChannel.Dialogue).Select(c => c.Text)), Is.Empty);
            Assert.That(DialogueTagRows(view, "LineTags"), Is.Empty, "어제 찾은 대사는 오늘의 응대 수첩에 없다");
            var seenToday = today.Clues.Single(c => c.Key == seen.Key);
            var unseenToday = today.Clues.Single(c => c.Key == unseen.Key);
            Assert.That(HasPortraitCircle(view, today, seenToday), Is.True);
            Assert.That(HasPortraitCircle(view, today, unseenToday), Is.False);
            Assert.That(DialogueTagRows(view, "PortraitTags").Single(), Does.Contain(seen.TagName));
            var lineText = view.GetComponentInChildren<TextLinkClick>().GetComponent<TMP_Text>();
            Assert.That(lineText.text, Does.Not.Contain("<u>"));
            var word = todayWords.First();
            yield return ClickPhrase(lineText, word.Text);
            Assert.That(lineText.text, Does.Contain("<u>"));
            Assert.That(DialogueTagRows(view, "LineTags").Length, Is.EqualTo(1));
            int? risk = today.NotebookRisk(word.Axis);
            int actual = today.ActualRisk(word.Axis);
            Assert.That(risk.HasValue, Is.True);
            yield return ClickPhrase(lineText, word.Text);
            Assert.That(DialogueTagRows(view, "LineTags").Length, Is.EqualTo(1));
            Assert.That(today.NotebookRisk(word.Axis), Is.EqualTo(risk));
            Assert.That(today.KnownCauses.Count(c => c.CauseId == word.CauseId), Is.EqualTo(1));
            Assert.That(today.ActualRisk(word.Axis), Is.EqualTo(actual));

            BasementComposition.Current.Game.SaveManual();
            yield return ContinueToPreparation(2);
            yield return Until(() => FindScene().Guests.Agents.Any(a => a.Visit.VisitId == today.VisitId), "같은 방문 복원");
            var restored = FindScene().Guests.Agents.Single(a => a.Visit.VisitId == today.VisitId).Visit;
            var presenter = Object.FindAnyObjectByType<FirstGuestDialogue>();
            if (!DialogueReady())
            {
                if (!FindScene().Hud.Dialogue.BlocksWorldInput)
                    Assert.That(presenter.TryOpenVisit(restored, true), Is.True);
                yield return Until(DialogueReady, "저장 복원 후 응대");
            }
            view = Object.FindAnyObjectByType<GuestDialogueView>();
            Assert.That(restored.IsDiscovered(word.Key), Is.True);
            Assert.That(restored.NotebookRisk(word.Axis), Is.EqualTo(risk));
            Assert.That(restored.KnownCauses.Count(c => c.CauseId == word.CauseId), Is.EqualTo(1));
            Assert.That(DialogueTagRows(view, "LineTags").Length, Is.EqualTo(1));
            Assert.That(HasPortraitCircle(view, restored, restored.Clues.Single(c => c.Key == seen.Key)), Is.True);
            Assert.That(HasPortraitCircle(view, restored, restored.Clues.Single(c => c.Key == unseen.Key)), Is.False);
        }

        // 스키마 17은 방문별 클릭 키가 없다. 그 방문의 당일 단서로 원래 던전 문장을 복원하고
        // 당시 눌렀던 종족 대사의 위험은 보존하되 이를 오늘의 초상 발견이나 던전 대사로 바꾸지 않는다.
        [UnityTest]
        public IEnumerator SchemaSeventeenServiceSaveReopensTheRecordedDungeonExpressionWithoutMarkingTheOldRaceLineAsAPortrait()
        {
            const int seed = 13;
            var guest = new GuestRecord("old-save", "나루", "수인", "마법사", null, 2, false, 2);
            string id = DailyRoster.NewId(new System.Random(seed));
            var entrance = new VisitProgress(id, guest.GuestId, ServiceVisitStage.AtEntrance, ServiceVisitEnd.None, 0, 0, false, null, null, -1);
            const string floorKey = "floor.1.poison/Dialogue/슬라임 점액";
            const string oldRaceKey = "race.beastfolk.poison/Dialogue/톡 쏘는 냄새";
            var daily = new[]
            {
                new ClueRecord(guest.GuestId, guest.Race, guest.Job, "1층 슬라임 숲", floorKey, "슬라임 점액", "독", 1,
                    "floor.1.poison", (int)ClueSource.Line, (int)ClueRecordTarget.Floor),
                new ClueRecord(guest.GuestId, guest.Race, guest.Job, "1층 슬라임 숲", oldRaceKey, "톡 쏘는 냄새", "독", 1,
                    "race.beastfolk.poison", (int)ClueSource.Line, (int)ClueRecordTarget.Race)
            };
            var saves = new FirstServiceSaveStore(directory);
            var progress = new DayProgress(DayPhase.Service, null, 50, Garlic(1), new RosterProgress(0, false, new[] { entrance }), clues: daily);
            saves.SavePreparation(FirstServiceSaveSlot.Manual, 2, 50, Garlic(1), guests: new[] { guest }, daySeed: seed, progress: progress);
            string path = Path.Combine(directory, "manual.json");
            string json = File.ReadAllText(path).Replace("\"schemaVersion\":" + FirstServiceSaveData.CurrentSchemaVersion, "\"schemaVersion\":17");
            Assert.That(json, Does.Contain("\"schemaVersion\":17").And.Not.Contain("discoveredKeys"));
            File.WriteAllText(path, json);

            yield return ContinueToPreparation(2);
            yield return Until(() => FindScene().Guests.Agents.Any(a => a.Visit.VisitId == id), "17번 스키마의 영업 중 방문 복원");
            var visit = FindScene().Guests.Agents.Single(a => a.Visit.VisitId == id).Visit;
            var presenter = Object.FindAnyObjectByType<FirstGuestDialogue>();
            Assert.That(presenter.TryOpenVisit(visit, true), Is.True);
            yield return Until(DialogueReady, "옛 방문의 대사 화면");
            var view = Object.FindAnyObjectByType<GuestDialogueView>();
            var text = view.GetComponentInChildren<TextLinkClick>().GetComponent<TMP_Text>();
            Assert.That(visit.IsDiscovered(floorKey), Is.True);
            Assert.That(text.text, Does.Contain("<u>").And.Contain("슬라임 점액").And.Not.Contain("톡 쏘는 냄새"));
            Assert.That(visit.DiscoveredKeys, Does.Contain(oldRaceKey));
            Assert.That(visit.KnownCauses.Count(c => c.CauseId == "race.beastfolk.poison"), Is.EqualTo(1));
            Assert.That(visit.KnownCauses.Count(c => c.CauseId == "floor.1.poison"), Is.EqualTo(1));
            Assert.That(visit.NotebookRisk("독"), Is.EqualTo(2));
            var nose = visit.Clues.Single(c => c.Channel == DialogueClueChannel.Observation && c.CauseId == "race.beastfolk.poison");
            Assert.That(HasPortraitCircle(view, visit, nose), Is.False);
            Assert.That(DialogueTagRows(view, "PortraitTags"), Is.Empty);
        }
    }
}
#endif