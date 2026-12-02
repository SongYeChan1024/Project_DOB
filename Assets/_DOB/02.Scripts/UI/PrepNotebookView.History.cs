// =====================================================================
// PrepNotebookView.History — 준비 수첩의 다섯째 책갈피 「방문」 (손님별 방명록 · 입맛 짐작)
// 역할   : 방명록을 남긴 손님을 왼쪽 목록에 늘어놓고, 고른 손님이 남긴 글(최신 먼저)과
//          플레이어가 적어 둔 입맛 짐작 태그를 오른쪽에 보인다. 태그를 누르면 짐작을 켜고 끈다.
//          손님의 숨은 입맛은 받지도 보이지도 않는다. 고를 수 있는 입맛 목록(tasteChoices)과 플레이어의 짐작만 그린다.
// 호출자 : PrepNotebookView (Awake → BuildHistoryTab, Show → DrawHistory)
// 호출   : PrepViewData.toggleTasteNote (태그를 누를 때 백엔드에 손님 ID · 입맛 이름을 알림)
// 상태   : 지금 고른 손님 ID, 마지막으로 받은 표시 데이터, 복사해 만든 칸 목록
//
// 의사코드
// [만들기]  프리팹은 고치지 않는다. 원본 책갈피가 넷이고 면이 다섯이면, 레시피 책갈피를 복사해 한 칸 아래에 「방문」을 붙이고
//           단골 면(제목 · 부제 · 안내 글)을 복사해 방문 면을 만든다. 레시피 책갈피 번호(3)와 원래 단추는 그대로 둔다.
//           원본 구성이 다르면 아무것도 만들지 않는다.
// [그리기]  손님이 없으면 「아직 방명록을 남긴 손님이 없어요」. 있으면 손님 ID로 고른 손님을 지키고(없어졌으면 첫 손님),
//           왼쪽 목록(스크롤) · 오른쪽 손님 이름 · 글 목록(스크롤, 받은 순서 = 최신 먼저) · 입맛 태그를 그린다.
//           글이 없으면 「이 손님이 남긴 글이 아직 없어요」. 빈 글은 건너뛴다.
// [태그]    누르면 화면의 그 손님 짐작 목록을 바로 바꿔 켜진 모양으로 보이고, toggleTasteNote(손님 ID, 입맛)를 알린다.
//           Presenter가 다시 Show하면 받은 값으로 다시 그린다.
// [입력]    Tab · ESC는 기존 수첩(Codex) 처리 그대로. 이 쪽은 마우스 클릭 · 휠만 쓴다.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DOB.UI
{
    public sealed partial class PrepNotebookView
    {
        /// <summary>방문 기록 책갈피 번호 (레시피 다음).</summary>
        public const int HistoryBookmark = 4;

        private static readonly Color HistoryInk = new Color32(58, 38, 24, 255);
        private static readonly Color GuestRowColor = new Color32(226, 208, 176, 120);
        private static readonly Color GuestRowSelectedColor = new Color32(250, 240, 215, 255);
        private static readonly Color TasteOffColor = new Color32(226, 208, 176, 200);
        private static readonly Color TasteOnColor = new Color32(205, 150, 30, 255);

        private GameObject historySpread;
        private TMP_Text historyEmpty, historyGuestName, historyLinesEmpty, historyTasteHeader;
        private RectTransform historyGuests, historyLines, historyTastes;
        private readonly List<GameObject> historySpawned = new List<GameObject>();
        private PrepViewData historyData;
        private string selectedGuestId;

        /// <summary>지금 방문 기록 쪽에서 고른 손님 ID. 없으면 null.</summary>
        public string SelectedHistoryGuestId => selectedGuestId;

        private void BuildHistoryTab()
        {
            if (historySpread || bookmarks == null || spreads == null || bookmarks.Length != 4 || spreads.Length != 5 || !spreads[1])
                return;

            // 책갈피: 레시피 책갈피를 복사해 같은 간격만큼 아래에 둔다.
            var recipeMark = (RectTransform)bookmarks[3].transform;
            float step = recipeMark.anchoredPosition.y - ((RectTransform)bookmarks[2].transform).anchoredPosition.y;
            // 복사본을 꺼진 채로 만들어 자리를 먼저 옮긴다. ButtonFeel이 Awake에서 제자리를 기억하므로,
            // 켠 채로 복사하면 레시피 자리를 기억해 그 위로 되돌아가 레시피 책갈피를 가린다.
            bool active = bookmarks[3].gameObject.activeSelf;
            bookmarks[3].gameObject.SetActive(false);
            var mark = Instantiate(bookmarks[3], recipeMark.parent);
            bookmarks[3].gameObject.SetActive(active);
            mark.name = "Bookmark_5";
            mark.onClick.RemoveAllListeners();
            var markRect = (RectTransform)mark.transform;
            markRect.anchoredPosition = recipeMark.anchoredPosition + new Vector2(0f, step);
            markRect.SetSiblingIndex(recipeMark.GetSiblingIndex() + 1);
            mark.gameObject.SetActive(active);
            var markLabel = mark.GetComponentInChildren<TMP_Text>(true);
            if (markLabel) markLabel.text = "방문";
            bookmarks = bookmarks.Append(mark).ToArray();

            // 면: 단골 면을 복사해 제목 · 부제 · 안내 글 모양을 그대로 쓴다.
            historySpread = Instantiate(spreads[1], spreads[1].transform.parent);
            historySpread.name = "Spread_VisitHistory";
            historySpread.SetActive(false);
            spreads = spreads.Append(historySpread).ToArray();

            TMP_Text title = null, sub = null;
            foreach (Transform child in historySpread.transform)
            {
                var text = child.GetComponent<TMP_Text>();
                if (!text) continue;
                if (child.name.StartsWith("Title_")) { title = text; text.text = "방문 기록"; }
                else if (child.name.StartsWith("Sub_")) { sub = text; text.text = "손님을 고르면 남긴 글과 내 입맛 짐작이 보여요"; }
                else if (child.name == "Later") { historyEmpty = text; text.text = "아직 방명록을 남긴 손님이 없어요"; }
            }
            if (!title || !sub || !historyEmpty)
                return; // 단골 면 모양이 바뀌었으면 빈 면만 둔다

            const float right = 283f; // 오른쪽 쪽 가운데 (단서 사전 오른쪽 목록 −5 + 576/2)
            historyGuests = HistoryScroll("GuestList", new Vector2(-627f, 280f), new Vector2(576f, 560f), 8f);

            historyGuestName = HistoryText(title, "GuestName", new Vector2(right, ((RectTransform)title.transform).anchoredPosition.y));
            HistoryText(sub, "LinesHeader", new Vector2(right, ((RectTransform)sub.transform).anchoredPosition.y)).text = "남긴 글 · 최신 순";
            historyLines = HistoryScroll("Lines", new Vector2(-5f, 280f), new Vector2(576f, 330f), 14f);
            historyLinesEmpty = HistoryText(historyEmpty, "LinesEmpty", new Vector2(right, 220f));
            historyLinesEmpty.text = "이 손님이 남긴 글이 아직 없어요";
            historyTasteHeader = HistoryText(sub, "TasteHeader", new Vector2(right, -80f));
            historyTasteHeader.text = "내가 짐작한 입맛 · 눌러서 적기/지우기";

            historyTastes = HistoryRect("Tastes", historySpread.transform, new Vector2(-5f, -110f), new Vector2(576f, 200f));
            var grid = historyTastes.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(132f, 46f);
            grid.spacing = new Vector2(12f, 12f);
        }

        // 위 왼쪽 모서리 기준 사각형 (면 가운데 기준 좌표, 다른 면의 칸과 같은 방식)
        private static RectTransform HistoryRect(string name, Transform parent, Vector2 topLeft, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = topLeft;
            rect.sizeDelta = size;
            return rect;
        }

        // 세로로 쌓고 휠로 내리는 목록. 돌려주는 것은 칸을 넣을 내용 칸.
        private RectTransform HistoryScroll(string name, Vector2 topLeft, Vector2 size, float spacing)
        {
            var view = HistoryRect(name, historySpread.transform, topLeft, size);
            view.gameObject.AddComponent<RectMask2D>();
            view.gameObject.AddComponent<Image>().color = Color.clear; // 빈 곳에서도 휠을 받는다
            var scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;

            var content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(view, false);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 1f);
            content.sizeDelta = Vector2.zero;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = view;
            scroll.content = content;
            return content;
        }

        // 원본 글자(제목 · 부제 · 안내)를 복사해 같은 글꼴 · 크기로 다른 자리에 둔다.
        private TMP_Text HistoryText(TMP_Text source, string name, Vector2 position)
        {
            var text = Instantiate(source, historySpread.transform);
            text.name = name;
            ((RectTransform)text.transform).anchoredPosition = position;
            return text;
        }

        // 목록 · 태그 안의 글자. 레이아웃이 크기를 정하므로 앵커만 맞춘다.
        private TMP_Text HistoryLabel(Transform parent, string value, float size, Color color, TextAlignmentOptions align)
        {
            var text = Instantiate(historyEmpty, parent);
            text.name = "Label";
            text.gameObject.SetActive(true); // 원본(빈 상태 문구)이 꺼져 있을 때도 보이게
            text.text = value;
            text.fontSize = size;
            text.color = color;
            text.alignment = align;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.raycastTarget = false;
            var rect = (RectTransform)text.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(12f, 4f);
            rect.offsetMax = new Vector2(-12f, -4f);
            return text;
        }

        private void DrawHistory(PrepViewData data)
        {
            historyData = data;
            foreach (var go in historySpawned) { go.SetActive(false); Destroy(go); }
            historySpawned.Clear();
            if (!historySpread || !historyGuests) return;

            var guests = (data.visitHistory ?? Array.Empty<VisitHistoryGuestData>())
                .Where(g => g != null && !string.IsNullOrEmpty(g.guestId)).ToList();
            bool any = guests.Count > 0;
            historyEmpty.gameObject.SetActive(!any);
            historyGuestName.gameObject.SetActive(any);
            historyTasteHeader.gameObject.SetActive(any);
            historyLines.parent.gameObject.SetActive(any);
            historyTastes.gameObject.SetActive(any);
            historyLinesEmpty.gameObject.SetActive(false);
            if (!any) { selectedGuestId = null; return; }

            var selected = guests.FirstOrDefault(g => g.guestId == selectedGuestId) ?? guests[0];
            selectedGuestId = selected.guestId;

            // 왼쪽: 손님 목록
            foreach (var guest in guests)
            {
                var row = HistoryButton(historyGuests, "Guest_" + guest.guestId, 56f,
                    guest.guestId == selectedGuestId ? GuestRowSelectedColor : GuestRowColor);
                int count = guest.lines?.Count(l => !string.IsNullOrEmpty(l)) ?? 0;
                string name = string.IsNullOrEmpty(guest.name) ? "이름 모를 손님" : guest.name;
                HistoryLabel(row.transform, count > 0 ? $"{name} · 글 {count}개" : name, 28f, HistoryInk, TextAlignmentOptions.MidlineLeft);
                string id = guest.guestId; // 람다가 반복 변수 대신 고정된 ID를 쓰도록 복사
                row.onClick.AddListener(() => { selectedGuestId = id; DrawHistory(historyData); });
            }

            // 오른쪽: 이름 · 글 (받은 순서 = 최신 먼저)
            historyGuestName.text = string.IsNullOrEmpty(selected.name) ? "이름 모를 손님" : selected.name;
            int lines = 0;
            foreach (string line in selected.lines ?? Array.Empty<string>())
            {
                if (string.IsNullOrEmpty(line)) continue;
                var holder = HistoryRect("HistoryLine", historyLines, Vector2.zero, Vector2.zero);
                historySpawned.Add(holder.gameObject);
                var label = HistoryLabel(holder, line, 24f, HistoryInk, TextAlignmentOptions.TopLeft);
                // 글 길이만큼 칸 높이를 잡는다 (레이아웃이 이 칸의 선호 높이를 읽는다)
                var fit = holder.gameObject.AddComponent<LayoutElement>();
                fit.preferredHeight = label.GetPreferredValues(line, 576f - 24f, 0f).y + 8f;
                lines++;
            }
            historyLinesEmpty.gameObject.SetActive(lines == 0);
            ResetScroll(historyLines);

            // 오른쪽 아래: 입맛 짐작 태그 (고를 수 있는 입맛 전체, 이 손님에게 적은 것만 켜짐)
            var noted = new HashSet<string>(selected.notedTastes ?? Array.Empty<string>());
            foreach (string taste in data.tasteChoices ?? Array.Empty<string>())
            {
                if (string.IsNullOrEmpty(taste)) continue;
                bool on = noted.Contains(taste);
                var tag = HistoryButton(historyTastes, "Taste_" + taste, 0f, on ? TasteOnColor : TasteOffColor);
                HistoryLabel(tag.transform, taste, 26f, on ? Color.white : HistoryInk, TextAlignmentOptions.Center).fontStyle = on ? FontStyles.Bold : FontStyles.Normal;
                string guestId = selected.guestId, t = taste;
                tag.onClick.AddListener(() => ToggleTaste(guestId, t));
            }
        }

        // 태그를 누른 손님(ID)의 짐작을 화면에서 바로 바꾸고 백엔드에 알린다.
        private void ToggleTaste(string guestId, string taste)
        {
            var guest = historyData?.visitHistory?.FirstOrDefault(g => g != null && g.guestId == guestId);
            if (guest == null) return;
            var noted = (guest.notedTastes ?? Array.Empty<string>()).ToList();
            if (!noted.Remove(taste)) noted.Add(taste);
            guest.notedTastes = noted.ToArray();
            historyData.toggleTasteNote?.Invoke(guestId, taste);
            DrawHistory(historyData);
        }

        private Button HistoryButton(Transform parent, string name, float height, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.color = color;
            var button = go.AddComponent<Button>();
            button.targetGraphic = image;
            if (height > 0f) go.AddComponent<LayoutElement>().preferredHeight = height;
            historySpawned.Add(go);
            return button;
        }

        private static void ResetScroll(RectTransform content)
        {
            var scroll = content.GetComponentInParent<ScrollRect>(true);
            content.anchoredPosition = Vector2.zero;
            if (scroll) scroll.verticalNormalizedPosition = 1f;
        }
    }
}
