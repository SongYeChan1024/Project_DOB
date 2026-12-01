#if UNITY_EDITOR
// preparation-screen-access 명세 (이슈 #64 2번): 준비 단계에는 식당 물건 E·Tab으로 준비 화면을 열고(수첩 Tab은 영업 중에도), 영업 시작은 입구 문패 한 경로로 한 번만 받는다.
// 방명록은 마감 뒤 저절로 뜨지 않고 물건 E로 연다. 실제 Title → 이어하기 경로와 PlayMode 키보드를 쓴다.
// (이기혁 2026-12-01) 입구 옆 영업 팻말(OpenSign)도 문패와 같은 화면을 연다(영업 시작 화면은 하나).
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
        [UnityTest]
        public IEnumerator PreparationOpensScreensFromRestaurantObjectsAndTheDoorSignStartsServiceOnce()
        {
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 59, Garlic(1),
                guestbook: new[] { new GuestbookProgress("g-old", "v-old", "하루", "어제의 빵", 0f) });
            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(2), "2일차 아침");
            var game = BasementComposition.Current.Game;
            var s = FindScene();

            // BasementUI에 화면 프리팹 다섯 개가 있고, 하루 진행 칸은 실제 화면을 쓴다. 옛 임시 화면은 없다.
            Assert.That(s.Hud.Preparation, Is.InstanceOf<PrepGuideView>());
            Assert.That(s.Hud.Guestbook, Is.InstanceOf<GuestbookBookView>());
            Assert.That(Object.FindObjectsByType<TempPreparationView>(FindObjectsInactive.Include), Is.Empty);
            Assert.That(Object.FindObjectsByType<TempGuestbookView>(FindObjectsInactive.Include), Is.Empty);
            foreach (var screen in new[] { PrepScreen.Market, PrepScreen.Upgrade, PrepScreen.Notebook, PrepScreen.DoorSign })
            {
                Assert.That(UIManager.OpenPrepScreen(screen), Is.True, screen + " 화면이 UIManager에 등록됨");
                UIManager.ClosePrepScreen();
            }

            UIManager.HandleStartBusiness();
            Assert.That(game.Phase, Is.EqualTo(DayPhase.MorningReport), "아침 보고 중 영업 시작 요청은 단계를 바꾸지 않는다");
            yield return ConfirmMorningReport();
            Assert.That(game.Phase, Is.EqualTo(DayPhase.Preparation));
            yield return Until(() => s.Service.isActiveAndEnabled && UIManager.InteractionPrompt != null, "준비 단계에 식당 입장");
            // 준비 안내 (홍준우 2026-11-30): 위 띠 대신 다음 갈 곳의 바닥에 고리. 고리 위에 서면 그 물건의 [E]가 뜬다
            Assert.That(Object.FindAnyObjectByType<PrepGuideBannerView>().GetComponentsInChildren<TMP_Text>().Any(t => t.text.Contains("준비")), Is.False,
                "준비 안내 띠는 보이지 않는다");
            var ring = Object.FindAnyObjectByType<FloorRingView>();
            Assert.That(ring && ring.isActiveAndEnabled, Is.True, "준비 단계에 바닥 고리");
            Place(s.Player, new Vector3(ring.transform.position.x, s.Player.transform.position.y, ring.transform.position.z));
            yield return null;
            Assert.That(UIManager.InteractionPrompt.Target, Is.EqualTo(s.Layout.OrderLedger), "고리 위 = 장부 [E] 자리");
            Assert.That(UIManager.IsPrepScreenOpen, Is.False, "준비 단계에 들어와도 문패를 저절로 열지 않는다");
            Assert.That((s.Guests.Roster, s.Guests.Agents.Count), Is.EqualTo(((ServiceRoster)null, 0)), "명단은 영업 단계에서 열어 첫 입장 대기가 0이어도 손님이 미리 들어오지 않는다");

            var doorSign = PrepScreens(PrepScreen.DoorSign);
            var shop = PrepScreens(PrepScreen.Market);
            var notebook = PrepScreens(PrepScreen.Notebook);
            var book = (GuestbookBookView)s.Hud.Guestbook;
            Assert.That(s.Layout.NoticeBoard && s.Layout.OrderLedger && s.Layout.Guestbook, Is.True, "Restaurant의 준비 물건을 이름으로 찾음");

            // 문패 E → 입구 문패. [E] 표시와 실제 E가 같은 대상을 가리키고, 화면이 열린 동안 이동은 막힌다.
            StandBeside(s, s.Layout.NoticeBoard);
            yield return null;
            Assert.That((UIManager.InteractionPrompt.Target, UIManager.InteractionPrompt.Action), Is.EqualTo((s.Layout.NoticeBoard, "문패 보기")));
            yield return Press(Key.E);
            Assert.That(doorSign.Current, Is.EqualTo(PrepScreen.DoorSign));
            Vector3 start = s.Player.transform.position;
            InputSystem.QueueStateEvent(input.Keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(Key.W));
            for (int i = 0; i < 5; i++)
                yield return null;
            InputSystem.QueueStateEvent(input.Keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState());
            yield return null;
            Assert.That(Vector3.Distance(start, s.Player.transform.position), Is.LessThan(0.01f), "문패가 열린 동안 이동하지 않는다");
            UIManager.ClosePrepScreen();

            // (이기혁 2026-12-01) 손님이 내려오는 입구 옆 영업 팻말 E도 같은 입구 문패 화면을 연다.
            Assert.That(s.Layout.OpenSign, Is.Not.Null, "입구 옆 영업 팻말을 이름으로 찾음");
            StandBeside(s, s.Layout.OpenSign);
            yield return null;
            Assert.That((UIManager.InteractionPrompt.Target, UIManager.InteractionPrompt.Action), Is.EqualTo((s.Layout.OpenSign, "문패 보기")), "팻말 앞 [E] 문패 보기");
            yield return Press(Key.E);
            Assert.That(doorSign.Current, Is.EqualTo(PrepScreen.DoorSign), "팻말 E로 입구 문패");
            UIManager.ClosePrepScreen();
            yield return null;

            // Tab → 수첩. 수첩이 열린 채로 장부 E를 눌러도 시장은 열리지 않는다.
            yield return Press(Key.Tab);
            Assert.That(notebook.Current, Is.EqualTo(PrepScreen.Notebook), "Tab으로 수첩");
            StandBeside(s, s.Layout.OrderLedger);
            yield return Press(Key.E);
            Assert.That((notebook.Current, shop.Current), Is.EqualTo((PrepScreen.Notebook, PrepScreen.None)), "다른 화면이 열려 있으면 열지 않는다");
            UIManager.ClosePrepScreen();
            yield return null;
            Assert.That(UIManager.InteractionPrompt.Action, Is.EqualTo("장부 보기"));
            yield return Press(Key.E);
            Assert.That(shop.Current, Is.EqualTo(PrepScreen.Market), "장부 E로 시장");
            UIManager.ClosePrepScreen();
            // 장부를 본 뒤 고리는 문패 앞으로 옮겨 가고, 그 위에 서면 문패 [E]
            Place(s.Player, new Vector3(ring.transform.position.x, s.Player.transform.position.y, ring.transform.position.z));
            yield return null;
            Assert.That(UIManager.InteractionPrompt.Target, Is.EqualTo(s.Layout.NoticeBoard), "장부를 본 뒤 고리 = 문패 [E] 자리");

            StandBeside(s, s.Layout.Guestbook);
            yield return Press(Key.E);
            Assert.That(book.IsOpen, Is.True, "준비 단계 방명록 E");
            Assert.That(book.GetComponentsInChildren<TMP_Text>().Any(t => t.text.Contains("어제의 빵")), "지난 날의 글이 준비 단계 방명록에 보인다");
            book.Hide();
            yield return null;

            // [문 열기] 뒤에 같은 요청이 한 번 더 와도 영업은 한 번만 시작한다.
            yield return OpenDoorAndStartService();
            Assert.That(game.Phase, Is.EqualTo(DayPhase.Service));
            yield return Until(() => s.Guests.Roster != null, "영업 단계에서 명단 열림");
            float firstArrival = s.Guests.Roster.NextArrivalSeconds;
            UIManager.HandleStartBusiness();
            yield return null;
            Assert.That(game.Phase, Is.EqualTo(DayPhase.Service), "두 번째 요청은 거절");
            Assert.That(s.Guests.Roster.NextArrivalSeconds, Is.LessThanOrEqualTo(firstArrival), "입장 시계를 다시 시작하지 않는다");

            // 영업 중 장부 E는 준비 화면을 열지 않는다.
            StandBeside(s, s.Layout.OrderLedger);
            yield return null;
            Assert.That(UIManager.InteractionPrompt.Action, Is.Not.EqualTo("장부 보기"));
            yield return Press(Key.E);
            Assert.That(UIManager.IsPrepScreenOpen, Is.False, "영업 중 장부 E");

            // 영업 중에도 Tab은 수첩을 연다. 수첩이 열려 있어도 시간은 멈추지 않는다.
            yield return Press(Key.Tab);
            Assert.That(notebook.Current, Is.EqualTo(PrepScreen.Notebook), "영업 중 Tab으로 수첩");
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            UIManager.ClosePrepScreen();
        }

        [UnityTest]
        public IEnumerator TheGuestbookStaysClosedAfterServiceAndOpensFromItsObject()
        {
            yield return StartFromTitle();
            var s = FindScene();
            var book = (GuestbookBookView)s.Hud.Guestbook;
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "손님 입장");
            yield return GreetAndSeat(s, s.Guests.Agents[0], 0);
            yield return CookAndServe(s, s.Guests.Agents[0]);
            yield return Until(() => ClosingReached(), "마감");
            Assert.That(BasementComposition.Current.Game.Phase, Is.EqualTo(DayPhase.Closing));
            for (int i = 0; i < 5; i++)
                yield return null;
            Assert.That(book.IsOpen, Is.False, "방명록이 저절로 열리지 않는다");

            // 마감 단계 안내 (홍준우 2026-11-30): 방명록 앞 바닥 고리. 그 위에 서면 방명록 [E]
            var ring = Object.FindAnyObjectByType<FloorRingView>();
            Assert.That(ring && ring.isActiveAndEnabled, Is.True, "마감 단계에 바닥 고리");
            Place(s.Player, new Vector3(ring.transform.position.x, s.Player.transform.position.y, ring.transform.position.z));
            yield return null;
            Assert.That((UIManager.InteractionPrompt.Target, UIManager.InteractionPrompt.Action), Is.EqualTo((s.Layout.Guestbook, "방명록 보기")));
            yield return Press(Key.E);
            Assert.That(book.IsOpen, Is.True, "방명록 E");
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(ClosingReached(), Is.True, "방명록을 열어도 하루 시계는 정지 사유가 없다");
        }


        private static PrepScreenPresenter PrepScreens(PrepScreen screen) =>
            Object.FindObjectsByType<PrepScreenPresenter>().Single(presenter => presenter.Has(screen));

        // 물건에서 식당 가운데(플레이어 시작점) 쪽으로 0.6m 떨어진 바닥에 선다. 높이는 이동 컴포넌트가 바닥에 맞춘다.
        private static bool ClosingReached() => BasementComposition.Current.Game.Phase == DayPhase.Closing;

        // 마감 단계에 방명록을 E로 열고 Esc로 닫아 하루를 마무리한다 (2026-11-30, 마감 확인 버튼을 대체).
        private IEnumerator EndDayByGuestbook()
        {
            var s = FindScene();
            var book = (GuestbookBookView)s.Hud.Guestbook;
            // 마감 확인 버튼은 BasementUI에서 지웠다 (홍준우 2026-11-30, PR #79 인계)
            Assert.That(s.Hud.transform.Find("SettleDay"), Is.Null, "마감 확인 버튼은 없다");
            StandBeside(s, s.Layout.Guestbook);
            yield return null;
            yield return Press(Key.E);
            Assert.That(book.IsOpen, Is.True, "마감 단계 방명록 E");
            Assert.That(ClosingReached(), Is.True, "방명록을 여는 것만으로는 하루가 끝나지 않는다");
            yield return Press(Key.Escape);
            Assert.That(book.IsOpen, Is.False, "Esc로 방명록 닫기");
        }

        private static void StandBeside(Dining s, Transform target)
        {
            var spot = target.position;
            var center = s.Layout.PlayerSpawn.position;
            spot.y = center.y = s.Player.transform.position.y;
            Place(s.Player, Vector3.MoveTowards(spot, center, 0.6f));
        }
    }
}
#endif
