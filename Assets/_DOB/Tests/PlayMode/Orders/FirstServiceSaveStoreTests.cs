using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using DOB.Define;
using DOB.Systems;
using NUnit.Framework;

namespace DOB.Tests
{
    public sealed class FirstServiceSaveStoreTests
    {
        private string directory;
        private FirstServiceSaveStore store;

        private static MaterialCount[] Garlic(int count) => new[] { new MaterialCount("garlic", count) };

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "DOB-SaveTest-" + Guid.NewGuid().ToString("N"));
            store = new FirstServiceSaveStore(directory);
        }

        [Test]
        public void PastGuestbookLinesRoundTripAndOlderSchemasReadAsEmpty()
        {
            var lines = new[] { new GuestbookProgress("g1", "v1", "하루", "어제의 빵", 0f), new GuestbookProgress("g2", "v2", "보리", "스튜", 0f) };
            store.SavePreparation(FirstServiceSaveSlot.Auto, 2, 59, Garlic(1));
            // 마감 정산과 일차 시작·수동 저장 모두 지난 글을 그대로 싣는다.
            Assert.That(store.SettleDay(2, 68, Garlic(0), guestbook: lines).Guestbook.Count, Is.EqualTo(2));
            store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 68, Garlic(0), guestbook: lines);
            foreach (var slot in new[] { FirstServiceSaveSlot.Auto, FirstServiceSaveSlot.Manual })
            {
                Assert.That(new FirstServiceSaveStore(directory).TryLoad(slot, out var loaded), Is.True);
                Assert.That(loaded.Guestbook.Select(e => (e.GuestId, e.VisitId, e.GuestName, e.Line)),
                    Is.EqualTo(new[] { ("g1", "v1", "하루", "어제의 빵"), ("g2", "v2", "보리", "스튜") }), slot + ": 순서대로 돌아온다");
            }

            // 방명록 항목이 없는 스키마 9 파일은 빈 방명록으로 열린다.
            string path = Path.Combine(directory, "manual.json");
            string valid = File.ReadAllText(path);
            string schemaNine = Regex.Replace(valid, ",\"guestbook\":\\[.*?\\]", "")
                .Replace("\"schemaVersion\":" + FirstServiceSaveData.CurrentSchemaVersion, "\"schemaVersion\":9");
            Assert.That(schemaNine, Does.Not.Contain("어제의 빵").And.Contain("\"schemaVersion\":9"));
            File.WriteAllText(path, schemaNine);
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out var old), Is.True);
            Assert.That(old.Guestbook, Is.Empty);

            // 방문 ID가 빈 글은 손상된 저장이다.
            File.WriteAllText(path, valid.Replace("\"visitId\":\"v2\"", "\"visitId\":\"\""));
            File.Delete(path + ".bak");
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out _), Is.False);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        [Test]
        public void SlotsAreIndependentAndLatestCheckpointSurvivesReopening()
        {
            Assert.That(store.TryLoadLatest(out _), Is.False);
            Assert.That(Directory.Exists(directory), Is.False);
            var auto = store.SavePreparation(FirstServiceSaveSlot.Auto, 1, 50, Garlic(2));
            var manual = store.SavePreparation(FirstServiceSaveSlot.Manual, 2, 59, Garlic(1));
            var reopened = new FirstServiceSaveStore(directory);
            Assert.That(reopened.TryLoadLatest(out var latest), Is.True);
            Assert.That(latest.Slot, Is.EqualTo(FirstServiceSaveSlot.Manual));
            Assert.That(latest.SavedAtUtc, Is.EqualTo(manual.SavedAtUtc));
            Assert.That(latest.SavedAtUtc.Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That(latest.SavedAtUtc, Is.GreaterThan(auto.SavedAtUtc));
            Assert.That(latest.SchemaVersion, Is.EqualTo(FirstServiceSaveData.CurrentSchemaVersion));
            Assert.That(latest.Stage, Is.EqualTo("Preparation"));
            Assert.That(latest.Gold, Is.EqualTo(59));
            Assert.That(latest.GarlicStock, Is.EqualTo(1));
            Assert.That(reopened.TryLoad(FirstServiceSaveSlot.Auto, out var first), Is.True);
            Assert.That(first.Day, Is.EqualTo(1));
            Assert.That(first.Gold, Is.EqualTo(50));
        }

        [Test]
        public void ManualSlotsAreSeparateFilesAndAutosaveLeavesThemAlone()
        {
            // manual-save-slots 명세: 자동 1 + 수동 N(SO_Save 3칸). 자동 저장·정산은 수동 슬롯을 바꾸지 않는다.
            Assert.That(store.ManualSlotCount, Is.EqualTo(SaveRules.Load().ManualSlotCount));
            Assert.That(store.ManualSlotCount, Is.GreaterThanOrEqualTo(2), "이 테스트는 수동 슬롯 2개 이상을 전제로 한다");
            store.SavePreparation(FirstServiceSaveSlot.Manual, 1, 50, Garlic(2), manualIndex: 2);
            string second = File.ReadAllText(Path.Combine(directory, "manual2.json"));
            store.SavePreparation(FirstServiceSaveSlot.Auto, 1, 50, Garlic(2));
            store.SettleDay(1, 59, Garlic(1));

            Assert.That(File.ReadAllText(Path.Combine(directory, "manual2.json")), Is.EqualTo(second));
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out var loaded, 2), Is.True);
            Assert.That((loaded.Slot, loaded.ManualIndex, loaded.Day), Is.EqualTo((FirstServiceSaveSlot.Manual, 2, 1)));
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out _, 1), Is.False, "1번은 비어 있다");
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out var auto), Is.True);
            Assert.That((auto.Day, auto.ManualIndex), Is.EqualTo((2, 0)));
        }

        [Test]
        public void TheOldSingleManualSaveIsManualSlotOne()
        {
            // 이 변경 전의 수동 저장은 manual.json·slot "manual"이었다. 파일 이름·값이 그대로라 1번으로 읽힌다.
            store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 70, Garlic(1));
            Assert.That(File.Exists(Path.Combine(directory, "manual.json")), Is.True);
            Assert.That(File.ReadAllText(Path.Combine(directory, "manual.json")), Does.Contain("\"slot\":\"manual\""));
            var reopened = new FirstServiceSaveStore(directory);
            Assert.That(reopened.TryLoad(FirstServiceSaveSlot.Manual, out var old), Is.True);
            Assert.That((old.ManualIndex, old.Day, old.Gold), Is.EqualTo((1, 3, 70)));
            Assert.That(reopened.TryLoad(FirstServiceSaveSlot.Manual, out _, 2), Is.False);
        }

        [Test]
        public void ContinuePicksTheLatestOfAllSlotsAndRejectsUnknownNumbers()
        {
            int last = store.ManualSlotCount;
            store.SavePreparation(FirstServiceSaveSlot.Auto, 1, 50, Garlic(2));
            store.SavePreparation(FirstServiceSaveSlot.Manual, 2, 55, Garlic(2));
            store.SavePreparation(FirstServiceSaveSlot.Manual, 4, 80, Garlic(2), manualIndex: last);
            Assert.That(new FirstServiceSaveStore(directory).TryLoadLatest(out var latest), Is.True);
            Assert.That((latest.ManualIndex, latest.Day), Is.EqualTo((last, 4)), "가장 늦게 저장한 수동 칸");
            store.SettleDay(4, 90, Garlic(1));
            Assert.That(store.TryLoadLatest(out latest), Is.True);
            Assert.That((latest.Slot, latest.Day), Is.EqualTo((FirstServiceSaveSlot.Auto, 5)), "그 뒤 자동 저장이 최신");

            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out _, 0), Is.False);
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out _, last + 1), Is.False);
            Assert.Throws<ArgumentOutOfRangeException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 1, 50, Garlic(2), manualIndex: 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 1, 50, Garlic(2), manualIndex: last + 1));
            // 다른 번호로 옮겨 놓은 파일은 그 번호의 저장으로 인정하지 않는다(slot 값과 파일 이름이 다름).
            File.Copy(Path.Combine(directory, "manual.json"), Path.Combine(directory, "manual2.json"), true);
            File.Delete(Path.Combine(directory, "manual2.json.bak"));
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out _, 2), Is.False);
        }

        [Test]
        public void RepeatedOrConcurrentSettlementKeepsTheFirstPaidResult()
        {
            store.SavePreparation(FirstServiceSaveSlot.Auto, 1, 50, Garlic(2));
            var sameDirectory = new FirstServiceSaveStore(directory);
            FirstServiceSaveData left = null, right = null;
            Parallel.Invoke(() => left = store.SettleDay(1, 59, Garlic(1)), () => right = sameDirectory.SettleDay(1, 59, Garlic(1)));
            Assert.That(left.Day, Is.EqualTo(2));
            Assert.That(left.SavedAtUtc, Is.EqualTo(right.SavedAtUtc));

            var duplicate = sameDirectory.SettleDay(1, 68, Garlic(0));
            Assert.That(duplicate.Gold, Is.EqualTo(59));
            Assert.That(duplicate.GarlicStock, Is.EqualTo(1));
            Assert.That(duplicate.SavedAtUtc, Is.EqualTo(left.SavedAtUtc));
            var next = store.SettleDay(2, 69, Garlic(0));
            Assert.That(next.Day, Is.EqualTo(3));
            Assert.That(next.Gold, Is.EqualTo(69));
            Assert.That(sameDirectory.SettleDay(1, 68, Garlic(0)).Day, Is.EqualTo(3));
        }

        [Test]
        public void ACorruptOrWrongSlotPrimaryRecoversTheLastValidBackup()
        {
            store.SavePreparation(FirstServiceSaveSlot.Auto, 1, 50, Garlic(2));
            string primary = Path.Combine(directory, "autosave.json");
            File.WriteAllText(primary, "{");
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out var initialBackup), Is.True);
            Assert.That(initialBackup.Day, Is.EqualTo(1));
            store.SettleDay(1, 59, Garlic(1));
            store.SavePreparation(FirstServiceSaveSlot.Manual, 2, 59, Garlic(1));

            // 유효한 JSON이라도 슬롯이 다르면 원본으로 쓸 수 없다.
            File.Copy(Path.Combine(directory, "manual.json"), primary, true);
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out var recovered), Is.True);
            Assert.That(recovered.Day, Is.EqualTo(1));
            Assert.That(recovered.Gold, Is.EqualTo(50));

            File.WriteAllText(primary + ".bak", "null");
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out _), Is.False);
            Assert.That(store.TryLoadLatest(out var latest), Is.True);
            Assert.That(latest.Slot, Is.EqualTo(FirstServiceSaveSlot.Manual));
        }

        [Test]
        public void UnsupportedSchemaAndInvalidBalancesDoNotReplaceAValidRecord()
        {
            store.SavePreparation(FirstServiceSaveSlot.Manual, 1, 0, Garlic(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 2, -1, Garlic(0)));
            string primary = Path.Combine(directory, "manual.json");
            string valid = File.ReadAllText(primary);
            File.WriteAllText(primary, valid.Replace("\"gold\":0", "\"gold\":99999999999999999999"));
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out var oldBalance), Is.True);
            Assert.That(oldBalance.Gold, Is.Zero);
            File.WriteAllText(primary, valid + "unexpected");
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out _), Is.True);
            string future = valid.Replace("\"schemaVersion\":" + FirstServiceSaveData.CurrentSchemaVersion, "\"schemaVersion\":999");
            Assert.That(future, Is.Not.EqualTo(valid));
            File.WriteAllText(primary, future);
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out var recovered), Is.True);
            Assert.That(recovered.SchemaVersion, Is.EqualTo(FirstServiceSaveData.CurrentSchemaVersion));
            File.WriteAllText(primary + ".bak", future);
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out _), Is.False);
        }

        private static VisitResult Report(string visit, ExpeditionGrade grade, params string[] loot) =>
            new VisitResult("guest-" + visit, visit, "하루", 1, "구운 빵", true, new[] { (int)grade, 0, 0, 0, 0, 0 }, grade, loot);

        [Test]
        public void MaterialsAndPendingReportsSurviveReopening()
        {
            store.SavePreparation(FirstServiceSaveSlot.Auto, 1, 50, Garlic(2));
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out var empty), Is.True);
            Assert.That(empty.Materials, Is.Empty);
            Assert.That(empty.PendingReports, Is.Empty);

            store.SavePreparation(FirstServiceSaveSlot.Manual, 2, 59, Garlic(1), new[] { new MaterialCount("숲버섯", 2) },
                new[] { Report("v1", ExpeditionGrade.Success, "들풀", "숲 당근") });
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Manual, out var saved), Is.True);
            Assert.That(saved.SchemaVersion, Is.EqualTo(FirstServiceSaveData.CurrentSchemaVersion));
            Assert.That(saved.Day, Is.EqualTo(2));
            Assert.That(saved.Gold, Is.EqualTo(59));
            Assert.That(saved.GarlicStock, Is.EqualTo(1));
            Assert.That(saved.Materials.Single().Id, Is.EqualTo("숲버섯"));
            Assert.That(saved.Materials.Single().Count, Is.EqualTo(2));
            var report = saved.PendingReports.Single();
            Assert.That(report.GuestId, Is.EqualTo("guest-v1"));
            Assert.That(report.VisitId, Is.EqualTo("v1"));
            Assert.That(report.GuestName, Is.EqualTo("하루"));
            Assert.That(report.Floor, Is.EqualTo(1));
            Assert.That(report.Dish, Is.EqualTo("구운 빵"));
            Assert.That(report.UsedSeasoning, Is.True);
            Assert.That(report.Grade, Is.EqualTo(ExpeditionGrade.Success));
            Assert.That(report.Shortfalls, Is.EqualTo(new[] { 1, 0, 0, 0, 0, 0 }));
            Assert.That(report.Loot, Is.EqualTo(new[] { "들풀", "숲 당근" }));
        }

        // expedition-loot-by-grade: 저장 스키마는 그대로다. 이 변경 전 규칙(자격이 있으면 부상 귀환도 희귀 재료 1개)으로
        // 정산해 둔 미처리 보고는 다시 계산하지 않고 저장된 전리품 그대로 지급한다.
        [Test]
        public void APendingReportSettledBeforeLootByGradeIsPaidAsStored()
        {
            var old = new VisitResult("guest-v1", "v1", "하루", 1, "구운 빵", true, new[] { 3, 0, 0, 0, 0, 0 },
                ExpeditionGrade.GreatFailure, new[] { "숲 송로" });
            store.SavePreparation(FirstServiceSaveSlot.Auto, 2, 59, Garlic(1), null, new[] { old });
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Auto, out var saved), Is.True, "저장 검증 통과");
            var stock = new MaterialStock(saved.Materials);
            var reports = new ReturnReportLog(saved.PendingReports, stock);
            Assert.That(reports.ConfirmAll(), Is.EqualTo(1));
            Assert.That(stock.All().Select(m => (m.Id, m.Count)), Is.EqualTo(new[] { ("숲 송로", 1) }));
        }

        [Test]
        public void ReportRisksAndProtectionsSurviveReopeningAndOlderReportsLoadWithoutThem()
        {
            int[] risks = { 2, 0, 0, 0, 1, 1 }, protections = { 1, 0, 0, 0, 1, 1 };
            var withCells = new VisitResult("guest-v1", "v1", "하루", 1, "구운 빵", true, new[] { 1, 0, 0, 0, 0, 0 },
                ExpeditionGrade.Success, new[] { "들풀" }, risks, protections);
            store.SavePreparation(FirstServiceSaveSlot.Auto, 2, 59, Garlic(1), null, new[] { withCells, Report("v2", ExpeditionGrade.GreatSuccess) });
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Auto, out var saved), Is.True);
            Assert.That(saved.PendingReports[0].Risks, Is.EqualTo(risks));
            Assert.That(saved.PendingReports[0].Protections, Is.EqualTo(protections));
            Assert.That(saved.PendingReports[1].Risks, Is.Null, "위험·효과 칸이 없던 보고는 null로 읽힌다");
            Assert.That(saved.PendingReports[1].Protections, Is.Null);

            // 축 수가 맞지 않거나 음수인 칸이 든 슬롯은 거절한다.
            string primary = Path.Combine(directory, "autosave.json");
            string valid = File.ReadAllText(primary);
            foreach (var (from, to) in new[] { ("\"risks\":[2,0,0,0,1,1]", "\"risks\":[2,0]"), ("\"protections\":[1,0,0,0,1,1]", "\"protections\":[1,0,0,0,1,-1]") })
            {
                string broken = valid.Replace(from, to);
                Assert.That(broken, Is.Not.EqualTo(valid), from);
                File.WriteAllText(primary, broken);
                File.WriteAllText(primary + ".bak", broken);
                Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out _), Is.False, from);
            }
        }

        [Test]
        public void ReportDetailsSurviveReopeningAndASchemaEightReportLoadsWithoutThem()
        {
            var details = new VisitReportDetails { Race = "엘프", Job = "마법사", FloorName = "슬라임 숲", PortraitId = "Haru", AffinityBefore = 3, Remark = "또 올게." };
            var described = new VisitResult("guest-v1", "v1", "하루", 1, "구운 빵", true, new[] { 1, 0, 0, 0, 0, 0 },
                ExpeditionGrade.Success, Array.Empty<string>(), details: details).WithLoot(new[] { "들풀" });
            store.SavePreparation(FirstServiceSaveSlot.Auto, 2, 59, Garlic(1), null, new[] { described });
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Auto, out var saved), Is.True);
            var report = saved.PendingReports.Single();
            Assert.That(new[] { report.Race, report.Job, report.FloorName, report.PortraitId, report.Remark },
                Is.EqualTo(new[] { "엘프", "마법사", "슬라임 숲", "Haru", "또 올게." }));
            Assert.That(report.AffinityBefore, Is.EqualTo(3));
            Assert.That(report.Loot, Is.EqualTo(new[] { "들풀" }), "전리품 사본도 설명 값을 유지한다");

            // 새 항목을 지운 스키마 8 파일은 보고가 그대로 열리고 새 값만 비어 있다.
            string primary = Path.Combine(directory, "autosave.json");
            string valid = File.ReadAllText(primary);
            // 항목이 객체 맨 앞이면 뒤 쉼표, 그 밖이면 앞 쉼표를 함께 지워야 JSON이 유지된다.
            const string field = "\"(race|job|floorName|portraitId|affinityBefore|remark)\":(\"[^\"]*\"|\\d+)";
            string schemaEight = Regex.Replace(Regex.Replace(valid, "(?<=\\{)" + field + ",", ""), "," + field, "")
                .Replace("\"schemaVersion\":" + FirstServiceSaveData.CurrentSchemaVersion, "\"schemaVersion\":8");
            Assert.That(schemaEight, Does.Not.Contain("Haru").And.Contain("\"schemaVersion\":8"));
            File.WriteAllText(primary, schemaEight);
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out var old), Is.True);
            var oldReport = old.PendingReports.Single();
            Assert.That(oldReport.VisitId, Is.EqualTo("v1"));
            Assert.That(oldReport.Loot, Is.EqualTo(new[] { "들풀" }));
            Assert.That(new[] { oldReport.Race, oldReport.Job, oldReport.FloorName, oldReport.PortraitId, oldReport.Remark }, Has.All.Null);
            Assert.That(oldReport.AffinityBefore, Is.Null);

            // 음수 누적 호감은 손상된 저장이다.
            string broken = valid.Replace("\"affinityBefore\":3", "\"affinityBefore\":-1");
            Assert.That(broken, Is.Not.EqualTo(valid));
            File.WriteAllText(primary, broken);
            File.WriteAllText(primary + ".bak", broken);
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out _), Is.False);
        }

        [Test]
        public void SettlementCarriesStockAndTodaysVisitsIntoTheNextDayOnce()
        {
            store.SavePreparation(FirstServiceSaveSlot.Auto, 1, 50, Garlic(2));
            var first = store.SettleDay(1, 59, Garlic(1), null, new[] { Report("v1", ExpeditionGrade.GreatSuccess, "들풀", "들풀", "숲버섯") });
            Assert.That(first.Day, Is.EqualTo(2));
            Assert.That(first.PendingReports.Single().VisitId, Is.EqualTo("v1"));

            var duplicate = store.SettleDay(1, 68, Garlic(0), new[] { new MaterialCount("들풀", 9) }, new[] { Report("v2", ExpeditionGrade.Success, "들풀") });
            Assert.That(duplicate.SavedAtUtc, Is.EqualTo(first.SavedAtUtc));
            Assert.That(duplicate.Materials, Is.Empty);
            Assert.That(duplicate.PendingReports.Single().VisitId, Is.EqualTo("v1"));

            // 2일차 아침에 받은 전리품은 2일차 정산 때 3일차 시작 재고로 넘어간다.
            var next = store.SettleDay(2, 68, Garlic(1), new[] { new MaterialCount("들풀", 2), new MaterialCount("숲버섯", 1) });
            Assert.That(next.Day, Is.EqualTo(3));
            Assert.That(next.Materials.Single(m => m.Id == "들풀").Count, Is.EqualTo(2));
            Assert.That(next.PendingReports, Is.Empty);
        }

        [Test]
        public void ASchemaOneSlotIsReadWithEmptyStockAndReportsThenRewrittenAsTheCurrentSchema()
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "autosave.json"),
                "{\"day\":2,\"garlicStock\":1,\"gold\":59,\"savedAtUtc\":\"2026-11-24T00:00:00.0000000Z\"," +
                "\"schemaVersion\":1,\"slot\":\"autosave\",\"stage\":\"Preparation\"}");
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out var old), Is.True);
            Assert.That(old.SchemaVersion, Is.EqualTo(1));
            Assert.That(old.Day, Is.EqualTo(2));
            Assert.That(old.Gold, Is.EqualTo(59));
            Assert.That(old.GarlicStock, Is.EqualTo(1));
            Assert.That(old.Spices.Select(x => (x.Id, x.Count)), Is.EqualTo(new[] { ("garlic", 1) }), "이전 스키마는 마늘만 있다");
            Assert.That(old.Floors, Is.Null, "이전 스키마는 층 진행이 없다(1층만 열림)");
            Assert.That(old.Materials, Is.Empty);
            Assert.That(old.PendingReports, Is.Empty);

            Assert.That(store.SettleDay(2, 68, Garlic(0)).SchemaVersion, Is.EqualTo(FirstServiceSaveData.CurrentSchemaVersion));
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out var rewritten), Is.True);
            Assert.That(rewritten.SchemaVersion, Is.EqualTo(FirstServiceSaveData.CurrentSchemaVersion));
            Assert.That(rewritten.Day, Is.EqualTo(3));
        }

        [Test]
        public void NegativeStockAndReportsWithoutAVisitDoNotReplaceAValidRecord()
        {
            store.SavePreparation(FirstServiceSaveSlot.Manual, 2, 59, Garlic(1), new[] { new MaterialCount("숲버섯", 2) },
                new[] { Report("v1", ExpeditionGrade.Success, "들풀") });
            string primary = Path.Combine(directory, "manual.json");
            string valid = File.ReadAllText(primary);

            foreach (var (from, to) in new[] { ("\"count\":2", "\"count\":-2"), ("\"visitId\":\"v1\"", "\"visitId\":\"\""),
                         ("\"grade\":1", "\"grade\":9"), ("\"schemaVersion\":" + FirstServiceSaveData.CurrentSchemaVersion, "\"schemaVersion\":" + (FirstServiceSaveData.CurrentSchemaVersion + 1)) })
            {
                string broken = valid.Replace(from, to);
                Assert.That(broken, Is.Not.EqualTo(valid), from);
                File.WriteAllText(primary, broken);
                Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out var recovered), Is.True, from);
                Assert.That(recovered.Materials.Single().Count, Is.EqualTo(2), "유효한 백업을 읽는다: " + from);
                File.WriteAllText(primary + ".bak", broken);
                Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out _), Is.False, from);
                File.WriteAllText(primary + ".bak", valid);
            }

            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 2, 59, Garlic(1),
                new[] { new MaterialCount("숲버섯", -1) }));
        }

        // ── 스키마 3: 전날 방문 호감과 입소문 추가 인원 ──

        private static VisitAffinity[] Affinities() => new[]
        {
            new VisitAffinity("g1", "v1", ServiceVisitEnd.Dispatched, 2, 0, 1, 3),
            new VisitAffinity("g2", "v2", ServiceVisitEnd.WaitedOut, 0, 0, 0, -4),
            new VisitAffinity("g3", "v3", ServiceVisitEnd.SentHome, 0, 0, 0, -4)
        };

        [Test]
        public void VisitAffinitiesAndWordOfMouthSurviveReopeningInOrder()
        {
            store.SavePreparation(FirstServiceSaveSlot.Auto, 2, 59, Garlic(1), null, null, Affinities(), 1);
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Auto, out var saved), Is.True);
            Assert.That(saved.SchemaVersion, Is.EqualTo(FirstServiceSaveData.CurrentSchemaVersion));
            Assert.That(saved.WordOfMouthBonus, Is.EqualTo(1));
            Assert.That(saved.VisitAffinities.Select(a => (a.GuestId, a.VisitId, a.End, a.Wait, a.Taste, a.Expedition, a.Total)),
                Is.EqualTo(Affinities().Select(a => (a.GuestId, a.VisitId, a.End, a.Wait, a.Taste, a.Expedition, a.Total))));
        }

        [Test]
        public void SchemaOneAndTwoSlotsLoadWithNoAffinitiesAndNoBonus()
        {
            Directory.CreateDirectory(directory);
            foreach (int schema in new[] { 1, 2 })
            {
                File.WriteAllText(Path.Combine(directory, "autosave.json"),
                    "{\"day\":2,\"garlicStock\":1,\"gold\":59,\"savedAtUtc\":\"2026-11-24T00:00:00.0000000Z\"," +
                    $"\"schemaVersion\":{schema},\"slot\":\"autosave\",\"stage\":\"Preparation\",\"materials\":[],\"pendingReports\":[]}}");
                Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out var old), Is.True, "스키마 " + schema);
                Assert.That(old.VisitAffinities, Is.Empty);
                Assert.That(old.WordOfMouthBonus, Is.Zero);
            }
        }

        [Test]
        public void BrokenAffinitiesOrANegativeBonusAreRejected()
        {
            store.SavePreparation(FirstServiceSaveSlot.Manual, 2, 59, Garlic(1), null, null, Affinities(), 1);
            string primary = Path.Combine(directory, "manual.json");
            string valid = File.ReadAllText(primary);
            foreach (var (from, to) in new[] { ("\"visitId\":\"v2\"", "\"visitId\":\"v1\""), ("\"visitId\":\"v2\"", "\"visitId\":\"\""),
                         ("\"end\":2", "\"end\":9"), ("\"end\":2", "\"end\":0"), ("\"wordOfMouthBonus\":1", "\"wordOfMouthBonus\":-1") })
            {
                string broken = valid.Replace(from, to);
                Assert.That(broken, Is.Not.EqualTo(valid), from);
                File.WriteAllText(primary, broken);
                File.WriteAllText(primary + ".bak", broken);
                Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out _), Is.False, from);
            }

            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 2, 59, Garlic(1), null, null, null, -1));
            var duplicate = new[] { Affinities()[0], Affinities()[0] };
            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 2, 59, Garlic(1), null, null, duplicate));
        }

        [Test]
        public void ASecondSettlementOfTheSameDayKeepsTheFirstAffinities()
        {
            store.SavePreparation(FirstServiceSaveSlot.Auto, 1, 50, Garlic(2));
            var first = store.SettleDay(1, 59, Garlic(1), null, null, Affinities(), 1);
            var again = store.SettleDay(1, 59, Garlic(1), null, null, Affinities().Take(1), 4);
            Assert.That(again.SavedAtUtc, Is.EqualTo(first.SavedAtUtc));
            Assert.That(again.VisitAffinities.Count, Is.EqualTo(3));
            Assert.That(again.WordOfMouthBonus, Is.EqualTo(1));
        }

        // ── 스키마 4: 손님 명부와 일차 시드 ──

        private static GuestRecord[] Ledger() => new[]
        {
            new GuestRecord("g1", "하루", "수인", "사제", "독", 7, false, 3),
            new GuestRecord("g2", "보리", "인간", "전사", null, 0, true, 3),
            new GuestRecord("g3", "솔", "엘프", "궁수", null, 36, false, 5)
        };

        [Test]
        public void TheGuestLedgerAndDaySeedSurviveReopening()
        {
            var saved = store.SavePreparation(FirstServiceSaveSlot.Auto, 3, 59, Garlic(1), null, null, null, 0, Ledger(), 12345);
            Assert.That(saved.SchemaVersion, Is.EqualTo(FirstServiceSaveData.CurrentSchemaVersion));
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Auto, out var loaded), Is.True);
            Assert.That(loaded.DaySeed, Is.EqualTo(12345));
            CollectionAssert.AreEqual(
                new[] { ("g1", "하루", "수인", "사제", "독", 7, false, 3), ("g2", "보리", "인간", "전사", (string)null, 0, true, 3),
                    ("g3", "솔", "엘프", "궁수", (string)null, 36, false, 5) },
                loaded.Guests.Select(g => (g.GuestId, g.Name, g.Race, g.Job, g.Weakness, g.Affinity, g.Rejected, g.ReturnDay)));

            var settled = store.SettleDay(3, 70, Garlic(0), null, null, null, 2, Ledger().Take(1), -7);
            Assert.That((settled.Day, settled.Guests.Count, settled.DaySeed), Is.EqualTo((4, 1, (int?)-7)), "정산도 명부와 음수 시드를 그대로 쓴다");
        }

        [Test]
        public void ASchemaThreeSlotLoadsWithAnEmptyLedgerAndASeedComputedFromTheSave()
        {
            // persist-legacy-day-seed (PR #48): 시드가 없는 저장은 일차·저장 시각으로 늘 같은 시드를 얻고, 파일은 바뀌지 않는다.
            WriteSchemaThree(2, "2026-11-24T00:00:00.0000000Z");
            string path = Path.Combine(directory, "autosave.json");
            byte[] original = File.ReadAllBytes(path);
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out var old), Is.True);
            Assert.That(old.Guests, Is.Empty);
            Assert.That(old.DaySeed, Is.Not.Null);
            Assert.That(old.WordOfMouthBonus, Is.EqualTo(1), "다른 항목은 그대로 읽는다");
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out var again), Is.True);
            Assert.That(again.DaySeed, Is.EqualTo(old.DaySeed), "다시 읽어도 같은 시드");
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(original), "읽기만 하고 파일은 다시 쓰지 않는다");

            WriteSchemaThree(3, "2026-11-24T00:00:00.0000000Z");
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out var otherDay), Is.True);
            WriteSchemaThree(2, "2026-11-24T00:00:01.0000000Z");
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out var otherTime), Is.True);
            Assert.That(new[] { otherDay.DaySeed, otherTime.DaySeed }, Has.None.EqualTo(old.DaySeed), "일차나 저장 시각이 다르면 다른 시드");
        }

        private void WriteSchemaThree(int day, string savedAtUtc)
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "autosave.json"),
                "{\"day\":" + day + ",\"garlicStock\":1,\"gold\":59,\"savedAtUtc\":\"" + savedAtUtc + "\"," +
                "\"schemaVersion\":3,\"slot\":\"autosave\",\"stage\":\"Preparation\",\"materials\":[],\"pendingReports\":[]," +
                "\"visitAffinities\":[],\"wordOfMouthBonus\":1}");
        }

        [Test]
        public void ABrokenLedgerIsRejected()
        {
            store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 59, Garlic(1), null, null, null, 0, Ledger(), 1);
            string primary = Path.Combine(directory, "manual.json");
            string valid = File.ReadAllText(primary);
            foreach (var (from, to) in new[] { ("\"guestId\":\"g2\"", "\"guestId\":\"g1\""), ("\"guestId\":\"g2\"", "\"guestId\":\"\""),
                         ("\"name\":\"보리\"", "\"name\":\"\""), ("\"affinity\":7", "\"affinity\":-1"), ("\"returnDay\":5", "\"returnDay\":0") })
            {
                string broken = valid.Replace(from, to);
                Assert.That(broken, Is.Not.EqualTo(valid), from);
                File.WriteAllText(primary, broken);
                File.WriteAllText(primary + ".bak", broken);
                Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out _), Is.False, from);
            }

            var duplicate = new[] { Ledger()[0], Ledger()[0] };
            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 59, Garlic(1), null, null, null, 0, duplicate));
        }

        [Test]
        public void TheDemoCompleteSlotIsReadOnlyOnPurpose()
        {
            Assert.That(store.TryLoad(FirstServiceSaveSlot.DemoComplete, out _), Is.False, "엔딩을 본 적이 없으면 슬롯 없음");
            store.SavePreparation(FirstServiceSaveSlot.Auto, 4, 50, Garlic(2));
            store.SavePreparation(FirstServiceSaveSlot.DemoComplete, 5, 70, Garlic(1));
            Assert.That(store.TryLoadLatest(out var latest), Is.True);
            Assert.That(latest.Slot, Is.EqualTo(FirstServiceSaveSlot.Auto), "이어하기는 데모 완료 슬롯을 고르지 않는다");
            Assert.That(store.TryLoad(FirstServiceSaveSlot.DemoComplete, out var demo), Is.True);
            Assert.That((demo.Day, demo.Slot), Is.EqualTo((5, FirstServiceSaveSlot.DemoComplete)));
        }

        [Test]
        public void SpicesAndFloorProgressRoundTripAndBadSpicesAreRejected()
        {
            var spices = new[] { new MaterialCount("garlic", 1), new MaterialCount("salt", 4) };
            var floors = new FloorProgressState(2, 1, new[] { new FloorReveal(1, new[] { "독", "체력" }) });
            store.SavePreparation(FirstServiceSaveSlot.Auto, 3, 40, spices, floors: floors);
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out var loaded), Is.True);
            Assert.That(loaded.Spices.Select(x => (x.Id, x.Count)), Is.EqualTo(new[] { ("garlic", 1), ("salt", 4) }));
            Assert.That((loaded.Floors.OpenFloors, loaded.Floors.DeepestWins), Is.EqualTo((2, 1)));
            Assert.That(loaded.Floors.Revealed.Single().Axes, Is.EqualTo(new[] { "독", "체력" }));
            Assert.That(File.ReadAllText(Path.Combine(directory, "autosave.json")), Does.Not.Contain("garlicStock"), "스키마 6은 마늘 개수를 따로 쓰지 않는다");

            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 40, new[] { new MaterialCount("salt", -1) }), "음수 재고");
            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 40, new[] { new MaterialCount("truffle", 1) }), "모르는 양념");
            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 40, spices, floors: new FloorProgressState(0, 0, null)), "열린 층 0");

            // 손상된 파일의 모르는 양념은 읽지 않고 백업으로 돌아간다.
            store.SavePreparation(FirstServiceSaveSlot.Auto, 3, 40, spices, floors: floors);
            string path = Path.Combine(directory, "autosave.json");
            File.WriteAllText(path, File.ReadAllText(path).Replace("\"salt\"", "\"truffle\""));
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out var fallback), Is.True);
            Assert.That(fallback.Spices.Any(x => x.Id == "truffle"), Is.False);
        }

        [Test]
        public void AServiceProgressSurvivesTheFileAndAMismatchedOneFallsBackToTheBackup()
        {
            var roster = new RosterProgress(3f, false, new[] { new VisitProgress("v1", "g1", ServiceVisitStage.Seated, ServiceVisitEnd.None, 12f, 9f, true, null, null, 1) });
            var progress = new DayProgress(DayPhase.Service, null, 60, Garlic(1), roster, new[] { new OrderProgress("v1", FirstGuestOrderState.Cooking, 4f, "Bread", "garlic", 0) });
            store.SavePreparation(FirstServiceSaveSlot.Manual, 1, 50, Garlic(2), progress: progress);
            // 두 번째 쓰기에서 첫 파일이 백업이 된다.
            store.SavePreparation(FirstServiceSaveSlot.Manual, 1, 50, Garlic(2), progress: progress);
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out var loaded), Is.True);
            Assert.That(loaded.SchemaVersion, Is.EqualTo(FirstServiceSaveData.CurrentSchemaVersion));
            Assert.That(loaded.Progress.Phase, Is.EqualTo(DayPhase.Service));
            Assert.That(loaded.Progress.Orders.Single().RemainingSeconds, Is.EqualTo(4f));
            Assert.That(loaded.Progress.Roster.Visits.Single().Seat, Is.EqualTo(1));
            var waited = loaded.Progress.Roster.Visits.Single();
            Assert.That((waited.FrontWaitSeconds, waited.BackWaitSeconds, waited.Followed), Is.EqualTo((12f, 9f, true)), "두 구간과 따라오세요 여부를 그대로 잇는다");

            string path = Path.Combine(directory, "manual.json");
            string text = File.ReadAllText(path);
            Assert.That(text, Does.Contain("\"spices\":[\"garlic\"],\"state\":1,\"visitId\":\"v1\""), "스키마 12는 양념 목록으로 쓴다");
            Assert.That(text, Does.Not.Contain("usedGarlic"), "스키마 7은 레시피·양념 id로 쓴다");
            File.WriteAllText(path, text.Replace("\"state\":1,\"visitId\":\"v1\"", "\"state\":1,\"visitId\":\"v9\""));
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out var fallback), Is.True, "명단에 없는 주문이면 백업을 읽는다");
            Assert.That(fallback.Progress.Orders.Single().VisitId, Is.EqualTo("v1"));

            var orphan = new DayProgress(DayPhase.Service, null, 60, Garlic(1), roster, new[] { new OrderProgress("v9", FirstGuestOrderState.Waiting, 6f, null, null, -1) });
            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 1, 50, Garlic(2), progress: orphan));
        }

        [Test]
        public void AnOlderVisitWaitIsReadAsTheBackSegmentOnlyWhenSeated()
        {
            var roster = new RosterProgress(3f, false, new[]
            {
                new VisitProgress("v1", "g1", ServiceVisitStage.Seated, ServiceVisitEnd.None, 1f, 2f, true, null, null, 0),
                new VisitProgress("v2", "g2", ServiceVisitStage.AtEntrance, ServiceVisitEnd.None, 3f, 0f, false, null, null, -1),
            });
            store.SavePreparation(FirstServiceSaveSlot.Manual, 1, 50, Garlic(2), progress: new DayProgress(DayPhase.Service, null, 60, Garlic(1), roster));
            string path = Path.Combine(directory, "manual.json");
            // 스키마 7 방문에는 두 구간 대신 대기 시간 하나만 있었다.
            string text = File.ReadAllText(path).Replace("\"schemaVersion\":" + FirstServiceSaveData.CurrentSchemaVersion, "\"schemaVersion\":7");
            foreach (string name in new[] { "frontWaitSeconds", "backWaitSeconds", "followed" })
                text = Regex.Replace(text, "\"" + name + "\":[^,}]*,?", "");
            text = text.Replace("\"guestId\":\"g1\"", "\"guestId\":\"g1\",\"waitSeconds\":11").Replace("\"guestId\":\"g2\"", "\"guestId\":\"g2\",\"waitSeconds\":11");
            File.WriteAllText(path, text);

            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out var legacy), Is.True);
            var seated = legacy.Progress.Roster.Visits.Single(v => v.VisitId == "v1");
            var entrance = legacy.Progress.Roster.Visits.Single(v => v.VisitId == "v2");
            Assert.That((seated.FrontWaitSeconds, seated.BackWaitSeconds, seated.Followed), Is.EqualTo((0f, 11f, true)), "착석 손님은 뒤 구간");
            Assert.That((entrance.FrontWaitSeconds, entrance.BackWaitSeconds, entrance.Followed), Is.EqualTo((11f, 0f, false)), "입구 손님은 앞 구간");
        }

        [Test]
        public void UnlockedRecipesRoundTripAndOlderSavesHaveNone()
        {
            var saved = store.SavePreparation(FirstServiceSaveSlot.Auto, 3, 40, Garlic(1), unlockedRecipes: new[] { "Bread", "MushroomSoup" });
            Assert.That(saved.SchemaVersion, Is.EqualTo(FirstServiceSaveData.CurrentSchemaVersion));
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out var loaded), Is.True);
            Assert.That(loaded.UnlockedRecipes, Is.EqualTo(new[] { "Bread", "MushroomSoup" }));

            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 40, Garlic(1), unlockedRecipes: new[] { "Pizza" }), "모르는 레시피");
            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 40, Garlic(1), unlockedRecipes: new[] { "Bread", "Bread" }), "겹친 레시피");

            // 스키마 6 파일에는 열린 레시피가 없다. 불러오는 쪽이 시작 레시피 + 재고로 다시 연다.
            store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 40, Garlic(1));
            string path = Path.Combine(directory, "manual.json");
            File.WriteAllText(path, File.ReadAllText(path).Replace("\"schemaVersion\":" + FirstServiceSaveData.CurrentSchemaVersion, "\"schemaVersion\":6"));
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out var legacy), Is.True);
            Assert.That(legacy.UnlockedRecipes, Is.Null);
            Assert.That(legacy.Burners, Is.Null, "이전 저장은 시작 화구 수로 연다");
        }

        // 의사코드(kitchen-recipes-deeper-floors): 2~5층 레시피 id도 같은 저장 칸에 남고 스키마 번호는 그대로다.
        //   이 변경 전 빌드가 쓴 저장(열린 레시피 = 시작 셋, 재료에 물이끼)을 불러와 하루를 열면
        //   KitchenManager.BeginDay와 같은 순서(저장 목록으로 장부 → 재고로 RefreshFrom)로 물이끼 레시피 둘이 열린다.
        [Test]
        public void DeeperFloorRecipesRoundTripAndAnOlderSaveOpensThemFromItsMaterials()
        {
            var saved = store.SavePreparation(FirstServiceSaveSlot.Auto, 3, 40, Garlic(1), unlockedRecipes: new[] { "Bread", "MossColdSoup" });
            Assert.That(saved.SchemaVersion, Is.EqualTo(15), "레시피 추가는 스키마를 올리지 않는다(12는 화덕·양념 선반, 13은 진행 좌석, 14는 싫어하는 맛, 15는 그날 쓴 금화)");
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out var loaded), Is.True);
            Assert.That(loaded.UnlockedRecipes, Is.EqualTo(new[] { "Bread", "MossColdSoup" }));

            store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 40, Garlic(1), materials: new[] { new MaterialCount("물이끼", 1) },
                unlockedRecipes: new[] { "Bread", "PotatoStew", "GrilledMeat" });
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out var older), Is.True);
            var book = new RecipeBook(KitchenRules.Load(), older.UnlockedRecipes);
            Assert.That(book.RefreshFrom(new MaterialStock(older.Materials)), Is.EqualTo(new[] { "MossColdSoup", "MossSalad" }));
        }

        [Test]
        public void OwnedBurnersRoundTripAndZeroIsRejected()
        {
            store.SavePreparation(FirstServiceSaveSlot.Auto, 3, 40, Garlic(1), burners: 2);
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out var loaded), Is.True);
            Assert.That(loaded.Burners, Is.EqualTo(2));
            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 40, Garlic(1), burners: 0));
            var progress = new DayProgress(DayPhase.Preparation, null, 10, Garlic(1), burners: 2);
            store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 40, Garlic(1), progress: progress, burners: 1);
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out var manual), Is.True);
            Assert.That((manual.Burners, manual.Progress.Burners), Is.EqualTo(((int?)1, (int?)2)), "일차 시작 1칸, 누른 시점 2칸");
        }
    }
}
