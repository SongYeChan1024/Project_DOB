// 의사코드: 게임이 불러오는 카탈로그에서 신호·단계로 클립을 찾고, 지정한 음원과 샘플이 있는지 확인한다.
//   타이틀은 전용곡을 선택하고, 보조 씬과 데모 엔딩은 재생 중인 곡을 이어 간다.
using DOB.Define;
using NUnit.Framework;
using UnityEngine;

namespace DOB.Tests
{
    public sealed class SoundCatalogTests
    {
        private SoundCatalog catalog;

        [SetUp]
        public void LoadCatalog()
        {
            catalog = SoundCatalog.Load();
            Assert.That(catalog, Is.Not.Null);
        }

        [TestCase(SoundCue.GuestEntered, "SFX_EntryBell")]
        [TestCase(SoundCue.CookFinished, "SFX_CookReady")]
        [TestCase(SoundCue.Served, "SFX_ServeDish")]
        [TestCase(SoundCue.GoldEarned, "SFX_EarnCoins")]
        [TestCase(SoundCue.ReportStamped, "SFX_ReportStamp")]
        [TestCase(SoundCue.ButtonPressed, "SFX_Click")]
        public void EachCueResolvesItsAssignedClip(SoundCue cue, string expectedClip)
        {
            var clip = catalog.ClipOf(cue, out float volume);
            AssertClip(clip, expectedClip);
            Assert.That(volume, Is.GreaterThan(0f).And.LessThanOrEqualTo(1f));
        }

        [TestCase(DayPhase.MorningReport, "BGM_ReturnReport")]
        [TestCase(DayPhase.Preparation, "BGM_Preparation")]
        [TestCase(DayPhase.Service, "BGM_Service")]
        [TestCase(DayPhase.Closing, "BGM_Close")]
        public void EachDayPhaseResolvesItsAssignedMusic(DayPhase phase, string expectedClip)
        {
            var track = catalog.TrackForPhase(phase);
            Assert.That(track, Is.Not.Null.And.Not.Empty);
            AssertClip(catalog.TrackClip(track), expectedClip);
        }

        [Test]
        public void TitleSelectsItsMusicAndTheGameScenesAndDemoEndingKeepTheCurrentTrack()
        {
            Assert.That(catalog.TrackForScene("Title"), Is.EqualTo("Title"));
            AssertClip(catalog.TrackClip("Title"), "BGM_Title");
            foreach (var scene in new[] { "Loading", "Basement", "Restaurant", "BasementUI" })
                Assert.That(catalog.TrackForScene(scene), Is.Null, scene);
            Assert.That(catalog.TrackForPhase(DayPhase.DemoEnding), Is.Null);
        }

        private static void AssertClip(AudioClip clip, string expectedName)
        {
            Assert.That(clip, Is.Not.Null, expectedName);
            Assert.That(clip.name, Is.EqualTo(expectedName));
            Assert.That(clip.samples, Is.GreaterThan(0), expectedName);
        }
    }
}
