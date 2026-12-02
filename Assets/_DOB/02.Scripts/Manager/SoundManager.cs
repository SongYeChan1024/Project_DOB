// SoundManager — BGM·효과음 재생, 음량, 씬 전환 시 BGM 중복 방지를 총괄한다 (sound-playback 명세).
// 호출자: GameManager(하루 단계와 성공 결과), UIManager(버튼 입력), Unity(타이틀 등 씬 진입).
// 호출  : SoundCatalog(클립·단계별 곡·씬별 곡·일시 정지 비율), GameSettings(BGM·효과음 음량).
// 상태  : 하나뿐인 인스턴스, BGM·효과음 AudioSource 하나씩, 지금 곡 id.
// 의사코드:
//   생성 — 첫 씬의 게임 흐름이 시작되기 전에 만들고, 씬이 바뀌어도 같은 인스턴스를 유지한다.
//   Play(신호) — 인스턴스가 없으면 무시. 있으면 Played로 알리고, 클립이 있을 때만 효과음 음원에서 한 번 낸다.
//   씬 진입·하루 단계 변경 — 해당 씬 또는 단계에 지정한 곡만 요청한다. 매핑이 없는 보조 씬·단계는 현재 곡을 이어 간다.
//   PlayBgm(곡) — 지금 곡과 같으면 처음부터 다시 틀지 않는다. 클립이 없으면 BGM을 멈추고 곡 id만 바꾼다.
//   귀환 도장 — 들리는 도장을 찍을 때마다 BGM을 낮추고 유지 종료 시각을 갱신한다. 다른 효과음은 그대로 재생한다.
//   매 프레임 — BGM 음량 = 설정 BGM 음량 × 일시 정지 비율 × 도장 비율. 도장 비율은 일시 정지 중에도 실시간으로 복귀한다.
using System;
using DOB.Define;
using DOB.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DOB.Manager
{
    public sealed class SoundManager : MonoBehaviour
    {
        private static SoundManager instance;
        private AudioSource bgm;
        private AudioSource sfx;
        private SoundCatalog catalog;
        private double stampHoldUntil = double.NegativeInfinity;

        /// <summary>효과음을 요청할 때마다 알린다(클립이 없어도). 테스트가 재생 횟수를 센다.</summary>
        public static event Action<SoundCue> Played;
        /// <summary>지금 곡 id. 인스턴스가 없거나 곡이 없으면 null.</summary>
        public static string CurrentTrack { get; private set; }
        /// <summary>지금 BGM 음원의 음량. 인스턴스가 없으면 0.</summary>
        public static float BgmVolume => instance ? instance.bgm.volume : 0f;
        /// <summary>지금 효과음 음원의 음량. 인스턴스가 없으면 0.</summary>
        public static float SfxVolume => instance ? instance.sfx.volume : 0f;
        /// <summary>살아 있는 BGM 음원 수(중복 방지 확인용).</summary>
        public static int BgmSourceCount => instance ? 1 : 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void CreateOnce()
        {
            if (!instance)
                new GameObject(nameof(SoundManager)).AddComponent<SoundManager>();
        }

        /// <summary>성공 결과의 효과음. 인스턴스가 없으면 아무것도 하지 않는다.</summary>
        public static void Play(SoundCue cue)
        {
            if (!instance)
                return;
            Played?.Invoke(cue);
            float volume = 0f;
            var clip = instance.catalog ? instance.catalog.ClipOf(cue, out volume) : null;
            if (!clip)
                return;
            if (cue == SoundCue.ReportStamped)
                instance.DuckBgmForStamp(volume);
            instance.sfx.PlayOneShot(clip, volume);
        }

        /// <summary>하루 단계에 지정된 곡을 고른다. 별도 곡을 지정하지 않은 단계는 현재 곡을 이어 간다.</summary>
        public static void PlayPhaseBgm(DayPhase phase)
        {
            if (!instance || !instance.catalog)
                return;

            string track = instance.catalog.TrackForPhase(phase);
            if (track != null)
                PlayBgm(track);
        }

        /// <summary>곡을 튼다. 지금 곡과 같으면 이어서 튼다.</summary>
        public static void PlayBgm(string trackId)
        {
            if (!instance || trackId == CurrentTrack)
                return;
            CurrentTrack = trackId;
            var clip = instance.catalog ? instance.catalog.TrackClip(trackId) : null;
            instance.bgm.clip = clip;
            if (clip) instance.bgm.Play();
            else instance.bgm.Stop();
        }

        private void Awake()
        {
            if (instance && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
            DontDestroyOnLoad(gameObject);
            catalog = SoundCatalog.Load();
            if (catalog && catalog.Validate() is string error)
                Debug.LogWarning("[DOB] 사운드 목록을 확인하세요. " + error, catalog);
            bgm = gameObject.AddComponent<AudioSource>();
            bgm.loop = true;
            bgm.playOnAwake = false;
            sfx = gameObject.AddComponent<AudioSource>();
            sfx.playOnAwake = false;
            SceneManager.sceneLoaded += OnSceneLoaded;
            var activeScene = SceneManager.GetActiveScene();
            if (activeScene.isLoaded)
                OnSceneLoaded(activeScene, LoadSceneMode.Single);
            Update();
        }

        private void OnDestroy()
        {
            if (instance != this)
                return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            instance = null;
            CurrentTrack = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            string track = catalog ? catalog.TrackForScene(scene.name) : null;
            if (track != null)
                PlayBgm(track);
        }

        private void Update()
        {
            ApplyBgmVolume();
            sfx.volume = GameSettings.GetVolume(GameSettings.Volume.Sfx);
        }

        private void DuckBgmForStamp(float cueVolume)
        {
            // 음량 설정과 도장 입력이 같은 프레임에 들어와도 실제 재생에 쓰일 값을 확인한다.
            sfx.volume = GameSettings.GetVolume(GameSettings.Volume.Sfx);
            if (cueVolume <= 0f || sfx.volume <= 0f || AudioListener.volume <= 0f ||
                sfx.mute || !sfx.isActiveAndEnabled || AudioListener.pause)
                return;

            stampHoldUntil = Time.unscaledTimeAsDouble + catalog.StampHoldSeconds;
            ApplyBgmVolume();
        }

        private void ApplyBgmVolume()
        {
            float pause = Time.timeScale <= 0f && catalog ? catalog.PauseBgmScale : 1f;
            bgm.volume = GameSettings.GetVolume(GameSettings.Volume.Bgm) * pause * StampBgmScale();
        }

        private float StampBgmScale()
        {
            if (!catalog)
                return 1f;
            double elapsed = Time.unscaledTimeAsDouble - stampHoldUntil;
            if (elapsed < 0d)
                return catalog.StampBgmScale;
            if (elapsed >= catalog.StampReleaseSeconds)
                return 1f;
            return Mathf.SmoothStep(catalog.StampBgmScale, 1f, (float)(elapsed / catalog.StampReleaseSeconds));
        }
    }
}
