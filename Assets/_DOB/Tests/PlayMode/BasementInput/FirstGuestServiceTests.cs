// FirstGuestServiceTests — 실제 식당·Gameplay 구성에서 첫 방문에 대한 공간 상호작용을 검증한다.
// 의사코드: 모든 자리를 점유하고 먼 거리와 빈 자리 없는 응대를 거절한다. 하나를 비운 뒤 같은 방문으로 재시도한다.
// 응대 페이드/카메라 복귀, 점유석과 손님의 도착 거리, 정확한 좌석 하나와 한 번의 착석 알림·퇴장을 확인한다.
// PF_Player 단독 검사: 손님 서비스 없이 프리팹만 생성해 PlayerInput·Player 맵·보이는 캡슐과 WASD 이동·정지를 확인한다.
// 키 입력은 PlayerInput 사용자를 테스트 키보드·마우스의 Keyboard&Mouse 스킴에만 짝지어 실제(또는 다른) 키보드가 이동을 가로채지 못하게 한다.
// 장치는 씬·프리팹보다 먼저 SetUp에서 만들고, TearDown에서 생성물·씬·장치를 모두 정리한다.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DOB.Manager;
using NUnit.Framework;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DOB.Tests
{
    public sealed class FirstGuestServiceTests
    {
        private const string DemoPath = "Assets/_DOB/01.Scenes/Basement.unity";
        private const string PlayerPrefabPath = "Assets/_DOB/03.Prefabs/Characters/PF_Player.prefab";
        private const string PlayerActionsPath = "Assets/_DOB/08.Data/DOB_PlayerControls.inputactions";
        private const string PlayerMap = "Player";
        // 이동 판정용 허용 오차다. 기획 수치가 아니라 테스트가 방향·정지를 구분하는 기준이다.
        private const float MinimumStep = 0.25f;
        private const float DirectionDot = 0.9f;
        private const float StillTolerance = 0.001f;
        private const string KeyboardMouseScheme = "Keyboard&Mouse";

        private readonly List<GameObject> spawned = new List<GameObject>();
        private BasementTestKeyboard input;
        private Keyboard keyboard;
        private Mouse mouse;
        private Keyboard otherKeyboard;
        private float initialTimeScale;

        // 배치 실행에서도 PC와 같은 Keyboard&Mouse 조합과 장치 짝짓기를 검증하도록
        // 게임 씬이나 PF_Player를 켜기 전에 가상 키보드와 마우스를 먼저 만든다.
        [SetUp]
        public void SetUp()
        {
            initialTimeScale = Time.timeScale;
            spawned.Clear();
            input = new BasementTestKeyboard();
            // 기존 한 손님 흐름은 손님 1명·넉넉한 대기 한도로 검증한다. 여러 손님 테스트는 본문에서 다시 정한다.
            TestGuestRoster.Use(guests: 1);
            keyboard = input.Keyboard;
            mouse = InputSystem.AddDevice<Mouse>("TestMouse");
        }

        // 생성한 오브젝트와 로드한 씬을 Title로 정리한 뒤 추가한 장치와 입력 설정을 되돌린다.
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            try
            {
                foreach (var item in spawned)
                    if (item) UnityEngine.Object.Destroy(item);
                spawned.Clear();
                yield return SceneManager.LoadSceneAsync(SceneComposition.Title, LoadSceneMode.Single);
            }
            finally
            {
                Time.timeScale = initialTimeScale;
                if (otherKeyboard != null && otherKeyboard.added) InputSystem.RemoveDevice(otherKeyboard);
                if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
                input?.Dispose();
                TestGuestRoster.Clear();
                otherKeyboard = null;
                mouse = null;
                keyboard = null;
                input = null;
            }
        }

        // 의사코드:
        // 1. 빈 테스트 씬만 남기고 다른 씬을 내린다. 손님 서비스가 없음을 확인한다.
        // 2. 바닥 콜라이더를 깔고 PF_Player 프리팹을 그 위에 단독으로 생성한다.
        // 3. 루트의 CharacterController, PlayerInput(전용 액션·Player 맵), VisualRoot/ModelSlot 아래 보이는 렌더러를 확인한다.
        // 4. PlayerInput 사용자를 테스트 키보드·마우스의 Keyboard&Mouse 스킴에만 짝짓고 자동 장치 전환을 끈다.
        // 5. 다른 키보드의 D는 무시되는지, 테스트 키보드의 W는 +z, D는 +x로 움직이는지, 키를 떼면 몇 프레임 동안 멈춰 있는지 수평 이동량으로 확인한다.
        [UnityTest]
        public IEnumerator StandalonePlayerPrefabMovesWithItsOwnPlayerInput()
        {
            // 실제 키보드처럼 플레이어보다 먼저 존재하는 다른 키보드다. 자동 짝짓기가 이 장치를 고를 수 있는 상황을 만든다.
            otherKeyboard = InputSystem.AddDevice<Keyboard>("OtherKeyboardStandIn");
            var scene = SceneManager.CreateScene("StandalonePlayerTest");
            SceneManager.SetActiveScene(scene);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var other = SceneManager.GetSceneAt(i);
                if (other != scene && other.isLoaded)
                    yield return SceneManager.UnloadSceneAsync(other);
            }
            Assert.That(UnityEngine.Object.FindAnyObjectByType<FirstGuestService>(), Is.Null, "손님 서비스 없이 단독 검사");

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            spawned.Add(ground);
            ground.transform.localScale = new Vector3(10f, 1f, 10f);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Assert.That(prefab, Is.Not.Null, PlayerPrefabPath);
            var player = UnityEngine.Object.Instantiate(prefab, new Vector3(0f, 0.05f, 0f), Quaternion.identity);
            spawned.Add(player);
            yield return null;

            Assert.That(player.GetComponent<CharacterController>(), Is.Not.Null, "루트 CharacterController");
            var playerInput = player.GetComponent<PlayerInput>();
            Assert.That(playerInput, Is.Not.Null, "루트 PlayerInput");
            AssertPlayerActions(playerInput);
            Assert.That(VisibleRenderer(player.transform), Is.Not.Null, "VisualRoot/ModelSlot 아래 보이는 캡슐 렌더러");

            PairWithTestDevices(playerInput);
            var standIn = otherKeyboard;
            Vector3 start = player.transform.position;
            InputSystem.QueueStateEvent(standIn, new KeyboardState(Key.D));
            yield return Until(() => standIn.dKey.isPressed, "다른 키보드의 D 전달");
            yield return null;
            yield return null;
            Assert.That(Horizontal(player.transform.position - start).magnitude, Is.LessThan(StillTolerance), "다른 키보드는 이동을 가로채지 못함");
            AssertPairedToTestDevices(playerInput, "다른 키보드 입력 뒤에도 짝지은 장치 유지");
            InputSystem.QueueStateEvent(standIn, new KeyboardState());
            yield return null;

            yield return PressAndMeasure(keyboard, Key.W, player.transform, Vector3.forward, "W 전진");
            yield return PressAndMeasure(keyboard, Key.D, player.transform, Vector3.right, "D 오른쪽");
            yield return PressAndMeasure(keyboard, Key.S, player.transform, Vector3.back, "S 후진");
            yield return PressAndMeasure(keyboard, Key.A, player.transform, Vector3.left, "A 왼쪽");
        }

        [UnityTest]
        public IEnumerator KeyboardWDAndEControlTheActualPlayerAndDialogue()
        {
            yield return LoadDemo();
            var layout = FindLayout();
            var player = SceneManager.GetSceneByName(BasementComposition.BaseScene).GetRootGameObjects().Single(root => root.name == "RuntimeCharacters")
                .transform.Find("PF_Player");
            yield return Until(() => FirstGuest() != null, "첫 손님 생성");
            var guest = FirstGuest();
            var dialogue = UnityEngine.Object.FindAnyObjectByType<FirstGuestDialogue>();
            var service = UnityEngine.Object.FindAnyObjectByType<FirstGuestService>();
            var controls = UnityEngine.Object.FindAnyObjectByType<FirstGuestControls>();
            AssertVisibleFromMainCamera(player);
            var playerInput = player.GetComponent<PlayerInput>();
            Assert.That(playerInput, Is.Not.Null, "게임 플레이어의 PlayerInput");
            AssertPlayerActions(playerInput);
            try
            {
                PairWithTestDevices(playerInput);
                var moveAction = playerInput.actions.FindAction("Player/Move", true);
                Assert.That(moveAction.enabled, Is.True, "플레이어 Player/Move 액션 활성화");
                Assert.That(playerInput.actions.FindAction("Player/Interact", true).enabled, Is.True,
                    "플레이어 Player/Interact 액션 활성화");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                yield return Until(() => keyboard.wKey.isPressed, "가상 키보드의 W 입력 전달");
                Assert.That(controls.Move.y, Is.GreaterThan(0.9f), "W 바인딩에서 전진 입력 읽기");
                Vector3 start = player.position;
                yield return Until(() => (player.position - start).magnitude > 0.25f, "W 키로 실제 이동");
                Vector3 forward = Vector3.ProjectOnPlane(Camera.main.transform.forward, Vector3.up).normalized;
                Assert.That(Vector3.Dot((player.position - start).normalized, forward), Is.GreaterThan(0.9f));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D));
                yield return Until(() => keyboard.dKey.isPressed, "가상 키보드의 D 입력 전달");
                Assert.That(controls.Move.x, Is.GreaterThan(0.9f), "D 바인딩에서 오른쪽 입력 읽기");
                start = player.position;
                yield return Until(() => (player.position - start).magnitude > 0.25f, "D 키로 실제 이동");
                Assert.That(Vector3.Dot((player.position - start).normalized, Vector3.Cross(Vector3.up, forward)),
                    Is.GreaterThan(0.9f));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;

                yield return Until(() => service.IsWaitingToGreet && guest.position == layout.GreetingPoint.position, "입장");
                PlacePlayer(player.GetComponent<CharacterController>(), guest.position + Vector3.right * 0.9f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
                yield return Until(() => Time.timeScale == 0f, "ESC로 일시정지");
                start = player.position;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E, Key.W));
                yield return null;
                yield return null;
                Assert.That(dialogue.BlocksWorldInput, Is.False, "일시정지 중 E 입력");
                Assert.That(Vector3.Distance(start, player.position), Is.LessThan(0.001f), "일시정지 중 W 입력");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
                yield return Until(() => Time.timeScale == initialTimeScale, "ESC로 영업 복귀");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
                yield return Until(() => dialogue.BlocksWorldInput, "E 키로 실제 응대 화면 열기");
                start = player.position;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                yield return null;
                yield return null;
                Assert.That(Vector3.Distance(start, player.position), Is.LessThan(0.001f), "응대 중 이동 잠금");
            }
            finally
            {
                Time.timeScale = initialTimeScale;
            }
            yield return SceneManager.LoadSceneAsync(SceneComposition.Title);
            yield return null;
            Assert.That(SceneManager.GetSceneByName(BasementComposition.UiScene).isLoaded, Is.False);
            Assert.That(SceneManager.GetSceneByName(BasementComposition.RestaurantScene).isLoaded, Is.False);
            Assert.That(UnityEngine.Object.FindAnyObjectByType<FirstGuestDialogue>(), Is.Null);
            yield return LoadDemo();
            var scenes = Enumerable.Range(0, SceneManager.sceneCount).Select(index => SceneManager.GetSceneAt(index).name);
            CollectionAssert.AreEquivalent(new[] { BasementComposition.BaseScene, BasementComposition.UiScene, BasementComposition.RestaurantScene }, scenes);
            Assert.That(UnityEngine.Object.FindObjectsByType<EventSystem>().Length, Is.EqualTo(1));
            Assert.That(UnityEngine.Object.FindObjectsByType<Camera>().Length, Is.EqualTo(1));
            Assert.That(UnityEngine.Object.FindAnyObjectByType<FirstGuestDialogue>().BlocksWorldInput, Is.False);
            yield return SceneManager.LoadSceneAsync(SceneComposition.Title);
        }

        // 입력 검수 (홍준우 2026-11-28): 영업 중 방명록 책이 덮고 있으면 E 안내가 숨으므로 E·W가 뒤에서 응대·이동을 하지 않는다.
        // Esc는 ESC 메뉴를 열지 않고 방명록만 닫고, 닫힌 뒤에는 E가 다시 응대를 연다.
        [UnityTest]
        public IEnumerator GuestbookOverServiceBlocksWorldInputAndEscClosesOnlyIt()
        {
            yield return LoadDemo();
            var layout = FindLayout();
            var player = SceneManager.GetSceneByName(BasementComposition.BaseScene).GetRootGameObjects().Single(root => root.name == "RuntimeCharacters")
                .transform.Find("PF_Player");
            yield return Until(() => FirstGuest() != null, "첫 손님 생성");
            var guest = FirstGuest();
            var dialogue = UnityEngine.Object.FindAnyObjectByType<FirstGuestDialogue>();
            var service = UnityEngine.Object.FindAnyObjectByType<FirstGuestService>();
            PairWithTestDevices(player.GetComponent<PlayerInput>());
            var book = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_DOB/03.Prefabs/UI/PF_Guestbook.prefab"));
            spawned.Add(book);
            var bookView = book.GetComponentInChildren<DOB.UI.GuestbookBookView>(true);
            bookView.Closed += bookView.Hide; // DayFlowPresenter와 같은 연결

            yield return Until(() => service.IsWaitingToGreet && guest.position == layout.GreetingPoint.position, "입장");
            PlacePlayer(player.GetComponent<CharacterController>(), guest.position + Vector3.right * 0.9f);
            bookView.Show(new[] { new DOB.UI.GuestbookLineData("하루", "잘 먹었어요") });
            Assert.That(UIManager.IsScreenOpen, Is.True, "방명록이 화면으로 잡힘");
            Vector3 start = player.position;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E, Key.W));
            for (int i = 0; i < 5; i++)
                yield return null;
            Assert.That(dialogue.BlocksWorldInput, Is.False, "방명록 뒤 E 입력");
            Assert.That(Vector3.Distance(start, player.position), Is.LessThan(StillTolerance), "방명록 뒤 W 입력");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
            yield return Until(() => !bookView.IsOpen, "Esc로 방명록 닫기");
            Assert.That(BasementPauseMenu.IsPaused, Is.False, "같은 Esc로 ESC 메뉴를 열지 않음");
            Assert.That(Time.timeScale, Is.EqualTo(initialTimeScale));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
            yield return Until(() => dialogue.BlocksWorldInput, "닫은 뒤 E로 응대 열기");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return SceneManager.LoadSceneAsync(SceneComposition.Title);
        }

        // 쪽 넘김 연출 (홍준우 2026-11-30): 종이가 넘어가는 동안 두 번째 누름은 무시해 한 면만 넘어가고, 끝나면 글자가 다시 다 보인다.
        [UnityTest]
        public IEnumerator GuestbookPageFlipTurnsOneSpreadAndIgnoresClicksMidFlip()
        {
            var book = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_DOB/03.Prefabs/UI/PF_Guestbook.prefab"));
            spawned.Add(book);
            var view = book.GetComponentInChildren<DOB.UI.GuestbookBookView>(true);
            view.Show(Enumerable.Range(1, 5).Select(day => new DOB.UI.GuestbookLineData("하루", "글 " + day, day)).ToArray());
            var page = book.transform.Find("Guestbook/Book/LeftPage");
            var title = page.Find("GuestName").GetComponent<TMPro.TMP_Text>();
            var leaf = book.GetComponentInChildren<DOB.UI.PageCurlGraphic>(true).gameObject;
            Assert.That(title.text, Is.EqualTo("5일차"), "가장 최근 면");

            var prev = book.transform.Find("Guestbook/Book/PrevPage").GetComponent<Button>();
            prev.onClick.Invoke();
            prev.onClick.Invoke();
            Assert.That(leaf.activeSelf, Is.True, "종이가 넘어간다");
            yield return Until(() => !leaf.activeSelf, "넘김 끝");
            Assert.That(title.text, Is.EqualTo("3일차"), "넘기는 중 두 번째 누름은 무시");
            Assert.That(page.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f), "넘긴 뒤 글자가 다 보임");
        }

        // 방명록 빈 쪽 (시안 2026-11-30): 오늘 글이 없으면 「N일차」 쪽에 안내를 적고, 오늘 글이 있으면 빈 쪽을 더하지 않는다.
        [Test]
        public void GuestbookShowsAnEmptyTodayPageOnlyWhenTodayHasNoLines()
        {
            var book = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_DOB/03.Prefabs/UI/PF_Guestbook.prefab"));
            spawned.Add(book);
            var view = book.GetComponentInChildren<DOB.UI.GuestbookBookView>(true);
            var right = book.transform.Find("Guestbook/Book/RightPage");
            var lines = new[] { new DOB.UI.GuestbookLineData("하루", "잘 먹었어요", 1) };

            view.Show(lines, 2);
            Assert.That(right.Find("GuestName").GetComponent<TMPro.TMP_Text>().text, Is.EqualTo("2일차"));
            StringAssert.Contains("오늘은 남긴 글이 없어요", right.Find("Line").GetComponent<TMPro.TMP_Text>().text);

            view.Show(lines, 1);
            Assert.That(right.Find("GuestName").GetComponent<TMPro.TMP_Text>().text, Is.Empty, "오늘 글이 있으면 빈 쪽 없음");
        }

        // 레시피 책 「신규」 (홍준우 2026-11-30): 플레이 중 알아낸 레시피에만 붙고, 자세히 보면 떨어진다. 처음부터 열린 레시피 · 잠긴 레시피에는 없다.
        [UnityTest]
        public IEnumerator RecipeBookMarksOnlyLearnedRecipesUntilTheyAreOpened()
        {
            var shop = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_DOB/03.Prefabs/UI/PF_Notebook.prefab"));
            spawned.Add(shop);
            var notebook = shop.transform.Find("Content/Notebook");
            notebook.gameObject.SetActive(true);
            var book = notebook.GetComponentInChildren<DOB.UI.RecipeBookView>(true);
            book.gameObject.SetActive(true);
            string learnedId = "Test_" + Guid.NewGuid().ToString("N"); // 실행 동안 본 레시피 기록과 겹치지 않게
            book.Show(new DOB.UI.PrepViewData
            {
                recipes = new[]
                {
                    new DOB.UI.RecipeItemData { id = "Test_Start", name = "처음", unlocked = true },
                    new DOB.UI.RecipeItemData { id = learnedId, name = "알아냄", unlocked = true, learned = true },
                    new DOB.UI.RecipeItemData { id = "Test_Locked", name = "잠김", unlocked = false, learned = true },
                },
            });
            yield return null;
            var rows = book.GetComponentsInChildren<DOB.UI.RecipeRowView>(false);
            bool Tagged(int i) => rows[i].transform.Find("NewTag").gameObject.activeSelf;
            Assert.That(new[] { Tagged(0), Tagged(1), Tagged(2) }, Is.EqualTo(new[] { false, true, false }));
            // 줄을 누르면 부르는 자세히 보기를 직접 부른다 (수첩 프리팹 전체의 입력 흐름은 이 검사 범위 밖)
            typeof(DOB.UI.RecipeBookView).GetMethod("ShowDetail", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(book, new object[] { 1 });
            Assert.That(Tagged(1), Is.False, "열어 보면 「신규」를 뗀다");
        }

        // 시장 금화 부족 (홍준우 2026-11-30): 금화를 넘는 [+]는 더하지 않고 「금화가 모자라요」를 보이며 지갑을 흔든다.
        [UnityTest]
        public IEnumerator MarketPlusBeyondGoldIsRejectedWithANotice()
        {
            var shop = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_DOB/03.Prefabs/UI/PF_Shop.prefab"));
            spawned.Add(shop);
            var market = shop.GetComponentInChildren<DOB.UI.MarketView>(true);
            market.gameObject.SetActive(true);
            market.Show(new DOB.UI.PrepViewData { gold = 3, spices = new[] { new DOB.UI.SpiceItemData { id = "garlic", name = "마늘", price = 2 } } });
            yield return null;
            var change = typeof(DOB.UI.MarketView).GetMethod("ChangeQuantity", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var spice = new DOB.UI.SpiceItemData { id = "garlic", price = 2 };
            change.Invoke(market, new object[] { spice, 1 });
            change.Invoke(market, new object[] { spice, 1 });
            var texts = market.GetComponentsInChildren<TMPro.TMP_Text>(false).Select(t => t.text).ToArray();
            Assert.That(texts, Has.Member("금화 2개"), "한 개만 담김 (합계)");
            Assert.That(texts, Has.Member("금화가 모자라요."));
        }

        // 아침 보고 카엘 그림 (홍준우 2026-11-30): 그날 일러스트가 없으면 펼친 손님의 결과에 맞는 카엘 그림을 보인다.
        [UnityTest]
        public IEnumerator MorningReportShowsKaelForTheOpenedGuestsResult()
        {
            var go = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_DOB/03.Prefabs/UI/PF_ReturnReport.prefab"));
            spawned.Add(go);
            var view = go.GetComponentInChildren<DOB.UI.ReturnReportView>(true);
            view.Show(new DOB.UI.MorningReportData(2, 50, 2));
            view.ShowReport(new DOB.UI.ReturnReportViewData
            {
                guests = new[]
                {
                    new DOB.UI.ReturnGuestData { guestId = "a", visitId = "v1", name = "하루", result = DOB.UI.ReturnResult.Success },
                    new DOB.UI.ReturnGuestData { guestId = "b", visitId = "v2", name = "보리", result = DOB.UI.ReturnResult.GreatFailure },
                },
            });
            yield return null;
            var picture = go.transform.Find("Content/Window/Illustration").GetComponent<Image>();
            Assert.That(picture.sprite ? picture.sprite.name : null, Is.EqualTo("T_UI_Return_Kael_Success"));
            ((Button)new SerializedObject(view).FindProperty("nextButton").objectReferenceValue).onClick.Invoke();
            yield return null;
            Assert.That(picture.sprite ? picture.sprite.name : null, Is.EqualTo("T_UI_Return_Kael_Injured"), "다음 손님(부상)");
        }

        private static IEnumerator LoadDemo()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(DemoPath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return Until(() => SceneManager.GetSceneByName(BasementComposition.UiScene).isLoaded
                && SceneManager.GetSceneByName(BasementComposition.RestaurantScene).isLoaded && !SceneManager.GetSceneByName("Loading").isLoaded,
                "Basement 월드와 UI 조합 로드");
            yield return OpenDoorForService();
            yield return Until(() => UnityEngine.Object.FindAnyObjectByType<FirstGuestService>() is FirstGuestService service
                && service.isActiveAndEnabled && !string.IsNullOrEmpty(service.VisitId), "개점 후 첫 방문");
            yield return null;
        }

        // 1일차는 준비부터 연다(첫 본영업 준비). 손님을 기다리기 전에 입구 문패 [문 열기]로 영업을 시작한다.
        // 이미 영업 중이면 그대로 둔다.
        private static IEnumerator OpenDoorForService()
        {
            yield return Until(() => BasementComposition.Current && BasementComposition.Current.Game && BasementComposition.Current.Game.IsReady, "하루 진행 준비");
            var game = BasementComposition.Current.Game;
            if (game.Phase == DOB.Define.DayPhase.Service) yield break;
            yield return Until(() => game.Phase == DOB.Define.DayPhase.Preparation, "1일차 준비 단계");
            yield return Until(() => UIManager.OpenPrepScreen(DOB.UI.PrepScreen.DoorSign), "입구 문패 화면 열기");
            Button open = null;
            yield return Until(() => (open = UnityEngine.Object.FindObjectsByType<Button>()
                .FirstOrDefault(b => b.name == "OpenButton" && b.isActiveAndEnabled && b.IsInteractable())) != null, "문 열기 버튼");
            open.onClick.Invoke();
            // 팻말이 뒤집힌 뒤에 [문 열기]를 알린다 (DoorSignView 연출).
            yield return Until(() => game.Phase == DOB.Define.DayPhase.Service, "문 열기로 영업 시작");
        }

        [UnityTest]
        public IEnumerator FirstVisitCanOnlyTakeTheNearbyFreeSeatAndLeaveOnce()
        {
            yield return LoadDemo();

            var layout = FindLayout();
            var service = UnityEngine.Object.FindAnyObjectByType<FirstGuestService>();
            var presenter = UnityEngine.Object.FindAnyObjectByType<FirstGuestDialogue>();
            Assert.That(layout && service && presenter, Is.True, "공용 Gameplay의 첫 손님 연결");
            var runtime = SceneManager.GetSceneByName(BasementComposition.BaseScene).GetRootGameObjects()
                .Single(item => item.name == "RuntimeCharacters").transform;
            var player = runtime.Find("PF_Player").GetComponent<CharacterController>();
            yield return Until(() => FirstGuest() != null, "첫 손님 생성");
            var guest = FirstGuest();
            var camera = Camera.main.transform;
            // 전경은 플레이어를 따라가는 추적 카메라다. 줌아웃 뒤 메인 카메라가 그 카메라와 같은 자리로 돌아오는지 본다.
            var overhead = GameObject.Find("FollowCamera").transform;
            yield return Until(() => service.IsWaitingToGreet && guest.position == layout.GreetingPoint.position, "입장");

            Assert.That(service.TryInteract(), Is.False, "멀리서 손님을 열 수 없어야 함");
            for (int i = 0; i < 3; i++)
                Assert.That(layout.TryAssign(i, "other_visit_" + i), Is.True);
            Assert.That(layout.HasFreeSeat(), Is.False);

            PlacePlayer(player, guest.position + Vector3.right * 0.9f);
            Assert.That(service.IsNearPlayer(guest), Is.True, "플레이어와 대기 손님이 응대 거리 안에 있어야 함");
            Assert.That(presenter.FirstGuestId, Is.EqualTo("tutorial_guest_01"), "응대 프로필 연결");
            Assert.That(service.TryInteract(), Is.True, "대기 손님 앞에서 응대를 여는 E 요청");
            Assert.That(service.TryInteract(), Is.False, "줌인 중 E 연타");
            Assert.That(presenter.BlocksWorldInput, Is.False, "줌인이 끝나기 전에는 응대 화면을 열지 않음");
            yield return Until(() => presenter.BlocksWorldInput, "줌인 후 응대 화면 생성");
            var follow = DialogueElement("FollowButton").GetComponent<Button>();
            var close = DialogueElement("CloseButton").GetComponent<Button>();
            var fade = DialogueElement("FadeOverlay").GetComponent<Image>();
            yield return Until(() => follow.isActiveAndEnabled && !fade.raycastTarget, "첫 응대 화면 열기");
            // 플레이어는 손님 옆에 서 있지만 카메라는 손님 얼굴 정면에서 얼굴을 바라봐야 한다.
            var toCamera = camera.position - guest.Find("Anchors/FacePoint").position;
            Assert.That(Vector3.Dot(toCamera, guest.forward), Is.GreaterThan(0.05f), "카메라가 손님 얼굴 앞");
            Assert.That(Vector3.Cross(toCamera, guest.forward).magnitude, Is.LessThan(0.01f), "카메라가 얼굴 정면 축 위");
            Assert.That(Vector3.Angle(camera.forward, -guest.forward), Is.LessThan(0.5f), "카메라가 얼굴을 바라봄");

            follow.onClick.Invoke();
            Assert.That(DialogueElement("NoticeText").gameObject.activeInHierarchy, Is.True, "만석 거절 안내");
            close.onClick.Invoke();
            yield return Until(() => !presenter.BlocksWorldInput, "닫기");
            Assert.That(service.TryInteract(), Is.False, "줌아웃 중 E");
            yield return Until(() => Vector3.Distance(overhead.position, camera.position) < 0.001f
                && Quaternion.Angle(overhead.rotation, camera.rotation) < 0.01f, "줌아웃 후 전경 복귀");
            var hud = UnityEngine.Object.FindAnyObjectByType<BasementHud>();
            yield return Until(() => hud.Guidance.text.Contains("손님을 맞이"), "줌아웃 입력 잠금 종료");

            layout.Release(1, "stale_visit");
            Assert.That(layout.IsOccupied(1), Is.True);
            layout.Release(1, "other_visit_1");
            Assert.That(layout.TryAssign(1, "other_visit_0"), Is.False, "한 방문에 좌석 두 개를 배정할 수 없음");

            Assert.That(service.TryInteract(), Is.True);
            yield return Until(() => presenter.BlocksWorldInput, "줌인 후 응대 다시 생성");
            follow = DialogueElement("FollowButton").GetComponent<Button>();
            fade = DialogueElement("FadeOverlay").GetComponent<Image>();
            yield return Until(() => follow.isActiveAndEnabled && !fade.raycastTarget, "응대 다시 열기");
            follow.onClick.Invoke();
            follow.onClick.Invoke();
            yield return Until(() => !presenter.BlocksWorldInput, "동행 수락 후 응대 닫기");

            var occupied = layout.GetSeat(0);
            var chosen = layout.GetSeat(1);
            PlacePlayer(player, chosen.position);
            Assert.That(service.TryInteract(), Is.False, "따라오는 손님이 먼 상태");
            PlacePlayer(player, occupied.position + Vector3.back * 0.6f);
            yield return Until(() => Vector3.Distance(guest.position, occupied.position) < 1.6f, "점유석 근처 도착");
            Assert.That(service.TryInteract(), Is.False, "다른 방문이 사용하는 자리");
            PlacePlayer(player, chosen.position + Vector3.back * 0.6f);
            yield return Until(() => Vector3.Distance(guest.position, chosen.position) < 1.6f, "빈 자리 근처 도착");

            int notifications = 0;
            service.GuestSeated += (visit, seat) =>
            {
                Assert.That(visit, Is.EqualTo(service.VisitId));
                Assert.That(seat, Is.SameAs(chosen));
                notifications++;
            };
            Assert.That(service.TryInteract(), Is.True);
            Assert.That(service.TryInteract(), Is.False, "의자로 걷는 동안 중복 착석");
            yield return Until(() => service.IsSeated, "의자에 도착");
            Assert.That(service.SeatedAt, Is.SameAs(chosen));
            // 손님은 외형 프리팹의 착석 보정만큼 의자 반대 방향·위·앞으로 옮겨 앉는다(GuestAgent.SitAt).
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var agent = guest.GetComponent<GuestAgent>();
            float seatHeight = (float)typeof(GuestAgent).GetField("seatHeight", flags).GetValue(agent);
            float seatForward = (float)typeof(GuestAgent).GetField("seatForward", flags).GetValue(agent);
            var back = Vector3.ProjectOnPlane(-chosen.forward, Vector3.up).normalized;
            Assert.That(Vector3.Distance(guest.position, chosen.position + Vector3.up * seatHeight + back * seatForward), Is.LessThan(0.01f));
            Assert.That(notifications, Is.EqualTo(1));

            Assert.That(service.TryDepartForDungeon("stale_visit"), Is.False);
            Assert.That(layout.IsOccupied(1), Is.True);
            string visitId = service.VisitId;
            Assert.That(service.TryDepartForDungeon(visitId), Is.True);
            Assert.That(service.TryDepartForDungeon(visitId), Is.False);
            Assert.That(layout.IsOccupied(1), Is.False);
            yield return Until(() => !guest.gameObject.activeSelf, "계단으로 퇴장");
            // 계단 점이 있으면 마지막 점(계단 안쪽)까지 내려간 뒤 사라진다.
            var lastStairs = layout.StairsDownCount > 0 ? layout.StairsDown(layout.StairsDownCount - 1) : layout.StairsExit;
            Assert.That(Vector3.Distance(guest.position, lastStairs.position), Is.LessThan(0.01f));
            yield return SceneManager.LoadSceneAsync(SceneComposition.Title);
        }

        private static void AssertPlayerActions(PlayerInput playerInput)
        {
            var playerActions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(PlayerActionsPath);
            Assert.That(playerActions, Is.Not.Null, PlayerActionsPath);
            Assert.That(playerInput.actions, Is.Not.Null, "PlayerInput 액션 자산 연결");
            Assert.That(playerInput.actions, Is.Not.SameAs(InputSystem.actions), "UI와 플레이어의 액션 수명을 분리한다");
            // PlayerInput은 여러 플레이어를 위해 자산을 복제할 수 있으므로 같은 원본의 맵 ID로 비교한다.
            Assert.That(playerInput.actions.FindActionMap(PlayerMap, true).id, Is.EqualTo(playerActions.FindActionMap(PlayerMap, true).id),
                "플레이어 전용 액션 사용");
            Assert.That(playerInput.defaultActionMap, Is.EqualTo(PlayerMap));
            Assert.That(playerInput.currentActionMap?.name, Is.EqualTo(PlayerMap));
        }

        // 테스트 키보드·마우스만 이 플레이어의 Keyboard&Mouse 장치로 남긴다. 자동 전환을 끄지 않으면 다른 키보드 입력이 장치를 바꿀 수 있다.
        private void PairWithTestDevices(PlayerInput playerInput)
        {
            Assert.That(playerInput.user.valid, Is.True, "PlayerInput user valid");
            playerInput.neverAutoSwitchControlSchemes = true;
            playerInput.SwitchCurrentControlScheme(KeyboardMouseScheme, keyboard, mouse);
            Assert.That(playerInput.currentControlScheme, Is.EqualTo(KeyboardMouseScheme));
            AssertPairedToTestDevices(playerInput, "테스트 키보드·마우스만 짝지음");
        }

        private void AssertPairedToTestDevices(PlayerInput playerInput, string step) =>
            CollectionAssert.AreEquivalent(new InputDevice[] { keyboard, mouse }, playerInput.user.pairedDevices.ToArray(), step);

        // player-grounding (PR #51 버그): 걷는 동안 바닥 높이를 지키고, y 1.88로 떠오르면 입력이 없어도·응대 중이어도 한 프레임 뒤 바닥으로 돌아온다.
        [UnityTest]
        public IEnumerator ThePlayerStaysOnTheFloorAndDropsBackWhenLiftedEvenWithoutInputOrWhileTalking()
        {
            yield return LoadDemo();
            var layout = FindLayout();
            var player = SceneManager.GetSceneByName(BasementComposition.BaseScene).GetRootGameObjects().Single(root => root.name == "RuntimeCharacters")
                .transform.Find("PF_Player");
            yield return Until(() => FirstGuest() != null, "첫 손님 생성");
            var guest = FirstGuest();
            var body = player.GetComponent<CharacterController>();
            var dialogue = UnityEngine.Object.FindAnyObjectByType<FirstGuestDialogue>();
            var service = UnityEngine.Object.FindAnyObjectByType<FirstGuestService>();
            float ground = layout.GroundedPivotY(body.center.y - body.height / 2f);
            Assert.That(player.position.y, Is.EqualTo(ground).Within(0.01f), "시작 높이는 바닥 높이");
            try
            {
                PairWithTestDevices(player.GetComponent<PlayerInput>());
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                yield return Until(() => keyboard.wKey.isPressed, "W 입력 전달");
                Vector3 start = player.position;
                float drift = 0f;
                while (Horizontal(player.position - start).magnitude < MinimumStep)
                {
                    yield return null;
                    drift = Mathf.Max(drift, Mathf.Abs(player.position.y - ground));
                }
                Assert.That(drift, Is.LessThanOrEqualTo(0.011f), "걷는 동안 바닥 높이를 지킨다");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return Until(() => !keyboard.wKey.isPressed, "W 뗌");

                // 손님 캡슐 꼭대기(1.80) + 피부 두께(0.08)로 떠오른 상태를 만든다.
                Vector3 lifted = new Vector3(player.position.x, 1.88f, player.position.z);
                PlacePlayer(body, lifted);
                yield return null;
                Assert.That(player.position.y, Is.EqualTo(ground).Within(0.01f), "입력이 없어도 한 프레임 뒤 바닥으로");
                Assert.That(Horizontal(player.position - lifted).magnitude, Is.LessThan(StillTolerance), "수평 위치는 그대로");

                yield return Until(() => service.IsWaitingToGreet && guest.position == layout.GreetingPoint.position, "입장");
                PlacePlayer(body, guest.position + Vector3.right * 0.9f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
                yield return Until(() => dialogue.BlocksWorldInput, "E 키로 응대 화면 열기");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                lifted = new Vector3(player.position.x, 1.88f, player.position.z);
                PlacePlayer(body, lifted);
                yield return null;
                yield return null;
                Assert.That(player.position.y, Is.EqualTo(ground).Within(0.01f), "응대 중에도 높이는 바닥으로");
                Assert.That(Horizontal(player.position - lifted).magnitude, Is.LessThan(StillTolerance), "응대 중 수평 이동은 잠긴 채");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
            }
            finally
            {
                Time.timeScale = initialTimeScale;
            }
        }

        private static IEnumerator PressAndMeasure(Keyboard keyboard, Key key, Transform player, Vector3 direction, string step)
        {
            Vector3 start = player.position;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return Until(() => keyboard[key].isPressed, step + " 키 전달");
            yield return Until(() => Horizontal(player.position - start).magnitude > MinimumStep, step + " 이동");
            Assert.That(Vector3.Dot(Horizontal(player.position - start).normalized, direction), Is.GreaterThan(DirectionDot), step + " 방향");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return Until(() => !keyboard[key].isPressed, step + " 키 뗌");
            yield return null;
            Vector3 released = player.position;
            for (int i = 0; i < 5; i++)
                yield return null;
            Assert.That(Horizontal(player.position - released).magnitude, Is.LessThan(StillTolerance), step + " 뗀 뒤 정지");
        }

        private static Vector3 Horizontal(Vector3 delta) => new Vector3(delta.x, 0f, delta.z);

        private static Renderer VisibleRenderer(Transform player)
        {
            var slot = player.Find("VisualRoot/ModelSlot");
            return slot ? slot.GetComponentsInChildren<Renderer>().FirstOrDefault(item => item.enabled && item.gameObject.activeInHierarchy) : null;
        }

        // 시작 위치에서 캡슐이 메인 카메라 시야 안에 있고, 카메라와 캡슐 중심 사이를 다른 충돌체가 가리지 않는지 본다.
        private static void AssertVisibleFromMainCamera(Transform player)
        {
            var camera = Camera.main;
            Assert.That(camera, Is.Not.Null, "메인 카메라");
            var renderer = VisibleRenderer(player);
            Assert.That(renderer, Is.Not.Null, "게임 플레이어의 보이는 렌더러");
            Assert.That(GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(camera), renderer.bounds), Is.True,
                "시작 위치의 플레이어가 카메라 시야 안");
            if (Physics.Linecast(camera.transform.position, renderer.bounds.center, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                Assert.That(hit.transform.IsChildOf(player), Is.True, "카메라와 플레이어 사이를 가리는 물체: " + hit.collider.name);
        }

        private static void PlacePlayer(CharacterController controller, Vector3 position)
        {
            controller.enabled = false;
            controller.transform.position = position;
            controller.enabled = true;
        }

        // 요리 화면·상점 등도 CloseButton을 가지므로 응대 화면(GuestDialogueView, 테스트가 참조하지 않는 DOB.UI) 안에서만 찾는다.
        private static Transform DialogueElement(string name) => SceneManager.GetSceneByName(BasementComposition.UiScene).GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<Transform>(true))
            .Single(item => item.name == name && item.GetComponentsInParent<MonoBehaviour>(true).Any(m => m.GetType().Name == "GuestDialogueView"));

        private static RestaurantLayout FindLayout() => SceneManager.GetSceneByName(BasementComposition.RestaurantScene).GetRootGameObjects()
            .Single(root => root.name == "LayoutAnchors").GetComponent<RestaurantLayout>();

        // 손님은 입장할 때 외형 프리팹으로 생성된다(씬의 PF_Guest는 꺼 둔 기본 외형). 첫 손님은 GuestManager의 첫 에이전트다.
        private static Transform FirstGuest()
        {
            var guests = UnityEngine.Object.FindAnyObjectByType<GuestManager>();
            return guests && guests.Agents.Count > 0 ? guests.Agents[0].transform : null;
        }

        private static IEnumerator Until(Func<bool> condition, string step)
        {
            float deadline = Time.realtimeSinceStartup + 30f;
            while (!condition() && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(condition(), Is.True, step);
        }
    }
}
#endif
