#if UNITY_EDITOR
// day-screen-input-block · prep-recipe-book 명세 (김언호 2026-12-02): 실제 Title → 새 게임/이어하기 경로와 PlayMode 키보드를 쓴다.
// 의사코드:
//   데모 엔딩 — 손님 1명 기준의 엔딩으로 하루를 마친다. 마감 단계에서는 이동 키로 움직이고 방명록 E가 책을 연다.
//     엔딩 단계가 되면 식당 가운데에서 이동 키를 눌러도 위치가 그대로이고, 방명록 앞 E가 방명록을 열지 않고 [E] 대상이 없다. Tab 수첩은 엔딩 화면 위로 연다.
//   아침 보고 — 2일차 자동 저장을 이어 보고 화면이 떠 있는 동안 이동 키로 위치가 그대로다. 보고를 확정한 준비 단계에서는 움직인다.
//   레시피북 — 타이틀(주방 총괄·요리 화면 계약 없음)에서는 시작 레시피만. 물이끼를 가진 저장의 준비 단계에는 물이끼 냉국·무침이 열리고
//     열린 줄 수가 주방 총괄의 열린 레시피 수와 같다. 같은 하루의 영업 단계와 열린 줄·「신규」가 같다. 새 게임 1일차는 시작 레시피만.
using System.Collections;
using System.Linq;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using DOB.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        // 식당 가운데에서 W를 몇 프레임 누른 뒤의 수평 이동 거리(m). 프레임마다 게임 시간 1/60초(SetUp)라 실제 시간과 겨루지 않는다.
        private IEnumerator WalkFromSpawn(Dining s, System.Action<float> moved)
        {
            Place(s.Player, s.Layout.PlayerSpawn.position);
            yield return null;
            Vector3 start = s.Player.transform.position;
            InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.W));
            yield return Until(() => input.Keyboard.wKey.isPressed, "W 누름이 PlayMode 키보드에 전달됨");
            for (int i = 0; i < 10; i++)
                yield return null;
            InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState());
            yield return Until(() => !input.Keyboard.wKey.isPressed, "W 뗌이 PlayMode 키보드에 전달됨");
            Vector3 delta = s.Player.transform.position - start;
            delta.y = 0f;
            moved(delta.magnitude);
        }

        [UnityTest]
        public IEnumerator NotebookOverlayCoversDemoEndingAndRestoresItsTitleButton()
        {
            TestGuestRoster.UseDemoEnding(1);
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "손님 입장");
            yield return GreetAndSeat(s, s.Guests.Agents[0], 0);
            yield return CookAndServe(s, s.Guests.Agents[0]);
            yield return Until(() => ClosingReached(), "마감");
            float walked = 0f;
            yield return WalkFromSpawn(s, d => walked = d);
            Assert.That(walked, Is.GreaterThan(0.1f), "마감 단계에는 방명록까지 걸어간다");
            // 마감 단계 방명록 E가 책을 연다(EndDayByGuestbook 안에서 확인).
            yield return EndDayByGuestbook();
            yield return Until(() => BasementComposition.Current.Game.Phase == DayPhase.DemoEnding, "데모 엔딩");
            yield return null;

            yield return WalkFromSpawn(s, d => walked = d);
            Assert.That(walked, Is.LessThan(0.01f), "데모 엔딩 화면 뒤에서 움직이지 않는다");

            var book = (GuestbookBookView)s.Hud.Guestbook;
            StandBeside(s, s.Layout.Guestbook);
            yield return null;
            Assert.That(UIManager.InteractionPrompt?.Target, Is.Null, "데모 엔딩 중 [E] 대상 없음");
            yield return Press(Key.E);
            Assert.That(book.IsOpen, Is.False, "데모 엔딩 중 방명록 E");
            var ending = Object.FindAnyObjectByType<DemoEndingView>();
            var title = ending.GetComponentsInChildren<UnityEngine.UI.Button>().Single(b => b.IsInteractable());
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(title.gameObject);
            yield return Press(Key.Tab);
            Assert.That(PrepScreens(PrepScreen.Notebook).Current, Is.EqualTo(PrepScreen.Notebook), "엔딩 화면 위 수첩");
            Assert.That(title.IsInteractable() || PointerHits(title, out _), Is.False);
            yield return Click("Bookmark_1");
            yield return Press(Key.Escape);
            Assert.That(UIManager.IsScreenOpen || BasementPauseMenu.IsPaused, Is.False);
            Assert.That(BasementComposition.Current.Game.Phase, Is.EqualTo(DayPhase.DemoEnding));
            Assert.That(title.IsInteractable(), Is.True);
            Assert.That(UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject, Is.EqualTo(title.gameObject));
        }

        [UnityTest]
        public IEnumerator TheMorningReportTakesNoMovementAndPreparationDoes()
        {
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 59, Garlic(1));
            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(2), "2일차 아침");
            Assert.That(BasementComposition.Current.Game.Phase, Is.EqualTo(DayPhase.MorningReport));
            var s = FindScene();
            float walked = 0f;
            yield return WalkFromSpawn(s, d => walked = d);
            Assert.That(walked, Is.LessThan(0.01f), "아침 보고 화면 뒤에서 움직이지 않는다");

            yield return ConfirmMorningReport();
            yield return Until(() => s.Service.isActiveAndEnabled && UIManager.InteractionPrompt != null, "준비 단계에 식당 입장");
            yield return WalkFromSpawn(s, d => walked = d);
            Assert.That(walked, Is.GreaterThan(0.1f), "준비 단계에는 움직인다");
        }

        [UnityTest]
        public IEnumerator ThePreparationRecipeBookShowsTheRecipesTheKitchenUnlocked()
        {
            var rules = KitchenRules.Load();
            var starting = rules.Recipes.Where(r => r.startUnlocked).Select(r => r.id).ToArray();
            string[] Opened(RecipeItemData[] book) => book.Where(r => r.unlocked).Select(r => r.id).ToArray();
            string[] Learned(RecipeItemData[] book) => book.Where(r => r.learned).Select(r => r.id).ToArray();

            // 새 게임 1일차(영업 단계부터 시작)는 시작 레시피만.
            yield return StartFromTitle();
            CollectionAssert.AreEquivalent(starting, Opened(PrepScreenPresenter.BookRecipes()), "새 게임 1일차");
            Assert.That(Learned(PrepScreenPresenter.BookRecipes()), Is.Empty);

            yield return LoadTitle();
            Assert.That((UIManager.KitchenRules, UIManager.KitchenOrders), Is.EqualTo(((KitchenManager)null, (IKitchenOrders)null)));
            CollectionAssert.AreEquivalent(starting, Opened(PrepScreenPresenter.BookRecipes()), "주방 총괄·요리 화면 계약이 없는 단독 화면은 시작 레시피");

            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 59, Garlic(1), materials: new[] { new MaterialCount("물이끼", 2) });
            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(2), "2일차 아침");
            yield return ConfirmMorningReport();
            Assert.That(BasementComposition.Current.Game.Phase, Is.EqualTo(DayPhase.Preparation));
            Assert.That(UIManager.KitchenOrders, Is.Null, "준비 단계에는 요리 화면 계약이 없다");
            var kitchen = UIManager.KitchenRules;
            Assert.That(kitchen, Is.Not.Null);
            var prep = PrepScreenPresenter.BookRecipes();
            Assert.That(Opened(prep), Does.Contain("MossColdSoup").And.Contain("MossSalad"), "물이끼로 연 레시피가 준비 단계에 보인다");
            CollectionAssert.AreEquivalent(kitchen.Unlocked, Opened(prep), "알아낸 요리 = 주방 총괄의 열린 레시피");
            Assert.That(Learned(prep), Does.Contain("MossColdSoup").And.Contain("MossSalad"), "「신규」");
            // 레시피북은 새로 배운 것 → 열린 것 → 잠긴 것 순으로 보인다
            var shown = PrepScreenPresenter.OrderedBook();
            int Group(RecipeItemData r) => r.unlocked ? (r.learned ? 0 : 1) : 2;
            Assert.That(shown.Select(Group), Is.Ordered, "신규 → 열림 → 잠김");
            Assert.That(shown.Take(2).Select(r => r.id), Is.EquivalentTo(new[] { "MossColdSoup", "MossSalad" }), "첫 줄은 새로 배운 레시피");

            yield return OpenDoorAndStartService();
            yield return Until(() => UIManager.KitchenOrders != null, "영업 단계 요리 화면 계약");
            var service = PrepScreenPresenter.BookRecipes();
            CollectionAssert.AreEquivalent(Opened(prep), Opened(service), "준비·영업 단계의 열린 레시피가 같다");
            CollectionAssert.AreEquivalent(Learned(prep), Learned(service), "준비·영업 단계의 「신규」가 같다");
        }
    }
}
#endif
