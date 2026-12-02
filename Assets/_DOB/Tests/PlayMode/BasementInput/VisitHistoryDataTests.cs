// 수첩 「방문」의 데이터: 방명록 글을 손님 ID로 묶는 규칙과 입맛 짐작 메모 · 저장(스키마 16).
// 의사코드: 방명록(GuestbookLog)에 지난 글과 오늘 글을 넣고 Archive를 PrepScreenPresenter.BuildVisitHistory로 묶어
//             손님 순서(최근 방문 먼저) · 글 순서(최신 먼저) · 일차 모름 · 작성 중 글 제외 · 같은 이름 다른 ID · 빈 글 제외를 본다.
//           GuestTasteNotes의 켜고 끄기 · 손님 ID 구분 · 잘못된 저장 줄 건너뛰기를 본다.
//           저장소로 슬롯마다 따로 쓰고 읽기, 마감 정산이 다음 일차로 넘기기, 스키마 15 파일은 빈 메모로 읽기, 잘못된 메모는 거절을 본다.
//           RelationshipManager.BeginDay가 저장값으로 열고, 값이 없으면(새 게임 · 연습) 비우는지 본다.
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using NUnit.Framework;
using UnityEngine;

namespace DOB.Tests
{
    public sealed class VisitHistoryDataTests
    {
        private string directory;
        private FirstServiceSaveStore store;

        private static MaterialCount[] Garlic(int count) => new[] { new MaterialCount("garlic", count) };

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "DOB-VisitHistoryTest-" + Guid.NewGuid().ToString("N"));
            store = new FirstServiceSaveStore(directory);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        [Test]
        public void HistoryGroupsByGuestIdNewestFirstAndSkipsUnfinishedAndEmptyLines()
        {
            var past = new[]
            {
                new GuestbookProgress("g1", "v1", "니아", "고소해서 좋았어요.", 0f, 1),
                new GuestbookProgress("g2", "v2", "니아", "달콤하면 좋겠어요.", 0f, 1),
                new GuestbookProgress("g1", "v3", "니아", "다음엔 더 진하게!", 0f, 2),
                new GuestbookProgress("g3", "v0", "하루", "처음 왔을 때 남긴 글", 0f),
                new GuestbookProgress("g5", "v9", "빈칸", "", 0f, 2),
            };
            var log = new GuestbookLog(5f, past, 3);
            Assert.That(log.TryBegin("g4", "v4", "미래", "아직 쓰는 중"), Is.True);
            Assert.That(log.TryBegin("g1", "v5", "니아", "오늘도 맛있었어요."), Is.True);
            Assert.That(log.StartWriting("v5"), Is.True);
            log.Tick(5f);

            var notes = new GuestTasteNotes();
            notes.Toggle("g2", "달콤");
            var history = PrepScreenPresenter.BuildVisitHistory(log.Archive(), id => id == "g1" ? "니아(명부)" : null, notes.Of);

            Assert.That(history.Select(h => h.guestId), Is.EqualTo(new[] { "g1", "g3", "g2" }), "최근에 다녀간 손님부터, 작성 중인 g4 · 빈 글뿐인 g5는 없다");
            Assert.That(history[0].lines, Is.EqualTo(new[] { "3일차 · 오늘도 맛있었어요.", "2일차 · 다음엔 더 진하게!", "1일차 · 고소해서 좋았어요." }),
                "오늘 완성된 글(명부에 아직 없는 글)까지 최신부터");
            Assert.That(history[0].name, Is.EqualTo("니아(명부)"), "명부 이름이 있으면 그 이름");
            Assert.That((history[2].name, history[2].lines.Single()), Is.EqualTo(("니아", "1일차 · 달콤하면 좋겠어요.")), "같은 이름이어도 다른 ID는 따로");
            Assert.That(history[1].lines, Is.EqualTo(new[] { "날짜 모름 · 처음 왔을 때 남긴 글" }));
            Assert.That(history[2].notedTastes, Is.EqualTo(new[] { "달콤" }));
            Assert.That(history[0].notedTastes, Is.Empty, "다른 손님의 짐작은 섞이지 않는다");
            Assert.That(PrepScreenPresenter.BuildVisitHistory(new GuestbookLog(5f).Archive(), null, null), Is.Empty);
        }

        [Test]
        public void TasteNotesToggleByGuestIdAndSkipBadSavedLines()
        {
            var notes = new GuestTasteNotes(new[]
            {
                new TasteNote("g1", new[] { "고소", "고소", "", "진한" }), new TasteNote("", new[] { "달콤" }), null,
                new TasteNote("g2", null),
            });
            Assert.That(notes.Of("g1"), Is.EqualTo(new[] { "고소", "진한" }));
            Assert.That(notes.Of("g2"), Is.Empty);
            Assert.That(notes.Toggle("g1", "고소"), Is.True);
            Assert.That(notes.Of("g1"), Is.EqualTo(new[] { "진한" }), "켜진 짐작을 다시 누르면 꺼진다");
            Assert.That(notes.Toggle("g2", "진한") && notes.Toggle(null, "진한") == false && notes.Toggle("g3", "") == false, Is.True);
            Assert.That(notes.Toggle("g1", "진한"), Is.True);
            Assert.That(notes.Snapshot().Select(n => (n.GuestId, string.Join(",", n.Tastes))), Is.EqualTo(new[] { ("g2", "진한") }), "빈 손님은 저장 줄을 만들지 않는다");
            Assert.That(notes.Of(null), Is.Empty);
        }

        [Test]
        public void TasteNotesAreSavedPerSlotAndCarriedToTheNextDay()
        {
            store.SavePreparation(FirstServiceSaveSlot.Manual, 2, 50, Garlic(1),
                tasteNotes: new[] { new TasteNote("g1", new[] { "고소", "진한" }) });
            store.SavePreparation(FirstServiceSaveSlot.Manual, 3, 50, Garlic(1), manualIndex: 2);
            var reopened = new FirstServiceSaveStore(directory);
            Assert.That(reopened.TryLoad(FirstServiceSaveSlot.Manual, out var first), Is.True);
            Assert.That(first.SchemaVersion, Is.EqualTo(FirstServiceSaveData.CurrentSchemaVersion));
            Assert.That(first.TasteNotes.Select(n => (n.GuestId, string.Join(",", n.Tastes))), Is.EqualTo(new[] { ("g1", "고소,진한") }));
            Assert.That(reopened.TryLoad(FirstServiceSaveSlot.Manual, out var second, 2) && second.TasteNotes.Count == 0, Is.True, "다른 슬롯의 메모는 섞이지 않는다");

            var next = store.SettleDay(2, 60, Garlic(0), tasteNotes: new[] { new TasteNote("g1", new[] { "진한" }) });
            Assert.That((next.Day, next.TasteNotes.Single().Tastes.Single()), Is.EqualTo((3, "진한")), "마감 정산이 다음 일차로 넘긴다");
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Auto, out var auto) && auto.TasteNotes.Single().GuestId == "g1", Is.True);
        }

        [Test]
        public void ASchemaFifteenSaveReadsNoTasteNotesAndBadNotesAreRejected()
        {
            store.SavePreparation(FirstServiceSaveSlot.Manual, 2, 50, Garlic(1),
                tasteNotes: new[] { new TasteNote("g1", new[] { "a" }), new TasteNote("g2", new[] { "b" }) });
            string path = Path.Combine(directory, "manual.json");
            File.Delete(path + ".bak");
            string saved = File.ReadAllText(path);

            string old = Regex.Replace(saved, ",?\"tasteNotes\":(null|\\[(\\{[^{}]*\\},?)*\\])", "").Replace("{,", "{")
                .Replace("\"schemaVersion\":" + FirstServiceSaveData.CurrentSchemaVersion, "\"schemaVersion\":15");
            Assert.That(old, Does.Contain("\"schemaVersion\":15").And.Not.Contain("tasteNotes"));
            File.WriteAllText(path, old);
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Manual, out var loaded), Is.True);
            Assert.That((loaded.SchemaVersion, loaded.TasteNotes.Count, loaded.Gold), Is.EqualTo((15, 0, 50)), "옛 저장은 빈 메모, 나머지는 그대로");

            File.WriteAllText(path, saved.Replace("\"guestId\":\"g2\"", "\"guestId\":\"g1\""));
            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Manual, out _), Is.False, "같은 손님 줄이 둘이면 유효하지 않다");
            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 2, 50, Garlic(1), manualIndex: 3,
                tasteNotes: new[] { new TasteNote("g1", new[] { "a", "a" }) }));
            Assert.Throws<ArgumentException>(() => store.SavePreparation(FirstServiceSaveSlot.Manual, 2, 50, Garlic(1), manualIndex: 3,
                tasteNotes: new[] { new TasteNote("", new[] { "a" }) }));
        }

        [Test]
        public void NotesChangedDuringClosingRewriteTheSettledAutosaveWithTheSameDayData()
        {
            var host = new GameObject("SaveManagerTest");
            try
            {
                var saves = host.AddComponent<SaveManager>();
                saves.Begin(store);
                var settled = saves.Settle(true, 1, 70, Garlic(2), null, null, null, 0, null, 1234, null,
                    tasteNotes: new[] { new TasteNote("g1", new[] { "고소" }) });
                string path = Path.Combine(directory, "autosave.json");
                byte[] before = File.ReadAllBytes(path);

                Assert.That(saves.UpdateTasteNotes(new[] { new TasteNote("g1", new[] { "고소" }) }), Is.SameAs(settled), "같은 메모면 다시 쓰지 않는다");
                Assert.That(File.ReadAllBytes(path), Is.EqualTo(before));

                var updated = saves.UpdateTasteNotes(new[] { new TasteNote("g1", new[] { "고소", "진한" }) });
                Assert.That(saves.Settled, Is.SameAs(updated), "다음 일차로 넘길 결과도 바뀐다");
                Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Auto, out var auto), Is.True);
                Assert.That((auto.Day, auto.Gold, auto.DaySeed, auto.GarlicStock), Is.EqualTo((2, 70, (int?)1234, 2)), "정산 값은 그대로");
                Assert.That(auto.TasteNotes.Single().Tastes, Is.EqualTo(new[] { "고소", "진한" }), "마감 중 바꾼 메모가 자동 저장에 실린다");
                Assert.That(saves.UpdateTasteNotes(null).TasteNotes, Is.Empty, "모두 지우면 빈 메모로 다시 쓴다");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        [Test]
        public void BeginDayOpensSavedNotesAndANewGameOrPracticeStartsEmpty()
        {
            var host = new GameObject("RelationshipTest");
            try
            {
                var relationship = host.AddComponent<RelationshipManager>();
                relationship.BeginDay(5f, savedTasteNotes: new[] { new TasteNote("g1", new[] { "고소" }) });
                Assert.That(relationship.TasteNotes.Of("g1"), Is.EqualTo(new[] { "고소" }));
                relationship.TasteNotes.Toggle("g1", "진한");
                relationship.BeginDay(5f);
                Assert.That(relationship.TasteNotes.Snapshot(), Is.Empty, "저장값이 없으면(새 게임 · 연습 · 연습 뒤 첫날) 빈 메모");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }
    }
}
