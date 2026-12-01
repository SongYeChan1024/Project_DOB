// 저장 스키마 13 (seat-progress-save 명세, #95): 수동 저장 진행의 좌석 수·소품 왕복, 스키마 12 파일의 진행 좌석 없음과 파일 보존,
// 잘못된 진행 좌석(일차 시작보다 적음·최대 초과·모르는 소품·일차 시작 소품 누락) 거절과 백업 읽기.
// 의사코드: 실제 저장소로 쓰고 다시 연다. 이전 스키마 파일은 저장한 JSON에서 진행의 새 칸을 지우고 번호를 12로 바꿔 만든다.
//   기준은 SO_SeatUpgrades(시작 3석·최대 6석, 소품 Curtain 1번·HerbPot 2번 …)를 쓴다.
using System;
using System.IO;
using System.Text.RegularExpressions;
using DOB.Define;
using DOB.Systems;
using NUnit.Framework;

namespace DOB.Tests
{
    public sealed class SaveSchemaThirteenTests
    {
        private string directory;
        private FirstServiceSaveStore store;

        private static MaterialCount[] Spices() => new[] { new MaterialCount("garlic", 1) };
        private static DayProgress Preparation(int? seats, params string[] props) =>
            new DayProgress(DayPhase.Preparation, null, 80, Spices(), seats: seats, props: seats == null && props.Length == 0 ? null : props);

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "DOB-Save13Test-" + Guid.NewGuid().ToString("N"));
            store = new FirstServiceSaveStore(directory);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        [Test]
        public void ProgressSeatsAndPropsRoundTripBesideTheDayStartSeats()
        {
            store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 150, Spices(), progress: Preparation(5, "Curtain", "HerbPot"), manualIndex: 2,
                seats: 4, props: new[] { "Curtain" });
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Manual, out var manual, 2), Is.True);
            Assert.That((manual.SchemaVersion, manual.Gold, manual.Seats, manual.Progress.Gold, manual.Progress.Seats),
                Is.EqualTo((FirstServiceSaveData.CurrentSchemaVersion, 150, (int?)4, 80, (int?)5)), "일차 시작 칸 = 일차 시작, 진행 = 누른 시점");
            Assert.That(manual.Props, Is.EqualTo(new[] { "Curtain" }));
            Assert.That(manual.Progress.Props, Is.EqualTo(new[] { "Curtain", "HerbPot" }));

            store.SavePreparation(FirstServiceSaveSlot.DemoComplete, 3, 150, Spices(), seats: 4, props: new[] { "Curtain" });
            Assert.That(store.TryLoad(FirstServiceSaveSlot.DemoComplete, out var demo), Is.True);
            Assert.That((demo.Progress, demo.Seats), Is.EqualTo(((DayProgress)null, (int?)4)), "진행 없는 저장은 일차 시작 칸만");

            store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 150, Spices(), progress: Preparation(null));
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out var noSeats), Is.True);
            Assert.That(noSeats.Progress.Seats, Is.Null, "진행 좌석은 없을 수 있다");
            Assert.That(noSeats.Progress.Props, Is.Null);
        }

        [Test]
        public void ASchemaTwelveManualSaveHasNoProgressSeatsAndIsNotRewritten()
        {
            store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 150, Spices(), progress: Preparation(null), seats: 4, props: new[] { "Curtain" });
            string path = Path.Combine(directory, "manual.json");
            string schemaTwelve = Regex.Replace(File.ReadAllText(path), ",?\"(seats|props)\":null", "").Replace("{,", "{")
                .Replace("\"schemaVersion\":" + FirstServiceSaveData.CurrentSchemaVersion, "\"schemaVersion\":12");
            Assert.That(schemaTwelve, Does.Contain("\"schemaVersion\":12").And.Contain("\"seats\":4").And.Not.Contain("\"seats\":null").And.Not.Contain("\"props\":null"));
            File.WriteAllText(path, schemaTwelve);
            File.Delete(path + ".bak");
            byte[] before = File.ReadAllBytes(path);
            var lastWrite = File.GetLastWriteTimeUtc(path);

            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Manual, out var old), Is.True);
            Assert.That((old.SchemaVersion, old.Seats, old.Progress.Seats), Is.EqualTo((12, (int?)4, (int?)null)), "진행 좌석 없음 → 일차 시작 칸의 좌석으로 연다");
            Assert.That(old.Progress.Props, Is.Null);
            Assert.That(old.Props, Is.EqualTo(new[] { "Curtain" }));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(before), "읽기만 한 옛 파일은 바뀌지 않는다");
            Assert.That(File.GetLastWriteTimeUtc(path), Is.EqualTo(lastWrite));
        }

        [Test]
        public void BrokenProgressSeatsMakeTheSlotInvalidAndTheBackupIsRead()
        {
            store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 150, Spices(), progress: Preparation(5, "Curtain", "HerbPot"), seats: 4, props: new[] { "Curtain" });
            string path = Path.Combine(directory, "manual.json");
            string valid = File.ReadAllText(path);
            File.Delete(path + ".bak");

            foreach (var (from, to) in new[]
                     {
                         ("\"seats\":5", "\"seats\":3"), ("\"seats\":5", "\"seats\":7"),
                         ("[\"Curtain\",\"HerbPot\"]", "[\"Curtain\",\"Ghost\"]"), ("[\"Curtain\",\"HerbPot\"]", "[\"HerbPot\"]"),
                         ("[\"Curtain\",\"HerbPot\"]", "[\"Curtain\",\"Curtain\"]"), ("[\"Curtain\",\"HerbPot\"]", "[\"Curtain\",\"\"]"),
                     })
            {
                string broken = valid.Replace(from, to);
                Assert.That(broken, Is.Not.EqualTo(valid), from);
                File.WriteAllText(path, broken);
                Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out _), Is.False, from + " → " + to);
            }

            File.WriteAllText(path, valid);
            File.Copy(path, path + ".bak");
            File.WriteAllText(path, valid.Replace("\"seats\":5", "\"seats\":3"));
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out var backup), Is.True, "백업을 읽는다");
            Assert.That(backup.Progress.Seats, Is.EqualTo(5));

            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 150, Spices(), progress: Preparation(3), seats: 4),
                "일차 시작보다 적은 진행 좌석은 쓰지 않는다");
            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 150, Spices(), progress: Preparation(4), seats: 4,
                props: new[] { "Curtain" }), "일차 시작 소품이 빠진 진행");
        }
    }
}
