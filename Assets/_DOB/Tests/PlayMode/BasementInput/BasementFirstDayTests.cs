#if UNITY_EDITOR
// 격리한 저장 경로에서 실제 Title 씬과 포인터 레이캐스트·키 입력을 사용해 새 게임, 이어하기, 첫 방문, 서빙, 다음 날 준비까지 연다.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        private const string SaveVariable = "DOB_BASEMENT_SAVE_DIR";
        private const string TitleScene = "Title";
        private const string TitlePath = "Assets/_DOB/01.Scenes/Title.unity";
        private static readonly List<RaycastResult> RaycastHits = new List<RaycastResult>();
        private readonly List<string> loadedScenes = new List<string>();
        private string previousDirectory;
        private string directory;
        private BasementTestKeyboard input;
        private float previousTimeScale;

        [SetUp]
        public void SetUp()
        {
            previousDirectory = Environment.GetEnvironmentVariable(SaveVariable);
            directory = Path.Combine(Path.GetTempPath(), "DOB-FirstDayTest-" + Guid.NewGuid().ToString("N"));
            Environment.SetEnvironmentVariable(SaveVariable, directory);
            previousTimeScale = Time.timeScale;
            Time.timeScale = 1f;
            // 프레임마다 게임 시간 1/60초가 흐르게 해, 걷기·조리·대기를 실제 시간으로 기다리지 않는다(전체 20분 → 수 분). 일시 정지(timeScale 0)는 그대로 멈춘다.
            Time.captureFramerate = 60;
            loadedScenes.Clear();
            SceneManager.sceneLoaded += RecordScene;
            input = new BasementTestKeyboard();
            // 기존 한 손님 흐름은 손님 1명·넉넉한 대기 한도로 검증한다. 여러 손님 테스트는 본문에서 다시 정한다.
            TestGuestRoster.Use(guests: 1);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            SceneManager.sceneLoaded -= RecordScene;
            try
            {
                yield return SceneManager.LoadSceneAsync(TitlePath, LoadSceneMode.Single);
            }
            finally
            {
                Time.captureFramerate = 0;
                Time.timeScale = previousTimeScale;
                input?.Dispose();
                TestGuestRoster.Clear();
                Environment.SetEnvironmentVariable(SaveVariable, previousDirectory);
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        [UnityTest]
        public IEnumerator FreshStartWithoutSaveHidesContinue()
        {
            yield return LoadTitle();
            var continueButton = TitleButton("ContinueButton");
            Assert.That(continueButton, Is.Not.Null, "Title에 ContinueButton이 있어야 한다");
            Assert.That(continueButton.gameObject.activeInHierarchy, Is.False, "저장이 없으면 이어하기를 숨긴다");
            Assert.That(FindActiveButton("NewGameButton"), Is.Not.Null, "새 게임 버튼은 보인다");
            Assert.That(Directory.Exists(directory) && Directory.GetFiles(directory, "*.json").Length > 0, Is.False,
                "타이틀 표시만으로 저장 슬롯을 만들지 않는다");
        }

        [UnityTest]
        public IEnumerator NewGameGoesThroughLoadingToRestaurantAndUi()
        {
            // found-clues: 앞선 플레이의 수첩이 메모리에 남아 있어도 새 게임의 수첩은 빈 채로 시작한다.
            NotebookRecord.Session.Add("stale-guest", new FoundClue { key = "line:stale", tag = "남은 단서" }, null, null, null);
            yield return StartFromTitle();
            Assert.That(NotebookRecord.Session.AllClues(), Is.Empty, "새 게임 수첩은 비어 있다");
            Assert.That(SceneManager.GetSceneByName(TitleScene).isLoaded, Is.False, "Title은 게임 진입 후 남지 않는다");
            Assert.That(SceneManager.GetSceneByName(BasementComposition.BaseScene).isLoaded, Is.True);
            Assert.That(SceneManager.GetSceneByName(BasementComposition.RestaurantScene).isLoaded, Is.True);
            Assert.That(SceneManager.GetSceneByName(BasementComposition.UiScene).isLoaded, Is.True);
            // camera-bounds: 지금 식당과 처음 넣은 여백이면 카메라 이동 범위는 이 변경 전과 같다.
            yield return AssertCameraBounds(CameraBoundsBefore, "새 게임");
        }

        [UnityTest]
        public IEnumerator NewGameServesTheGeneratedGuestAndOpensTheAutosavedSecondDay()
        {
            yield return StartFromTitle();
            var service = UnityEngine.Object.FindAnyObjectByType<FirstGuestService>();
            var kitchen = UnityEngine.Object.FindAnyObjectByType<FirstGuestKitchen>();
            var hud = UnityEngine.Object.FindAnyObjectByType<BasementHud>();
            var layout = UnityEngine.Object.FindAnyObjectByType<RestaurantLayout>();
            var actors = SceneManager.GetSceneByName(BasementComposition.BaseScene).GetRootGameObjects()
                .Single(obj => obj.name == "RuntimeCharacters").transform;
            var player = actors.Find("PF_Player").GetComponent<CharacterController>();
            yield return Until(() => FirstGuest() != null, "첫 손님 생성");
            var guest = FirstGuest();
            string firstVisit = service.VisitId;
            var visit = service.CurrentVisit;
            Assert.That(visit, Is.Not.Null);
            Assert.That(visit.VisitId, Is.EqualTo(firstVisit));
            Assert.That(visit.GuestId, Is.EqualTo(service.GuestId).And.Not.EqualTo(hud.Dialogue.FirstGuestId));
            Assert.That(visit.GuestName, Is.Not.Empty);
            string servedVisit = null, servedName = null, servedLine = null;
            kitchen.Served += meal => { servedVisit = meal.VisitId; servedName = meal.GuestName; servedLine = meal.Line; };
            Assert.That(kitchen.Gold, Is.EqualTo(50));
            Assert.That(kitchen.GarlicStock, Is.EqualTo(2));
            Assert.That(ClosingReached(), Is.False);

            yield return Until(() => guest.position == layout.GreetingPoint.position, "손님 입장");
            Place(player, layout.GreetingPoint.position + Vector3.right * .9f);
            yield return Until(() => hud.Guidance.text.Contains("손님을 맞이"), "입장 완료 및 E 응대 가능 안내");
            var camera = Camera.main.transform;
            // 전경은 플레이어를 따라가는 추적 카메라다. 줌아웃 뒤 메인 카메라가 그 카메라와 같은 자리로 돌아오는지 본다.
            var overhead = GameObject.Find("FollowCamera").transform;
            yield return Press(Key.E);
            yield return Until(() => hud.Dialogue.BlocksWorldInput, "E로 실제 응대 화면 생성");
            var fade = SceneManager.GetSceneByName(BasementComposition.UiScene).GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Image>(true)).Single(image => image.name == "FadeOverlay");
            yield return Until(() => FindActiveButton("FollowButton") && !fade.raycastTarget, "동행 버튼 입력 가능");
            Assert.That(FindActiveButton("SendHomeButton"), Is.Not.Null, "본영업에서는 첫날부터 손님을 돌려보낼 수 있다");
            var view = UnityEngine.Object.FindAnyObjectByType<GuestDialogueView>();
            Assert.That(view.GetComponentsInChildren<TMP_Text>().Single(t => t.name == "NameText").text, Is.EqualTo(visit.GuestName));
            var lineClue = visit.Clues.First(c => c.Channel == DialogueClueChannel.Dialogue);
            var observation = visit.Clues.First(c => c.Channel == DialogueClueChannel.Observation);
            var lineText = view.GetComponentInChildren<TextLinkClick>().GetComponent<TMP_Text>();
            Assert.That(visit.NotebookRisk(lineClue.Axis), Is.Null);
            yield return ClickPhrase(lineText, lineClue.Text);
            Assert.That(visit.IsDiscovered(lineClue.Key), Is.True);
            var marker = view.GetComponentsInChildren<ClueTooltip>().First();
            yield return ClickClue(marker);
            Assert.That(visit.IsDiscovered(observation.Key), Is.True);
            Assert.That(NotebookRecord.Session.Has(visit.GuestId, observation.Key), Is.True);
            // found-clues: 응대에서 찾은 단서는 관계 총괄의 보관소에도 손님 ID와 함께 한 번씩 남는다.
            var relationship = UnityEngine.Object.FindAnyObjectByType<RelationshipManager>();
            Assert.That(relationship.TodaysClues.Count, Is.EqualTo(2));
            Assert.That(relationship.TodaysClues.All(c => c.GuestId == visit.GuestId), Is.True);
            Assert.That(relationship.TodaysClues.Select(c => c.Key), Does.Contain(observation.Key));
            int? known = visit.NotebookRisk(lineClue.Axis);

            yield return Click("CloseButton");
            yield return Until(() => !hud.Dialogue.BlocksWorldInput && hud.Guidance.text.Contains("손님을 맞이")
                && Vector3.Distance(overhead.position, camera.position) < 0.001f
                && Quaternion.Angle(overhead.rotation, camera.rotation) < 0.01f, "전경 복귀 및 E 응대 재활성");
            yield return Press(Key.E);
            yield return Until(DialogueReady, "같은 손님 응대 다시 열기");
            Assert.That(service.CurrentVisit, Is.SameAs(visit));
            view = UnityEngine.Object.FindAnyObjectByType<GuestDialogueView>();
            lineText = view.GetComponentInChildren<TextLinkClick>().GetComponent<TMP_Text>();
            Assert.That(lineText.text, Does.Contain("<u>").And.Contain(lineClue.Text));
            Assert.That(view.GetComponentsInChildren<ClueTooltip>().First().transform.Find("FoundMark").gameObject.activeSelf, Is.True);
            Assert.That(visit.NotebookRisk(lineClue.Axis), Is.EqualTo(known));
            // 다시 연 응대 화면의 단서 알림 구독은 하나이고, 찾은 단서를 또 눌러도 보관소는 그대로다.
            var clueFound = (Delegate)typeof(GuestDialogueView)
                .GetField(nameof(GuestDialogueView.ClueFound), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(view);
            Assert.That(clueFound?.GetInvocationList().Length, Is.EqualTo(1), "다시 열어도 단서 알림 구독은 하나");
            yield return ClickClue(view.GetComponentsInChildren<ClueTooltip>().First());
            Assert.That(relationship.TodaysClues.Count, Is.EqualTo(2));
            yield return Click("FollowButton");
            yield return Until(() => !hud.Dialogue.BlocksWorldInput, "동행 시작");
            Transform seat = layout.GetSeat(0);
            Place(player, seat.position + Vector3.back * .6f);
            yield return Until(() => Vector3.Distance(guest.position, seat.position) < 1.6f, "손님이 자리 근처에 도착");
            yield return Press(Key.E);
            yield return Until(() => service.IsSeated, "같은 손님 착석");

            Place(player, layout.Kitchen.position);
            // BasementUI의 요리 화면(PF_KitchenScreen)이 등록되어 있으면 E는 그 화면을 연다. 화면 조작 대신 화면이 쓰는 같은 요청으로 굽는다.
            yield return Press(Key.E);
            Assert.That(UIManager.IsKitchenOpen, Is.True, "주방 E는 요리 화면을 연다");
            var orders = UIManager.KitchenOrders;
            Assert.That(orders.OrderId, Is.EqualTo(visit.VisitId));
            // 초상 id는 초상 목록에서 이름으로 정해져 방문에 실린다. 목록에 없는 이름이면 비어 있다(얼굴 칸 숨김).
            var portraits = Resources.Load<GuestPortraitCatalog>(GuestPortraitCatalog.ResourceName);
            Assert.That(portraits.PortraitIdOf("하루"), Is.EqualTo("Haru"));
            Assert.That(portraits.PortraitIdOf("다온"), Is.Null);
            // 무작위 손님은 이름 대신 종족·직업 외형의 초상 id를 받는다 (이기혁 2026-11-30).
            Assert.That(visit.PortraitId, Is.EqualTo(portraits.PortraitIdOf(visit.GuestName, visit.Race, visit.Job)));
            Assert.That(((IServiceStatus)kitchen).PortraitIdAt(0), Is.EqualTo(visit.PortraitId), "주문표 칸의 초상 id = 방문의 초상 id");
            Assert.That(orders.TryStartCooking(visit.VisitId, BreadFlour(), "garlic", null), Is.EqualTo(CookStartResult.Started));
            Assert.That(UIManager.KitchenBurners.CookSecondsAt(0), Is.EqualTo(6f));
            UIManager.CloseKitchen();
            Assert.That(UIManager.IsKitchenOpen, Is.False);
            Assert.That(kitchen.GarlicStock, Is.EqualTo(1));
            Assert.That(service.TryInteract(), Is.False, "조리 중인 접시는 픽업할 수 없다");
            yield return Until(() => service.MealGuidance().Contains("접시 들기"), "6초 조리 완료");
            yield return Press(Key.E);
            var plate = player.transform.Find("Anchors/PlatePoint/FirstGuestPlateVisual");
            Assert.That(plate, Is.Not.Null);
            Assert.That(plate.gameObject.activeInHierarchy, Is.True, "접시를 들면 캡슐 앞에 빵이 보인다");
            Place(player, seat.position + Vector3.back * .6f);
            yield return Press(Key.E);
            Assert.That(plate.gameObject.activeInHierarchy, Is.False, "서빙한 접시를 손에 계속 표시하지 않는다");
            Assert.That(kitchen.HasServed, Is.True);
            // 대금은 손님 입맛과 접시 맛(구운 빵 + 마늘)으로 정한 맛 점수에 따른다.
            var market = MarketRules.Load();
            int paid = PriceJudge.Payment(market, 8, UnityEngine.Object.FindAnyObjectByType<GuestManager>().FlavorScoreFor(market, visit.GuestId, "구운 빵", new[] { "마늘" }), 1);
            Assert.That(kitchen.Gold, Is.EqualTo(50 + paid));
            Assert.That(kitchen.GarlicStock, Is.EqualTo(1));
            // daily-income: 그날 수입은 서빙 대금의 합이고, 새 게임 1일차는 어제 번 금화가 없다.
            var dayOneEconomy = UnityEngine.Object.FindAnyObjectByType<EconomyManager>();
            Assert.That((dayOneEconomy.TodayIncome, dayOneEconomy.YesterdayIncome), Is.EqualTo((paid, (int?)null)));
            Assert.That(hud.Receipt.text, Does.Contain($"+{paid}금화"));
            Assert.That(servedVisit, Is.EqualTo(visit.VisitId));
            Assert.That(servedName, Is.EqualTo(visit.GuestName));
            Assert.That(hud.Receipt.text, Does.Contain(servedName).And.Contain(servedLine));
            Assert.That(KitchenRules.Load().TryGet("Bread", out var bread), Is.True);
            var shortfalls = ExpeditionJudge.Shortfalls(visit.ActualRisk, axis => RecipeJudge.Protection(bread, market, "garlic", axis));
            int shortfall = ExpeditionJudge.Total(shortfalls);
            Assert.That(servedLine, Is.EqualTo(visit.TasteLine(true)));
            Assert.That(hud.Receipt.text, Does.Contain(visit.DepartureLine(shortfall)));
            // 서빙한 순간 그 방문의 탐험 결과가 한 번 확정되고, 등급은 출발 한마디와 같은 부족 합에서 나온다.
            var served = UnityEngine.Object.FindAnyObjectByType<SettlementManager>().TodayResults.Single();
            Assert.That(served.VisitId, Is.EqualTo(visit.VisitId));
            Assert.That(served.GuestId, Is.EqualTo(visit.GuestId));
            Assert.That(served.Shortfalls, Is.EqualTo(shortfalls));
            Assert.That(served.Grade, Is.EqualTo(ExpeditionJudge.Grade(shortfall)));
            // 보고 화면이 "막아냈다" 줄을 그릴 수 있게 그날의 실제 위험과 요리가 막은 칸도 함께 남는다.
            Assert.That(served.Risks, Is.EqualTo(ExpeditionJudge.PerAxis(visit.ActualRisk)));
            Assert.That(served.Protections, Is.EqualTo(ExpeditionJudge.PerAxis(axis => RecipeJudge.Protection(bread, market, "garlic", axis))));
            // 보고 화면이 손님과 층을 설명할 값도 함께 남는다. 새 게임의 첫 손님은 정산 전 누적 호감이 0이다.
            Assert.That(new[] { served.Race, served.Job, served.PortraitId }, Is.EqualTo(new[] { visit.Race, visit.Job, visit.PortraitId }));
            Assert.That(served.FloorName, Is.EqualTo(FloorProgressRules.Load().NameOf(1)).And.Not.Empty);
            Assert.That(served.AffinityBefore, Is.EqualTo(0));
            Assert.That(served.Remark, Is.Null, "한마디 원고가 없으면 비운다");
            // 전리품 자격은 그날 정산 뒤 누적 호감으로 정하므로 서빙 시점에는 비어 있다.
            Assert.That(served.Loot, Is.Empty);
            Assert.That(UnityEngine.Object.FindAnyObjectByType<EconomyManager>().Materials.All(), Is.Empty, "전리품은 다음 아침에 받는다");
            // 하단 중앙 영수증 글자는 화면에 띄우지 않는다 (홍준우 2026-11-30). 글자 내용은 위에서 확인한다
            Assert.That(hud.Receipt.gameObject.activeInHierarchy, Is.False, "영수증 글자는 숨김");
            yield return Until(() => ClosingReached(), "정산 버튼 활성화");
            int codexEntries = CodexEntries();
            // 수첩 기록은 메모리에만 있다. 비워 두면 2일차 수첩은 저장된 단서로만 다시 채워진다.
            NotebookRecord.ResetSession();
            loadedScenes.Clear();
            yield return EndDayByGuestbook();
            yield return Until(() => ReadyDay(2), "2일차 로드");
            // found-clues: 정산이 단서를 다음 일차 시작에 싣고, 하루를 열 때 수첩·도감을 다시 채운다.
            var dayTwoRelationship = UnityEngine.Object.FindAnyObjectByType<RelationshipManager>();
            Assert.That((dayTwoRelationship.Clues.Count, dayTwoRelationship.TodaysClues.Count), Is.EqualTo((2, 0)));
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Auto, out var dayTwoSave), Is.True);
            Assert.That(dayTwoSave.Clues.Count, Is.EqualTo(2));
            Assert.That(NotebookRecord.Session.CluesOf(visit.GuestId).Count, Is.EqualTo(2));
            Assert.That(NotebookRecord.Session.Has(visit.GuestId, observation.Key), Is.True);
            Assert.That(CodexEntries(), Is.EqualTo(codexEntries), "도감도 같은 만큼 다시 적힌다");
            Assert.That(loadedScenes, Does.Contain("Loading"));
            Assert.That(UnityEngine.Object.FindAnyObjectByType<FirstGuestService>().VisitId, Is.Not.EqualTo(firstVisit));
            kitchen = UnityEngine.Object.FindAnyObjectByType<FirstGuestKitchen>();
            Assert.That(kitchen.Gold, Is.EqualTo(50 + paid));
            Assert.That(kitchen.GarlicStock, Is.EqualTo(1));
            Assert.That(kitchen.HasServed, Is.False);
            AssertCheckpoint("autosave", 2, 50 + paid, 1);
            var dayTwoEconomy = UnityEngine.Object.FindAnyObjectByType<EconomyManager>();
            Assert.That((dayTwoEconomy.YesterdayIncome, dayTwoEconomy.TodayIncome), Is.EqualTo(((int?)paid, 0)), "마감 뒤 다음 날 아침의 어제 번 금화");
            // 어제 방명록 글은 저장을 거쳐 2일차 방명록의 지난 글로 넘어온다.
            Assert.That(UnityEngine.Object.FindAnyObjectByType<RelationshipManager>().Guestbook.Past.Select(e => e.VisitId),
                Is.EqualTo(new[] { firstVisit }));

            // 2일차는 아침보고 → 준비 → 영업 순서로 열리고, 영업 전에는 손님이 들어오지 않는다.
            var game = BasementComposition.Current.Game;
            Assert.That(game.Phase, Is.EqualTo(DOB.Define.DayPhase.MorningReport));
            yield return null;
            Assert.That(UnityEngine.Object.FindAnyObjectByType<DOB.UI.ServiceHudView>().GetComponent<CanvasGroup>().alpha, Is.Zero, "아침 보고 위로 영업 HUD가 비치지 않는다");
            Assert.That(UnityEngine.Object.FindAnyObjectByType<FirstGuestService>().enabled, Is.False);
            // 어제의 방문이 오늘 아침의 미처리 귀환 보고로 넘어오고, 보고가 끝나면 전리품이 한 번 반영된다.
            var settlement = UnityEngine.Object.FindAnyObjectByType<SettlementManager>();
            var economy = UnityEngine.Object.FindAnyObjectByType<EconomyManager>();
            var report = settlement.Reports.Single();
            Assert.That(report.VisitId, Is.EqualTo(firstVisit));
            Assert.That(report.Grade, Is.EqualTo(served.Grade));
            // expedition-loot: 처음 온 손님은 누적 호감이 최대 6이라 희귀 재료 자격(9)이 없고, 등급에 맞는 1층 던전 재료만 가져온다.
            var rewards = UnityEditor.AssetDatabase.LoadAssetAtPath<ExpeditionRewards>("Assets/_DOB/08.Data/SO_ExpeditionRewards.asset");
            Assert.That(report.Loot.Count, Is.EqualTo(rewards.AmountsOf(report.Grade).materials), "등급의 던전 재료 개수 (" + report.Grade + ")");
            Assert.That(report.Loot.All(rewards.Materials(1).Contains), Is.True, "1층 일반 재료만, 희귀 재료 없음");
            Assert.That(dayTwoSave.PendingReports.Single().Loot, Is.EqualTo(report.Loot), "정산 때 저장한 전리품 그대로 보고에 온다");
            Assert.That(report.Risks, Is.EqualTo(served.Risks), "위험 칸도 저장을 거쳐 다음 날 보고로 넘어온다");
            Assert.That(new object[] { report.Race, report.Job, report.FloorName, report.PortraitId, report.AffinityBefore },
                Is.EqualTo(new object[] { served.Race, served.Job, served.FloorName, served.PortraitId, served.AffinityBefore }), "설명 값도 저장을 거쳐 넘어온다");
            Assert.That(report.Loot.All(settlement.IsNewMaterial), Is.True, "빈 재고에서 처음 받는 재료는 모두 신규다");
            // 아침 보고 화면이 첫 손님 보고를 펼치면서 확정한다(#69, 화면은 UIManager.ConnectDay로 정산을 읽는다).
            yield return Until(() => settlement.IsReportConfirmed(firstVisit), "보고 화면이 펼친 보고를 확정");
            Assert.That(settlement.TodayResults, Is.Empty);
            Assert.That(economy.Materials.All().Sum(m => m.Count), Is.EqualTo(report.Loot.Count), "보고의 획득 목록만큼 재고가 늘었다");
            Assert.That(report.Loot.All(economy.SeenMaterials.Contains), Is.True, "처음 얻은 재료는 얻은 적 있는 재료에 남는다");
            yield return ConfirmMorningReport();
            Assert.That(game.Phase, Is.EqualTo(DOB.Define.DayPhase.Preparation));
            Assert.That(settlement.IsReportConfirmed(firstVisit), Is.True);
            Assert.That(economy.Materials.All().Sum(m => m.Count), Is.EqualTo(report.Loot.Count));
            Assert.That(settlement.ConfirmReport(firstVisit), Is.EqualTo(ReportConfirmResult.AlreadyConfirmed));
            Assert.That(economy.Materials.All().Sum(m => m.Count), Is.EqualTo(report.Loot.Count));
            Assert.That(kitchen.Gold, Is.EqualTo(50 + paid), "귀환 보고는 금화를 바꾸지 않는다");
            yield return OpenDoorAndStartService();
            Assert.That(game.Phase, Is.EqualTo(DOB.Define.DayPhase.Service));
            yield return Until(() => UnityEngine.Object.FindAnyObjectByType<FirstGuestService>().VisitId != null, "2일차 영업에서 손님 입장");

            // 게임을 다시 켠 것처럼 수첩을 비우고 이어하기: 2일차 시작 저장의 어제 번 금화·단서가 그대로 돌아온다.
            NotebookRecord.ResetSession();
            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(2), "이어하기로 2일차 진입");
            Assert.That(UnityEngine.Object.FindAnyObjectByType<EconomyManager>().YesterdayIncome, Is.EqualTo(paid), "이어하기도 같은 어제 번 금화");
            Assert.That(UnityEngine.Object.FindAnyObjectByType<SettlementManager>().Reports.Single().Loot, Is.EqualTo(report.Loot), "이어하기도 정산 때 정한 전리품");
            Assert.That(NotebookRecord.Session.CluesOf(visit.GuestId).Count, Is.EqualTo(2), "이어하기로 연 수첩");
            Assert.That(CodexEntries(), Is.EqualTo(codexEntries));
        }

        [UnityTest]
        public IEnumerator SavedPortraitHistoryKeepsOnlyThisGuestsFixedMarksAndDoesNotRevealTodaysCondition()
        {
            var guest = new GuestRecord("repeat", "나루", "수인", "사제", "독", 2, false, 2);
            var prior = new[]
            {
                new ClueRecord("repeat", "수인", "사제", "1층", "race.beastfolk.poison/Observation/예전 묘사", "옛 코", "독", 1,
                    "race.beastfolk.poison", (int)ClueSource.Portrait, (int)ClueRecordTarget.Race),
                new ClueRecord("other", "수인", "사제", "1층", "job.priest.poison/Observation", "정화의 가호", "독", -1,
                    "job.priest.poison", (int)ClueSource.Portrait, (int)ClueRecordTarget.Job),
                new ClueRecord("repeat", "수인", "사제", "1층", "weakness.poison/Observation", "예전 컨디션", "독", 1,
                    "weakness.poison", (int)ClueSource.Portrait, (int)ClueRecordTarget.None),
                new ClueRecord("repeat", "수인", "사제", "1층", "condition.tired.stamina/Observation", "어제의 피로", "체력", 1,
                    "condition.tired.stamina", (int)ClueSource.Portrait, (int)ClueRecordTarget.None)
            };
            var saves = new FirstServiceSaveStore(directory);
            saves.SavePreparation(FirstServiceSaveSlot.Auto, 2, 50, Garlic(1), guests: new[] { guest }, daySeed: 12345, clues: prior);
            yield return ContinueToService(2);
            yield return Until(() => FindScene().Guests.Agents.Any(a => a.GuestId == "repeat"), "구 저장의 재방문");
            var visit = FindScene().Guests.Agents.Single(a => a.GuestId == "repeat").Visit;
            var presenter = UnityEngine.Object.FindAnyObjectByType<FirstGuestDialogue>();
            Assert.That(presenter.TryOpenVisit(visit, true), Is.True);
            yield return Until(DialogueReady, "응대 화면");
            var view = UnityEngine.Object.FindAnyObjectByType<GuestDialogueView>();
            var observations = visit.Clues.Where(c => c.Channel == DialogueClueChannel.Observation).ToArray();
            var nose = observations.Single(c => c.CauseId == "race.beastfolk.poison");
            var condition = observations.Single(c => c.CauseId == "weakness.poison");
            Assert.That(HasPortraitCircle(view, visit, nose), Is.True, "같은 손님에게 실제로 발견한 영구 단서");
            foreach (var clue in observations.Where(c => c != nose))
                Assert.That(HasPortraitCircle(view, visit, clue), Is.False, clue.Key);
            Assert.That(DialogueTagRows(view, "PortraitTags").Single(), Does.Contain(nose.TagName));
            var before = visit.NotebookRisk("독");
            int notifications = 0;
            view.ClueFound += _ => notifications++;
            yield return ClickClue(ObservationMarker(view, visit, nose));
            Assert.That(visit.IsDiscovered(nose.Key), Is.True, "오늘 실제로 다시 누른 키는 저장할 수 있다");
            Assert.That(notifications, Is.Zero, "이미 표시된 고정 특징은 새 단서 발견을 알리지 않는다");
            Assert.That(DialogueTagRows(view, "PortraitTags").Length, Is.EqualTo(1));
            Assert.That(visit.NotebookRisk("독"), Is.EqualTo(before), "이미 반영한 종족 원인은 재가산하지 않는다");
            yield return ClickClue(ObservationMarker(view, visit, condition));
            Assert.That(visit.IsDiscovered(condition.Key), Is.True);
            Assert.That(DialogueTagRows(view, "PortraitTags").Length, Is.EqualTo(2));
            var after = visit.NotebookRisk("독");
            BasementComposition.Current.Game.SaveManual();
            Assert.That(saves.TryLoad(FirstServiceSaveSlot.Manual, out var manual), Is.True);
            Assert.That(manual.Progress.Roster.Visits.Single(v => v.GuestId == "repeat").DiscoveredKeys,
                Is.EquivalentTo(new[] { nose.Key, condition.Key }), "오늘 직접 누른 두 키만 저장한다");
            yield return ContinueToPreparation(2);
            yield return Until(() => FindScene().Guests.Agents.Any(a => a.GuestId == "repeat" && a.Visit.IsDiscovered(condition.Key)), "오늘 누른 컨디션 복원");
            var restored = FindScene().Guests.Agents.Single(a => a.GuestId == "repeat").Visit;
            Assert.That(restored.IsDiscovered(nose.Key), Is.True);
            Assert.That(restored.IsDiscovered(prior[1].Key), Is.False, "다른 사람에게서 발견한 성표는 이 방문의 클릭이 아니다");
            Assert.That(restored.NotebookRisk("독"), Is.EqualTo(after));
            Assert.That(restored.KnownCauses.Count(c => c.CauseId == nose.CauseId), Is.EqualTo(1));
            Assert.That(restored.KnownCauses.Count(c => c.CauseId == condition.CauseId), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator AllFourSimultaneousObservationsCanBeFoundInTheRestaurantDialogue()
        {
            yield return StartFromTitle();
            var data = new GuestVisitInput
            {
                GuestId = Guid.NewGuid().ToString("N"), VisitId = "four-observations", GuestName = "관찰 시험",
                Day = 2, Floor = 1, Race = "수인", Job = "사제", IsTired = true, PersonalWeakness = "독"
            };
            var rules = Resources.Load<GuestDialogueRules>("SO_GuestDialogueRules");
            // 독 축의 층 대사에 서로 다른 클릭 표현이 둘 있는 출시 원고를 고른다.
            var visit = Enumerable.Range(0, 128)
                .Select(seed => GuestDialogueGenerator.Generate(rules, data, new System.Random(seed)))
                .First(v => v.Clues.Count(c => c.CauseId == "floor.1.poison" && c.Channel == DialogueClueChannel.Dialogue) >= 2);
            var presenter = UnityEngine.Object.FindAnyObjectByType<FirstGuestDialogue>();
            Assert.That(presenter.TryOpenVisit(visit, true), Is.True);
            yield return Until(DialogueReady, "네 관찰 단서를 가진 응대 화면");
            var clues = visit.Clues.Where(c => c.Channel == DialogueClueChannel.Observation).ToArray();
            var view = UnityEngine.Object.FindAnyObjectByType<GuestDialogueView>();
            var markers = view.GetComponentsInChildren<ClueTooltip>();
            Assert.That(clues.Length, Is.EqualTo(4));
            Assert.That(markers.Length, Is.EqualTo(clues.Length));
            // 성표만 발견하면 표시할 독 위험은 0이고, 수첩에는 확인된 보호 보정 -1을 적는다.
            int priest = Array.FindIndex(clues, c => c.Condition == DialogueCondition.Job);
            yield return ClickClue(markers[priest]);
            Assert.That(visit.NotebookRisk("독"), Is.EqualTo(0));
            Assert.That(view.GetComponentsInChildren<TMP_Text>().Select(t => t.text), Does.Contain("독 보정 -1"));
            foreach (int i in Enumerable.Range(0, clues.Length).Where(i => i != priest))
                yield return ClickClue(markers[i]);
            Assert.That(clues.All(c => visit.IsDiscovered(c.Key)), Is.True);
            Assert.That(NotebookRecord.Session.CluesOf(visit.GuestId).Count, Is.EqualTo(4));
            Assert.That(visit.NotebookRisk("독"), Is.EqualTo(1), "수인 +1, 사제 -1, 개인 취약 +1");
            Assert.That(visit.NotebookRisk("체력"), Is.EqualTo(1));

            // 종족·개인 취약과 같은 독 축이어도 층 위험은 별개 원인이다. 같은 층 원고의 두 표현은 한 번만 더한다.
            var words = visit.Clues.Where(c => c.Channel == DialogueClueChannel.Dialogue && c.CauseId == "floor.1.poison").Take(2).ToArray();
            var dialogue = view.GetComponentInChildren<TextLinkClick>().GetComponent<TMP_Text>();
            foreach (var word in words)
            {
                yield return Click("ExpandTab");
                yield return ClickPhrase(dialogue, word.Text);
                Assert.That(visit.IsDiscovered(word.Key), Is.True);
                Assert.That(visit.NotebookRisk("독"), Is.EqualTo(2));
            }
            Assert.That(visit.KnownCauses.Count(c => c.CauseId == "floor.1.poison"), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator EscapeMenuCancelsSavesAndReloadsTheManualPreparationCheckpoint()
        {
            yield return StartFromTitle();
            // 1일차는 문을 연 뒤에 손님이 들어오므로, 첫 방문이 생긴 뒤에 저장해야 불러올 때 같은 방문을 비교할 수 있다.
            string firstVisit = null;
            yield return Until(() => (firstVisit = UnityEngine.Object.FindAnyObjectByType<FirstGuestService>().VisitId) != null, "개점 후 첫 방문");
            yield return Press(Key.Escape);
            Assert.That(Time.timeScale, Is.Zero);
            yield return Click("Save");
            yield return Click("CancelSave");
            Assert.That(File.Exists(Path.Combine(directory, "manual.json")), Is.False);
            yield return Click("Save");
            yield return Click("SaveSlot1");
            AssertCheckpoint("manual", 1, 50, 2);

            // manual-save-slots 명세: 저장이 있는 칸은 덮어쓰기를 확인하고, 취소하면 파일이 그대로다. 다른 칸은 따로 저장된다.
            string firstSave = File.ReadAllText(Path.Combine(directory, "manual.json"));
            yield return Click("Save");
            yield return Click("SaveSlot1");
            yield return Click("CancelOverwrite");
            yield return Click("CancelSave");
            Assert.That(File.ReadAllText(Path.Combine(directory, "manual.json")), Is.EqualTo(firstSave), "덮어쓰기 취소");
            yield return Click("Save");
            yield return Click("SaveSlot2");
            AssertCheckpoint("manual2", 1, 50, 2);
            Assert.That(File.ReadAllText(Path.Combine(directory, "manual.json")), Is.EqualTo(firstSave), "2번 저장은 1번을 바꾸지 않는다");
            yield return Click("Save");
            yield return Click("SaveSlot1");
            yield return Click("ConfirmOverwrite");
            Assert.That(File.ReadAllText(Path.Combine(directory, "manual.json")), Is.Not.EqualTo(firstSave), "덮어쓰기 확인");
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Manual, out var saved), Is.True);
            Assert.That(saved.Progress?.Roster?.Visits.Select(v => v.VisitId), Does.Contain(firstVisit), "불러올 1번 칸에 실제로 저장된 방문");

            yield return Click("Load");
            Assert.That(FindActiveButton("Manual2"), Is.Not.Null, "불러오기 목록에 수동 2번");
            Assert.That(FindActiveButton("Manual3"), Is.Not.Null, "불러오기 목록에 수동 3번(비어 있음)");
            yield return Click("Back");

            yield return Click("Load");
            yield return Click("Manual");
            yield return Click("CancelLoad");
            Assert.That(UnityEngine.Object.FindAnyObjectByType<FirstGuestService>().VisitId, Is.EqualTo(firstVisit));
            yield return Click("Manual");
            loadedScenes.Clear();
            yield return Click("ConfirmLoad");
            // 일차 시작 스냅샷에 그날의 시드가 들어 있어, 불러오면 같은 손님이 같은 방문 ID로 다시 온다.
            yield return Until(() => loadedScenes.Contains("Loading") && ReadyDay(1) &&
                UnityEngine.Object.FindAnyObjectByType<FirstGuestService>().VisitId == firstVisit, "수동 저장에서 같은 방문 복원");
            Assert.That(loadedScenes, Does.Contain("Loading"));
            var kitchen = UnityEngine.Object.FindAnyObjectByType<FirstGuestKitchen>();
            Assert.That(kitchen.Gold, Is.EqualTo(50));
            Assert.That(kitchen.GarlicStock, Is.EqualTo(2));
            Assert.That(Time.timeScale, Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator EscapeConfirmExitReturnsToTitleImmediately()
        {
            yield return StartFromTitle();
            yield return Press(Key.Escape);
            Assert.That(Time.timeScale, Is.Zero);
            yield return Click("Exit");
            loadedScenes.Clear();
            yield return Click("ConfirmExit");
            // 추가 확인 없이 타이틀로 돌아가야 하므로 이 대기 중에는 아무 입력도 보내지 않는다.
            yield return Until(() => TitleIsReady() && !SceneManager.GetSceneByName(BasementComposition.BaseScene).isLoaded && !SceneLoadService.IsLoading,
                "ConfirmExit 후 실제 Title 복귀");
            Assert.That(loadedScenes, Does.Contain(TitleScene));
            Assert.That(BasementComposition.Current, Is.Null);
            Assert.That(Time.timeScale, Is.EqualTo(1f), "타이틀 복귀 후 일시정지가 남지 않는다");
            Assert.That(FindActiveButton("ContinueButton"), Is.Not.Null, "새 게임 자동 저장이 있으므로 이어하기가 보인다");
        }

        [UnityTest]
        public IEnumerator DayScreensReadTheRealManagersOnlyWhileTheDayIsOpen()
        {
            // day-screen-connection 명세: 하루가 준비되면 준비·보고 화면이 실제 Manager를 읽고, 타이틀로 나가면 끊긴다.
            yield return StartFromTitle();
            AssertDayScreensConnected("새 게임 1일차");

            yield return Press(Key.Escape);
            yield return Click("Exit");
            yield return Click("ConfirmExit");
            yield return Until(() => TitleIsReady() && !SceneManager.GetSceneByName(BasementComposition.BaseScene).isLoaded && !SceneLoadService.IsLoading,
                "타이틀 복귀");
            Assert.That(new object[] { UIManager.Economy, UIManager.KitchenRules, UIManager.Settlement, UIManager.Relationship, UIManager.Guests },
                Has.All.Null, "타이틀에서는 하루 연결이 남지 않는다");

            // 다시 들어가면 새로 만든 Manager를 가리킨다(끊긴 이전 인스턴스가 아님).
            yield return Until(() => FindActiveButton("ContinueButton"), "이어하기 표시");
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(1), "이어하기로 1일차 진입");
            AssertDayScreensConnected("이어하기 재진입");
        }

        private static void AssertDayScreensConnected(string when)
        {
            Assert.That(UIManager.Economy, Is.SameAs(UnityEngine.Object.FindAnyObjectByType<EconomyManager>()), when + ": 경제");
            Assert.That(UIManager.KitchenRules, Is.SameAs(UnityEngine.Object.FindAnyObjectByType<KitchenManager>()), when + ": 주방 규칙");
            Assert.That(UIManager.Settlement, Is.SameAs(UnityEngine.Object.FindAnyObjectByType<SettlementManager>()), when + ": 정산");
            Assert.That(UIManager.Relationship, Is.SameAs(UnityEngine.Object.FindAnyObjectByType<RelationshipManager>()), when + ": 관계");
            Assert.That(UIManager.Guests, Is.SameAs(UnityEngine.Object.FindAnyObjectByType<GuestManager>()), when + ": 손님");
            Assert.That(UIManager.Economy, Is.Not.Null, when + ": 연결됨");
        }

        [UnityTest]
        public IEnumerator ContinueLoadsTheSavedSecondDay()
        {
            SeedAutosave(2, 59, 1);
            // 이전 플레이의 수첩이 메모리에 남아 있어도, 단서 칸이 없는 이전 스키마(1) 저장으로 연 하루의 수첩은 비어 있다.
            NotebookRecord.Session.Add("stale-guest", new FoundClue { key = "line:stale", tag = "남은 단서" }, null, null, null);
            yield return LoadTitle();
            yield return Until(() => FindActiveButton("ContinueButton"), "저장이 있으면 이어하기 표시");
            var label = FindActiveButton("ContinueButton").transform.Find("Detail").GetComponent<TMPro.TMP_Text>();
            Assert.That(label.text, Does.Contain("2일차"), "타이틀의 이어하기 버튼에 저장된 일차를 표시한다");
            loadedScenes.Clear();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(2), "이어하기로 2일차 진입");
            Assert.That(loadedScenes, Does.Contain("Loading"));
            var kitchen = UnityEngine.Object.FindAnyObjectByType<FirstGuestKitchen>();
            Assert.That(kitchen.Gold, Is.EqualTo(59));
            Assert.That(kitchen.GarlicStock, Is.EqualTo(1));
            Assert.That(kitchen.HasServed, Is.False);
            Assert.That(NotebookRecord.Session.AllClues(), Is.Empty, "이전 스키마 저장은 찾은 단서 없음");
            Assert.That(UnityEngine.Object.FindAnyObjectByType<EconomyManager>().YesterdayIncome, Is.Null, "이전 스키마 저장은 어제 번 금화 없음");
            // camera-bounds: 2일차는 아침 보고부터라 식당 연결은 보고를 넘겨 준비 단계가 된 뒤다. 새 게임과 같은 범위여야 한다.
            yield return ConfirmMorningReport();
            yield return AssertCameraBounds(CameraBoundsBefore, "이어하기");
            Assert.That(BasementComposition.OpenSaves().TutorialSeen, Is.False, "이어하기는 첫 연습 실행 여부를 바꾸지 않는다");
        }

        [UnityTest]
        public IEnumerator ReloadingRestartsTheMorningReportAndReceivedLootCarriesToTheNextDay()
        {
            var report = new VisitResult("guest-1", "visit-1", "하루", 1, "구운 빵", true, new[] { 0, 0, 0, 0, 0, 0 },
                ExpeditionGrade.GreatSuccess, new[] { "들풀", "들풀", "숲버섯" });
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 59, Garlic(1),
                new[] { new MaterialCount("숲버섯", 1) }, new[] { report });

            SettlementManager settlement = null;
            EconomyManager economy = null;
            // 보고 도중에는 저장하지 않는다. 다시 이어하면 같은 일차의 시작으로 돌아가 보고를 처음부터 받는다.
            for (int attempt = 0; attempt < 2; attempt++)
            {
                yield return LoadTitle();
                yield return Click("ContinueButton");
                yield return Until(() => ReadyDay(2), "이어하기로 2일차 진입 " + attempt);
                settlement = UnityEngine.Object.FindAnyObjectByType<SettlementManager>();
                economy = UnityEngine.Object.FindAnyObjectByType<EconomyManager>();
                Assert.That(settlement.Reports.Single().VisitId, Is.EqualTo("visit-1"));
                Assert.That(settlement.Reports.Single().Grade, Is.EqualTo(ExpeditionGrade.GreatSuccess));
                // 보고 화면이 펼치면서 확정한다(#69). 불러올 때마다 일차 시작 재고(숲버섯 1)에 전리품이 한 번만 더해진다.
                var loaded = settlement;
                yield return Until(() => loaded.IsReportConfirmed("visit-1"), "보고 화면이 펼친 보고를 확정 " + attempt);
                Assert.That(economy.Materials.Count("숲버섯"), Is.EqualTo(2), "일차 시작 값 + 전리품 한 번 " + attempt);
                Assert.That(economy.Materials.Count("들풀"), Is.EqualTo(2));

                // 이미 확정한 보고를 다시 요청하거나 아침 보고를 끝내도 다시 지급되지 않는다.
                Assert.That(settlement.ConfirmReport("visit-1"), Is.EqualTo(ReportConfirmResult.AlreadyConfirmed));
                yield return ConfirmMorningReport();
                Assert.That(settlement.IsReportConfirmed("visit-1"), Is.True);
                Assert.That(economy.Materials.Count("숲버섯"), Is.EqualTo(2));
                Assert.That(economy.Materials.Count("들풀"), Is.EqualTo(2));
            }

            // 2일차 손님을 돌려보내면 탐험 결과가 남지 않고, 아침에 받은 재료는 정산을 거쳐 3일차로 넘어간다.
            yield return OpenDoorAndStartService();
            var layout = UnityEngine.Object.FindAnyObjectByType<RestaurantLayout>();
            var hud = UnityEngine.Object.FindAnyObjectByType<BasementHud>();
            var actors = SceneManager.GetSceneByName(BasementComposition.BaseScene).GetRootGameObjects()
                .Single(obj => obj.name == "RuntimeCharacters").transform;
            yield return Until(() => FirstGuest() != null, "첫 손님 생성");
            var guest = FirstGuest();
            yield return Until(() => guest.position == layout.GreetingPoint.position, "2일차 손님 입장");
            Place(actors.Find("PF_Player").GetComponent<CharacterController>(), layout.GreetingPoint.position + Vector3.right * .9f);
            yield return Until(() => hud.Guidance.text.Contains("손님을 맞이"), "E 응대 가능 안내");
            yield return Press(Key.E);
            yield return Until(DialogueReady, "응대 화면 입력 가능");
            yield return Click("SendHomeButton");
            yield return Click("YesButton");
            yield return Until(() => ClosingReached(), "돌려보낸 뒤 정산 버튼 활성화");
            Assert.That(settlement.TodayResults, Is.Empty, "돌려보낸 손님은 탐험 결과가 없다");
            yield return EndDayByGuestbook();
            yield return Until(() => ReadyDay(3), "3일차 로드");
            Assert.That(UnityEngine.Object.FindAnyObjectByType<SettlementManager>().Reports, Is.Empty);
            economy = UnityEngine.Object.FindAnyObjectByType<EconomyManager>();
            Assert.That(economy.Materials.Count("숲버섯"), Is.EqualTo(2));
            Assert.That(economy.Materials.Count("들풀"), Is.EqualTo(2));
            // seen-materials: 스키마 11 저장이 없던 시작(숲버섯만 보유)에서 아침에 들풀을 처음 얻고, 마감을 거쳐 3일차 기록으로 넘어온다.
            CollectionAssert.AreEquivalent(new[] { "숲버섯", "들풀" }, economy.DayStartSeenMaterials);
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Auto, out var dayThree), Is.True);
            CollectionAssert.AreEquivalent(new[] { "숲버섯", "들풀" }, dayThree.SeenMaterials);
        }

        [UnityTest]
        public IEnumerator ASeedlessOldAutosaveOpensTheSameDayEveryTimeAndAManualSaveKeepsThatSeed()
        {
            // persist-legacy-day-seed (PR #48): 시드가 없는 옛 저장(스키마 1)을 두 번 이어해도 같은 시드·같은 명단, 파일은 그대로.
            SeedAutosave(2, 59, 1);
            string autosave = Path.Combine(directory, "autosave.json");
            byte[] original = File.ReadAllBytes(autosave);
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Auto, out var saved), Is.True);
            int expected = saved.DaySeed.Value;
            var seedField = typeof(GameManager).GetField("daySeed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

            var seeds = new List<int>();
            var rosters = new List<string>();
            for (int attempt = 0; attempt < 2; attempt++)
            {
                yield return LoadTitle();
                yield return Click("ContinueButton");
                yield return Until(() => ReadyDay(2), "옛 저장으로 2일차");
                seeds.Add((int)seedField.GetValue(BasementComposition.Current.Game));
                rosters.Add(string.Join(",", UnityEngine.Object.FindAnyObjectByType<GuestManager>().TodaysGuests.Select(g => g.GuestId)));
            }
            Assert.That(seeds, Is.EqualTo(new[] { expected, expected }), "두 번 모두 저장에서 계산한 시드");
            Assert.That(rosters[1], Is.EqualTo(rosters[0]), "같은 손님 명단");
            Assert.That(File.ReadAllBytes(autosave), Is.EqualTo(original), "옛 자동 저장은 다시 쓰지 않는다");

            BasementComposition.Current.Game.SaveManual();
            Assert.That(File.ReadAllText(Path.Combine(directory, "manual.json")), Does.Contain("\"daySeed\":" + expected), "수동 저장에는 그날 쓴 시드가 남는다");
        }

        [UnityTest]
        public IEnumerator NewGameWithExistingSaveRequiresConfirmationAndPreservesTheCheckpoint()
        {
            BasementComposition.OpenSaves().MarkTutorialSeen();
            SeedAutosave(2, 59, 1);
            string autosave = Path.Combine(directory, "autosave.json");
            byte[] original = File.ReadAllBytes(autosave);
            yield return LoadTitle();

            yield return Click("NewGameButton");
            yield return Until(() => FindActiveButton("YesButton") && FindActiveButton("NoButton"), "덮어쓰기 확인 표시");
            yield return Click("NoButton");
            yield return Until(() => !FindActiveButton("YesButton"), "취소 후 확인 창 닫힘");
            Assert.That(BasementComposition.Current, Is.Null, "취소하면 게임에 들어가지 않는다");
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(TitleScene));
            Assert.That(File.ReadAllBytes(autosave), Is.EqualTo(original), "취소하면 기존 저장을 유지한다");
            Assert.That(FindActiveButton("ContinueButton"), Is.Not.Null);

            yield return Click("NewGameButton");
            yield return Until(() => FindActiveButton("YesButton"), "다시 덮어쓰기 확인 표시");
            loadedScenes.Clear();
            yield return Click("YesButton");
            yield return Until(() => ReadyDay(1), "확인 후 새 게임 1일차 진입");
            Assert.That(loadedScenes, Does.Contain("Loading"));
            var kitchen = UnityEngine.Object.FindAnyObjectByType<FirstGuestKitchen>();
            Assert.That(kitchen.Gold, Is.EqualTo(50));
            Assert.That(kitchen.GarlicStock, Is.EqualTo(2));
            Assert.That(File.ReadAllBytes(autosave), Is.EqualTo(original), "새 게임의 첫 정산 전까지 직전 자동 저장을 유지한다");
        }

        private IEnumerator LoadTitle()
        {
            yield return SceneManager.LoadSceneAsync(TitlePath, LoadSceneMode.Single);
            yield return Until(TitleIsReady, "실제 Title 씬 로드");
            // TitlePresenter.Start가 저장 유무로 메뉴를 고친 뒤에 버튼 표시를 검사한다.
            yield return null;
        }

        private IEnumerator StartFromTitle()
        {
            BasementComposition.OpenSaves().MarkTutorialSeen();
            yield return LoadTitle();
            yield return Click("NewGameButton");
            yield return Until(() => ReadyDay(1), "타이틀에서 첫 영업 조합 진입");
            var expected = new[] { TitleScene, "Loading", BasementComposition.BaseScene, BasementComposition.RestaurantScene, BasementComposition.UiScene };
            CollectionAssert.AreEqual(expected, loadedScenes.Where(expected.Contains).ToArray());
            Assert.That(SceneManager.GetSceneByName("Loading").isLoaded, Is.False);
            AssertCheckpoint("autosave", 1, 50, 2);
            // 1일차는 귀환 보고 없이 영업 준비부터 연다. 영업 흐름을 보는 기존 테스트는 문 열기까지 지나 영업에서 시작한다.
            yield return AssertDayOnePreparationWithoutGuests("새 게임");
            yield return OpenDoorAndStartService();
            // 문을 연 뒤 첫 Update가 명단을 만들어야 주방·손님 조회가 열린다(그 전 프레임의 Roster는 null).
            yield return Until(() => FindScene().Guests.Roster != null, "개점 후 첫 명단");
        }

        // 1일차 준비 단계: 귀환 보고가 없고, 문을 열기 전에는 손님이 들어오지 않는다(테스트 명단은 첫 입장 0초라 영업이면 바로 들어온다).
        private static IEnumerator AssertDayOnePreparationWithoutGuests(string when)
        {
            var game = BasementComposition.Current.Game;
            Assert.That(game.Phase, Is.EqualTo(DayPhase.Preparation), when + ": 1일차는 준비부터");
            Assert.That(UnityEngine.Object.FindAnyObjectByType<SettlementManager>().Reports, Is.Empty, when + ": 1일차 귀환 보고 없음");
            yield return new WaitForSeconds(1.5f);
            var guests = UnityEngine.Object.FindAnyObjectByType<GuestManager>();
            Assert.That((game.Phase, guests.Agents.Count, guests.Roster?.Entered ?? 0), Is.EqualTo((DayPhase.Preparation, 0, 0)),
                when + ": 문을 열기 전에는 손님이 없다");
        }

        // 구운 빵 레시피의 재료(SO_Kitchen: 밀가루 2개). 요리 화면이 조리 시작 요청에 보내는 재료 사전과 같은 모양이다.
        private static Dictionary<string, int> BreadFlour(int flour = 2) => new Dictionary<string, int> { ["밀가루"] = flour };

        private static bool TitleIsReady() =>
            SceneManager.GetActiveScene().name == TitleScene && SceneManager.GetActiveScene().isLoaded && EventSystem.current;

        private static bool ReadyDay(int day) => BasementComposition.Current && BasementComposition.Current.IsReady &&
            BasementComposition.Current.Game.Day == day;

        // 숨긴 버튼도 찾기 위해 비활성 오브젝트를 포함해 Title 씬 안에서만 찾는다.
        private static Button TitleButton(string name) => SceneManager.GetSceneByPath(TitlePath).GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<Button>(true)).SingleOrDefault(button => button.name == name);

        // 이동은 독립 키보드 테스트에서 검사한다. 이 테스트는 상호작용 반경까지 배치한 후 실제 E를 누른다.
        private static void Place(CharacterController player, Vector3 position)
        {
            player.enabled = false;
            player.transform.position = position;
            player.enabled = true;
        }

        private IEnumerator Press(Key key)
        {
            var keyboard = input.Keyboard;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return Until(() => keyboard[key].isPressed, key + " 누름이 PlayMode 키보드에 전달됨");
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return Until(() => !keyboard[key].isPressed, key + " 뗌이 PlayMode 키보드에 전달됨");
            yield return null;
        }

        private static Button FindActiveButton(string name) =>
            UnityEngine.Object.FindObjectsByType<Button>().SingleOrDefault(button => button.name == name);

        private static bool DialogueReady()
        {
            var view = UnityEngine.Object.FindAnyObjectByType<GuestDialogueView>();
            return view && view.IsOpen && !view.transform.Find("FadeOverlay").GetComponent<Image>().raycastTarget;
        }

        private static IEnumerator ClickPhrase(TMP_Text text, string phrase)
        {
            int index = -1;
            yield return Until(() =>
            {
                Canvas.ForceUpdateCanvases();
                text.ForceMeshUpdate();
                index = Array.FindIndex(text.textInfo.linkInfo, 0, text.textInfo.linkCount, item => item.GetLinkID() == phrase);
                return index >= 0;
            }, $"대사 원문의 링크 ID 생성: {phrase}");
            var link = text.textInfo.linkInfo[index];
            Assert.That(link.GetLinkText(), Is.EqualTo(phrase), "원문의 한글이 대체 글자 없이 그려져야 한다");
            var letter = text.textInfo.characterInfo[link.linkTextfirstCharacterIndex];
            var localPoint = (letter.bottomLeft + letter.topRight) * .5f;
            yield return ClickAt(text.gameObject, text.transform.TransformPoint(localPoint));
        }

        private static IEnumerator ClickClue(ClueTooltip marker)
        {
            var tab = FindActiveButton("ExpandTab");
            if (tab.GetComponentInChildren<TMP_Text>().text == "접기")
                yield return Click("ExpandTab");
            var rect = (RectTransform)marker.transform;
            yield return ClickAt(marker.gameObject, rect.TransformPoint(rect.rect.center));
        }

        private static IEnumerator ClickAt(GameObject target, Vector3 worldPoint)
        {
            var canvas = target.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var point = RectTransformUtility.WorldToScreenPoint(camera, worldPoint);
            var data = new PointerEventData(EventSystem.current) { position = point, button = PointerEventData.InputButton.Left };
            yield return Until(() =>
            {
                RaycastHits.Clear();
                EventSystem.current.RaycastAll(data, RaycastHits);
                return RaycastHits.Count > 0 && ExecuteEvents.GetEventHandler<IPointerClickHandler>(RaycastHits[0].gameObject) == target;
            }, target.name + " 단서가 화면의 포인터를 받음");
            data.pointerPressRaycast = RaycastHits[0];
            data.pointerCurrentRaycast = RaycastHits[0];
            ExecuteEvents.Execute(target, data, ExecuteEvents.pointerClickHandler);
        }

        // 귀환 보고 확인 = [최종 정산]으로 정산 창을 연 뒤 결재란(ConfirmMorningReport)에 날인 (시안 27 · 28, 홍준우)
        private static IEnumerator ConfirmMorningReport()
        {
            yield return Click("OpenSettlement");
            yield return Click("ConfirmMorningReport");
        }

        // 준비 단계의 영업 시작은 입구 문패 [문 열기] 한 경로다 (이슈 #64 2번). 문패 화면을 열고 OpenButton을 실제 포인터로 누른다.
        // 물건 E로 여는 경로는 PreparationOpensScreensFromRestaurantObjects가 따로 검사한다.
        private static IEnumerator OpenDoorAndStartService()
        {
            yield return Until(() => UIManager.OpenPrepScreen(PrepScreen.DoorSign), "입구 문패 화면 열기");
            yield return Click("OpenButton");
            // 팻말이 뒤집힌 뒤에 [문 열기]를 알린다 (DoorSignView 연출).
            yield return Until(() => BasementComposition.Current.Game.Phase == DayPhase.Service, "문 열기로 영업 시작");
        }

        // 버튼 중심에서 EventSystem 레이캐스트의 최상단 클릭 대상이 그 버튼일 때만 실제 포인터 이벤트로 누른다.
        // 새로 만든 UI는 한 번 그려진 뒤에야 레이캐스트 깊이가 생기므로 프레임을 넘기며 기다린다.
        private static IEnumerator Click(string name) => Click(() => FindActiveButton(name), name);

        // 이름이 겹치는 버튼(시장 줄마다 있는 Plus 등)은 찾는 방법을 넘겨 같은 포인터 경로로 누른다.
        private static IEnumerator Click(Func<Button> find, string name)
        {
            Button button = null;
            RaycastResult hit = default;
            yield return Until(() =>
            {
                button = find();
                return button && button.IsInteractable() && PointerHits(button, out hit);
            }, name + " 버튼이 활성화되고 포인터 레이캐스트 최상단에 있음");

            var data = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = hit.screenPosition,
                pointerCurrentRaycast = hit,
                pointerPressRaycast = hit,
                rawPointerPress = hit.gameObject,
                pointerPress = button.gameObject,
                eligibleForClick = true,
                clickCount = 1,
            };
            ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerClickHandler);
        }

        private static bool PointerHits(Button button, out RaycastResult hit)
        {
            hit = default;
            var events = EventSystem.current;
            var canvas = button.GetComponentInParent<Canvas>();
            if (!events || !canvas)
                return false;
            Canvas.ForceUpdateCanvases();
            canvas = canvas.rootCanvas;
            var rect = (RectTransform)button.transform;
            Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
            RaycastHits.Clear();
            events.RaycastAll(new PointerEventData(events) { position = point }, RaycastHits);
            if (RaycastHits.Count == 0)
                return false;
            hit = RaycastHits[0];
            return ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit.gameObject) == button.gameObject;
        }

        [Serializable]
        private sealed class SavedCheckpoint
        {
            public int day = -1, gold = -1;
            public string stage = "", slot = "";
        }

        private static MaterialCount[] Garlic(int count) => new[] { new MaterialCount("garlic", count) };

        // 저장 로더가 읽는 기존 DataContract JSON 형식으로 이전 진행을 준비한다.
        private static int CodexEntries() =>
            NotebookRecord.Session.Races.Concat(NotebookRecord.Session.Jobs).Concat(NotebookRecord.Session.Floors).Sum(e => e.Clues.Count);

        private void SeedAutosave(int day, int gold, int garlic)
        {
            Directory.CreateDirectory(directory);
            string savedAt = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            File.WriteAllText(Path.Combine(directory, "autosave.json"),
                "{\"day\":" + day + ",\"garlicStock\":" + garlic + ",\"gold\":" + gold + ",\"savedAtUtc\":\"" + savedAt +
                "\",\"schemaVersion\":1,\"slot\":\"autosave\",\"stage\":\"Preparation\"}");
        }

        private void AssertCheckpoint(string slot, int day, int gold, int garlic)
        {
            var path = Path.Combine(directory, slot + ".json");
            Assert.That(File.Exists(path), Is.True, "격리된 저장 슬롯 " + slot);
            var save = JsonUtility.FromJson<SavedCheckpoint>(File.ReadAllText(path));
            Assert.That(save.slot, Is.EqualTo(slot));
            Assert.That(save.stage, Is.EqualTo("Preparation"));
            Assert.That(save.day, Is.EqualTo(day));
            Assert.That(save.gold, Is.EqualTo(gold));
            int manualIndex = slot == "manual" ? 1 : slot.StartsWith("manual") ? int.Parse(slot.Substring(6)) : 0;
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(manualIndex > 0 ? FirstServiceSaveSlot.Manual : FirstServiceSaveSlot.Auto,
                out var loaded, Math.Max(1, manualIndex)), Is.True);
            Assert.That(loaded.GarlicStock, Is.EqualTo(garlic));
        }

        private void RecordScene(Scene scene, LoadSceneMode mode) => loadedScenes.Add(scene.name);

        // 손님은 입장할 때 외형 프리팹으로 생성된다(씬의 PF_Guest는 꺼 둔 기본 외형). 첫 손님은 GuestManager의 첫 에이전트다.
        private static Transform FirstGuest()
        {
            var guests = UnityEngine.Object.FindAnyObjectByType<GuestManager>();
            return guests && guests.Agents.Count > 0 ? guests.Agents[0].transform : null;
        }

        private static IEnumerator Until(Func<bool> condition, string step)
        {
            float deadline = Time.realtimeSinceStartup + 40f;
            while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(condition(), Is.True, step);
        }
    }
}
#endif
