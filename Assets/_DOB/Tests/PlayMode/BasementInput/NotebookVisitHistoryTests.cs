#if UNITY_EDITOR
// 준비 수첩 다섯째 책갈피 「방문」 (손님별 방명록 · 입맛 짐작).
// 의사코드: 수첩 프리팹만 띄워 방문 기록 데이터를 넘기고
//   책갈피가 다섯이 되고 레시피 책갈피(3)는 그대로인지, 손님 ID로 고르고 글을 받은 순서(최신 먼저) 그대로 보이는지,
//   태그를 누르면 그 손님 ID로 알리고 켜진 모양이 바로 바뀌는지, 빈 상태 · 긴 기록 · 일차 모르는 옛 글을 확인한다.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DOB.UI;
using DOB.Define;
using DOB.Systems;
using UnityEngine.InputSystem;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DOB.Tests
{
    public sealed class NotebookVisitHistoryTests
    {
        private GameObject screen;
        private PrepNotebookView view;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            screen = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_DOB/03.Prefabs/UI/PF_Notebook.prefab"));
            view = screen.GetComponentInChildren<PrepNotebookView>(true);
            for (var t = view.transform; t; t = t.parent) t.gameObject.SetActive(true);
            yield return null;
        }

        [TearDown]
        public void TearDown() => Object.Destroy(screen);

        private Transform Spread => view.transform.GetComponentsInChildren<Transform>(true).First(t => t.name == "Spread_VisitHistory");

        // 지운 칸은 이번 프레임까지 남아 있으므로 켜진 것만 찾는다.
        private List<Transform> Active(string prefix) =>
            Spread.GetComponentsInChildren<Transform>(false).Where(t => t.name.StartsWith(prefix)).ToList();

        private Button Find(string name) => Active(name).Single(t => t.name == name).GetComponent<Button>();
        private static string Label(Component c) => c.transform.Find("Label").GetComponent<TMP_Text>().text;

        private static PrepViewData Data(List<(string, string)> toggles) => new PrepViewData
        {
            tasteChoices = new[] { "고소", "담백", "진한", "달콤" },
            visitHistory = new[]
            {
                new VisitHistoryGuestData { guestId = "g1", name = "니아", lines = new[] { "2일차 · 다음엔 더 진하게!", "1일차 · 고소해서 좋았어요." }, notedTastes = new[] { "고소" } },
                new VisitHistoryGuestData { guestId = "g2", name = "하루", lines = new[] { "날짜 모름 · 달콤하면 좋겠어요." } },
            },
            toggleTasteNote = (guest, taste) => toggles.Add((guest, taste)),
        };

        [UnityTest]
        public IEnumerator TheVisitTabListsGuestsByIdShowsTheirLinesNewestFirstAndTogglesNotesForTheRightGuest()
        {
            var toggles = new List<(string, string)>();
            var data = Data(toggles);
            view.Show(data);
            view.SelectBookmark(PrepNotebookView.HistoryBookmark);
            yield return null;

            var mark = view.GetComponentsInChildren<Button>(true).Single(b => b.name == "Bookmark_5");
            Assert.That(mark.GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo("방문"));
            var recipeMark = view.GetComponentsInChildren<Button>(true).Single(b => b.name == "Bookmark_4");
            yield return new WaitForSecondsRealtime(0.3f); // 단추 손맛(ButtonFeel)이 제자리로 돌아올 시간
            Assert.That(((RectTransform)mark.transform).anchoredPosition.y,
                Is.LessThan(((RectTransform)recipeMark.transform).anchoredPosition.y - 60f), "방문 책갈피가 레시피 책갈피를 가리지 않고 그 아래에 있다");
            Assert.That(Spread.gameObject.activeSelf, Is.True, "방문 책갈피는 방문 면을 연다");
            view.SelectBookmark(PrepNotebookView.RecipeBookmark);
            yield return null;
            Assert.That(PrepNotebookView.RecipeBookmark, Is.EqualTo(3), "레시피 책갈피 번호는 그대로");
            Assert.That(Spread.gameObject.activeSelf, Is.False);
            Assert.That(view.GetComponentsInChildren<Transform>(true).First(t => t.name == "Spread_Recipes").gameObject.activeSelf, Is.True);
            view.SelectBookmark(PrepNotebookView.HistoryBookmark);
            yield return null;

            Assert.That(Active("Guest_").Select(t => t.name), Is.EqualTo(new[] { "Guest_g1", "Guest_g2" }));
            Assert.That(view.SelectedHistoryGuestId, Is.EqualTo("g1"), "처음에는 첫 손님");
            Assert.That(Spread.Find("GuestName").GetComponent<TMP_Text>().text, Is.EqualTo("니아"));
            Assert.That(Active("HistoryLine").Select(Label), Is.EqualTo(new[] { "2일차 · 다음엔 더 진하게!", "1일차 · 고소해서 좋았어요." }), "받은 순서(최신 먼저) 그대로");
            Assert.That(Active("Taste_").Select(t => t.name), Is.EqualTo(new[] { "Taste_고소", "Taste_담백", "Taste_진한", "Taste_달콤" }), "고를 수 있는 입맛만");
            Assert.That(Find("Taste_고소").transform.Find("Label").GetComponent<TMP_Text>().fontStyle, Is.EqualTo(FontStyles.Bold), "적어 둔 짐작은 켜져 보인다");

            Find("Guest_g2").onClick.Invoke();
            yield return null;
            Assert.That(view.SelectedHistoryGuestId, Is.EqualTo("g2"));
            Assert.That(Active("HistoryLine").Select(Label), Is.EqualTo(new[] { "날짜 모름 · 달콤하면 좋겠어요." }), "일차를 모르는 옛 글도 받은 그대로");
            Assert.That(Find("Taste_고소").transform.Find("Label").GetComponent<TMP_Text>().fontStyle, Is.EqualTo(FontStyles.Normal), "다른 손님의 짐작은 섞이지 않는다");

            Find("Taste_달콤").onClick.Invoke();
            yield return null;
            Assert.That(toggles, Is.EqualTo(new[] { ("g2", "달콤") }), "고른 손님 ID로 알린다");
            Assert.That(Find("Taste_달콤").transform.Find("Label").GetComponent<TMP_Text>().fontStyle, Is.EqualTo(FontStyles.Bold), "누르면 바로 켜진다");
            Assert.That(data.visitHistory[0].notedTastes, Is.EqualTo(new[] { "고소" }), "첫 손님 짐작은 그대로");

            Find("Taste_달콤").onClick.Invoke();
            yield return null;
            Assert.That(toggles.Last(), Is.EqualTo(("g2", "달콤")));
            Assert.That(Find("Taste_달콤").transform.Find("Label").GetComponent<TMP_Text>().fontStyle, Is.EqualTo(FontStyles.Normal), "다시 누르면 꺼진다");

            // 다시 받은 데이터에서도 고른 손님(ID)을 지킨다
            view.Show(data);
            yield return null;
            Assert.That(view.SelectedHistoryGuestId, Is.EqualTo("g2"));
        }

        [UnityTest]
        public IEnumerator TheVisitTabShowsAnEmptyStateAndScrollsALongHistory()
        {
            view.Show(new PrepViewData());
            view.SelectBookmark(PrepNotebookView.HistoryBookmark);
            yield return null;
            Assert.That(Spread.Find("Later").gameObject.activeSelf, Is.True);
            Assert.That(Spread.Find("Later").GetComponent<TMP_Text>().text, Does.Contain("아직 방명록을 남긴 손님이 없어요"));
            Assert.That(Active("Guest_"), Is.Empty);
            Assert.That(view.SelectedHistoryGuestId, Is.Null);

            var lines = Enumerable.Range(1, 30).Reverse().Select(d => $"{d}일차 · 글 {d}").ToArray();
            view.Show(new PrepViewData
            {
                visitHistory = new[] { new VisitHistoryGuestData { guestId = "g9", name = "오래된 손님", lines = lines } },
                tasteChoices = new[] { "고소" },
            });
            yield return null;
            Assert.That(Spread.Find("Later").gameObject.activeSelf, Is.False);
            Assert.That(Active("HistoryLine").Count, Is.EqualTo(30), "긴 기록도 모두 쌓는다");
            var scroll = Spread.Find("Lines").GetComponent<ScrollRect>();
            Assert.That(scroll.content.rect.height, Is.GreaterThan(((RectTransform)scroll.transform).rect.height), "보이는 칸보다 길면 휠로 내린다");
            Assert.That(Active("HistoryLine").First().Find("Label").GetComponent<TMP_Text>().text, Is.EqualTo("30일차 · 글 30"));
        }
    }

    public sealed partial class BasementFirstDayTests
    {
        [UnityTest]
        public IEnumerator DungeonBookmarkKeepsThirdFloorHeatAtThreeAndShowsPastEventBesideUnknownRisks()
        {
            // 전날 열 이변(+1)을 본 손님의 기록과 귀환 보고로 공개한 3층 기본 열을 함께 복원한다.
            var pastEvent = new ClueRecord("지난손님", "인간", "전사", "3층 용암 균열",
                "event.heat/Dialogue/열기", "열기", "열", 1, "event.heat",
                (int)ClueSource.Line, (int)ClueRecordTarget.Floor);
            var floors = new FloorProgressState(3, 0, new[] { new FloorReveal(3, new[] { "열" }) });
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 3, 50, Garlic(1),
                daySeed: 17, floors: floors, clues: new[] { pastEvent });
            yield return ContinueToPreparation(3);
            yield return Press(Key.Tab);
            yield return Click("Bookmark_1");

            var notebook = Object.FindAnyObjectByType<PrepNotebookView>();
            var title = notebook.GetComponentsInChildren<TMP_Text>()
                .Single(t => t.name == "Title" && t.text == "3층 · 용암 균열");
            var card = title.transform.parent;
            var risks = card.Find("Risks").GetComponentsInChildren<TMP_Text>()
                .Where(t => t.isActiveAndEnabled).Select(t => t.text).ToArray();
            Assert.That(risks, Is.EquivalentTo(new[] { "열 3", "?", "?" }),
                "지난 열 이변을 기본 강도에 더하지 않고, 모르는 두 축은 이름 대신 ?로 보인다");
            var tags = card.Find("Tags").GetComponentsInChildren<TMP_Text>()
                .Where(t => t.isActiveAndEnabled).Select(t => t.text);
            Assert.That(tags, Does.Contain("이변 기록 · 열기"), "같은 3층 카드에 지난 이변의 표현이 남는다");
        }
    }
}
#endif
