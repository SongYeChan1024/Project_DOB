// 저장 스키마 11 (이슈 #82 PR 3a): 어제 번 금화·찾은 단서·얻은 적 있는 재료·좌석·소품·방문 수·진행의 수입·단서의 왕복, 이전 스키마 기본값, 손상된 값 거절.
using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;
using DOB.Define;
using DOB.Systems;
using NUnit.Framework;

namespace DOB.Tests
{
    public sealed class SaveSchemaElevenTests
    {
        private string directory;
        private FirstServiceSaveStore store;

        private static MaterialCount[] Garlic(int count) => new[] { new MaterialCount("garlic", count) };
        private static ClueRecord Clue(string guestId, string key) =>
            new ClueRecord(guestId, "인간", "전사", "1층 슬라임 숲", key, "젖은 장화", "냉기", 1, "cause-boots", 1, 2);
        private static readonly GuestRecord[] Ledger = { new GuestRecord("g1", "하루", "수인", "사제", null, 7, false, 3, null, 2) };

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "DOB-Save11Test-" + Guid.NewGuid().ToString("N"));
            store = new FirstServiceSaveStore(directory);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        [Test]
        public void AClueRecordRoundTripsThroughTheSerializer()
        {
            var clue = new ClueRecord("g1", "엘프", "궁수", "2층", "portrait:0", "깃털", "독", -1, null, 1, 3);
            var serializer = new DataContractJsonSerializer(typeof(ClueRecord));
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(stream, clue);
                stream.Position = 0;
                var read = (ClueRecord)serializer.ReadObject(stream);
                Assert.That((read.GuestId, read.Race, read.Job, read.Floor, read.Key, read.Tag, read.Risk, read.Delta, read.Cause, read.Source, read.RecordTo),
                    Is.EqualTo(("g1", "엘프", "궁수", "2층", "portrait:0", "깃털", "독", -1, (string)null, 1, 3)));
            }
        }

        [Test]
        public void SchemaElevenFieldsRoundTripInAutoManualAndDemoSlots()
        {
            var progress = new DayProgress(DayPhase.Preparation, null, 60, Garlic(1), income: 10, clues: new[] { Clue("g2", "line:b") });
            store.SavePreparation(FirstServiceSaveSlot.Auto, 3, 50, Garlic(1), guests: Ledger, yesterdayIncome: 22, clues: new[] { Clue("g1", "line:a") },
                seenMaterials: new[] { "jelly", "mushroom" }, seats: 4, props: new[] { "Sofa" });
            store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 50, Garlic(1), guests: Ledger, progress: progress, manualIndex: 2, yesterdayIncome: 22,
                clues: new[] { Clue("g1", "line:a") }, seenMaterials: new[] { "jelly", "mushroom" }, seats: 4, props: new[] { "Sofa" });
            store.SavePreparation(FirstServiceSaveSlot.DemoComplete, 3, 50, Garlic(1), guests: Ledger, yesterdayIncome: 22, clues: new[] { Clue("g1", "line:a") },
                seenMaterials: new[] { "jelly", "mushroom" }, seats: 4, props: new[] { "Sofa" });

            var reopened = new FirstServiceSaveStore(directory);
            foreach (var (slot, index) in new[] { (FirstServiceSaveSlot.Auto, 1), (FirstServiceSaveSlot.Manual, 2), (FirstServiceSaveSlot.DemoComplete, 1) })
            {
                Assert.That(reopened.TryLoad(slot, out var loaded, index), Is.True, slot.ToString());
                Assert.That(loaded.SchemaVersion, Is.EqualTo(FirstServiceSaveData.CurrentSchemaVersion));
                Assert.That(loaded.YesterdayIncome, Is.EqualTo(22), slot.ToString());
                var clue = loaded.Clues.Single();
                Assert.That((clue.GuestId, clue.Key, clue.Tag, clue.Risk, clue.Delta, clue.Cause, clue.Source, clue.RecordTo, clue.Race, clue.Job, clue.Floor),
                    Is.EqualTo(("g1", "line:a", "젖은 장화", "냉기", 1, "cause-boots", 1, 2, "인간", "전사", "1층 슬라임 숲")), slot.ToString());
                Assert.That(loaded.SeenMaterials, Is.EqualTo(new[] { "jelly", "mushroom" }), slot.ToString());
                Assert.That(loaded.Seats, Is.EqualTo(4), slot.ToString());
                Assert.That(loaded.Props, Is.EqualTo(new[] { "Sofa" }), slot.ToString());
                Assert.That(loaded.Guests.Single().Visits, Is.EqualTo(2), slot.ToString());
            }
            Assert.That(reopened.TryLoad(FirstServiceSaveSlot.Manual, out var manual, 2), Is.True);
            Assert.That(manual.Progress.Income, Is.EqualTo(10), "진행에 그 시점까지의 그날 수입이 들어 있다");
            Assert.That(manual.Progress.Clues.Single().Key, Is.EqualTo("line:b"), "진행에 그날 찾은 단서가 들어 있다");
        }

        [Test]
        public void SettlementWritesTodaysIncomeAsTheNextDaysYesterdayIncome()
        {
            store.SavePreparation(FirstServiceSaveSlot.Auto, 1, 50, Garlic(1));
            var next = store.SettleDay(1, 72, Garlic(0), todaysIncome: 22, clues: new[] { Clue("g1", "line:a") }, seenMaterials: new[] { "jelly" }, seats: 3,
                props: Array.Empty<string>());
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out var loaded), Is.True);
            Assert.That((loaded.Day, loaded.YesterdayIncome, loaded.Clues.Count, loaded.SeenMaterials.Single(), loaded.Seats, loaded.Props.Count),
                Is.EqualTo((2, (int?)22, 1, "jelly", (int?)3, 0)));
            Assert.That(store.SettleDay(1, 99, Garlic(0), todaysIncome: 99).YesterdayIncome, Is.EqualTo(next.YesterdayIncome), "같은 날 재정산은 처음 값");
            Assert.That(store.SavePreparation(FirstServiceSaveSlot.Manual, 2, 0, Garlic(0), yesterdayIncome: 0).YesterdayIncome, Is.EqualTo(0), "0과 없음은 다르다");
        }

        [Test]
        public void ASchemaTenSlotReadsTheNewFieldsAsDefaultsAndIsNotRewritten()
        {
            var progress = new DayProgress(DayPhase.Preparation, null, 60, Garlic(1), income: 10, clues: new[] { Clue("g2", "line:b") });
            store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 50, Garlic(1), new[] { new MaterialCount("jelly", 2), new MaterialCount("mushroom", 0) },
                guests: Ledger, progress: progress, yesterdayIncome: 22, clues: new[] { Clue("g1", "line:a") }, seenMaterials: new[] { "jelly", "mushroom", "herb" },
                seats: 4, props: new[] { "Sofa" });
            string path = Path.Combine(directory, "manual.json");
            string schemaTen = File.ReadAllText(path);
            foreach (string field in new[] { "yesterdayIncome", "seats", "income", "visits" })
                schemaTen = Regex.Replace(schemaTen, ",?\"" + field + "\":-?\\d+", "");
            foreach (string field in new[] { "clues", "seenMaterials", "props" })
                schemaTen = Regex.Replace(schemaTen, ",?\"" + field + "\":\\[[^\\]]*\\]", "");
            schemaTen = schemaTen.Replace("{,", "{").Replace("\"schemaVersion\":" + FirstServiceSaveData.CurrentSchemaVersion, "\"schemaVersion\":10");
            Assert.That(schemaTen, Does.Not.Contain("Sofa").And.Not.Contain("herb").And.Not.Contain("line:").And.Not.Contain("visits").And.Contain("\"schemaVersion\":10"));
            File.WriteAllText(path, schemaTen);
            File.Delete(path + ".bak");
            byte[] before = File.ReadAllBytes(path);
            var lastWrite = File.GetLastWriteTimeUtc(path);

            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Manual, out var old), Is.True);
            Assert.That(old.SchemaVersion, Is.EqualTo(10));
            Assert.That(old.YesterdayIncome, Is.Null, "어제 번 금화 없음");
            Assert.That(old.Clues, Is.Empty, "단서 없음");
            Assert.That(old.SeenMaterials, Is.EqualTo(new[] { "jelly" }), "얻은 적 있는 재료 = 수량 1 이상인 재료");
            Assert.That(old.Seats, Is.Null, "좌석 수 없음(시작 좌석 수로 연다)");
            Assert.That(old.Props, Is.Empty, "소품 없음");
            Assert.That(old.Guests.Single().Visits, Is.EqualTo(1), "명부 손님의 방문 수 1");
            Assert.That(old.Progress.Income, Is.EqualTo(0));
            Assert.That(old.Progress.Clues, Is.Empty);
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(before), "읽기만 한 옛 파일은 바뀌지 않는다");
            Assert.That(File.GetLastWriteTimeUtc(path), Is.EqualTo(lastWrite));
        }

        [Test]
        public void BrokenSchemaElevenValuesMakeTheSlotInvalid()
        {
            var progress = new DayProgress(DayPhase.Preparation, null, 60, Garlic(1), income: 10, clues: new[] { Clue("g2", "line:b") });
            store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 50, Garlic(1), guests: Ledger, progress: progress, yesterdayIncome: 22,
                clues: new[] { Clue("c1", "line:a") }, seenMaterials: new[] { "jelly", "mushroom" }, seats: 4, props: new[] { "Sofa", "Lamp" });
            string path = Path.Combine(directory, "manual.json");
            string valid = File.ReadAllText(path);
            File.Delete(path + ".bak");

            foreach (var (from, to) in new[]
                     {
                         ("\"yesterdayIncome\":22", "\"yesterdayIncome\":-1"), ("\"visits\":2", "\"visits\":-1"), ("\"seats\":4", "\"seats\":-1"),
                         ("\"income\":10", "\"income\":-1"), ("\"guestId\":\"c1\"", "\"guestId\":\"\""), ("\"key\":\"line:b\"", "\"key\":\"\""),
                         ("\"mushroom\"", "\"jelly\""), ("\"Lamp\"", "\"Sofa\""), ("\"Lamp\"", "\"\"")
                     })
            {
                string broken = valid.Replace(from, to);
                Assert.That(broken, Is.Not.EqualTo(valid), from);
                File.WriteAllText(path, broken);
                Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out _), Is.False, from + " → " + to);
            }
            File.WriteAllText(path, valid);
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out _), Is.True);

            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 50, Garlic(1), yesterdayIncome: -1));
            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 50, Garlic(1), clues: new[] { Clue(null, "line:a") }));
            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 50, Garlic(1), seenMaterials: new[] { "jelly", "jelly" }));
        }
    }
}
