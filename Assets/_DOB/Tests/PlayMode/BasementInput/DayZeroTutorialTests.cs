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
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        [UnityTest]
        public IEnumerator LeavingTheTutorialEarlyStillSkipsItOnTheNextNewGame()
        {
            SeedAutosave(2, 59, 1);
            yield return LoadTitle();
            yield return Click("NewGameButton");
            yield return Click("NoButton");
            Assert.That(BasementComposition.OpenSaves().TutorialSeen, Is.False);

            yield return Click("NewGameButton");
            yield return Click("YesButton");
            yield return Until(() => ReadyDay(0), "첫 새 게임은 0일차");
            Assert.That(new FirstServiceSaveStore(directory).TutorialSeen, Is.True);
            AssertCheckpoint("autosave", 2, 59, 1);
            yield return Press(Key.Escape);
            yield return Click("Exit");
            yield return Click("ConfirmExit");
            yield return Until(() => TitleIsReady() && !SceneLoadService.IsLoading && !BasementComposition.Current, "연습 도중 타이틀 복귀");
            yield return Click("NewGameButton");
            yield return Click("YesButton");
            yield return Until(() => ReadyDay(1), "다시 시작하면 본영업");
            Assert.That(BasementComposition.Current.Game.IsTutorialDay, Is.False);
            Assert.That(SceneManager.GetSceneByName(BasementComposition.TutorialScene).isLoaded, Is.False);
            AssertCheckpoint("autosave", 2, 59, 1);
        }

        // 재료 칸은 매 클릭 후 다시 그려진다. 각 칸에서 실제로 연결한 선택 이벤트를 호출한다.
        private static IEnumerator AddPantryItem(string scrollName, string spriteName)
        {
            yield return null;
            var scroll = Object.FindAnyObjectByType<KitchenView>().GetComponentsInChildren<ScrollRect>().Single(s => s.name == scrollName);
            var tile = scroll.content.GetComponentsInChildren<Button>().Single(b =>
            {
                var icon = b.transform.Find("Icon")?.GetComponent<Image>();
                return icon && icon.sprite && icon.sprite.name == spriteName;
            });
            Assert.That(tile.IsInteractable(), Is.True);
            tile.onClick.Invoke();
            yield return null;
        }

        [UnityTest]
        public IEnumerator GuestbookGuideReadsThePreferencesRevealedByEachEntry()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_DOB/03.Prefabs/UI/PF_Guestbook.prefab");
            var instance = Object.Instantiate(prefab);
            try
            {
                var book = instance.GetComponentInChildren<GuestbookBookView>(true);
                var lines = GuestbookLines.Load();
                var savory = lines.Find("고소");
                var sweet = lines.Find("달콤");
                var entries = new[]
                {
                    (savory.liked + " " + sweet.liked, "고소", "달콤", false),
                    (savory.liked + " " + sweet.wantMore, "고소", "달콤", true),
                    (sweet.liked + " " + savory.wantMore, "달콤", "고소", true),
                    (savory.missed, "고소", "", false),
                    ("오늘 들러서 기뻤어.", "", "", false)
                };
                foreach (var (line, liked, wanted, partial) in entries)
                {
                    book.Show(new[] { new GuestbookLineData("하루", line, 1) }, 1);
                    yield return Until(() => book.TutorialReadHint.Contains("닫으세요"), "방명록 한 줄 작성 완료");
                    string hint = book.TutorialReadHint;
                    Assert.That(hint, Does.Contain("하루"));
                    if (liked.Length != 0) Assert.That(hint, Does.Contain(liked));
                    if (wanted.Length != 0) Assert.That(hint, Does.Contain(wanted));
                    if (partial)
                    {
                        Assert.That(hint.IndexOf(liked, System.StringComparison.Ordinal),
                            Is.LessThan(hint.IndexOf(wanted, System.StringComparison.Ordinal)), "이번에 좋아한 맛, 더 원한 맛 순서");
                        Assert.That(hint, Does.Contain("원했"));
                    }
                    if (!line.Contains(sweet.liked) && !line.Contains(sweet.wantMore))
                        Assert.That(hint, Does.Not.Contain("달콤"), "글에 없는 선호를 안내가 공개하지 않는다");
                    if (liked.Length == 0) Assert.That(hint, Does.Not.Contain("고소"));
                }
                book.Show(System.Array.Empty<GuestbookLineData>(), 1);
                Assert.That(book.TutorialReadHint, Does.Contain("남긴 글이 없어요"));
            }
            finally { Object.Destroy(instance); }
        }

        // 보고 안내 계약(ReturnReportView): TutorialActionTarget/Hint, CanAdvanceTutorialHint, AdvanceTutorialHint.
        // 단계는 위험 → 재료 → 호감 순이다. 실제 보고 프리팹에 값을 넣어 단계별 대상·문구를 확인한다.
        private static ReturnGuestData ReportGuest(string name, LootData[] loot, int delta, bool hasAffection) => new ReturnGuestData
        {
            guestId = name, visitId = "v-" + name, name = name, result = ReturnResult.Success,
            axes = new[] { new AxisResultData { risk = "독", shortfall = 1, need = 2, have = 1 } },
            loot = loot,
            affectionDelta = delta,
            affectionWhy = hasAffection ? "대기 +1 · 맛 +1" : null,
            affectionNext = hasAffection ? "단골까지 6" : null,
            affectionRatio = .4f,
        };

        [UnityTest]
        public IEnumerator ReportGuideWalksRiskLootAndSignedAffectionForEachGuest()
        {
            var instance = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_DOB/03.Prefabs/UI/PF_ReturnReport.prefab"));
            try
            {
                var view = instance.GetComponentInChildren<ReturnReportView>(true);
                var fields = new UnityEditor.SerializedObject(view);
                T Field<T>(string name) where T : Object => (T)fields.FindProperty(name).objectReferenceValue;
                var axisList = Field<RectTransform>("axisList");
                var lootList = Field<RectTransform>("lootList");
                var lootScroll = (RectTransform)lootList.parent;
                var lootEmpty = (RectTransform)Field<GameObject>("lootEmpty").transform;
                // 호감 줄은 숫자·이유·다음 목표·막대가 형제로 놓인다. 안내 영역이 그 화면 위치를 덮는지로 확인한다.
                var affectionParts = new[] { "affectionDelta", "affectionWhy", "affectionNext" }
                    .Select(n => (RectTransform)Field<TMP_Text>(n).transform)
                    .Append(Field<RectTransform>("affectionFill")).ToArray();
                var corners = new Vector3[4];
                // 안내 영역(area)의 화면 사각형이 part의 중심을 덮는지.
                void AssertCovers(RectTransform area, RectTransform part, string what)
                {
                    area.GetWorldCorners(corners);
                    Vector3 c = part.TransformPoint(part.rect.center);
                    Assert.That(c.x >= corners[0].x && c.x <= corners[2].x && c.y >= corners[0].y && c.y <= corners[2].y, Is.True,
                        $"{what}이(가) {part.name}을(를) 덮는다");
                }
                var next = Field<Button>("nextButton");
                var confirm = Field<Button>("confirmButton");

                var guests = new[]
                {
                    ReportGuest("하루", new[] { new LootData { id = "slime", name = "슬라임 점액", count = 2 }, new LootData { id = "moss", name = "물이끼", count = 1 } }, 3, true),
                    ReportGuest("보리", System.Array.Empty<LootData>(), -1, true),
                    ReportGuest("솔", new[] { new LootData { id = "slime", name = "슬라임 점액", count = 1 } }, 0, true),
                    ReportGuest("모래", new[] { new LootData { id = "moss", name = "물이끼", count = 3 } }, 0, false),
                };
                view.Show(new MorningReportData(0, 50, 1));
                view.ShowReport(new ReturnReportViewData { guests = guests });
                yield return null;

                for (int g = 0; g < guests.Length; g++)
                {
                    if (g > 0)
                    {
                        // 다른 손님으로 넘기면 안내는 위험 단계부터 다시 시작한다. 일반 보고 조작은 안내 중에도 그대로 쓸 수 있다.
                        Assert.That(next.IsInteractable(), Is.True);
                        next.onClick.Invoke();
                        // 종이를 넘기는 동안은 대상이 없다. 넘김이 끝나면 위험 단계로 돌아온다.
                        yield return Until(() => view.TutorialActionTarget, "손님 변경 후 보고 넘김 완료");
                    }
                    var guest = guests[g];
                    Assert.That(view.TutorialActionTarget, Is.SameAs(axisList), guest.name + ": 위험 단계");
                    Assert.That(view.TutorialActionHint, Does.Contain("독"));
                    Assert.That(view.CanAdvanceTutorialHint, Is.True);
                    Assert.That(confirm.IsInteractable(), Is.True, "안내 중에도 최종 정산 단추가 살아 있다");

                    view.AdvanceTutorialHint();
                    yield return null;
                    var lootTarget = view.TutorialActionTarget;
                    // 재료 안내 영역은 「가져온 재료」 제목과 본문(재료 목록 또는 빈 칸 문구)을 함께 감싼다.
                    Assert.That(lootTarget, Is.Not.Null.And.Not.SameAs(axisList), guest.name + ": 재료 단계");
                    var lootBody = guest.loot.Length > 0 ? lootScroll : lootEmpty;
                    AssertCovers(lootTarget, lootBody, guest.name + ": 재료 안내 영역");
                    var lootHeader = lootBody.parent.Find("LootHeader") as RectTransform;
                    if (lootHeader) AssertCovers(lootTarget, lootHeader, guest.name + ": 재료 안내 영역");
                    string lootHint = view.TutorialActionHint;
                    if (guest.loot.Length == 0) Assert.That(lootHint, Does.Contain("없"), "가져온 재료가 없음");
                    foreach (var item in guest.loot)
                    {
                        Assert.That(lootHint, Does.Contain(item.name));
                        if (item.count > 1) Assert.That(lootHint, Does.Contain(item.count.ToString()), item.name + " 개수");
                    }
                    Assert.That(view.CanAdvanceTutorialHint, Is.True);

                    view.AdvanceTutorialHint();
                    yield return null;
                    var affectionTarget = view.TutorialActionTarget;
                    Assert.That(affectionTarget, Is.Not.Null, guest.name + ": 호감 단계");
                    Assert.That(affectionTarget, Is.Not.SameAs(axisList).And.Not.SameAs(lootTarget));
                    foreach (var part in affectionParts) AssertCovers(affectionTarget, part, guest.name + ": 호감 안내 영역");
                    string affectionHint = view.TutorialActionHint;
                    var signed = new System.Text.RegularExpressions.Regex(@"[+\-−]\d");
                    // 기대값은 모두 보고 기록(affectionDelta·affectionWhy)에서 온다.
                    if (!string.IsNullOrEmpty(guest.affectionWhy))
                    {
                        string expected = guest.affectionDelta > 0 ? "+" + guest.affectionDelta : guest.affectionDelta.ToString();
                        if (guest.affectionDelta < 0)
                            Assert.That(affectionHint.Contains(expected) || affectionHint.Contains("−" + -guest.affectionDelta), Is.True, "음수 호감: " + affectionHint);
                        else if (guest.affectionDelta == 0)
                            Assert.That(System.Text.RegularExpressions.Regex.IsMatch(affectionHint, @"(?<![\d])\+?0(?!\d)"), Is.True, "0 호감: " + affectionHint);
                        else
                            Assert.That(affectionHint, Does.Contain(expected));
                    }
                    else
                        Assert.That(signed.IsMatch(affectionHint), Is.False, "호감 기록이 없으면 숫자를 지어내지 않는다: " + affectionHint);
                    Assert.That(view.CanAdvanceTutorialHint, Is.False, "호감이 마지막 단계");
                }
            }
            finally { Object.Destroy(instance); }
        }

        [UnityTest]
        public IEnumerator DayZeroUsesTheRealRestaurantThroughTheReportAndLoadsDayOne()
        {
            TestGuestRoster.Clear();
            yield return LoadTitle();
            yield return Click("NewGameButton");
            yield return Until(() => ReadyDay(0), "0일차 식당 진입");
            Assert.That(BasementComposition.Current.Game.IsTutorialDay, Is.True);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(BasementComposition.RestaurantScene));
            var guide = Object.FindAnyObjectByType<TutorialFocusGuide>();
            Assert.That(guide, Is.Not.Null);
            Assert.That(guide.GetComponentsInChildren<Graphic>(true).All(g => !g.raycastTarget), Is.True);
            Assert.That(BasementComposition.OpenSaves().TryLoad(FirstServiceSaveSlot.Auto, out _), Is.False);
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "입구의 첫 손님");
            var first = s.Guests.Agents[0];
            Assert.That(s.Service.TryGetTutorialGuide(out var target, out _, out _), Is.True);
            Assert.That(target, Is.EqualTo(first.transform));
            yield return Greet(s, first);
            Assert.That(FindActiveButton("SendHomeButton"), Is.Null);
            var view = Object.FindAnyObjectByType<GuestDialogueView>();
            var speech = first.Visit.Clues.First(c => c.Channel == DialogueClueChannel.Dialogue);
            yield return ClickPhrase(view.GetComponentInChildren<TextLinkClick>().GetComponent<TMP_Text>(), speech.Text);
            Assert.That(first.Visit.IsDiscovered(speech.Key), Is.True);
            var observation = view.GetComponentsInChildren<ClueTooltip>().FirstOrDefault();
            if (observation) yield return ClickClue(observation);
            yield return Click("FollowButton");
            yield return Until(() => !s.Hud.Dialogue.BlocksWorldInput, "동행 시작");
            var seat = s.Layout.GetSeat(0);
            Place(s.Player, seat.position + Vector3.back * .6f);
            yield return Until(() => Vector3.Distance(first.transform.position, seat.position) < 1.6f, "자리 도착");
            yield return Retry(s.Service.TryInteract, "자리 안내");
            yield return Until(() => first.Move == GuestAgent.Movement.Seated, "착석");
            Place(s.Player, s.Layout.Kitchen.position);
            yield return Retry(s.Service.TryInteract, "실제 주방 열기");
            Assert.That(UIManager.IsKitchenOpen, Is.True);
            var orders = UIManager.KitchenOrders;
            Assert.That(s.Kitchen.TryGetTutorialGuide(out _, out var shelf, out var emptyHint), Is.True);
            Assert.That(shelf, Is.Not.Null);
            yield return AddPantryItem("IngredientScroll", "T_UI_IngFlour");
            Assert.That(s.Kitchen.TryGetTutorialGuide(out _, out _, out var partialHint), Is.True);
            Assert.That(partialHint, Does.Contain("밀가루").And.Contain("1개").And.Not.EqualTo(emptyHint));
            yield return AddPantryItem("IngredientScroll", "T_UI_IngFlour");
            yield return AddPantryItem("IngredientScroll", "T_UI_IngFlour");
            Assert.That(s.Kitchen.TryGetTutorialGuide(out _, out var excess, out var excessHint), Is.True);
            Assert.That(excess.GetComponent<Button>().IsInteractable(), Is.True, "빼야 하는 재료가 담긴 칸");
            Assert.That(excessHint, Does.Contain("빼"));
            yield return Click(excess.name);
            yield return Click("PotSlot2");
            yield return Click("PotSlot1");
            var spices = MarketRules.Load().Spices.Where(s0 => orders.StockOf(s0.id) > 0).Select(s0 => s0.id).Prepend(null);
            var choices = from recipe in KitchenRules.Load().Recipes where recipe.startUnlocked
                          from spice in spices
                          let ingredients = recipe.ingredients.ToDictionary(i => i.id, i => i.count)
                          where orders.Preview(first.VisitId, ingredients, spice, recipe.tool).Check == CookStartResult.Started
                          select new { ingredients, spice, recipe.tool };
            var meal = choices.FirstOrDefault();
            Assert.That(meal, Is.Not.Null, "발견한 단서를 시작 재고로 충족할 수 있다");
            // 실제 재료·양념 버튼으로 해당 방문에 맞는 조합을 만들고, 그때 표시되는 조리 버튼을 누른다.
            foreach (var ingredient in meal.ingredients)
            {
                string icon = ingredient.Key switch
                {
                    "밀가루" => "T_UI_IngFlour", "감자" => "T_UI_IngPotato", "고기" => "T_UI_IngMeat",
                    _ => throw new System.InvalidOperationException("예상하지 못한 연습 재료 " + ingredient.Key)
                };
                for (int i = 0; i < ingredient.Value; i++) yield return AddPantryItem("IngredientScroll", icon);
            }
            if (meal.spice != null)
            {
                string icon = "T_UI_Spice" + char.ToUpperInvariant(meal.spice[0]) + meal.spice.Substring(1);
                yield return AddPantryItem("SpiceScroll", icon);
            }
            Assert.That(s.Kitchen.TryGetTutorialGuide(out _, out var cook, out _), Is.True);
            Assert.That(cook, Is.EqualTo(FindActiveButton("CookButton").transform));
            yield return Click("CookButton");
            Assert.That(UIManager.IsKitchenOpen, Is.False, "확정 뒤 자동 조리는 화면 밖에서도 계속된다");
            yield return Until(() => s.Service.MealGuidance().Contains("접시 들기"), "조리 완료");
            yield return Retry(s.Service.TryInteract, "접시 들기");
            Place(s.Player, s.Service.SeatOf(first.VisitId).position);
            yield return Retry(s.Service.TryInteract, "첫 접시 서빙");
            yield return Until(() => s.Guests.Agents.Count == 3 && s.Guests.Agents.Skip(1).All(g => g.Move == GuestAgent.Movement.Queued), "후속 두 손님 입장");
            Assert.That(s.Kitchen.TryGetTutorialGuide(out _, out _, out _), Is.False);
            Assert.That(UIManager.OpenKitchen(0), Is.True);
            Assert.That(s.Kitchen.TryGetTutorialGuide(out _, out _, out _), Is.False, "첫 손님이 떠난 뒤 다시 연 주방에는 단계 안내가 없다");
            UIManager.CloseKitchen();
            foreach (var guest in s.Guests.Agents.Skip(1).ToArray())
            {
                yield return Greet(s, guest);
                yield return Click("SendHomeButton");
                yield return Click("YesButton");
            }
            yield return Until(ClosingReached, "연습 마감");
            var book = (GuestbookBookView)s.Hud.Guestbook;
            StandBeside(s, s.Layout.Guestbook);
            yield return null;
            yield return Press(Key.E);
            Assert.That(book.IsOpen, Is.True);
            Assert.That(book.TutorialReadTarget.GetComponent<TMP_Text>().text, Does.Contain(first.Visit.GuestName));
            var caption = guide.GetComponentInChildren<Text>(true);
            yield return Until(() => caption.isActiveAndEnabled && caption.text == book.TutorialReadHint, "실제 방명록 본문에 맞는 읽기 안내");
            yield return Until(() => caption.text.Contains("다음") || caption.text.Contains("다시"), "완성된 소감과 다음 주문 연결");
            yield return Press(Key.Escape);
            yield return Until(() => BasementComposition.Current.Game.Phase == DayPhase.MorningReport, "실제 귀환 보고");
            Assert.That(Object.FindAnyObjectByType<SettlementManager>().Reports.Single().VisitId, Is.EqualTo(first.VisitId));
            // 보고 안내: 위험 → 재료 → 호감. 총괄의 오버레이 단추(NextReportHint)로 넘기고, 단계마다 대상·문구가 바뀐다.
            var report = Object.FindAnyObjectByType<ReturnReportView>();
            yield return Until(() => report.TutorialActionTarget, "보고 안내 대상");
            var reportSteps = new System.Collections.Generic.List<(RectTransform target, string hint)> { (report.TutorialActionTarget, report.TutorialActionHint) };
            while (report.CanAdvanceTutorialHint)
            {
                yield return Click("NextReportHint");
                reportSteps.Add((report.TutorialActionTarget, report.TutorialActionHint));
                Assert.That(reportSteps.Count, Is.LessThanOrEqualTo(3), "위험 → 재료 → 호감 세 단계");
            }
            Assert.That(reportSteps.Count, Is.EqualTo(3));
            Assert.That(reportSteps.Select(r => r.hint).Distinct().Count(), Is.EqualTo(3), "단계마다 다른 설명");
            Assert.That(reportSteps.All(r => r.target), Is.True);
            // 연습 끝 도장을 누른 뒤 본영업 1일차로 넘어가며 「첫 영업」을 알린다. 표시가 잠깐 뜨고 사라져도 잡도록 도장부터 매 프레임 본다.
            bool firstServiceShown = false;
            yield return ConfirmMorningReport();
            yield return Until(() => (firstServiceShown |= ShowsFirstService()) && ReadyDay(1), "도장 후 본영업과 첫 영업 표시");
            Assert.That(firstServiceShown, Is.True, "연습 끝 도장 뒤 첫 영업 표시");
            yield return AssertDayOnePreparationWithoutGuests("연습 뒤 1일차");
            Assert.That(SceneManager.GetSceneByName(BasementComposition.TutorialScene).isLoaded, Is.False);
            Assert.That(Object.FindAnyObjectByType<TutorialFocusGuide>(), Is.Null);
            AssertCheckpoint("autosave", 1, 50, 2);
        }
    }
}
#endif
