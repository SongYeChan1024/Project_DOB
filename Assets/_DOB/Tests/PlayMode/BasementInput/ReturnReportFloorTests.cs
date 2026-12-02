#if UNITY_EDITOR
// 귀환 보고 화면이 정산 Manager에 이어졌을 때(UIManager.ConnectDay): 손님 보고를 펼치면 확정을 요청하고,
// 공개된 층 위험을 「수첩에 적은 층 위험」 칸에 보이는지, 최종 정산은 남은 보고를 확정하고 층을 한 번만 여는지 (FeatureManagerMap F9 홍준우 인계).
using System.Collections;
using System.Linq;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using DOB.UI;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DOB.Tests
{
    public sealed class ReturnReportFloorTests
    {
        private const string ReportPrefab = "Assets/_DOB/03.Prefabs/UI/PF_ReturnReport.prefab";
        private const string RewardsAsset = "Assets/_DOB/08.Data/SO_ExpeditionRewards.asset";
        private GameObject screen;
        private GameObject managers;
        private SettlementManager settlement;
        private ReturnReportView view;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            managers = new GameObject("TestManagers");
            managers.SetActive(false);
            settlement = managers.AddComponent<SettlementManager>();
            var serialized = new SerializedObject(settlement);
            serialized.FindProperty("rewards").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ExpeditionRewards>(RewardsAsset);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            managers.SetActive(true);

            screen = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ReportPrefab));
            view = screen.GetComponentInChildren<ReturnReportView>(true);
            Assert.That(view, Is.Not.Null, "PF_ReturnReport에 ReturnReportView가 있어야 한다");
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            UIManager.DisconnectDay(settlement);
            Object.Destroy(screen);
            Object.Destroy(managers);
        }

        // 1층(독 · 체력)에 다녀와 체력이 모자랐던 성공 귀환 두 건 → 첫 보고가 체력 · 독을 공개, 두 번째 성공으로 2층이 열린다
        private void BeginDayWithTwoSuccesses()
        {
            var log = new VisitResultLog();
            var shortHealth = new[] { 0, 0, 0, 0, 1, 0 };
            var risks = new[] { 1, 0, 0, 0, 1, 0 };
            Assert.That(log.TryRecord("g1", "v1", "하루", 1, "구운 빵", false, shortHealth, risks, new[] { 1, 0, 0, 0, 0, 0 }, out _), Is.True);
            Assert.That(log.TryRecord("g2", "v2", "보리", 1, "구운 빵", false, shortHealth, risks, new[] { 1, 0, 0, 0, 0, 0 }, out _), Is.True);
            Assert.That(settlement.BeginDay(log.Results, new MaterialStock()), Is.True, "보상 · 층 기준으로 하루를 열 수 있어야 한다");
            UIManager.ConnectDay(settlement, null, null);
            screen.GetComponentInChildren<ReturnReportPresenter>(true).Bind(() => settlement.Reports, settlement.IsNewMaterial);
        }

        private bool ShowsText(string part) =>
            screen.GetComponentsInChildren<TMP_Text>(true).Any(t => t.gameObject.activeInHierarchy && t.text != null && t.text.Contains(part));

        [UnityTest]
        public IEnumerator ARevealedFloorWritesItsBaseStrengthWithoutTheGuestsOrTodaysModifiers()
        {
            var log = new VisitResultLog();
            var risks = new[] { 0, 4, 0, 0, 1, 1 };
            var shortfalls = new[] { 0, 1, 0, 0, 0, 0 };
            Assert.That(log.TryRecord("guest", "visit", "솔", 3, "구운 빵", false, shortfalls, risks,
                new[] { 0, 3, 0, 0, 1, 1 }, out _), Is.True);
            Assert.That(settlement.BeginDay(log.Results, new MaterialStock(), new FloorProgressState(3, 0, null)), Is.True);
            UIManager.ConnectDay(settlement, null, null);
            screen.GetComponentInChildren<ReturnReportPresenter>(true).Bind(() => settlement.Reports, settlement.IsNewMaterial);
            view.Show(new MorningReportData(3, 50, 0));
            yield return null;

            Assert.That(settlement.IsRiskRevealed(3, "열"), Is.True);
            Assert.That(ShowsText("열 ■■■"), Is.True, "손님의 열 4 중 용암 균열의 기본 열 3을 수첩에 옮긴다");
            Assert.That(ShowsText("열 ■■■■"), Is.False);
        }

        [UnityTest]
        public IEnumerator OpeningTheReportConfirmsTheFirstGuestAndWritesRevealedFloorRisks()
        {
            BeginDayWithTwoSuccesses();
            view.Show(new MorningReportData(2, 50, 0));
            yield return null;

            Assert.That(settlement.IsReportConfirmed("v1"), Is.True, "처음 펼친 손님 보고는 확정을 요청한다");
            Assert.That(settlement.IsReportConfirmed("v2"), Is.False, "안 펼친 보고는 아직 확정하지 않는다");
            Assert.That(settlement.FloorOutcomeOf("v1").Revealed, Is.EquivalentTo(new[] { "체력", "독" }));
            Assert.That(ShowsText("1층 슬라임 숲"), Is.True, "수첩 칸에 다녀온 층 이름이 보인다");
            Assert.That(ShowsText("체력 ■") && ShowsText("독 ■"), Is.True, "공개된 위험이 수첩 칸에 보인다");
        }

        [UnityTest]
        public IEnumerator SettlementConfirmsTheRestAndAnnouncesTheOpenedFloorOnce()
        {
            BeginDayWithTwoSuccesses();
            view.Show(new MorningReportData(2, 50, 0));
            yield return null;
            var openSettlement = screen.GetComponentsInChildren<Button>(true).First(b => b.name == "OpenSettlement");
            openSettlement.onClick.Invoke();
            yield return null;

            Assert.That(settlement.IsReportConfirmed("v2"), Is.True, "[최종 정산]은 안 펼친 보고도 확정을 요청한다");
            Assert.That(settlement.OpenFloors, Is.EqualTo(2));

            // 다시 열어도(재열기) 확정은 한 번뿐이고 층은 더 열리지 않는다
            view.Hide();
            view.Show(new MorningReportData(2, 50, 0));
            yield return null;
            Assert.That(settlement.OpenFloors, Is.EqualTo(2), "보고를 다시 열어도 층 진행이 다시 바뀌지 않는다");
            Assert.That(ShowsText("1층 슬라임 숲"), Is.True, "이미 확정된 보고는 다시 열 때도 수첩 칸이 보인다");
        }

        // 같은 재료는 한 칸에 ×N, 칸마다 그림이 있고 ×N 합이 받은 개수와 같다 (#98 획득 목록 표시)
        [UnityTest]
        public IEnumerator LootSlotsGroupTheSameMaterialWithACountAndAnIcon()
        {
            // 2층 대성공 3개 + 단골 희귀 3개처럼 같은 재료가 겹친 전리품 (6개 → 3칸)
            var log = new VisitResultLog();
            Assert.That(log.TryRecord("g1", "v1", "솔", 2, "구운 빵", false, new int[6], new int[6], new int[6], out _), Is.True);
            var loot = new[] { "물이끼", "물이끼", "슬라임 젤리", "반딧불 이끼", "반딧불 이끼", "반딧불 이끼" };
            Assert.That(settlement.BeginDay(new[] { log.Results.Single().WithLoot(loot) }, new MaterialStock()), Is.True);
            UIManager.ConnectDay(settlement, null, null);
            screen.GetComponentInChildren<ReturnReportPresenter>(true).Bind(() => settlement.Reports, settlement.IsNewMaterial);
            view.Show(new MorningReportData(2, 50, 0));
            yield return null;

            var slots = screen.GetComponentsInChildren<HoverInfo>(false)
                .Where(h => h.transform.Find("Count") && h.transform.Find("Icon")).ToArray();
            Assert.That(slots.Length, Is.EqualTo(loot.Distinct().Count()), "같은 재료는 한 칸");
            int shown = slots.Sum(s =>
            {
                var count = s.transform.Find("Count");
                return count.gameObject.activeSelf ? int.Parse(count.GetComponent<TMP_Text>().text.TrimStart('×')) : 1;
            });
            Assert.That(shown, Is.EqualTo(loot.Length), "×N 합 = 받은 개수");
            Assert.That(slots.All(s => s.transform.Find("Icon").GetComponent<Image>().sprite), Is.True, "칸마다 재료 그림");

            // 2~5층 재료도 보고 화면이 그림을 찾는 표(준비 화면 재료 표)에 이름이 있다
            var rewards = AssetDatabase.LoadAssetAtPath<ExpeditionRewards>(RewardsAsset);
            var names = PrepScreenPresenter.Ingredients.Values.Select(v => v.name).ToHashSet();
            for (int floor = 1; floor <= 5; floor++)
                Assert.That(rewards.Materials(floor).Append(rewards.RareMaterial(floor)).Where(m => m != null && !names.Contains(m)), Is.Empty, floor + "층 재료 그림 이름표");
        }

        // 최종 정산 창(영업만 시안): 손님마다 장부 한 줄(돌려보낸 손님도), 영업 중에 알게 된 것만 — 귀환 보고에서 알게 되는 등급 · 위험 · 재료 · 층은 없다
        [UnityTest]
        public IEnumerator TheSettlementShowsOnlyWhatServiceRevealed()
        {
            view.Show(new MorningReportData(3, 50, 0));
            yield return null;
            screen.GetComponentsInChildren<Button>(true).Single(b => b.name == "OpenSettlement").onClick.Invoke();
            yield return null;

            var rows = screen.transform.Find("Content/Settlement/Paper/Ledger/Viewport/Rows");
            var shown = rows.Cast<Transform>().Where(r => r.gameObject.activeSelf).ToArray();
            Assert.That(shown.Select(r => r.Find("Name").GetComponent<TMP_Text>().text), Is.EqualTo(new[] { "하루", "보리", "솔", "그렌" }), "손님마다 한 줄");
            Assert.That(shown.Select(r => r.Find("Dish/Text").GetComponent<TMP_Text>().text).Last(), Is.EqualTo("돌려보냈어요"), "돌려보낸 손님은 요리 대신 이유");
            Assert.That(shown.All(r => r.Find("Grade") == null && r.Find("Axes") == null && r.Find("Loot") == null), Is.True, "등급 · 위험 · 재료 칸 없음");
            var paper = screen.transform.Find("Content/Settlement/Paper").GetComponentsInChildren<TMP_Text>(false).Select(t => t.text).ToArray();
            Assert.That(paper.Where(t => t.Contains("대성공") || t.Contains("막음") || t.Contains("층 곰팡이") || t.Contains("단골까지")), Is.Empty,
                "귀환 보고에서 알게 되는 것은 정산 창에 없다");
            Assert.That(paper.Any(t => t.Contains("새 손님")) && paper.Any(t => t.Contains("새 글")), Is.True, "오늘 손님 · 방명록 카드");
        }

        // 손님이 장부 칸보다 많으면 「▼ N명 더 있어요」, 끝까지 내리면 사라진다
        [UnityTest]
        public IEnumerator TheLedgerSaysHowManyGuestsAreBelowUntilScrolledToTheEnd()
        {
            view.Show(new MorningReportData(3, 50, 0));
            yield return null;
            var guests = Enumerable.Range(0, 5).Select(i => new SettleGuestData { name = "손님" + i, dish = "구운 빵" }).ToArray();
            view.ShowReport(new ReturnReportViewData { settlement = new DaySettlementData { day = 2, guests = guests } });
            yield return null;
            screen.GetComponentsInChildren<Button>(true).Single(b => b.name == "OpenSettlement").onClick.Invoke();
            yield return null;
            yield return null;

            var more = screen.transform.Find("Content/Settlement/Paper/Ledger/More");
            Assert.That(more.gameObject.activeSelf, Is.True, "장부 칸(3줄)보다 손님이 많다");
            Assert.That(more.GetComponent<TMP_Text>().text, Does.Contain("2명"));
            screen.GetComponentsInChildren<ScrollRect>(true).Single(s => s.name == "Viewport").verticalNormalizedPosition = 0f;
            yield return null;
            Assert.That(more.gameObject.activeSelf, Is.False, "끝까지 내리면 숨는다");
        }

        [UnityTest]
        public IEnumerator CancellingTheFinalSealBeforeItLandsKeepsItSilent()
        {
            // 의사코드: 실제 결재란을 누른 직후 보고를 다시 열어 날인 연출을 중단하고, 새 화면에 예약된 소리가 넘어오지 않는지 본다.
            BeginDayWithTwoSuccesses();
            var morning = new MorningReportData(2, 50, 0);
            view.Show(morning);
            var buttons = screen.GetComponentsInChildren<Button>(true);
            buttons.Single(button => button.name == "OpenSettlement").onClick.Invoke();
            var sign = buttons.Single(button => button.name == "ConfirmMorningReport");
            var seal = sign.transform.Find("Seal");
            int sounds = 0;
            void CountStamp(SoundCue cue)
            {
                if (cue == SoundCue.ReportStamped) sounds++;
            }
            SoundManager.Played += CountStamp;
            try
            {
                sign.onClick.Invoke();
                Assert.That(seal.gameObject.activeInHierarchy, Is.True);
                Assert.That(seal.localScale.x, Is.GreaterThan(1f), "도장이 보이지만 아직 착지 전이다");
                view.Show(morning);
                Assert.That(seal.gameObject.activeInHierarchy, Is.False);
                for (float elapsed = 0f; elapsed < 0.8f; elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f))
                    yield return null;
                Assert.That(sounds, Is.Zero, "중단된 결재와 이미 확인한 첫 장을 다시 그리는 동안에는 무음");
            }
            finally
            {
                SoundManager.Played -= CountStamp;
            }
        }

        [UnityTest]
        public IEnumerator WithoutTheDayConnectionTheReportLeavesReportsUnconfirmed()
        {
            BeginDayWithTwoSuccesses();
            UIManager.DisconnectDay(settlement);
            view.Show(new MorningReportData(2, 50, 0));
            yield return null;
            Assert.That(settlement.IsReportConfirmed("v1"), Is.False, "연결 전에는 예전처럼 화면이 확정하지 않는다 (준비로 넘어갈 때 백엔드가 확정)");
        }
    }
}
#endif
