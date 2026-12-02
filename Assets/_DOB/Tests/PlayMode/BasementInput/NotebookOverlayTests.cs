#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using DOB.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        [UnityTest]
        public IEnumerator NotebookOverlayKeepsReportAndMarketCartAndSkipsPause()
        {
            SeedAutosave(2, 59, 1);
            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(2), "2일차 귀환");
            var game = BasementComposition.Current.Game;
            var notebook = PrepScreens(PrepScreen.Notebook);
            yield return Click("OpenSettlement");
            var stamp = FindActiveButton("ConfirmMorningReport");
            EventSystem.current.SetSelectedGameObject(stamp.gameObject);
            yield return Press(Key.Tab);
            Assert.That(notebook.IsOpen, Is.True, "결재 창 위 수첩");
            Assert.That(stamp.IsInteractable(), Is.False);
            Assert.That(PointerHits(stamp, out _), Is.False);
            yield return Click("Bookmark_1");
            yield return Press(Key.Escape);
            Assert.That(notebook.IsOpen || BasementPauseMenu.IsPaused, Is.False);
            Assert.That(game.Phase, Is.EqualTo(DayPhase.MorningReport), "수첩을 닫아도 보고는 미승인");
            Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(stamp.gameObject));
            yield return Click("ConfirmMorningReport");

            yield return Until(() => game.Phase == DayPhase.Preparation, "준비");
            var shop = PrepScreens(PrepScreen.Market);
            UIManager.OpenPrepScreen(PrepScreen.Market);
            var plus = shop.GetComponentsInChildren<Button>().First(b => b.name == "Plus" && b.IsInteractable());
            plus.onClick.Invoke();
            var pay = FindActiveButton("PayButton");
            Assert.That(pay.IsInteractable(), Is.True, "장바구니에 양념을 담음");
            var economy = Object.FindAnyObjectByType<EconomyManager>();
            int gold = economy.Gold;
            EventSystem.current.SetSelectedGameObject(pay.gameObject);
            yield return Press(Key.Tab);
            Assert.That(shop.IsOpen && notebook.IsOpen, Is.True);
            Assert.That(pay.IsInteractable(), Is.False);
            yield return Click("Bookmark_1");
            yield return Press(Key.Enter);
            yield return Press(Key.Tab);
            Assert.That(notebook.IsOpen, Is.False);
            Assert.That(shop.Current, Is.EqualTo(PrepScreen.Market));
            Assert.That(pay.IsInteractable(), Is.True, "장바구니 복원");
            Assert.That(economy.Gold, Is.EqualTo(gold), "수첩에서 결제되지 않음");
            Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(pay.gameObject));
            yield return Press(Key.Escape);
            yield return Press(Key.Escape);
            Assert.That(BasementPauseMenu.IsPaused, Is.True);
            yield return Press(Key.Tab);
            Assert.That(notebook.IsOpen, Is.False, "일시정지 중에는 수첩을 열지 않음");
        }

        [UnityTest]
        public IEnumerator NotebookOverlayKeepsGreetingAndKitchenOpen()
        {
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "입구 손님");
            var first = s.Guests.Agents[0];
            yield return Greet(s, first);
            var notebook = PrepScreens(PrepScreen.Notebook);
            var follow = FindActiveButton("FollowButton");
            EventSystem.current.SetSelectedGameObject(follow.gameObject);
            yield return Press(Key.Tab);
            Assert.That(notebook.IsOpen, Is.True);
            Assert.That(follow.IsInteractable() || PointerHits(follow, out _), Is.False, "응대 단추 입력 차단");
            yield return Click("Bookmark_1");
            yield return Press(Key.Escape);
            Assert.That(DialogueReady() && follow.IsInteractable(), Is.True);
            Assert.That(s.Guests.Roster.Find(first.VisitId).Stage, Is.EqualTo(ServiceVisitStage.Greeting));
            Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(follow.gameObject));
            Object.FindAnyObjectByType<GuestDialogueView>().Close();
            yield return Until(() => !s.Hud.Dialogue.BlocksWorldInput && !s.Service.IsCloseUp, "식당 복귀");
            yield return GreetAndSeat(s, first, 0);
            Place(s.Player, s.Layout.Kitchen.position);
            yield return Retry(s.Service.TryInteract, "주방 열기");
            Assert.That(UIManager.IsKitchenOpen, Is.True);
            yield return Press(Key.Tab);
            Assert.That(UIManager.IsKitchenOpen && notebook.IsOpen, Is.True);
            yield return Press(Key.Escape);
            Assert.That(notebook.IsOpen || BasementPauseMenu.IsPaused, Is.False);
            Assert.That(UIManager.IsKitchenOpen, Is.True, "Esc 1회로 수첩만 닫힘");
            yield return Press(Key.Escape);
            Assert.That(UIManager.IsKitchenOpen, Is.False);
        }

        [UnityTest]
        public IEnumerator NotebookOverlayKeepsClosingGuestbookUntilItIsExplicitlyClosed()
        {
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "손님 입장");
            yield return GreetAndSeat(s, s.Guests.Agents[0], 0);
            yield return CookAndServe(s, s.Guests.Agents[0]);
            yield return Until(ClosingReached, "마감");
            var notebook = PrepScreens(PrepScreen.Notebook);
            var book = (GuestbookBookView)s.Hud.Guestbook;
            yield return Press(Key.Tab);
            Assert.That(notebook.IsOpen && !book.IsOpen, Is.True, "마감 때도 어디서나 수첩");
            var completed = Object.FindAnyObjectByType<RelationshipManager>().Guestbook.Entries.Single(e => e.IsComplete);
            yield return Click("Bookmark_5");
            Assert.That(notebook.GetComponentsInChildren<TMP_Text>().Any(t => t.text.Contains(completed.Line)), Is.True,
                "식당의 방명록을 열기 전에도 방문 책갈피에서 오늘 완성된 글을 읽을 수 있다");
            yield return Press(Key.Tab);
            StandBeside(s, s.Layout.Guestbook);
            yield return null;
            yield return Press(Key.E);
            Assert.That(book.IsOpen, Is.True);
            yield return Press(Key.Tab);
            Assert.That(book.IsOpen && notebook.IsOpen, Is.True);
            yield return Press(Key.Escape);
            Assert.That(notebook.IsOpen || BasementPauseMenu.IsPaused, Is.False);
            Assert.That(book.IsOpen && ClosingReached(), Is.True, "수첩에서 Esc를 눌러도 마감하지 않음");
            yield return Press(Key.Escape);
            yield return Until(() => ReadyDay(2), "방명록을 직접 닫은 뒤에만 다음 날");
        }
    }
}
#endif
