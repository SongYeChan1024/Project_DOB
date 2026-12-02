// 저장 스키마 12 (save-schema-12 명세): 화덕 단계·양념 칸 수(일차 시작·수동 저장 진행)와 주문의 양념 목록의 왕복,
// 스키마 11 파일의 기본값(화덕 없음·칸 수 없음·옛 양념 하나 → 목록 하나)과 파일 보존, 잘못된 값 거절과 백업 읽기.
// 의사코드: 실제 저장소로 쓰고 다시 연다. 이전 스키마 파일은 저장한 JSON에서 새 칸을 지우고 번호를 11로 바꿔 만든다.
//   범위 검사는 주방 기준(SO_Kitchen: 화덕 최대 2단계, 양념 1~2칸)과 시장 기준(SO_Market) 양념 id를 쓴다.
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DOB.Define;
using DOB.Systems;
using NUnit.Framework;

namespace DOB.Tests
{
    public sealed class SaveSchemaTwelveTests
    {
        private string directory;
        private FirstServiceSaveStore store;

        private static MaterialCount[] Spices() => new[] { new MaterialCount("garlic", 1), new MaterialCount("salt", 1) };
        private static RosterProgress Roster() =>
            new RosterProgress(3f, false, new[] { new VisitProgress("v1", "g1", ServiceVisitStage.Seated, ServiceVisitEnd.None, 1f, 2f, true, null, null, 0) });
        private static DayProgress Cooking(int? hearth, int? spiceSlots, string oldSpice, params string[] spices) =>
            new DayProgress(DayPhase.Service, null, 60, Spices(), Roster(),
                new[] { new OrderProgress("v1", FirstGuestOrderState.Cooking, 4f, "Bread", oldSpice, 0, spices.Length > 0 ? spices : null) },
                hearth: hearth, spiceSlots: spiceSlots);

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "DOB-Save12Test-" + Guid.NewGuid().ToString("N"));
            store = new FirstServiceSaveStore(directory);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        [Test]
        public void SchemaTwelveFieldsRoundTripInAutoManualDemoAndSettlement()
        {
            store.SavePreparation(FirstServiceSaveSlot.Auto, 3, 50, Spices(), hearth: 1, spiceSlots: 2);
            store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 50, Spices(), progress: Cooking(2, 2, null, "garlic", "salt"), manualIndex: 2, hearth: 1, spiceSlots: 2);
            store.SavePreparation(FirstServiceSaveSlot.DemoComplete, 3, 50, Spices(), hearth: 1, spiceSlots: 2);

            var reopened = new FirstServiceSaveStore(directory);
            foreach (var (slot, index) in new[] { (FirstServiceSaveSlot.Auto, 1), (FirstServiceSaveSlot.Manual, 2), (FirstServiceSaveSlot.DemoComplete, 1) })
            {
                Assert.That(reopened.TryLoad(slot, out var loaded, index), Is.True, slot.ToString());
                Assert.That((loaded.SchemaVersion, loaded.Hearth, loaded.SpiceSlots), Is.EqualTo((FirstServiceSaveData.CurrentSchemaVersion, (int?)1, (int?)2)), slot.ToString());
            }
            Assert.That(reopened.TryLoad(FirstServiceSaveSlot.Manual, out var manual, 2), Is.True);
            Assert.That((manual.Progress.Hearth, manual.Progress.SpiceSlots), Is.EqualTo(((int?)2, (int?)2)), "진행에 누른 시점의 값");
            Assert.That(manual.Progress.Orders.Single().Spices, Is.EqualTo(new[] { "garlic", "salt" }));
            string text = File.ReadAllText(Path.Combine(directory, "manual2.json"));
            Assert.That(text, Does.Contain("\"spices\":[\"garlic\",\"salt\"]").And.Not.Contain("\"spice\":"), "스키마 12는 옛 spice 칸을 쓰지 않는다");

            var next = store.SettleDay(3, 70, Spices(), hearth: 2, spiceSlots: 2);
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Auto, out var settled), Is.True);
            Assert.That((settled.Day, settled.Hearth, settled.SpiceSlots), Is.EqualTo((4, (int?)2, (int?)2)));
            Assert.That(store.SettleDay(3, 70, Spices(), hearth: 0, spiceSlots: 1).Hearth, Is.EqualTo(next.Hearth), "같은 날 재정산은 처음 값");
        }

        [Test]
        public void ASchemaElevenSlotReadsDefaultsAndItsOneSpiceAsAListAndIsNotRewritten()
        {
            store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 50, Spices(), progress: Cooking(null, null, "garlic"));
            string path = Path.Combine(directory, "manual.json");
            string schemaEleven = File.ReadAllText(path);
            Assert.That(schemaEleven, Does.Contain("\"spices\":[\"garlic\"]"));
            schemaEleven = Regex.Replace(schemaEleven.Replace("\"spices\":[\"garlic\"]", "\"spice\":\"garlic\""), ",?\"(hearth|spiceSlots)\":(null|\\d+)", "");
            schemaEleven = schemaEleven.Replace("{,", "{")
                .Replace("\"schemaVersion\":" + FirstServiceSaveData.CurrentSchemaVersion, "\"schemaVersion\":11");
            Assert.That(schemaEleven, Does.Not.Contain("hearth").And.Not.Contain("spiceSlots").And.Contain("\"spice\":\"garlic\"").And.Contain("\"schemaVersion\":11"));
            File.WriteAllText(path, schemaEleven);
            File.Delete(path + ".bak");
            byte[] before = File.ReadAllBytes(path);
            var lastWrite = File.GetLastWriteTimeUtc(path);

            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Manual, out var old), Is.True);
            Assert.That(old.SchemaVersion, Is.EqualTo(11));
            Assert.That((old.Hearth, old.SpiceSlots, old.Progress.Hearth, old.Progress.SpiceSlots), Is.EqualTo(((int?)null, (int?)null, (int?)null, (int?)null)),
                "없음 → 화덕 0단계·기본 칸 수로 연다(KitchenManager)");
            Assert.That(old.Progress.Orders.Single().Spices, Is.EqualTo(new[] { "garlic" }), "옛 양념 하나 → 목록 하나");
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(before), "읽기만 한 옛 파일은 바뀌지 않는다");
            Assert.That(File.GetLastWriteTimeUtc(path), Is.EqualTo(lastWrite));
        }

        [Test]
        public void BrokenSchemaTwelveValuesMakeTheSlotInvalidAndTheBackupIsRead()
        {
            store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 50, Spices(), progress: Cooking(2, 2, null, "garlic", "salt"), hearth: 1, spiceSlots: 1);
            string path = Path.Combine(directory, "manual.json");
            string valid = File.ReadAllText(path);
            File.Delete(path + ".bak");

            foreach (var (from, to) in new[]
                     {
                         ("\"hearth\":1", "\"hearth\":9"), ("\"hearth\":2", "\"hearth\":-1"),
                         ("\"spiceSlots\":1", "\"spiceSlots\":0"), ("\"spiceSlots\":2", "\"spiceSlots\":3"),
                         ("\"spiceSlots\":2", "\"spiceSlots\":1"),
                         ("[\"garlic\",\"salt\"]", "[\"garlic\",\"truffle\"]"), ("[\"garlic\",\"salt\"]", "[\"garlic\",null]"),
                         ("[\"garlic\",\"salt\"]", "[\"garlic\",\"salt\",\"garlic\"]"),
                     })
            {
                string broken = valid.Replace(from, to);
                Assert.That(broken, Is.Not.EqualTo(valid), from);
                File.WriteAllText(path, broken);
                Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out _), Is.False, from + " → " + to);
            }

            File.WriteAllText(path, valid);
            File.Copy(path, path + ".bak");
            File.WriteAllText(path, valid.Replace("\"hearth\":1", "\"hearth\":9"));
            Assert.That(store.TryLoad(FirstServiceSaveSlot.Manual, out var backup), Is.True, "백업을 읽는다");
            Assert.That((backup.Hearth, backup.SpiceSlots), Is.EqualTo(((int?)1, (int?)1)));

            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 50, Spices(), hearth: 9));
            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 50, Spices(), spiceSlots: 0));
            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 50, Spices(), progress: Cooking(0, 1, null, "garlic", "salt")),
                "칸 수보다 많은 주문 양념");
        }
    }
}
