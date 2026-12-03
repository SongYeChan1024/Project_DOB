using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using DOB.Define;
using DOB.Systems;
using NUnit.Framework;
using UnityEngine;
using Random = System.Random;

namespace DOB.Tests
{
    public sealed class GuestDialogueGeneratorTests
    {
        private GuestDialogueRules rules;
        private GuestVisitInput input;

        // 원고 후보의 처음/끝을 고정해 사전 표시와 실제 선택 문장을 함께 비교한다.
        private sealed class EdgeRandom : Random
        {
            private readonly bool last;
            public EdgeRandom(bool last = false) => this.last = last;
            public override int Next(int maxValue) => last ? maxValue - 1 : 0;
        }

        [SetUp]
        public void SetUp()
        {
            rules = Resources.Load<GuestDialogueRules>("SO_GuestDialogueRules");
            Assert.That(rules, Is.Not.Null);
            input = new GuestVisitInput { GuestId = "g1", VisitId = "v1", GuestName = "시험 손님",
                Day = 1, Floor = 1, Race = "수인", Job = "사제" };
        }

        private GuestDialogueVisit Generate(bool last = false) =>
            GuestDialogueGenerator.Generate(rules, input, new EdgeRandom(last));

        [Test]
        public void ShippedTableHas37DistinctCausesAndAllPositiveCausesHaveClickableLines()
        {
            Assert.That(rules.Causes.Count, Is.EqualTo(37));
            Assert.That(rules.Causes.Select(r => r.causeId).Distinct().Count(), Is.EqualTo(37));
            Assert.That(rules.Causes.Select(r => r.axis).Distinct().Count(), Is.EqualTo(6));
            foreach (var r in rules.Causes.Where(r => r.delta > 0))
                Assert.That(r.line, Does.Contain("[["), r.causeId);
        }

        [Test]
        public void ShippedPortraitTagsFitTheNotebookAndSpokenLinksIdentifyTheirCause()
        {
            var byPhrase = new Dictionary<string, string>();
            foreach (var rule in rules.Causes)
            {
                var environmental = rule.condition == DialogueCondition.Floor || rule.condition == DialogueCondition.Event;
                var earlierWords = new HashSet<string>();
                if (environmental)
                    Assert.That(rule.alternateLines, Is.Not.Null.And.Not.Empty, rule.causeId);
                if (!string.IsNullOrEmpty(rule.observation))
                {
                    Assert.That(rule.tagName, Is.Not.Null.And.Not.Empty, rule.causeId);
                    Assert.That(rule.tagName.Length, Is.LessThanOrEqualTo(9), rule.tagName);
                }
                foreach (var line in new[] { rule.line }.Concat(rule.alternateLines ?? Array.Empty<string>()))
                {
                    var words = Regex.Matches(line ?? "", @"\[\[([^\[\]]+)\]\]").Cast<Match>()
                        .Select(m => m.Groups[1].Value).Distinct().ToArray();
                    if (environmental) Assert.That(words, Is.Not.Empty, rule.causeId);
                    foreach (string phrase in words)
                    {
                        if (environmental) Assert.That(earlierWords.Add(phrase), Is.True, rule.causeId + " / " + phrase);
                        if (byPhrase.TryGetValue(phrase, out var first))
                            Assert.That(rule.causeId, Is.EqualTo(first), phrase);
                        byPhrase[phrase] = rule.causeId;
                    }
                }
            }
        }

        [Test]
        public void TheVisitKeepsThePortraitIdAndTheAffinityFromBeforeTodaysSettlement()
        {
            input.Affinity = 3;
            input.PortraitId = "Bori";
            var visit = Generate();
            Assert.That(visit.AffinityBefore, Is.EqualTo(3), "다음 아침 보고의 어제까지 호감");
            Assert.That(visit.PortraitId, Is.EqualTo("Bori"));
            input.PortraitId = null;
            Assert.That(Generate().PortraitId, Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AliasesAndSignedCausesAreIndependentOfDiscoveryOrder(bool blessingFirst)
        {
            var visit = Generate();
            var aliases = visit.Clues.Where(c => c.CauseId == "floor.1.poison").ToArray();
            Assert.That(aliases.Length, Is.EqualTo(2));
            var slime = aliases[0];
            var sting = aliases[1];
            var nose = visit.Clues.Single(c => c.CauseId == "race.beastfolk.poison");
            var blessing = visit.Clues.Single(c => c.CauseId == "job.priest.poison");
            Assert.That(visit.ActualRisk("독"), Is.EqualTo(1));
            Assert.That(visit.NotebookRisk("독"), Is.Null);
            if (blessingFirst)
            {
                Assert.That(visit.Discover(blessing.Key), Is.True);
                Assert.That(visit.NotebookRisk("독"), Is.EqualTo(0));
            }
            Assert.That(visit.Discover(slime.Key), Is.True);
            Assert.That(visit.Discover(slime.Key), Is.False);
            Assert.That(visit.Discover(sting.Key), Is.True);
            Assert.That(visit.IsDiscovered(slime.Key) && visit.IsDiscovered(sting.Key), Is.True);
            Assert.That(visit.NotebookRisk("독"), Is.EqualTo(blessingFirst ? 0 : 1));
            Assert.That(visit.Discover(nose.Key), Is.True);
            Assert.That(visit.NotebookRisk("독"), Is.EqualTo(blessingFirst ? 1 : 2));
            if (!blessingFirst) visit.Discover(blessing.Key);
            Assert.That(visit.NotebookRisk("독"), Is.EqualTo(1));
            Assert.That(visit.ActualRisk("독"), Is.EqualTo(1));
            Assert.That(visit.Discover("다른 방문 원인"), Is.False);
        }

        [Test]
        public void SameGuestRotatesTheSameDungeonCauseOnTheNextVisitAndReopeningKeepsItsWords()
        {
            input.Race = "인간";
            input.Job = "전사";
            var first = Generate();
            var firstKey = first.Clues.First(c => c.Channel == DialogueClueChannel.Dialogue).Key;
            Assert.That(first.Discover(firstKey), Is.True);
            input.VisitId = "v2";
            input.PreviousVisits = 1;
            var second = Generate(last: true);
            Assert.That(first.VisitId, Is.EqualTo("v1"));
            Assert.That(second.VisitId, Is.EqualTo("v2"));
            Assert.That(second.Line, Is.Not.EqualTo(first.Line));
            Assert.That(Generate().Line, Is.EqualTo(second.Line), "같은 방문·원인은 다시 생성해도 같은 표현");
            Assert.That(second.DiscoveredKeys, Is.Empty);
            Assert.That(second.Clues.Any(c => c.Key == firstKey), Is.False);
            Assert.That(second.NotebookRisk("독"), Is.Null);
            foreach (var clue in second.Clues.Where(c => c.Channel == DialogueClueChannel.Dialogue))
                Assert.That(second.Line, Does.Contain("[[" + clue.Text + "]]"));
            input.VisitId = "v3";
            input.PreviousVisits++;
            var third = Generate();
            Assert.That(third.Line, Is.EqualTo(first.Line), "두 표현을 한 바퀴 돌아도 이번 방문의 클릭은 새로 시작");
            Assert.That(third.IsDiscovered(firstKey), Is.False);
        }

        [Test]
        public void TiesCanChooseEitherHighestAxisAndRegularCanGetASecondCause()
        {
            Assert.That(Generate().Clues.Any(c => c.Channel == DialogueClueChannel.Dialogue && c.CauseId == "floor.1.poison"), Is.True);
            Assert.That(Generate(last: true).Clues.Any(c => c.Channel == DialogueClueChannel.Dialogue && c.Axis == "체력"), Is.True);
            input.Affinity = rules.SecondClueAffinity - 1;
            Assert.That(Generate().Clues.Where(c => c.Channel == DialogueClueChannel.Dialogue)
                .Select(c => c.CauseId).Distinct().Count(), Is.EqualTo(1));
            input.Affinity++;
            var clues = Generate().Clues.Where(c => c.Channel == DialogueClueChannel.Dialogue).ToArray();
            Assert.That(clues.Select(c => c.Axis).Distinct().Count(), Is.EqualTo(2));
            input.Job = "전사"; // 체력이 0이고 수인의 독도 개인 원인이라 층 대사 하나만 남는다.
            clues = Generate().Clues.Where(c => c.Channel == DialogueClueChannel.Dialogue).ToArray();
            Assert.That(clues.Select(c => c.CauseId).Distinct(), Is.EqualTo(new[] { "floor.1.poison" }));
            input.Day = 2;
            input.EventFloor = 1;
            input.EventAxis = "독";
            clues = Generate().Clues.Where(c => c.Channel == DialogueClueChannel.Dialogue).ToArray();
            Assert.That(clues.Select(c => c.CauseId).Distinct(), Is.EquivalentTo(new[] { "floor.1.poison", "event.poison" }));
        }

        [Test]
        public void DayAndFloorGateNewsFatigueAndWeakness()
        {
            input.EventAxis = "열";
            input.EventFloor = 2;
            input.IsTired = true;
            input.PersonalWeakness = "열";
            input.Race = "엘프";
            var firstDay = Generate();
            Assert.That(firstDay.ActualRisk("열"), Is.EqualTo(1));
            Assert.That(firstDay.ActualRisk("체력"), Is.EqualTo(1));
            input.Day = 2;
            var otherFloor = Generate();
            Assert.That(otherFloor.ActualRisk("열"), Is.EqualTo(2));
            Assert.That(otherFloor.Clues.Any(c => c.Channel == DialogueClueChannel.News), Is.False);
            input.Floor = 2;
            var visit = Generate();
            Assert.That(visit.ActualRisk("열"), Is.EqualTo(3));
            var spoken = visit.Clues.First(c => c.Channel == DialogueClueChannel.Dialogue);
            var news = visit.Clues.Single(c => c.Channel == DialogueClueChannel.News);
            Assert.That(spoken.Axis, Is.EqualTo("열")); // 최고 축은 2층의 기본 위험 바깥에도 있을 수 있다.
            Assert.That(spoken.CauseId, Is.EqualTo(news.CauseId));
            visit.Discover(news.Key);
            visit.Discover(spoken.Key);
            Assert.That(visit.NotebookRisk("열"), Is.EqualTo(1));
            Assert.That(visit.ActualRisk("체력"), Is.EqualTo(1));
        }

        [TestCase(false, "703cb39807b0d70a2dd2999bfe84b3ee", false, 0.554582013541172)]
        [TestCase(true, "9807b0d70a2dd2999bfe84b3eebf201d", true, 0.783073151383117)]
        public void DungeonOnlyLinesPreserveTheOldNextArrivalVisitIdAndFatigue(bool regular, string nextId, bool tired, double arrival)
        {
            // 8f33540: 이 조합의 양수 원인은 층 독과 수인 독. 구 생성기는 일반 1회, 단골 2회 원고를 추첨했다.
            input.Job = "전사";
            input.Affinity = regular ? rules.SecondClueAffinity : 0;
            var rng = new Random(89);
            var visit = GuestDialogueGenerator.Generate(rules, input, rng);
            Assert.That(visit.Clues.Where(c => c.Channel == DialogueClueChannel.Dialogue).Select(c => c.CauseId).Distinct(),
                Is.EqualTo(new[] { "floor.1.poison" }));
            Assert.That(rng.NextDouble(), Is.EqualTo(arrival).Within(1e-12), "다음 입장 간격 추첨");
            Assert.That(DailyRoster.NewId(rng), Is.EqualTo(nextId));
            var pool = Resources.Load<GuestArrivalPool>(GuestArrivalPool.ResourceName);
            Assert.That(pool.DrawTired(2, rng), Is.EqualTo(tired));
            Assert.That(pool.DrawIdentity("new", 2, rng).Visits, Is.Zero, "신규 신원의 첫 원고 순번");
        }

        [Test]
        public void SameVisitSaveRetainsItsClickedDungeonLineAndOnlyRemembersTheRemovedTraitLine()
        {
            const string floorKey = "floor.1.stamina/Dialogue/길도 멀고";
            const string traitKey = "race.beastfolk.poison/Dialogue/톡 쏘는 냄새";
            var keys = new[] { traitKey, floorKey };
            var visit = GuestDialogueGenerator.Generate(rules, input, new EdgeRandom(), keys);
            foreach (var key in keys) visit.RestoreDiscoveredKey(key);
            Assert.That(visit.Line, Does.Contain("[[길도 멀고]]").And.Not.Contain("톡 쏘는 냄새"));
            Assert.That(visit.IsDiscovered(floorKey), Is.True);
            Assert.That(visit.IsDiscovered(traitKey), Is.False);
            var portrait = visit.Clues.Single(c => c.CauseId == "race.beastfolk.poison");
            Assert.That(visit.IsDiscovered(portrait.Key), Is.False);
            Assert.That(visit.NotebookRisk("독"), Is.EqualTo(1));
            Assert.That(visit.NotebookRisk("체력"), Is.EqualTo(1));
            Assert.That(visit.DiscoveredKeys, Is.EqualTo(keys));

            var restored = GuestDialogueGenerator.Generate(rules, input, new EdgeRandom(), visit.DiscoveredKeys);
            foreach (var key in visit.DiscoveredKeys) restored.RestoreDiscoveredKey(key);
            Assert.That(restored.Line, Is.EqualTo(visit.Line));
            Assert.That(restored.DiscoveredKeys, Is.EqualTo(keys));
            Assert.That(restored.NotebookRisk("독"), Is.EqualTo(1));
        }

        [Test]
        public void CurrentSaveWithOnlyItsSecondClueClickedKeepsBothLinesInOrder()
        {
            input.Affinity = rules.SecondClueAffinity;
            var first = Generate();
            var clue = first.Clues.Last(c => c.Channel == DialogueClueChannel.Dialogue);
            first.Discover(clue.Key);
            var replay = GuestDialogueGenerator.Generate(rules, input, new EdgeRandom(), first.DiscoveredKeys);
            replay.RestoreDiscoveredKey(clue.Key);
            Assert.That(replay.Line, Is.EqualTo(first.Line));
            Assert.That(replay.DiscoveredKeys, Is.EqualTo(new[] { clue.Key }));
            Assert.That(replay.KnownCauses.Single().CauseId, Is.EqualTo(clue.CauseId));
        }

        [Test]
        public void OlderSaveOnlyRestoresTheRecordedGuestsMatchingDayAndDestinationEvidence()
        {
            const string cause = "race.beastfolk.poison";
            const string key = cause + "/Dialogue/톡 쏘는 냄새";
            ClueRecord Saved(string guest, string floor, string causeId, int source = 0, string tag = "톡 쏘는 냄새") =>
                new ClueRecord(guest, "수인", "사제", floor, key, tag, "독", 1, causeId, source, 1);
            var visit = Generate();
            visit.RestoreTodaysClue(Saved("someone-else", "1층", cause));
            visit.RestoreTodaysClue(Saved("g1", "11층", cause));
            visit.RestoreTodaysClue(Saved("g1", "1층", "event.poison"));
            visit.RestoreTodaysClue(Saved("g1", "1층", cause, source: 1));
            visit.RestoreTodaysClue(Saved("g1", "1층", cause, tag: "다른 표현"));
            visit.RestoreDiscoveredKey("event.heat/Dialogue/열기");
            Assert.That(visit.DiscoveredKeys, Is.Empty);
            visit.RestoreTodaysClue(Saved("g1", "1층 슬라임 숲", cause));
            Assert.That(visit.DiscoveredKeys, Is.EqualTo(new[] { key }));
            Assert.That(visit.NotebookRisk("독"), Is.EqualTo(1));
            Assert.That(visit.IsDiscovered(key), Is.False);
        }

        [Test]
        public void BreadTasteAndDepartureUseTheirOwnInputs()
        {
            var visit = Generate();
            Assert.That(visit.TasteLine(true), Is.EqualTo("고소한 빵에 마늘 향이 나네."));
            Assert.That(visit.TasteLine(false), Is.EqualTo("따뜻한 빵이 담백하네."));
            Assert.That(visit.DepartureLine(0), Is.EqualTo("이 정도면 끝까지 버틸 수 있겠어."));
            Assert.That(visit.DepartureLine(1), Is.EqualTo("한 군데만 더 조심하면 되겠어."));
            Assert.That(visit.DepartureLine(2), Is.EqualTo("내려가는 길에 조심할 게 많겠어."));
            Assert.That(visit.DepartureLine(5), Is.EqualTo(visit.DepartureLine(2)));
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        public void GuestsSpeakOnlyAboutTheHighestPositiveDestinationRiskAcrossFloors(int floor)
        {
            input.Day = 2;
            input.Floor = floor;
            input.EventFloor = floor;
            input.EventAxis = "함정";
            input.PersonalWeakness = "열";
            input.IsTired = true;
            var eligible = rules.Causes.Where(r => r.condition == DialogueCondition.Floor && r.floor == floor ||
                r.condition == DialogueCondition.Event && r.axis == input.EventAxis).ToArray();
            var races = rules.Causes.Where(r => r.condition == DialogueCondition.Race).Select(r => r.qualifier)
                .Concat(new[] { "인간" }).ToArray();
            var jobs = rules.Causes.Where(r => r.condition == DialogueCondition.Job).Select(r => r.qualifier);
            var random = new Random(floor);
            foreach (string race in races)
            foreach (string job in jobs)
            {
                input.Race = race;
                input.Job = job;
                var visit = GuestDialogueGenerator.Generate(rules, input, random);
                int largest = eligible.Max(r => visit.ActualRisk(r.axis));
                var spoken = visit.Clues.Where(c => c.Channel == DialogueClueChannel.Dialogue).ToArray();
                Assert.That(spoken.Length, Is.GreaterThan(0));
                Assert.That(spoken.All(c => eligible.Any(r => r.causeId == c.CauseId)), Is.True, race + " " + job);
                Assert.That(spoken.All(c => visit.ActualRisk(c.Axis) == largest), Is.True, race + " " + job);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NoPositiveDungeonCauseUsesNeutralLineEvenWhenPersonalRiskRemains(bool hasWeakness)
        {
            // 시험용 단일 층에서 직업 보정으로 위험이 모두 사라지는 경우를 재현한다.
            var fixture = ScriptableObject.CreateInstance<GuestDialogueRules>();
            try
            {
                JsonUtility.FromJsonOverwrite(@"{""calmLine"":""별일 없을 거야"",""secondClueAffinity"":21,""causes"":[
                    {""condition"":0,""causeId"":""floor.test"",""floor"":1,""axis"":""독"",""delta"":1,""line"":""[[점액]]""},
                    {""condition"":3,""causeId"":""job.priest"",""qualifier"":""사제"",""axis"":""독"",""delta"":-1},
                    {""condition"":5,""causeId"":""weakness.heat"",""axis"":""열"",""delta"":1,""line"":""[[덴 자리]]"",""observation"":""화상""}]}", fixture);
                input.PersonalWeakness = hasWeakness ? "열" : null;
                var visit = GuestDialogueGenerator.Generate(fixture, input, new Random(1));
                Assert.That(visit.Line, Is.EqualTo(fixture.CalmLine));
                Assert.That(visit.ActualRisk("독"), Is.Zero);
                Assert.That(visit.ActualRisk("열"), Is.EqualTo(hasWeakness ? 1 : 0));
                Assert.That(visit.Clues.Any(c => c.Channel == DialogueClueChannel.Observation), Is.EqualTo(hasWeakness));
                Assert.That(visit.Clues.Any(c => c.Channel == DialogueClueChannel.Dialogue), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(fixture);
            }
        }
    }
}
