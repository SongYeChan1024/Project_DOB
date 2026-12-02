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
