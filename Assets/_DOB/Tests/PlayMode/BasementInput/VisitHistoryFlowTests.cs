#if UNITY_EDITOR
// 수첩 「방문」 통합 흐름: 타이틀 새 게임 → 한 손님 방명록 완성 → 마감 Tab 수첩 「방문」에서 맛 태그 실제 클릭
// → 방명록을 닫아 마감(자동 저장) → 타이틀 이어하기 → 같은 손님 원문 · 고른 맛이 남는다
// → 태그를 다시 눌러 끄고 수첩을 다시 열어도 꺼져 있다 → 수동 저장 → 타이틀 이어하기 → 꺼진 채로 남는다.
// 의사코드: 기존 BasementFirstDayTests 도우미(StartFromTitle · GreetAndSeat · CookAndServe · Click · Press · StandBeside)와
//   실제 UI(Tab · 책갈피 · 태그 단추) → PrepScreenPresenter → RelationshipManager.TasteNotes → GameManager 저장 경로만 쓴다.
using System.Collections;
using System.Linq;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using DOB.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        private static TMP_Text TasteLabel(string taste) => FindActiveButton("Taste_" + taste).transform.Find("Label").GetComponent<TMP_Text>();

        // 수첩을 Tab으로 열고 방문 책갈피에서 그 손님의 원문이 보이는지 확인한다.
        private IEnumerator OpenVisitHistory(string guestId, string line)
        {
            yield return Press(Key.Tab);
            Assert.That(PrepScreens(PrepScreen.Notebook).IsOpen, Is.True, "Tab으로 수첩");
            yield return Click("Bookmark_5");
            Assert.That(FindActiveButton("Guest_" + guestId), Is.Not.Null, "방명록을 남긴 손님이 손님 ID로 보인다");
            Assert.That(PrepScreens(PrepScreen.Notebook).GetComponentsInChildren<TMP_Text>().Any(t => t.text.Contains(line)), Is.True, "그 손님의 원문");
        }

        [UnityTest]
        public IEnumerator AVisitHistoryTasteNoteSurvivesTheNextDayAndAManualSaveAndUnmarkingSticks()
        {
            string taste = Resources.Load<TasteRules>(TasteRules.ResourceName).Flavors.First(f => !string.IsNullOrEmpty(f));
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "손님 입장");
            yield return GreetAndSeat(s, s.Guests.Agents[0], 0);
            yield return CookAndServe(s, s.Guests.Agents[0]);
            yield return Until(ClosingReached, "방명록 완성 뒤 마감");
            var entry = Object.FindAnyObjectByType<RelationshipManager>().Guestbook.Entries.Single(e => e.IsComplete);
            string guestId = entry.GuestId, line = entry.Line;

            // 마감: 수첩 「방문」에서 맛 태그를 실제로 누른다
            yield return OpenVisitHistory(guestId, line);
            Assert.That(TasteLabel(taste).fontStyle, Is.EqualTo(FontStyles.Normal), "처음엔 짐작 없음");
            yield return Click("Taste_" + taste);
            Assert.That(TasteLabel(taste).fontStyle, Is.EqualTo(FontStyles.Bold), "누르면 켜진다");
            Assert.That(Object.FindAnyObjectByType<RelationshipManager>().TasteNotes.Of(guestId), Is.EqualTo(new[] { taste }), "관계 총괄에 적힌다");
            yield return Press(Key.Tab);

            // 방명록을 닫아 마감 → 다음 날 자동 저장
            yield return EndDayByGuestbook();
            yield return Until(() => ReadyDay(2), "다음 날");
            Assert.That(Object.FindAnyObjectByType<RelationshipManager>().TasteNotes.Of(guestId), Is.EqualTo(new[] { taste }), "바로 이어지는 다음 날에도 짐작이 있다");
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Auto, out var auto), Is.True);
            Assert.That(auto.TasteNotes.Single().GuestId, Is.EqualTo(guestId), "마감 자동 저장에 짐작이 담긴다");

            // 타이틀 이어하기 → 같은 손님 원문 · 켜진 짐작
            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(2), "자동 저장 이어하기");
            yield return Click("OpenSettlement");
            yield return OpenVisitHistory(guestId, line);
            Assert.That(TasteLabel(taste).fontStyle, Is.EqualTo(FontStyles.Bold), "이어해도 고른 맛이 남는다");

            // 끄고 다시 열면 꺼져 있다
            yield return Click("Taste_" + taste);
            Assert.That(TasteLabel(taste).fontStyle, Is.EqualTo(FontStyles.Normal));
            yield return Press(Key.Escape);
            Assert.That(PrepScreens(PrepScreen.Notebook).IsOpen, Is.False);
            yield return OpenVisitHistory(guestId, line);
            Assert.That(TasteLabel(taste).fontStyle, Is.EqualTo(FontStyles.Normal), "다시 열어도 꺼져 있다");
            yield return Press(Key.Escape);

            // 수동 저장 → 타이틀 이어하기 → 꺼진 채로
            BasementComposition.Current.Game.SaveManual();
            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(2), "수동 저장 이어하기");
            Assert.That(Object.FindAnyObjectByType<RelationshipManager>().TasteNotes.Of(guestId), Is.Empty, "수동 저장에 끈 상태가 담긴다");
            yield return Click("OpenSettlement");
            yield return OpenVisitHistory(guestId, line);
            Assert.That(TasteLabel(taste).fontStyle, Is.EqualTo(FontStyles.Normal), "불러와도 꺼져 있다");
        }
    }
}
#endif
