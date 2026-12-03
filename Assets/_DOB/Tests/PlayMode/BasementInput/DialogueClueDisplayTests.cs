// 방문 단서가 응대 화면 데이터로 옮겨질 때 원인 id와 짧은 이름이 함께 가는지 확인한다 (이슈 #64 8번).
// 출시 규칙 자산을 복제해 값을 바꾸므로 원본 자산은 건드리지 않는다.
using System.Linq;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using DOB.UI;
using NUnit.Framework;
using UnityEngine;

namespace DOB.Tests
{
    public sealed class DialogueClueDisplayTests
    {
        private GuestDialogueRules rules;

        private static readonly GuestVisitInput Input = new GuestVisitInput
        {
            GuestId = "g1", VisitId = "v1", GuestName = "시험 손님", Day = 1, Floor = 1, Race = "수인", Job = "사제"
        };

        [SetUp]
        public void SetUp()
        {
            var shipped = Resources.Load<GuestDialogueRules>("SO_GuestDialogueRules");
            Assert.That(shipped, Is.Not.Null);
            rules = Object.Instantiate(shipped);
        }

        [TearDown]
        public void TearDown() => Object.Destroy(rules);

        private static GuestDialogueVisit Generate(GuestDialogueRules from) =>
            GuestDialogueGenerator.Generate(from, Input, new System.Random(1));

        [Test]
        public void EveryClueCarriesItsCauseAndTheSameCauseSharesOneIdAcrossDialogueAndObservation()
        {
            // 고른 대사의 원인에도 관찰 문장이 있게 해, 같은 원인의 대사·관찰을 비교한다.
            foreach (var cause in rules.Causes.Where(c => string.IsNullOrEmpty(c.observation)))
                cause.observation = cause.causeId + " 관찰";
            var visit = Generate(rules);
            var data = FirstGuestDialogue.BuildDisplayData(visit);
            Assert.That(data.keywords, Is.Not.Empty);

            foreach (var keyword in data.keywords)
                Assert.That(keyword.cause, Is.EqualTo(visit.Clues.Single(c => c.Key == keyword.key).CauseId).And.Not.Empty);
            foreach (var marker in data.clues)
                Assert.That(marker.cause, Is.EqualTo(visit.Clues.Single(c => c.Key == marker.key).CauseId).And.Not.Empty);

            string spoken = data.keywords[0].cause;
            Assert.That(data.clues.Count(m => m.cause == spoken), Is.EqualTo(1), "대사 원인의 관찰 단서가 같은 원인 id");
            Assert.That(data.clues.Select(m => m.cause).Distinct().Count(), Is.EqualTo(data.clues.Length), "원인마다 다른 id");
        }

        [Test]
        public void AnObservationPassesTheShortNameOnlyWhenTheCauseHasOne()
        {
            var beforeVisit = Generate(rules);
            var before = beforeVisit.Clues.Single(c => c.CauseId == "race.beastfolk.poison");
            Assert.That(before.TagName, Is.EqualTo("예민한 코"));
            Assert.That(beforeVisit.Clues.Single(c => c.CauseId == "job.priest.poison").TagName, Is.EqualTo("정화의 가호"));
            rules.Causes.Single(c => c.causeId == "race.beastfolk.poison").tagName = "코를 감싼 손";
            rules.Causes.Single(c => c.causeId == "job.priest.poison").tagName = null;

            var visit = Generate(rules);
            var data = FirstGuestDialogue.BuildDisplayData(visit);
            var named = data.clues.Single(m => m.cause == "race.beastfolk.poison");
            Assert.That(named.tagName, Is.EqualTo("코를 감싼 손"));
            Assert.That(named.description, Is.EqualTo(before.Text));
            Assert.That(named.key, Is.EqualTo(before.Key), "짧은 이름은 발견 키를 바꾸지 않는다");

            var unnamed = data.clues.Single(m => m.cause == "job.priest.poison");
            Assert.That(unnamed.tagName, Is.Null.Or.Empty);
            Assert.That(visit.Clues.Select(c => c.Key), Is.EqualTo(beforeVisit.Clues.Select(c => c.Key)));
            Assert.That(visit.ActualRisk("독"), Is.EqualTo(beforeVisit.ActualRisk("독")));
        }

        [Test]
        public void RestoringAnOlderPortraitEntryShowsItsCurrentTagAndCountsTheCauseOnce()
        {
            var visit = Generate(rules);
            var nose = visit.Clues.Single(c => c.CauseId == "race.beastfolk.poison" && c.Channel == DialogueClueChannel.Observation);
            string oldKey = nose.CauseId + "/Observation/짐승 귀와 꼬리 · 냄새에 코를 감싼다";
            string json = "{\"guestId\":\"g1\",\"race\":\"수인\",\"job\":\"사제\",\"key\":\"" + oldKey +
                "\",\"tag\":\"짐승 귀와 꼬리\",\"risk\":\"독\",\"delta\":1,\"cause\":\"race.beastfolk.poison\",\"source\":1,\"recordTo\":1}";
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
            var saved = (ClueRecord)new DataContractJsonSerializer(typeof(ClueRecord)).ReadObject(stream);
            var guest = new GameObject("이전 방문 기록");
            try
            {
                guest.AddComponent<FirstGuestDialogue>().BeginDay(new[] { saved }, null);
                Assert.That(NotebookRecord.Session.CluesOf("g1").Single().tag, Is.EqualTo("예민한 코"));
                Assert.That(saved.Key, Is.EqualTo(nose.Key));
                Assert.That(visit.Discover(oldKey), Is.True);
                Assert.That(visit.IsDiscovered(nose.Key), Is.True);
                Assert.That(visit.Discover(nose.Key), Is.False);
                Assert.That(visit.NotebookRisk("독"), Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(guest);
                NotebookRecord.ResetSession();
            }
        }
    }
}
