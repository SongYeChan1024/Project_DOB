// ESC → 영업 시간 정지 → 저장 일차 확인, 슬롯 복원, 설정 또는 타이틀 복귀.
// 취소하면 파일과 진행 상태를 보존하고, 닫히거나 씬이 종료되면 열기 전 시간 배율과 포커스를 복원한다.
// 게임 시간(Time.timeScale)을 멈추는 곳은 이 메뉴 하나뿐이다. 응대 클로즈업 · 요리 화면은 timeScale 대신 영업 시계 정지 사유로
//   화면 밖 식당만 멈춘다(GameManager, F2 2026-12-02). 수첩 · 준비 화면에서는 시간이 계속 흐른다.
// (홍준우 2026-11-24) 화면을 다른 화면과 같은 나무 창 · 이름표 단추(PauseMenuView)로 바꾸고,
//   설정은 해상도 · 화면 모드 · 수직 동기화 · 음량 3종 창(SettingsView · GameSettings)으로 바꿨다. 흐름 · 단추 이름은 그대로.
// (홍준우 2026-11-25) 메뉴 겉모습을 코드 생성에서 PF_PauseMenu 프리팹(PauseMenuSkin.menuPrefab)으로 옮겼다.
// (김언호 2026-11-29) 수동 슬롯 여러 개(SO_Save, 3칸). 저장은 슬롯을 고르고, 저장이 있는 슬롯이면 덮어쓰기를 한 번 더 확인한다.
//   불러오기 목록은 자동 1 + 수동 N. 단추 이름: 저장 SaveSlot{n}, 덮어쓰기 ConfirmOverwrite·CancelOverwrite, 불러오기 Auto·Manual·Manual{n}(n ≥ 2).
//   슬롯 목록·덮어쓰기 창의 모양과 문구는 백엔드가 먼저 정했다. 홍준우 확인 뒤 고칠 점이 있으면 반영한다.
// (김언호 2026-11-29, 이슈 #64 10번) 저장 확인창은 실제 저장 시점을 말한다. 시점 문구는 SavePointText 하나에서 고른다(GameManager.SaveManual과 같은 조건):
//   엔딩을 확인하기 전에는 당일 마감을, 일반 마감·엔딩 화면에서는 다음 일차 시작을 저장한다.
//   저장한 슬롯은 Describe가 「N일차 시작」(진행 없음) 또는 「N일차 {단계} 중」(누른 시점 진행)으로 말하고, 불러오기·타이틀 복귀 확인창도 같은 함수를 쓴다.
//   데모 완료 슬롯으로 다시 플레이하는 중이면 칸 목록 대신 전용 안내를 띄운다(파일을 건드리지 않는다). 파일 쓰기 예외는 지금처럼 일반 문구.
//   문구는 백엔드가 먼저 정했다. 홍준우 확인 뒤 고칠 점이 있으면 반영한다.
using System;
using System.IO;
using DOB.Define;
using DOB.Systems;
using DOB.UI;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DOB.Manager
{
    [DisallowMultipleComponent]
    public sealed class BasementPauseMenu : MonoBehaviour
    {
        // 구 글꼴 참조. 코드는 읽지 않지만 BasementUI 씬에 값이 저장돼 있어 칸을 남긴다 (화면은 스킨의 연성 글꼴을 쓴다).
        [SerializeField] private Font font;
        [Tooltip("비워 두면 Resources/UI/PauseMenuSkin을 쓴다")]
        [SerializeField] private PauseMenuSkin skin;
        // ESC 메뉴는 BasementComposition.Current를 읽지 않는다. 저장소·일차·저장 요청은 GameManager가 Initialize·이벤트로 잇는다.
        private enum Page { Main, Save, Overwrite, Load, ConfirmLoad, Settings, Exit }
        private Page page;
        private PauseMenuView view;
        private GameObject previousFocus;
        private float previousScale;
        private static BasementPauseMenu openMenu;
        private FirstServiceSaveStore saves;
        private int day;
        private Func<DayPhase> currentPhase;
        private Func<bool> awaitingDemoEnding;
        private bool replayingDemo;
        public static bool IsPaused => openMenu;
        /// <summary>수동 슬롯(번호, 1부터)에 저장하기로 했을 때. 파일 오류는 이 호출로 그대로 올라와 메뉴에 안내된다.</summary>
        public event Action<int> SaveRequested;

        /// <summary>영업이 시작될 때 GameManager가 저장소·현재 일차·지금 하루 단계·데모 다시 하기 여부를 넘긴다. 그 전에는 ESC를 무시한다.</summary>
        public void Initialize(FirstServiceSaveStore store, int currentDay, Func<DayPhase> phase = null, bool demoReplay = false,
            Func<bool> endingPending = null)
        {
            saves = store;
            day = currentDay;
            currentPhase = phase;
            awaitingDemoEnding = endingPending;
            replayingDemo = demoReplay;
        }

        private void Awake()
        {
            // 겉모습은 PF_PauseMenu 프리팹 (Resources/UI/PauseMenuSkin이 가리킴). 없으면 ESC 메뉴를 열지 않는다
            var menuSkin = skin ? skin : Resources.Load<PauseMenuSkin>("UI/PauseMenuSkin");
            if (!menuSkin || !menuSkin.menuPrefab)
            {
                Debug.LogWarning("[DOB] Resources/UI/PauseMenuSkin 또는 PF_PauseMenu가 없어 ESC 메뉴를 열 수 없습니다.");
                return;
            }
            // HUD 캔버스(1280×720 기준) 안에 넣으면 1920×1080 기준 메뉴가 1.5배로 커진다 → 다른 화면처럼 자기 캔버스로 띄우고 같은 씬에 둔다
            view = Instantiate(menuSkin.menuPrefab);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(view.gameObject, gameObject.scene);
            view.name = "BasementPauseCanvas";
            view.Hide();
            // 설정 [뒤로] → 첫 화면 (Esc는 HandleEscape가 같은 곳으로 보낸다)
            if (view.Settings) view.Settings.Closed += () => { if (openMenu == this) Main(); };
        }

        public void HandleEscape()
        {
            if (!isActiveAndEnabled || saves == null || !view)
                return;
            if (!IsPaused)
            {
                previousFocus = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
                previousScale = Time.timeScale;
                Time.timeScale = 0;
                openMenu = this;
                Main();
            }
            else if (openMenu == this)
            {
                if (page == Page.Main) Close();
                else if (page == Page.ConfirmLoad) LoadSlots();
                else if (page == Page.Overwrite) ConfirmSave();
                else Main();
            }
        }

        public void Close()
        {
            if (openMenu != this) return;
            openMenu = null;
            Time.timeScale = previousScale;
            if (view) view.Hide();
            if (EventSystem.current)
                EventSystem.current.SetSelectedGameObject(previousFocus && previousFocus.activeInHierarchy ? previousFocus : null);
            previousFocus = null;
        }

        private void OnDisable() => Close();

        // 메뉴는 자식이 아니라 따로 띄웠으므로 함께 지운다
        private void OnDestroy()
        {
            if (view) Destroy(view.gameObject);
        }

        private void Main(string note = null)
        {
            page = Page.Main;
            view.Begin("일시정지");
            string recent = "최근 자동 저장 없음";
            TryIo(() =>
            {
                if (saves.TryLoad(FirstServiceSaveSlot.Auto, out var saved))
                    recent = "최근 자동 저장  " + Format(saved);
            }, error => recent = error);
            view.Action("Resume", "이어하기\n" + recent, Close);
            view.Action("Save", "저장", ConfirmSave);
            view.Action("Load", "불러오기", LoadSlots);
            view.Action("Settings", "설정", Settings);
            view.Action("Exit", "타이틀로", ConfirmExit);
            if (!string.IsNullOrEmpty(note)) view.Label(note);
            view.Focus();
        }

        // 저장할 수동 슬롯을 고른다. 빈 슬롯은 바로 저장하고, 저장이 있는 슬롯은 덮어쓰기를 확인한다.
        private void ConfirmSave()
        {
            // 데모 다시 하기는 GameManager.SaveManual이 거절하므로 칸을 고르기 전에 이유를 알린다.
            if (day == 0)
            {
                Main("연습 영업은 저장할 수 없어요. 본영업이 시작되면 저장할 수 있어요.");
                return;
            }
            if (replayingDemo)
            {
                Main("데모 다시 하기에서는 저장할 수 없어요. 이 하루를 마치면 데모가 끝나고, 기존 저장은 그대로 남아요.");
                return;
            }
            page = Page.Save;
            view.Begin("수동 저장");
            view.Label(SavePointText() + " 저장할 칸을 고르세요.", 24, 76);
            for (int index = 1; index <= saves.ManualSlotCount; index++)
            {
                int slot = index;
                var saved = ReadSlot(FirstServiceSaveSlot.Manual, slot, out string details);
                view.Action("SaveSlot" + slot, $"수동 저장 {slot}\n{details}",
                    () => { if (saved != null) ConfirmOverwrite(slot, saved); else Save(slot); });
            }
            view.Action("CancelSave", "취소", () => Main());
            view.Focus();
        }

        private void ConfirmOverwrite(int slot, FirstServiceSaveData saved)
        {
            page = Page.Overwrite;
            view.Begin("덮어쓰기");
            view.Label($"수동 저장 {slot}에 있는 {Format(saved)} 기록을 지우고 지금 진행을 저장합니까?", 23, 80);
            view.Action("ConfirmOverwrite", "덮어쓰기", () => Save(slot));
            view.Action("CancelOverwrite", "취소", ConfirmSave);
            view.Focus();
        }

        private void Save(int slot) => TryIo(() =>
        {
            SaveRequested?.Invoke(slot);
            Main($"수동 저장 {slot}에 저장했습니다. 현재 영업을 계속할 수 있어요.");
        }, Main);

        private void LoadSlots()
        {
            page = Page.Load;
            view.Begin("불러오기");
            AddSlot(FirstServiceSaveSlot.Auto, 1, "자동 저장");
            for (int index = 1; index <= saves.ManualSlotCount; index++)
                AddSlot(FirstServiceSaveSlot.Manual, index, "수동 저장 " + index);
            view.Action("Back", "뒤로", () => Main());
            view.Focus();
        }

        // 단추 이름은 Auto·Manual(1번, 이전 이름 그대로)·Manual2… 이다.
        private void AddSlot(FirstServiceSaveSlot slot, int manualIndex, string title)
        {
            var saved = ReadSlot(slot, manualIndex, out string details);
            string name = slot == FirstServiceSaveSlot.Manual && manualIndex > 1 ? "Manual" + manualIndex : slot.ToString();
            view.Action(name, title + "\n" + details, () => ConfirmLoad(saved), saved != null);
        }

        // 슬롯을 읽어 요약 문구를 낸다. 비었거나 읽을 수 없으면 null.
        private FirstServiceSaveData ReadSlot(FirstServiceSaveSlot slot, int manualIndex, out string details)
        {
            FirstServiceSaveData saved = null;
            string text = "비어 있음";
            TryIo(() =>
            {
                if (saves.TryLoad(slot, out saved, manualIndex))
                    text = Format(saved);
            }, error => text = error);
            details = text;
            return saved;
        }

        private void ConfirmLoad(FirstServiceSaveData saved)
        {
            page = Page.ConfirmLoad;
            view.Begin("저장한 일차 불러오기");
            view.Label($"현재 영업을 마치고 {Describe(saved)}(으)로 돌아갑니까?\n그 뒤에 조리하거나 서빙한 내용은 사라집니다.", 23, 88);
            view.Action("ConfirmLoad", "불러오기", () =>
            {
                if (BasementComposition.EnterDay(saved)) Close();
                else Main("저장한 일차의 씬을 열 수 없어요.");
            });
            view.Action("CancelLoad", "취소", LoadSlots);
            view.Focus();
        }

        private void Settings()
        {
            page = Page.Settings;
            if (!view.ShowSettings())
                Main("설정 창을 찾지 못했어요.");
        }

        private void ConfirmExit()
        {
            page = Page.Exit;
            view.Begin("타이틀로 돌아가기");
            string resume = "저장한 기록이 없어요.";
            TryIo(() =>
            {
                if (saves.TryLoadLatest(out var latest))
                    resume = $"이어하기는 가장 최근 저장인 {Describe(latest)}부터예요.";
            }, error => resume = error);
            view.Label("영업을 끝내고 타이틀로 돌아갑니까?\n" + resume, 23, 80);
            view.Action("ConfirmExit", "타이틀로", () =>
            {
                if (BasementComposition.GoToTitle()) Close();
                else Main("타이틀 씬을 열 수 없어요.");
            });
            view.Action("CancelExit", "취소", () => Main());
            view.Focus();
        }

        internal static string Format(FirstServiceSaveData saved) =>
            $"{Describe(saved)}  ·  {saved.SavedAtUtc.ToLocalTime():yyyy.MM.dd HH:mm}";

        /// <summary>지금 저장하면 담길 시점. GameManager.SaveManual과 같은 조건을 쓴다.</summary>
        internal string SavePointText()
        {
            var phase = currentPhase?.Invoke() ?? DayPhase.Service;
            if (awaitingDemoEnding?.Invoke() == true)
                return $"{day}일차 마감을 저장합니다. 이어서 방명록을 확인하면 엔딩을 볼 수 있어요.";
            return phase == DayPhase.Closing || phase == DayPhase.DemoEnding
                ? $"오늘 영업을 정산하고 {day + 1}일차 시작을 저장합니다."
                : $"지금 진행({day}일차 {PhaseName(phase)} 중)을 저장합니다. 불러오면 저장한 순간부터 이어집니다.";
        }

        /// <summary>저장한 슬롯의 시점. 진행이 없으면 일차 시작, 있으면 누른 시점의 단계.</summary>
        internal static string Describe(FirstServiceSaveData saved) =>
            saved.Progress == null ? $"{saved.Day}일차 시작" : $"{saved.Day}일차 {PhaseName(saved.Progress.Phase)} 중";

        private static string PhaseName(DayPhase phase) => phase switch
        {
            DayPhase.MorningReport => "아침 보고",
            DayPhase.Preparation => "준비",
            DayPhase.Service => "영업",
            DayPhase.Closing => "마감",
            _ => "엔딩",
        };

        internal static void TryIo(Action readOrWrite, Action<string> showError)
        {
            try { readOrWrite(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("[DOB] 저장 파일을 열 수 없습니다. " + e.Message);
                showError("저장 파일을 열 수 없어요. 폴더의 쓰기 권한을 확인해 주세요.");
            }
        }
    }
}
