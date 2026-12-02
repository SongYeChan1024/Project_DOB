#if UNITY_EDITOR
// 의사코드: 타이틀에서 귀환 보고를 열어 실제 도장 착지와 소리의 프레임을 비교한다.
//   복원·재열기·착지 전 숨김/넘김/정산 열기·남은 보고 일괄 확정은 무음이고, 마지막 결재란에는 한 번 울린다.
//   도장을 재생한 직후와 회복 뒤의 BGM 음량을 읽고, 효과음·전체 음량이 0일 때도 같은 경로를 확인한다.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using DOB.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        [UnityTest]
        public IEnumerator ReportStampSoundsFollowVisibleLandingsAndTheFinalSeal()
        {
            var reports = Enumerable.Range(1, 5).Select(i => new VisitResult("guest-" + i, "visit-" + i, "손님" + i,
                1, "구운 빵", true, new int[6], ExpeditionGrade.Success, new[] { "들풀" })).ToArray();
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 59, Garlic(1), null, reports);
            yield return LoadTitle();

            var sounds = new List<int>();
            var landings = new List<int>();
            StampPressView stamp = null;
            Image finalSeal = null;
            bool finalSealHadLanded = false;
            bool SealIsDown() => finalSeal && finalSeal.gameObject.activeInHierarchy &&
                finalSeal.rectTransform.localScale == Vector3.one && finalSeal.color == Color.white;
            void RecordLanding() => landings.Add(Time.frameCount);
            void RecordSound(SoundCue cue)
            {
                if (cue != SoundCue.ReportStamped) return;
                sounds.Add(Time.frameCount);
                if (finalSeal) finalSealHadLanded = SealIsDown();
            }
            void WatchReport(Scene scene, LoadSceneMode mode)
            {
                if (scene.name != BasementComposition.UiScene) return;
                stamp = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<StampPressView>(true)).FirstOrDefault();
                if (stamp) stamp.Pressed += RecordLanding;
            }

            SceneManager.sceneLoaded += WatchReport;
            SoundManager.Played += RecordSound;
            try
            {
                yield return Click("ContinueButton");
                yield return Until(() => ReadyDay(2), "귀환 보고");
                Assert.That(stamp, Is.Not.Null);
                yield return Until(() => landings.Count > 0, "첫 손님 도장 착지");
                Assert.That(sounds, Has.Count.EqualTo(1));
                CollectionAssert.AreEqual(landings, sounds, "첫 확정음은 도장이 닿는 프레임에 울린다");

                BasementComposition.Current.Game.SaveManual();
                yield return Click("NextButton");
                Assert.That(Object.FindAnyObjectByType<SettlementManager>().IsReportConfirmed("visit-2"), Is.True);
                Object.FindAnyObjectByType<ReturnReportView>().Hide();
                yield return WaitForReportAnimations();
                Assert.That(sounds, Has.Count.EqualTo(1), "도장 착지 전에 화면을 닫으면 울리지 않는다");

                yield return LoadTitle();
                yield return Click("ContinueButton");
                yield return Until(() => ReadyDay(2), "이미 첫 보고를 받은 아침 저장 복원");
                var settlement = Object.FindAnyObjectByType<SettlementManager>();
                Assert.That(settlement.IsReportConfirmed("visit-1"), Is.True);
                yield return WaitForReportAnimations();
                Assert.That(sounds, Has.Count.EqualTo(1), "복원 및 첫 장 다시 그리기는 조용하다");

                landings.Clear();
                yield return Click("NextButton");
                yield return Until(() => landings.Count > 0, "둘째 손님 도장 착지");
                Assert.That(settlement.IsReportConfirmed("visit-2"), Is.True);
                Assert.That(sounds, Has.Count.EqualTo(2));
                Assert.That(sounds[1], Is.EqualTo(landings[0]), "둘째 손님도 종이를 넘긴 뒤 착지할 때 울린다");
                yield return Click("PrevButton");
                yield return WaitForReportAnimations();
                Assert.That(sounds, Has.Count.EqualTo(2), "이미 확인한 손님을 다시 펼쳐도 소리는 되풀이하지 않는다");

                yield return Click("NextButton"); // 이미 본 둘째 장
                yield return Click("NextButton"); // 셋째 장을 처음 펼치고 곧바로 되돌아간다
                Assert.That(settlement.IsReportConfirmed("visit-3"), Is.True);
                yield return Click("PrevButton");
                yield return WaitForReportAnimations();
                Assert.That(sounds, Has.Count.EqualTo(2), "넘겨 버린 셋째 장의 도장은 다음 장에서 울리지 않는다");

                yield return Click("NextButton"); // 이미 본 셋째 장
                yield return Click("NextButton"); // 넷째 장 도장이 닿기 전에 최종 정산으로 가린다
                Assert.That(settlement.IsReportConfirmed("visit-4"), Is.True);
                Assert.That(settlement.IsReportConfirmed("visit-5"), Is.False);
                yield return Click("OpenSettlement");
                Assert.That(settlement.IsReportConfirmed("visit-5"), Is.True, "안 펼친 다섯째 보고는 일괄 확정된다");
                yield return WaitForReportAnimations();
                Assert.That(sounds, Has.Count.EqualTo(2), "정산 창 뒤의 도장과 일괄 확정한 보고는 모두 무음");
                var sign = FindActiveButton("ConfirmMorningReport");
                finalSeal = sign.transform.Find("Seal").GetComponent<Image>();
                Assert.That(finalSeal, Is.Not.Null);
                int soundsAtClick = -1;
                sign.onClick.AddListener(() => soundsAtClick = sounds.Count);
                yield return Click("ConfirmMorningReport");
                Assert.That(soundsAtClick, Is.EqualTo(2), "결재란을 눌렀을 때는 도장이 아직 공중에 있다");
                yield return Until(SealIsDown, "최종 결재 도장이 1배 크기·불투명 상태로 착지");
                Assert.That(sounds, Has.Count.EqualTo(3), "종이를 흔들기 시작할 때 이미 도장음이 한 번 울렸다");
                Assert.That(finalSealHadLanded, Is.True, "보이는 도장 자국이 1배 크기에 닿아야 소리가 난다");
                yield return Until(() => !sign.gameObject.activeInHierarchy, "결재 도장을 찍고 정산 창이 닫힘");
                Assert.That(BasementComposition.Current.Game.Phase, Is.EqualTo(DayPhase.Preparation));
                Assert.That(sounds, Has.Count.EqualTo(3), "최종 결재에서 한 번만 울린다");
            }
            finally
            {
                SceneManager.sceneLoaded -= WatchReport;
                SoundManager.Played -= RecordSound;
                if (stamp) stamp.Pressed -= RecordLanding;
            }
        }

        // 페이지 넘김과 도장 착지의 지연음까지 관찰한다. UI처럼 느린 프레임 한 번으로 연출 전체를 건너뛰지 않는다.
        private static IEnumerator WaitForReportAnimations()
        {
            for (float elapsed = 0f; elapsed < 1f; elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f))
                yield return null;
        }

        [UnityTest]
        public IEnumerator ReportStampDucksAndRestoresBgmOnlyWhenAudible()
        {
            yield return LoadTitle();
            const float baseline = 0.7f;
            var keys = new[]
            {
                (kind: GameSettings.Volume.Master, key: "DOB.Basement.MasterVolume"),
                (kind: GameSettings.Volume.Bgm, key: "DOB.Settings.BgmVolume"),
                (kind: GameSettings.Volume.Sfx, key: "DOB.Settings.SfxVolume")
            };
            var saved = keys.Select(k => (k.kind, k.key, existed: PlayerPrefs.HasKey(k.key), value: GameSettings.GetVolume(k.kind))).ToArray();
            float listenerVolume = AudioListener.volume;
            bool listenerPaused = AudioListener.pause;
            try
            {
                AudioListener.pause = false;
                GameSettings.SetVolume(GameSettings.Volume.Master, 1f);
                GameSettings.SetVolume(GameSettings.Volume.Bgm, baseline);
                GameSettings.SetVolume(GameSettings.Volume.Sfx, 1f);
                yield return Until(() => Mathf.Approximately(SoundManager.BgmVolume, baseline), "설정한 BGM 음량");

                SoundManager.Play(SoundCue.ReportStamped);
                Assert.That(SoundManager.BgmVolume, Is.InRange(0.0001f, baseline - 0.0001f), "도장이 들리는 순간 배경음이 낮아진다");
                var catalog = SoundCatalog.Load();
                double deadline = Time.unscaledTimeAsDouble + catalog.StampHoldSeconds + catalog.StampReleaseSeconds + 0.2f;
                while (Time.unscaledTimeAsDouble < deadline && !Mathf.Approximately(SoundManager.BgmVolume, baseline))
                    yield return null;
                Assert.That(SoundManager.BgmVolume, Is.EqualTo(baseline).Within(1e-4f), "설정한 유지·복귀 시간이 지나면 배경음이 돌아온다");

                foreach (var muted in new[] { GameSettings.Volume.Sfx, GameSettings.Volume.Master })
                {
                    GameSettings.SetVolume(muted, 0f);
                    SoundManager.Play(SoundCue.ReportStamped);
                    Assert.That(SoundManager.BgmVolume, Is.EqualTo(baseline).Within(1e-4f), muted + " 음소거 직후");
                    yield return null;
                    Assert.That(SoundManager.BgmVolume, Is.EqualTo(baseline).Within(1e-4f), muted + " 음소거 다음 프레임");
                    GameSettings.SetVolume(muted, 1f);
                }
            }
            finally
            {
                foreach (var setting in saved)
                {
                    GameSettings.SetVolume(setting.kind, setting.value);
                    if (!setting.existed) PlayerPrefs.DeleteKey(setting.key);
                }
                PlayerPrefs.Save();
                AudioListener.volume = listenerVolume;
                AudioListener.pause = listenerPaused;
            }
        }
    }
}
#endif
