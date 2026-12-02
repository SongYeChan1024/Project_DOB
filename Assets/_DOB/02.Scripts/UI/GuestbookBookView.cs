// =====================================================================
// GuestbookBookView — 방명록 화면 (GuestbookView의 실제 구현, 계약 초안 4장 · 시안 08)
// 역할   : 펼친 책 한 쪽에 하루씩(1일차 · 2일차 …), 그날 손님들의 이름과 맛 소감을 방문 순서로 적는다. 두 쪽씩 넘겨 본다.
// 호출자 : DayFlowPresenter (Show · Hide, Closed 구독). 계산 · 판정은 하지 않는다.
// 상태   : 마지막으로 받은 글로 나눈 쪽 목록과 지금 펼친 면 번호. 본 소감 목록(실행 동안), 써지는 글자 수. 게임 상태는 갖지 않는다.
//
// 의사코드
// [Show]  매번 전체 목록을 받는다 → 일차가 바뀌거나 한 쪽 줄 수(linesPerPage)를 넘으면 새 쪽으로 나눈다
//         → 가장 최근 쪽이 보이는 면을 펼친다 → 창을 켠다
//         일차를 모르는 글(일차 값이 생기기 전 저장)은 「지난 기록」 쪽에 모은다
//         오늘 일차를 받았는데 오늘 글이 없으면 「N일차」 빈 쪽을 끝에 더하고 「오늘은 남긴 글이 없어요」를 가운데 흐리게 적는다
// [그리기] 펼친 면의 왼쪽 · 오른쪽 쪽에 제목(N일차)과 그날 글을 「첫 방문 · 재방문」 소제목으로 나눠 채운다 (이름은 칸 표시). 쪽이 없으면 비운다 → 앞 · 뒤 넘김은 넘길 쪽이 있을 때만
// [넘김]  앞 · 뒤로 한 면(두 쪽)씩 옮겨 다시 그린다. PageFlip이 있으면 종이가 넘어가며 책등을 지날 때 바꾼다 (넘기는 중 누름은 무시)
// [새 글]  (시안 18 ⑤) 이번 실행에서 아직 안 본 소감은 펼친 쪽에서 한 글자씩 써지듯 나타난다 (왼쪽 다음 오른쪽, 이미 본 글 뒤부터).
//         다 써지면 본 글로 기억해 다음부터는 바로 보인다
// [이름]  손님 이름은 링크로 적고, 마우스가 그 위에 있으면 이름 · 종족 · 직업 · 누적 호감 카드를 마우스 옆에 띄운다 (값은 받은 그대로).
//         카드가 방명록 화면 밖으로 나가면 안쪽으로 밀어 넣는다
// [닫기]  [닫기] 버튼 · Esc → 닫기 입력을 알리고 스스로 숨는다 (DayFlowPresenter의 Hide가 다시 불려도 무해)
//         ESC 메뉴가 열려 있으면(timeScale 0) Esc는 메뉴 몫. UIManager.IsScreenOpen이 IsAnyOpen을 읽어 ESC 메뉴를 열지 않는다
// [Hide]  창을 끈다. 여러 번 불리거나 씬 종료 중(창 파괴됨)이어도 오류 없이 지나간다
// =====================================================================
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DOB.UI
{
    /// <summary>책 모양 방명록. 한 쪽에 하루.</summary>
    public sealed class GuestbookBookView : GuestbookView
    {
        /// <summary>보이고 숨길 창 루트. 평소 비활성.</summary>
        [SerializeField] private GameObject panel;
        /// <summary>왼쪽 · 오른쪽 쪽의 제목 (N일차).</summary>
        [SerializeField] private TMP_Text leftName, rightName;
        /// <summary>왼쪽 · 오른쪽 쪽의 그날 글 (손님 이름 + 맛 소감, 방문 순서).</summary>
        [SerializeField] private TMP_Text leftLine, rightLine;
        /// <summary>제목 밑줄. 빈 쪽에서는 숨긴다.</summary>
        [SerializeField] private GameObject leftRule, rightRule;
        [SerializeField] private Button prev, next, close;
        /// <summary>앞 · 뒤 쪽을 누를 때 종이가 넘어가는 연출. 비어 있으면 바로 바뀐다.</summary>
        [SerializeField] private PageFlip flip;

        /// <summary>새 소감이 써지는 빠르기 (초당 글자 수).</summary>
        [SerializeField] private float charsPerSecond = 25f;
        /// <summary>한 쪽에 적는 글 수. 넘치면 같은 일차를 다음 쪽에 이어 적는다.</summary>
        [SerializeField] private int linesPerPage = 6;
        /// <summary>글 앞 손님 이름 색.</summary>
        [SerializeField] private Color nameColor = new Color32(138, 90, 48, 255);
        /// <summary>오늘 글이 없는 쪽의 안내 글자 색 (흐리게).</summary>
        [SerializeField] private Color emptyColor = new Color32(138, 112, 85, 255);

        [Header("이름 마우스 카드")]
        /// <summary>이름에 마우스를 올리면 보이는 작은 카드 (이름 · 종족 · 직업 · 호감). 평소 비활성.</summary>
        [SerializeField] private RectTransform nameCard;
        [SerializeField] private TMP_Text nameCardText;
        /// <summary>카드가 마우스에서 떨어진 거리 (캔버스 단위).</summary>
        [SerializeField] private Vector2 nameCardOffset = new Vector2(18f, -18f);

        private sealed class PageData
        {
            public string title;
            public readonly List<GuestbookLineData> entries = new List<GuestbookLineData>();
        }

        private readonly List<PageData> pages = new List<PageData>();
        // 펼친 왼쪽 · 오른쪽 쪽의 글 (이름 링크 번호 → 글)
        private PageData leftShown, rightShown;
        private int spread;
        // 글 칸의 원래 세로 정렬 (빈 쪽 안내만 가운데로 옮겼다가 되돌린다)
        private VerticalAlignmentOptions? bodyAlign;

        // 이번 실행에서 다 써진 소감 (일차 + 이름 + 소감). 다시 열면 바로 보인다
        private static readonly HashSet<string> seenLines = new HashSet<string>();
        // 써지는 중인 쪽: 글자 칸, 이미 본 글까지의 글자 수, 다 써지면 본 글로 남길 키
        private readonly List<(TMP_Text text, int start, List<string> keys)> typing = new List<(TMP_Text, int, List<string>)>();
        private float typed;

        private int LastSpread => Mathf.Max(0, (pages.Count - 1) / 2);

        // 마지막으로 연 방명록 (Esc 순서용). 화면은 하나뿐이라 정적 하나로 충분하다
        private static GuestbookBookView current;

        // 0일차 안내 해설 캐시. 쪽이 바뀔 때(Show가 쪽을 새로 만들 때 포함)만 대사표와 다시 대조한다.
        private PageData explainedPage;
        private string explained;
        private static DOB.Define.GuestbookLines tasteTable;

        // 글을 대사표(GuestbookLineJudge가 고른 문장)와 대조해 그 글에 실제로 드러난 맛만 해설한다. 표 밖 글은 일반 안내.
        //   「모두 안 맞았을 때」 문장 → 맞은 맛 없음, 그 맛이 가장 먹고 싶은 맛.
        //   「맞았을 때」만 → 원하는 맛을 다 맞춤. 「맞았을 때」+「더 원할 때」 → 둘을 함께 담으라고.
        private static string ExplainTaste(GuestbookLineData entry)
        {
            string line = entry.Line ?? "";
            if (!tasteTable) tasteTable = DOB.Define.GuestbookLines.Load();
            var liked = new List<string>();
            var wanted = new List<string>();
            if (tasteTable)
                foreach (var e in tasteTable.Entries)
                {
                    if (e == null || string.IsNullOrEmpty(e.taste)) continue;
                    if (!string.IsNullOrEmpty(e.missed) && line.Contains(e.missed))
                        return $"이번 접시는 {entry.GuestName}의 입맛에 맞지 않았어요. 다음 주문에는 글에서 부탁한 ‘{e.taste}’ 키워드를 챙겨 보세요.";
                    if (!string.IsNullOrEmpty(e.liked) && line.Contains(e.liked)) liked.Add(e.taste);
                    else if (!string.IsNullOrEmpty(e.wantMore) && line.Contains(e.wantMore)) wanted.Add(e.taste);
                }
            if (liked.Count == 0)
                return $"{entry.GuestName}의 맛 소감이에요. 다시 오면 소감에 나온 맛을 떠올려 주세요.";
            string likedText = string.Join(" · ", liked);
            if (wanted.Count == 0)
                return $"‘{likedText}’ 모두 {entry.GuestName}의 입맛에 맞았어요. 다음에도 이 조합을 써 보세요.";
            return $"‘{likedText}’ 맛을 좋아했고 ‘{string.Join(" · ", wanted)}’ 맛도 원했어요. {entry.GuestName}의 다음 주문에는 함께 담아 보세요.";
        }

        /// <summary>0일차 안내: 가장 최근 쪽(펼치면 보이는 오늘 쪽)의 본문. 닫혀 있으면 null.</summary>
        public RectTransform TutorialReadTarget
        {
            get
            {
                if (!IsOpen) return null;
                var body = rightShown != null ? rightLine : leftLine;
                return body ? body.rectTransform : null;
            }
        }

        /// <summary>
        /// 0일차 안내: 소감이 써지는 중에는 읽는 법 한 줄, 다 써진 뒤에는 그 글에 드러난 입맛과 다음 주문에 활용하는 방법을 알려 준다.
        /// 빈 쪽이면 글이 없는 이유를 알린다.
        /// </summary>
        public string TutorialReadHint
        {
            get
            {
                var page = rightShown ?? leftShown;
                if (page == null || page.entries.Count == 0)
                    return "오늘은 남긴 글이 없어요. 식사를 마친 손님만 소감을 남겨요. ‘닫기’를 눌러 아침으로 넘어가세요.";
                // 쓰는 중에는 읽는 법 한 가지만. 다 써진 뒤에야 그 글에 드러난 맛의 뜻과 다음 행동을 붙인다(안내가 글보다 커지지 않게).
                if (typing.Count > 0)
                    return "이름 옆에 손님의 소감이 적혀요. 맛을 나타내는 표현을 찾아보세요.";
                if (explainedPage != page)
                {
                    explainedPage = page;
                    explained = ExplainTaste(page.entries[0]) + " 다 읽으면 Esc로 닫으세요.";
                }
                return explained;
            }
        }

        public bool IsOpen => panel && panel.activeInHierarchy;

        /// <summary>열려 있는 방명록이 있는지. 있으면 Esc는 방명록을 닫고 ESC 메뉴를 열지 않는다.</summary>
        public static bool IsAnyOpen => current && current.IsOpen;

        private void OnEnable()
        {
            if (close) close.onClick.AddListener(Close);
            if (prev) prev.onClick.AddListener(Prev);
            if (next) next.onClick.AddListener(Next);
        }

        private void OnDisable()
        {
            if (close) close.onClick.RemoveListener(Close);
            if (prev) prev.onClick.RemoveListener(Prev);
            if (next) next.onClick.RemoveListener(Next);
        }

        public override void Show(IReadOnlyList<GuestbookLineData> data, int today = 0)
        {
            Paginate(data);
            // 오늘 글이 없으면(모두 돌려보낸 날 · 아직 영업 전) 오늘 쪽을 빈 쪽으로 더한다 (시안 2026-11-30)
            if (today > 0 && (data == null || !data.Any(line => line.Day == today)))
                pages.Add(new PageData { title = $"{today}일차" });
            spread = LastSpread; // 새 글이 완성될 때마다 불리므로 가장 최근 쪽을 펼친다
            Draw();
            if (panel) panel.SetActive(true);
            current = this;
        }

        public override void Hide()
        {
            if (panel) panel.SetActive(false);
        }

        // 받은 순서(오래된 방문부터)를 지키며 일차가 바뀌거나 쪽이 차면 새 쪽을 연다
        private void Paginate(IReadOnlyList<GuestbookLineData> data)
        {
            pages.Clear();
            if (data == null) return;
            int perPage = Mathf.Max(1, linesPerPage);
            PageData page = null;
            int pageDay = -1;
            foreach (var line in data)
            {
                if (page == null || line.Day != pageDay || page.entries.Count >= perPage)
                {
                    bool continued = page != null && line.Day == pageDay;
                    page = new PageData { title = (line.Day > 0 ? $"{line.Day}일차" : "지난 기록") + (continued ? " (이어서)" : "") };
                    pages.Add(page);
                    pageDay = line.Day;
                }
                page.entries.Add(line);
            }
        }

        private void Update()
        {
            // ESC 메뉴가 먼저 받는다 (BasementPauseInput은 실행 순서 -150, 메뉴가 열리면 timeScale 0)
            if (IsOpen && !NotebookOverlay.BlocksUnderlyingInput && Time.timeScale > 0f && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                Close();
            if (IsOpen) Type();
            if (IsOpen) HoverName();
            else if (nameCard && nameCard.gameObject.activeSelf) nameCard.gameObject.SetActive(false);
        }

        // 마우스가 손님 이름(링크) 위에 있으면 그 손님의 이름 · 종족 · 직업 · 호감 카드를 마우스 옆에 띄운다
        private void HoverName()
        {
            if (!nameCard || !nameCardText) return;
            var line = Mouse.current != null ? NameUnder(Mouse.current.position.ReadValue()) : null;
            if (line == null)
            {
                if (nameCard.gameObject.activeSelf) nameCard.gameObject.SetActive(false);
                return;
            }
            var l = line.Value;
            var info = new StringBuilder($"<size=120%>{l.GuestName}</size>");
            info.Append("\n").Append(string.IsNullOrEmpty(l.RaceJob) ? "종족 · 직업 모름" : l.RaceJob);
            if (l.Affinity >= 0) info.Append($"\n호감 <color=#{ColorUtility.ToHtmlStringRGB(nameColor)}>{l.Affinity}</color>");
            nameCardText.text = info.ToString();
            var parent = (RectTransform)nameCard.parent;
            var canvas = nameCard.GetComponentInParent<Canvas>();
            var camera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (!nameCard.gameObject.activeSelf) nameCard.gameObject.SetActive(true);
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, Mouse.current.position.ReadValue(), camera, out var local))
            {
                // 오른쪽 · 아래 끝 이름에서도 카드가 화면 밖으로 나가지 않게 부모 안으로 밀어 넣는다 (글자 수에 맞춘 크기를 먼저 확정)
                LayoutRebuilder.ForceRebuildLayoutImmediate(nameCard);
                Vector2 p = local + nameCardOffset, size = nameCard.rect.size, pivot = nameCard.pivot;
                Rect area = parent.rect;
                p.x = Mathf.Clamp(p.x, area.xMin + size.x * pivot.x, area.xMax - size.x * (1f - pivot.x));
                p.y = Mathf.Clamp(p.y, area.yMin + size.y * pivot.y, area.yMax - size.y * (1f - pivot.y));
                nameCard.localPosition = p;
            }
        }

        private GuestbookLineData? NameUnder(Vector2 screen)
        {
            foreach (var (body, page) in new[] { (leftLine, leftShown), (rightLine, rightShown) })
            {
                if (!body || page == null) continue;
                var canvas = body.canvas;
                var camera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
                int link = TMP_TextUtilities.FindIntersectingLink(body, screen, camera);
                if (link < 0) continue;
                // 써지는 중이라 아직 안 보이는 이름은 고르지 않는다
                if (body.textInfo.linkInfo[link].linkTextfirstCharacterIndex >= body.maxVisibleCharacters) continue;
                if (int.TryParse(body.textInfo.linkInfo[link].GetLinkID(), out int i) && i >= 0 && i < page.entries.Count)
                    return page.entries[i];
            }
            return null;
        }

        // 써지는 중인 쪽을 왼쪽부터 차례로, 이미 본 글 뒤에서부터 한 글자씩 더 보인다. 다 써진 쪽의 글은 본 글로 기억한다
        private void Type()
        {
            if (typing.Count == 0) return;
            typed += Mathf.Min(Time.unscaledDeltaTime, 0.05f) * charsPerSecond;
            int left = Mathf.FloorToInt(typed);
            bool done = true;
            foreach (var (text, start, keys) in typing)
            {
                int length = text.GetParsedText().Length;
                int fresh = Mathf.Max(0, length - start);
                text.maxVisibleCharacters = start + Mathf.Clamp(left, 0, fresh);
                if (left >= fresh) foreach (var key in keys) seenLines.Add(key);
                else done = false;
                left -= fresh;
            }
            if (done) typing.Clear();
        }

        private void Close()
        {
            if (!IsOpen) return;
            Hide();
            RaiseClosed();
        }

        private void Prev() { if (spread > 0) Turn(false, () => { spread--; Draw(); }); }
        private void Next() { if (spread < LastSpread) Turn(true, () => { spread++; Draw(); }); }

        private void Turn(bool forward, System.Action swap)
        {
            if (flip) flip.Play(forward, swap);
            else swap();
        }

        private void Draw()
        {
            typing.Clear();
            typed = 0f;
            Page(spread * 2, leftName, leftLine, leftRule);
            Page(spread * 2 + 1, rightName, rightLine, rightRule);
            if (prev) prev.gameObject.SetActive(spread > 0);
            if (next) next.gameObject.SetActive(spread < LastSpread);
        }

        private static string Key(GuestbookLineData line) => line.Day + "\n" + line.GuestName + "\n" + line.Line;

        private void Page(int index, TMP_Text title, TMP_Text body, GameObject rule)
        {
            var page = index < pages.Count ? pages[index] : null;
            if (body == leftLine) leftShown = page; else rightShown = page;
            if (title) title.text = page != null ? page.title : "";
            if (rule) rule.SetActive(page != null);
            if (!body) return;
            if (bodyAlign == null) bodyAlign = body.verticalAlignment;
            body.verticalAlignment = page != null && page.entries.Count == 0 ? VerticalAlignmentOptions.Middle : bodyAlign.Value;
            if (page == null) { body.text = ""; return; }
            if (page.entries.Count == 0)
            {
                // 💡 문구 가안
                body.text = $"<align=center><color=#{ColorUtility.ToHtmlStringRGB(emptyColor)}><size=110%>오늘은 남긴 글이 없어요</size>\n\n<size=85%>손님이 식사를 마치면 여기에 소감을 남겨요</size></color></align>";
                body.maxVisibleCharacters = 99999;
                return;
            }

            // 쪽 안을 「첫 방문」 · 「재방문」 소제목으로 나눈다 (스케치 2026-11-30). 🔴 단골 기준값이 정해지면 「단골」 칸을 더한다
            // 새 글이 처음 나오는 곳부터 써지게, 그 앞까지 보이는 글자 수를 센다
            var text = new StringBuilder();
            string hex = ColorUtility.ToHtmlStringRGB(nameColor);
            int start = -1;
            var freshKeys = new List<string>();
            foreach (var (returning, heading) in Sections)
            {
                bool any = false;
                for (int i = 0; i < page.entries.Count; i++)
                {
                    var line = page.entries[i];
                    if (line.Returning != returning) continue;
                    if (!any)
                    {
                        if (text.Length > 0) text.Append("\n\n");
                        text.Append($"<size=80%><color=#{hex}><u>{heading}</u></color></size>");
                        any = true;
                    }
                    text.Append('\n');
                    string key = Key(line);
                    if (!seenLines.Contains(key))
                    {
                        if (start < 0) start = VisibleLength(text);
                        freshKeys.Add(key);
                    }
                    text.Append($"<link=\"{i}\"><mark=#{hex}30><color=#{hex}> {line.GuestName} </color></mark></link>  {line.Line}");
                }
            }
            body.text = text.ToString();
            body.maxVisibleCharacters = start < 0 ? 99999 : start;
            if (start >= 0) typing.Add((body, start, freshKeys));
        }

        private static readonly (bool returning, string heading)[] Sections = { (false, "첫 방문"), (true, "재방문") };

        // 서식 태그(<...>)를 뺀 글자 수 = TMP가 세는 보이는 글자 수
        private static int VisibleLength(StringBuilder text) =>
            System.Text.RegularExpressions.Regex.Replace(text.ToString(), "<[^>]*>", "").Length;
    }
}
