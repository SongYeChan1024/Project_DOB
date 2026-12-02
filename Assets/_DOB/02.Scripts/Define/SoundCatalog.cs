// =====================================================================
// SoundCatalog — 효과음 신호 → 클립·음량 비율, 씬·하루 단계 → BGM 곡, 일시 정지·귀환 도장 BGM 설정 (08.Data/Resources/SO_SoundCatalog)
// 호출자 : SoundManager(효과음 재생, 씬 진입·하루 단계 변경 시 BGM 선택, 음량 계산)
// 의사코드: 효과음과 곡은 목록에서 찾는다. Title 씬이 열리면 Title 트랙을, 영업 중에는 현재 하루 단계의 트랙을 고른다.
//   ClipOf(cue)        — 그 신호의 클립과 음량 비율. 없으면 null.
//   TrackForScene(씬)  — 그 씬이 열릴 때 틀 곡 id. 표에 없는 씬이면 null(지금 곡 유지).
//   TrackForPhase(단계) — 해당 단계가 등록된 곡 id. 단계가 표에 없으면 null(지금 곡 유지).
//   Validate           — 빈 곡 id, 중복된 곡 id·단계·효과음 신호, 0~1 범위를 벗어난 음량을 알린다.
// 💡 일시 정지 중 BGM 비율 0.4, 대화 중 BGM 유지는 기획 미정(🔴) 항목에 정한 임의값이다(송예찬 확인 전).
// =====================================================================
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DOB.Define
{
    /// <summary>효과음 신호. ButtonPressed(누를 수 있는 버튼을 누름)만 입력 반응이고 나머지는 실제 성공 결과에만 울린다.</summary>
    public enum SoundCue { GuestEntered, CookFinished, Served, GoldEarned, ReportStamped, ButtonPressed }

    [Serializable]
    public struct CueClip
    {
        public SoundCue cue;
        public AudioClip clip;
        /// <summary>효과음 음량에 곱하는 비율(0~1).</summary>
        [Range(0f, 1f)] public float volume;
    }

    [Serializable]
    public struct BgmTrack
    {
        public string id;
        public AudioClip clip;
        /// <summary>이 곡을 트는 씬 이름. Additive로 함께 열리는 씬은 하나만 적는다.</summary>
        public string[] scenes;
        /// <summary>같은 씬 안에서 이 곡으로 전환할 하루 단계들.</summary>
        public DayPhase[] phases;
    }

    [CreateAssetMenu(menuName = "DOB/사운드 목록", fileName = ResourceName)]
    public sealed class SoundCatalog : ScriptableObject
    {
        public const string ResourceName = "SO_SoundCatalog";

        [SerializeField] private CueClip[] cues = Array.Empty<CueClip>();
        [SerializeField] private BgmTrack[] tracks = Array.Empty<BgmTrack>();
        /// <summary>ESC 일시 정지 중 BGM 음량에 곱하는 비율.</summary>
        [SerializeField, Range(0f, 1f)] private float pauseBgmScale = 0.4f;
        [Header("귀환 도장 재생 중 BGM")]
        [Tooltip("도장이 들리는 동안 BGM에 곱하는 비율. 1이면 원래 음량을 유지합니다.")]
        [SerializeField, Range(0f, 1f)] private float stampBgmScale = 0.56f;
        [Tooltip("마지막 도장을 찍은 뒤 낮춘 음량을 유지하는 시간(초).")]
        [SerializeField, Min(0f)] private float stampHoldSeconds = 0.14f;
        [Tooltip("유지 시간이 끝난 뒤 원래 음량으로 부드럽게 돌아오는 시간(초).")]
        [SerializeField, Min(0f)] private float stampReleaseSeconds = 0.24f;

        public float PauseBgmScale => pauseBgmScale;
        public float StampBgmScale => stampBgmScale;
        public float StampHoldSeconds => stampHoldSeconds;
        public float StampReleaseSeconds => stampReleaseSeconds;
        public IReadOnlyList<BgmTrack> Tracks => tracks;

        public static SoundCatalog Load() => Resources.Load<SoundCatalog>(ResourceName);

        /// <summary>그 신호의 클립. 없으면 null이고 volume은 0.</summary>
        public AudioClip ClipOf(SoundCue cue, out float volume)
        {
            foreach (var entry in cues)
                if (entry.cue == cue && entry.clip)
                {
                    volume = entry.volume;
                    return entry.clip;
                }
            volume = 0f;
            return null;
        }

        /// <summary>그 씬이 열릴 때 틀 곡 id. 없으면 null.</summary>
        public string TrackForScene(string sceneName)
        {
            foreach (var track in tracks)
                if (track.scenes != null && Array.IndexOf(track.scenes, sceneName) >= 0)
                    return track.id;
            return null;
        }

        /// <summary>단계에 배정된 곡 id. 배정 전인 단계는 null을 반환해 현재 곡을 유지한다.</summary>
        public string TrackForPhase(DayPhase phase)
        {
            foreach (var track in tracks)
                if (track.phases != null && Array.IndexOf(track.phases, phase) >= 0)
                    return track.id;
            return null;
        }

        /// <summary>곡 id의 클립. 없으면 null.</summary>
        public AudioClip TrackClip(string id)
        {
            foreach (var track in tracks)
                if (track.id == id)
                    return track.clip;
            return null;
        }

        /// <summary>기준값 오류. 문제가 없으면 null. 클립이 비어 있는 것은 오류가 아니다.</summary>
        public string Validate()
        {
            var ids = new HashSet<string>();
            var usedPhases = new HashSet<DayPhase>();
            foreach (var track in tracks)
            {
                if (string.IsNullOrWhiteSpace(track.id) || !ids.Add(track.id)) return "BGM 곡 id가 비었거나 겹칩니다.";
                if (track.phases == null) continue;
                foreach (var phase in track.phases)
                    if (!usedPhases.Add(phase)) return $"{phase} 단계의 BGM이 중복 지정되었습니다.";
            }

            var usedCues = new HashSet<SoundCue>();
            foreach (var entry in cues)
            {
                if (!usedCues.Add(entry.cue)) return $"{entry.cue} 효과음 신호가 중복 지정되었습니다.";
                if (entry.volume < 0f || entry.volume > 1f) return $"{entry.cue}의 음량 비율은 0~1이어야 합니다.";
            }
            if (pauseBgmScale < 0f || pauseBgmScale > 1f) return "일시 정지 BGM 비율은 0~1이어야 합니다.";
            if (stampBgmScale < 0f || stampBgmScale > 1f) return "도장 재생 중 BGM 비율은 0~1이어야 합니다.";
            return stampHoldSeconds < 0f || stampReleaseSeconds < 0f ? "도장 BGM 유지·복귀 시간은 0초 이상이어야 합니다." : null;
        }
    }
}
