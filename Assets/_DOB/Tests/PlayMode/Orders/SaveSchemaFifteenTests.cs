// 저장 스키마 15 (daily-spending-total): 수동 저장 진행의 그날 쓴 금화(spent) 왕복, 스키마 14 진행은 0으로 읽기, 음수 지출 거절.
// 의사코드: 저장소로 진행이 든 수동 저장을 쓰고 다시 연다. 스키마 14 파일은 쓴 JSON에서 spent 칸을 지우고 번호를 14로 바꿔 만든다.
//           음수는 저장한 JSON의 값을 바꿔 만든다. 백업(.bak)이 대신 읽히지 않도록 지운다.
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DOB.Define;
using DOB.Systems;
using NUnit.Framework;

namespace DOB.Tests
{
    public sealed class SaveSchemaFifteenTests
    {
        private string directory;
        private FirstServiceSaveStore store;

        private static MaterialCount[] Garlic(int count) => new[] { new MaterialCount("garlic", count) };

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "DOB-Save15Test-" + Guid.NewGuid().ToString("N"));
            store = new FirstServiceSaveStore(directory);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        private string SaveManualWithSpent(int spent)
        {
            store.SavePreparation(FirstServiceSaveSlot.Manual, 2, 50, Garlic(1),
                progress: new DayProgress(DayPhase.Preparation, null, 40, Garlic(2), income: 7, spent: spent));
            string path = Path.Combine(directory, "manual.json");
            File.Delete(path + ".bak");
            return path;
        }

        [Test]
        public void TheDaysSpendingRoundTripsInTheManualProgressOnly()
        {
            SaveManualWithSpent(10);
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Manual, out var loaded), Is.True);
            Assert.That((loaded.SchemaVersion, loaded.Progress.Spent, loaded.Progress.Income, loaded.Progress.Gold), Is.EqualTo((FirstServiceSaveData.CurrentSchemaVersion, 10, 7, 40)));
            Assert.That(new DayProgress(DayPhase.Preparation, null, 0, Garlic(0)).Spent, Is.EqualTo(0), "지출을 넘기지 않은 진행은 0");
        }

        [Test]
        public void ASchemaFourteenProgressReadsNoSpendingAndKeepsTheRest()
        {
            string path = SaveManualWithSpent(10);
            string schemaFourteen = Regex.Replace(File.ReadAllText(path), ",?\"spent\":-?\\d+", "").Replace("{,", "{")
                .Replace("\"schemaVersion\":" + FirstServiceSaveData.CurrentSchemaVersion, "\"schemaVersion\":14");
            Assert.That(schemaFourteen, Does.Contain("\"schemaVersion\":14").And.Not.Contain("\"spent\""));
            File.WriteAllText(path, schemaFourteen);
            byte[] before = File.ReadAllBytes(path);

            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Manual, out var old), Is.True);
            Assert.That((old.SchemaVersion, old.Progress.Spent), Is.EqualTo((14, 0)), "지출 0으로 읽는다");
            Assert.That((old.Progress.Gold, old.Progress.Income, old.Progress.Spices.Single().Count), Is.EqualTo((40, 7, 2)), "금화·수입·양념은 저장된 그대로");
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(before), "읽기만 한 옛 파일은 바뀌지 않는다");
        }

        [Test]
        public void ANegativeSpendingMakesTheSlotInvalid()
        {
            string path = SaveManualWithSpent(10);
            string broken = File.ReadAllText(path).Replace("\"spent\":10", "\"spent\":-1");
            Assert.That(broken, Does.Contain("\"spent\":-1"));
            File.WriteAllText(path, broken);
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Manual, out _), Is.False);
            Assert.That(new DayProgress(DayPhase.Preparation, null, 0, Garlic(0), spent: -1).Validate(), Is.False);
        }
    }
}
