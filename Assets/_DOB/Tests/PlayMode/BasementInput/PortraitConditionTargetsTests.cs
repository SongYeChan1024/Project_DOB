#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using DOB.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        [UnityTest]
        public IEnumerator PortraitConditionTargetsOnTallArtKeepBothEyesAndOldTraitCluesClickable()
        {
            yield return StartFromTitle();
            var visit = PortraitVisit("보리", "하플링", "사제", true, "어둠");
            var presenter = UnityEngine.Object.FindAnyObjectByType<FirstGuestDialogue>();
            Assert.That(presenter.TryOpenVisit(visit, true), Is.True);
            yield return Until(DialogueReady, "보리 응대 화면");
            var view = UnityEngine.Object.FindAnyObjectByType<GuestDialogueView>();
            var portrait = view.PortraitArea;
            Assert.That(portrait.GetComponent<Image>().sprite.rect.width / portrait.GetComponent<Image>().sprite.rect.height,
                Is.EqualTo(.75f).Within(.001f));

            // 768×1024 원화에서 독립적으로 읽은 양쪽 눈. 왼쪽은 지침, 오른쪽은 어둠이다.
            yield return ClickPortraitArt(view, visit, DialogueCondition.Fatigue, .39f, .33f, .75f);
            Assert.That(visit.NotebookRisk("어둠"), Is.Null);
            yield return ClickPortraitArt(view, visit, DialogueCondition.PersonalWeakness, .59f, .33f, .75f);
            Assert.That(visit.NotebookRisk("체력"), Is.EqualTo(1));
            Assert.That(visit.NotebookRisk("어둠"), Is.EqualTo(1));
            yield return ClickPortraitArt(view, visit, DialogueCondition.Fatigue, .39f, .33f, .75f);
            Assert.That(NotebookRecord.Session.CluesOf(visit.GuestId).Count, Is.EqualTo(2));
            Assert.That(visit.NotebookRisk("체력"), Is.EqualTo(1));
            var markers = view.GetComponentsInChildren<ClueTooltip>();
            var observations = visit.Clues.Where(c => c.Channel == DialogueClueChannel.Observation).ToArray();
            foreach (int i in Enumerable.Range(0, observations.Length)
                .Where(i => observations[i].Condition == DialogueCondition.Race || observations[i].Condition == DialogueCondition.Job))
                yield return ClickClue(markers[i]);
            Assert.That(observations.All(c => visit.IsDiscovered(c.Key)), Is.True);
        }

        [UnityTest]
        public IEnumerator PortraitConditionTargetsFollowCheeksScarfAndCrutchAcrossSquareAndTallArt()
        {
            yield return StartFromTitle();
            var presenter = UnityEngine.Object.FindAnyObjectByType<FirstGuestDialogue>();
            // 독(입 주변), 열(붉은 뺨), 냉기(목도리), 함정(목발 손잡이).
            // 두 그림의 목발은 서로 반대편에 있다.
            var samples = new (string axis, bool tall, float x, float y)[]
            {
                ("독", false, .50f, .42f), ("열", false, .59f, .42f), ("냉기", false, .50f, .58f),
                ("함정", false, .41f, .70f), ("함정", true, .72f, .70f)
            };
            foreach (var point in samples)
            {
                var visit = point.tall ? PortraitVisit("보리", "하플링", "사제", false, point.axis)
                    : PortraitVisit("광부", "드워프", "광부", false, point.axis);
                Assert.That(presenter.TryOpenVisit(visit, true), Is.True);
                yield return Until(DialogueReady, point.axis + " 응대 화면");
                var view = UnityEngine.Object.FindAnyObjectByType<GuestDialogueView>();
                Assert.That(visit.NotebookRisk(point.axis), Is.Null);
                yield return ClickPortraitArt(view, visit, DialogueCondition.PersonalWeakness,
                    point.x, point.y, point.tall ? .75f : 1f);
                Assert.That(visit.NotebookRisk(point.axis), Is.EqualTo(1));
                Assert.That(NotebookRecord.Session.CluesOf(visit.GuestId).Count, Is.EqualTo(1));
                presenter.CancelDialogue();
                yield return null;
            }
            var calm = PortraitVisit("광부", "드워프", "광부", false, null);
            Assert.That(presenter.TryOpenVisit(calm, true), Is.True);
            yield return Until(DialogueReady, "2일차 상태 없는 손님");
            var calmView = UnityEngine.Object.FindAnyObjectByType<GuestDialogueView>();
            Assert.That(calmView.GetComponentsInChildren<ClueTooltip>().Length,
                Is.EqualTo(calm.Clues.Count(c => c.Channel == DialogueClueChannel.Observation
                    && (c.Condition == DialogueCondition.Job || c.Condition == DialogueCondition.Race))));
            Assert.That(calmView.PortraitArea.GetComponentsInChildren<Image>()
                .Count(image => image.sprite && image.sprite.name.StartsWith("T_UI_Portrait_", StringComparison.Ordinal)), Is.EqualTo(1));
        }

        [Test]
        public void PortraitConditionTargetsCoverAllCatalogLayersAndSkipTheTutorialAndFirstDay()
        {
            var catalog = Resources.Load<GuestPortraitCatalog>(GuestPortraitCatalog.ResourceName);
            var rules = Resources.Load<GuestDialogueRules>("SO_GuestDialogueRules");
            var pool = Resources.Load<GuestArrivalPool>(GuestArrivalPool.ResourceName);
            Assert.That(catalog.Entries.Length, Is.EqualTo(pool.Races.Count * pool.Jobs.Count));
            foreach (var entry in catalog.Entries)
            {
                Assert.That(entry.conditions.Select(l => l.condition), Is.EquivalentTo(new[] { "지침", "독", "열", "냉기", "어둠", "함정" }));
                foreach (var layer in entry.conditions)
                {
                    Assert.That(layer.sprite.rect.size, Is.EqualTo(entry.basePortrait.rect.size), entry.portraitId);
                    for (int axis = 0; axis < 2; axis++)
                    {
                        float half = layer.hitSize[axis] * .5f;
                        Assert.That(half, Is.GreaterThan(0), entry.portraitId + layer.condition);
                        Assert.That(layer.hitCenter[axis], Is.InRange(half, 1f - half), entry.portraitId + layer.condition);
                    }
                }
            }
            var random = new System.Random(12);
            var dayZero = TutorialGuestRoster.Draw(pool, rules, KitchenRules.Load(), MarketRules.Load(), random, null, null);
            Assert.That(dayZero.Select(p => p.Visit).All(v => !v.IsTired && string.IsNullOrEmpty(v.PersonalWeakness)), Is.True);
            for (int seed = 0; seed < 20; seed++)
            {
                var firstDay = pool.DrawIdentity("first-" + seed, 1, random);
                Assert.That(firstDay.Weakness, Is.Null.Or.Empty);
                Assert.That(pool.DrawTired(1, random), Is.False);
            }
        }

        [UnityTest]
        public IEnumerator BeastkinMageEarsAndStaffReceivePointersAndFloorDialogueAddsItsOwnPoisonCause()
        {
            yield return StartFromTitle();
            var rules = Resources.Load<GuestDialogueRules>("SO_GuestDialogueRules");
            var input = new GuestVisitInput
            {
                GuestId = Guid.NewGuid().ToString("N"), VisitId = "mage-ears", GuestName = "관찰 시험",
                Race = "수인", Job = "마법사", Day = 1, Floor = 1
            };
            var visit = Enumerable.Range(0, 32)
                .Select(seed => GuestDialogueGenerator.Generate(rules, input, new System.Random(seed)))
                .First(v => v.Clues.Any(c => c.CauseId == "floor.1.poison" && c.Channel == DialogueClueChannel.Dialogue));
            var presenter = UnityEngine.Object.FindAnyObjectByType<FirstGuestDialogue>();
            Assert.That(presenter.TryOpenVisit(visit, true), Is.True);
            yield return Until(DialogueReady, "수인 마법사 응대");
            var view = UnityEngine.Object.FindAnyObjectByType<GuestDialogueView>();
            Assert.That(view.PortraitArea.GetComponent<Image>().sprite.name, Does.EndWith("Beastkin_Mage"));
            // 카탈로그를 읽어 역산하지 않고 1:1 원화의 양쪽 귀 안쪽과 지팡이의 굽은 끝을 직접 누른다.
            yield return ClickPortraitArt(view, visit, DialogueCondition.Race, .679f, .129f, 1f);
            Assert.That(visit.NotebookRisk("독"), Is.EqualTo(1));
            yield return ClickPortraitArt(view, visit, DialogueCondition.Race, .337f, .142f, 1f);
            Assert.That(NotebookRecord.Session.CluesOf(visit.GuestId).Count, Is.EqualTo(1));
            yield return ClickPortraitArt(view, visit, DialogueCondition.Job, .90f, .415f, 1f);
            Assert.That(visit.NotebookRisk("열"), Is.EqualTo(0));
            var speech = visit.Clues.First(c => c.Channel == DialogueClueChannel.Dialogue && c.CauseId == "floor.1.poison");
            yield return ClickPhrase(view.GetComponentInChildren<TextLinkClick>().GetComponent<TMPro.TMP_Text>(), speech.Text);
            Assert.That(visit.IsDiscovered(speech.Key), Is.True);
            Assert.That(visit.NotebookRisk("독"), Is.EqualTo(2), "귀의 종족 위험과 오늘 던전의 독 위험은 독립된 두 원인");
        }

        [Test]
        public void TraitTargetsUseRegionsInsideEachBasePortrait()
        {
            var catalog = Resources.Load<GuestPortraitCatalog>(GuestPortraitCatalog.ResourceName);
            foreach (var entry in catalog.Entries)
            {
                Assert.That(entry.basePortrait, Is.Not.Null, entry.portraitId);
                AssertInside(entry.jobTarget, entry.portraitId);
                if (entry.race != "인간") AssertInside(entry.raceTarget, entry.portraitId);
                if (entry.race == "수인" || entry.race == "엘프")
                    AssertInside(entry.secondRaceTarget, entry.portraitId);
            }
        }

        private static void AssertInside(Rect target, string portraitId)
        {
            Assert.That(target.width, Is.GreaterThan(0), portraitId);
            Assert.That(target.height, Is.GreaterThan(0), portraitId);
            Assert.That(target.xMin, Is.GreaterThanOrEqualTo(0), portraitId);
            Assert.That(target.yMin, Is.GreaterThanOrEqualTo(0), portraitId);
            Assert.That(target.xMax, Is.LessThanOrEqualTo(1), portraitId);
            Assert.That(target.yMax, Is.LessThanOrEqualTo(1), portraitId);
        }

        private static GuestDialogueVisit PortraitVisit(string name, string race, string job, bool tired, string weakness)
        {
            return GuestDialogueGenerator.Generate(Resources.Load<GuestDialogueRules>("SO_GuestDialogueRules"), new GuestVisitInput
            {
                GuestId = Guid.NewGuid().ToString("N"), VisitId = Guid.NewGuid().ToString("N"),
                GuestName = name, Race = race, Job = job, Day = 2, Floor = 1, IsTired = tired, PersonalWeakness = weakness
            }, new System.Random(9));
        }

        private static IEnumerator ClickPortraitArt(GuestDialogueView view, GuestDialogueVisit visit, DialogueCondition condition,
            float x, float y, float artAspect)
        {
            var observations = visit.Clues.Where(c => c.Channel == DialogueClueChannel.Observation).ToArray();
            int i = Array.FindIndex(observations, clue => clue.Condition == condition);
            Assert.That(i, Is.GreaterThanOrEqualTo(0), condition.ToString());
            var marker = view.PortraitArea.GetComponentsInChildren<ClueTooltip>()[i];
            var rect = view.PortraitArea.rect;
            float height = Mathf.Min(rect.width / artAspect, rect.height);
            var point = rect.center + new Vector2((x - .5f) * height * artAspect, (.5f - y) * height);
            yield return ClickAt(marker.gameObject, view.PortraitArea.TransformPoint(point));
            Assert.That(visit.IsDiscovered(observations[i].Key), Is.True);
            Assert.That(NotebookRecord.Session.CluesOf(visit.GuestId).Any(c => c.key == observations[i].Key
                && c.cause == observations[i].CauseId), Is.True);
        }
    }
}
#endif
