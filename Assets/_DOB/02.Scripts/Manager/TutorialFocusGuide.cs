// TutorialFocusGuide — 0일차 연습에서 지금 해야 할 대상 하나를 테두리와 짧은 설명으로 강조한다.
// 호출자: BasementHud.BeginTutorialGuide(연습 날에만 만든다). 본영업에는 생기지 않는다.
// 호출  : FirstGuestService·FirstGuestKitchen.TryGetTutorialGuide(영업), GuestbookBookView.TutorialReadTarget(마감),
//         ReturnReportView.TutorialActionTarget·TutorialActionHint(아침 보고). 상태는 바꾸지 않고 읽기만 한다.
// 의사코드:
//   매 프레임(LateUpdate, 화면 배치가 끝난 뒤) 연습 날이 아니면 연습 모드를 끄고 스스로 사라진다.
//   로딩·일시 정지·수첩 등 준비 화면이 열려 있으면 숨긴다.
//   단계별 대상: 영업이면 응대(서비스) 안내를 먼저, 없으면 주방 안내. 마감이면 방명록이 펼쳐져 있으면 오늘 쪽 본문(소감의 쓰임),
//   닫혀 있으면 식당의 방명록 물건. 아침 보고는 위험·재료·호감 순으로 읽고 정산 창이 열리면 결재란을 짚는다.
//   읽을 내용을 강조하는 동안 다음 행동은 설명 끝에만 적고, 시간이 지났다고 대상을 바꾸지 않는다.
//   화면 대상은 RectTransform 네 모서리를 화면 좌표로, 식당 대상은 렌더러 경계(없으면 기준점 둘레)를 카메라로 투영한다.
//   응대 클로즈업·요리 화면이 덮은 동안 식당 대상은 보이지 않으므로 그리지 않는다.
//   테두리와 설명은 클릭을 통과시키고, 귀환 보고의 '다음 설명' 단추만 입력을 받는다.
using DOB.Define;
using DOB.UI;
using UnityEngine;
using UnityEngine.UI;

namespace DOB.Manager
{
    /// <summary>0일차 연습 강조 테두리. 입력을 막지 않는다.</summary>
    [DisallowMultipleComponent]
    public sealed class TutorialFocusGuide : MonoBehaviour
    {
        // 응대 화면(200)과 하루 진행 화면보다 위.
        private const int SortingOrder = 400;
        private const float Pad = 8f, Edge = 4f;
        private static readonly Color FrameColor = new Color32(0xF2, 0xC1, 0x4E, 255);
        private static readonly Color LabelBack = new Color(0.08f, 0.06f, 0.05f, 0.85f);

        private GameManager game;
        private BasementHud hud;
        private FirstGuestService service;
        private FirstGuestKitchen kitchen;
        private RectTransform root, frame, labelBox;
        private Text label;
        private Button nextReportHint;
        private Text nextCaption;
        private readonly Vector3[] corners = new Vector3[4];
        private Transform cachedTarget;
        private Renderer[] cachedRenderers;

        internal void Begin(GameManager owner, BasementHud screens, FirstGuestService guestService, FirstGuestKitchen guestKitchen)
        {
            game = owner;
            hud = screens;
            service = guestService;
            kitchen = guestKitchen;
            if (!root) Build();
        }

        private void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            root = (RectTransform)transform;

            frame = NewRect("Frame", root);
            foreach (var side in new[] { "Top", "Bottom", "Left", "Right" })
            {
                var edge = NewRect(side, frame);
                var image = edge.gameObject.AddComponent<Image>();
                image.color = FrameColor;
                image.raycastTarget = false;
                bool horizontal = side == "Top" || side == "Bottom";
                edge.anchorMin = side == "Top" ? new Vector2(0, 1) : side == "Right" ? new Vector2(1, 0) : Vector2.zero;
                edge.anchorMax = side == "Bottom" ? new Vector2(1, 0) : side == "Left" ? new Vector2(0, 1) : Vector2.one;
                edge.pivot = new Vector2(side == "Right" ? 1 : 0, side == "Top" ? 1 : 0);
                edge.sizeDelta = horizontal ? new Vector2(0, Edge) : new Vector2(Edge, 0);
                edge.anchoredPosition = Vector2.zero;
            }

            labelBox = NewRect("Label", root);
            var back = labelBox.gameObject.AddComponent<Image>();
            back.color = LabelBack;
            back.raycastTarget = false;
            var text = NewRect("Text", labelBox);
            text.anchorMin = Vector2.zero;
            text.anchorMax = Vector2.one;
            text.offsetMin = new Vector2(12, 6);
            text.offsetMax = new Vector2(-12, -6);
            label = text.gameObject.AddComponent<Text>();
            label.font = hud.Guidance ? hud.Guidance.font : null;
            label.color = Color.white;
            label.alignment = TextAnchor.MiddleLeft;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            Show(false);
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            return rect;
        }

        private void BuildReportButton(ReturnReportView report)
        {
            gameObject.AddComponent<GraphicRaycaster>();
            var rect = NewRect("NextReportHint", labelBox);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 0);
            rect.anchoredPosition = new Vector2(-12, 6);
            var back = rect.gameObject.AddComponent<Image>();
            back.color = FrameColor;
            nextReportHint = rect.gameObject.AddComponent<Button>();
            nextReportHint.targetGraphic = back;
            nextReportHint.onClick.AddListener(report.AdvanceTutorialHint);
            var caption = NewRect("Caption", rect);
            caption.anchorMax = Vector2.one;
            caption.offsetMin = caption.offsetMax = Vector2.zero;
            nextCaption = caption.gameObject.AddComponent<Text>();
            nextCaption.font = label.font;
            nextCaption.color = LabelBack;
            nextCaption.text = "다음 설명";
            nextCaption.alignment = TextAnchor.MiddleCenter;
            nextCaption.raycastTarget = false;
        }

        private void LateUpdate()
        {
            if (!game || !hud || !game.IsTutorialDay)
            {
                if (service) service.SetTutorialMode(false);
                Destroy(gameObject);
                return;
            }
            Show(TryFindTarget(out var area, out string text) && Place(area, text));
        }

        private bool Hidden => Time.timeScale <= 0f || BasementPauseMenu.IsPaused || SceneLoadService.IsLoading
            || UIManager.IsLoadingOpen || UIManager.IsPrepScreenOpen;

        // 화면 좌표 사각형과 설명을 고른다.
        private bool TryFindTarget(out Rect area, out string text)
        {
            area = default;
            text = null;
            if (Hidden) return false;
            Transform world = null;
            RectTransform ui = null;
            switch (game.Phase)
            {
                case DayPhase.Service:
                    if (!(service && service.TryGetTutorialGuide(out world, out ui, out text))
                        && !(kitchen && kitchen.TryGetTutorialGuide(out world, out ui, out text)))
                        return false;
                    break;
                case DayPhase.Closing:
                    // 펼쳐져 있으면 오늘 쪽 본문과 소감의 쓰임(다 써진 뒤에만 닫기를 덧붙임), 닫혀 있으면 식당의 방명록 물건.
                    var book = hud.Guestbook as GuestbookBookView;
                    ui = book ? book.TutorialReadTarget : null;
                    if (ui) text = book.TutorialReadHint;
                    else if (service && service.GuestbookObject)
                    {
                        world = service.GuestbookObject;
                        text = "손님이 남긴 글에서 입맛을 알아볼 수 있어요. 방명록 앞에서 E를 누르세요.";
                    }
                    break;
                case DayPhase.MorningReport:
                    if (hud.MorningReport is ReturnReportView report)
                    {
                        ui = report.TutorialActionTarget;
                        text = report.TutorialActionHint;
                    }
                    break;
            }
            if (ui) return ScreenRect(ui, out area);
            // 응대 클로즈업·요리 화면이 식당을 덮은 동안에는 식당 대상이 보이지 않는다.
            if (world && !UIManager.IsCloseUp && !UIManager.IsKitchenOpen) return ScreenRect(world, out area);
            return false;
        }

        private bool ScreenRect(RectTransform target, out Rect area)
        {
            area = default;
            if (!target.gameObject.activeInHierarchy) return false;
            var canvas = target.GetComponentInParent<Canvas>();
            var cam = canvas && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.rootCanvas.worldCamera : null;
            target.GetWorldCorners(corners);
            Vector2 min = RectTransformUtility.WorldToScreenPoint(cam, corners[0]), max = min;
            for (int i = 1; i < 4; i++)
            {
                var p = RectTransformUtility.WorldToScreenPoint(cam, corners[i]);
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            area = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return area.width > 1f && area.height > 1f;
        }

        private bool ScreenRect(Transform target, out Rect area)
        {
            area = default;
            var cam = Camera.main;
            if (!cam || !target.gameObject.activeInHierarchy) return false;
            // 렌더러 목록은 대상이 바뀔 때만 다시 모으고, 경계는 걷는 손님을 따라 매 프레임 다시 잰다.
            if (target != cachedTarget)
            {
                cachedTarget = target;
                cachedRenderers = target.GetComponentsInChildren<Renderer>();
            }
            var renderers = cachedRenderers;
            Bounds bounds = new Bounds(target.position, Vector3.one * 0.6f);
            bool any = false;
            foreach (var r in renderers)
            {
                if (!r || !r.enabled || r is ParticleSystemRenderer) continue;
                if (any) bounds.Encapsulate(r.bounds);
                else { bounds = r.bounds; any = true; }
            }
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
            var c = bounds.center; var e = bounds.extents;
            for (int i = 0; i < 8; i++)
            {
                var p = cam.WorldToScreenPoint(c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z));
                if (p.z <= 0f) return false; // 카메라 뒤
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            area = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return area.Overlaps(new Rect(0, 0, Screen.width, Screen.height));
        }

        private bool Place(Rect area, string text)
        {
            // 오버레이 캔버스는 화면 픽셀 좌표를 그대로 쓴다(CanvasScaler 없음).
            var screen = new Rect(0, 0, Screen.width, Screen.height);
            area = Rect.MinMaxRect(Mathf.Max(screen.xMin, area.xMin - Pad), Mathf.Max(screen.yMin, area.yMin - Pad),
                Mathf.Min(screen.xMax, area.xMax + Pad), Mathf.Min(screen.yMax, area.yMax + Pad));
            frame.anchoredPosition = area.position;
            frame.sizeDelta = area.size;

            bool hasText = !string.IsNullOrEmpty(text);
            labelBox.gameObject.SetActive(hasText);
            if (!hasText) return true;
            label.fontSize = Mathf.Max(16, Mathf.RoundToInt(Screen.height / 34f));
            label.text = text;
            float width = Mathf.Min(screen.width - 32f, Mathf.Max(260f, label.fontSize * 18f));
            var report = game.Phase == DayPhase.MorningReport ? hud.MorningReport as ReturnReportView : null;
            bool advance = report && report.CanAdvanceTutorialHint;
            if (advance && !nextReportHint) BuildReportButton(report);
            if (nextReportHint) nextReportHint.gameObject.SetActive(advance);
            float footer = advance ? Mathf.Max(32f, label.fontSize * 1.6f) + 6f : 0f;
            if (advance)
            {
                nextCaption.fontSize = label.fontSize;
                ((RectTransform)nextReportHint.transform).sizeDelta = new Vector2(label.fontSize * 5.1f, footer - 6f);
            }
            label.rectTransform.offsetMin = new Vector2(12, 6 + footer);
            var settings = label.GetGenerationSettings(new Vector2(width - 24f, 0f));
            float height = Mathf.Ceil(label.cachedTextGeneratorForLayout.GetPreferredHeight(text, settings) / label.pixelsPerUnit) + 12f + footer;
            labelBox.sizeDelta = new Vector2(width, height);
            // 대상 아래에 두고, 자리가 없으면 위에 둔다.
            float y = area.yMin - 10f - height >= 0f ? area.yMin - 10f - height : Mathf.Min(area.yMax + 10f, screen.height - height);
            float x = Mathf.Clamp(area.xMin, 16f, screen.width - 16f - width);
            // 보고 지면 왼쪽이 넓으면 설명을 그쪽에 펴서 재료·호감 줄과 정산 단추를 가리지 않는다.
            if (report && area.xMin >= width + 26f)
            {
                x = area.xMin - width - 10f;
                // 대상 아래끝보다 내려가지 않게 해 지면 아래 나무틀·이전/다음 단추에 걸치지 않는다.
                y = Mathf.Clamp(Mathf.Max(area.center.y - height * 0.5f, area.yMin), 0f, Mathf.Max(0f, screen.height - height));
            }
            labelBox.anchoredPosition = new Vector2(x, y);
            return true;
        }

        private void Show(bool visible)
        {
            if (frame && frame.gameObject.activeSelf != visible) frame.gameObject.SetActive(visible);
            if (labelBox && !visible && labelBox.gameObject.activeSelf) labelBox.gameObject.SetActive(false);
        }
    }
}
