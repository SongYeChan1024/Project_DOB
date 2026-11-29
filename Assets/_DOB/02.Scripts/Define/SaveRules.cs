// =====================================================================
// SaveRules — 저장 슬롯 기준값 (08.Data/Resources/SO_Save)
// 호출자 : FirstServiceSaveStore(수동 슬롯 수), BasementPauseMenu(저장·불러오기 목록 — 저장소를 거쳐 읽음)
// 의사코드: 값은 인스펙터에서만 정한다.
//   ManualSlotCount — 자동 슬롯 1개와 별도로 둘 수동 슬롯 수. 1번은 기존 manual.json이다.
//   Validate        — 슬롯 수가 범위(1~MaxManualSlots) 안인지 검사해 오류 문구를 돌려준다.
// 수동 슬롯은 3개로 정했다 (2026-11-29 김언호, 이슈 #64 6번 「수동 저장 슬롯 여러 개」).
// =====================================================================
using UnityEngine;

namespace DOB.Define
{
    [CreateAssetMenu(menuName = "DOB/저장 기준", fileName = ResourceName)]
    public sealed class SaveRules : ScriptableObject
    {
        public const string ResourceName = "SO_Save";
        /// <summary>파일 이름(manual2 …)과 목록 크기를 감당할 수 있는 상한.</summary>
        public const int MaxManualSlots = 9;

        /// <summary>수동 저장 슬롯 수(개, 1 ~ MaxManualSlots).</summary>
        [SerializeField, Range(1, MaxManualSlots)] private int manualSlotCount = 3;

        public int ManualSlotCount => manualSlotCount;

        public static SaveRules Load() => Resources.Load<SaveRules>(ResourceName);

        /// <summary>문제가 없으면 null, 있으면 첫 오류 문구.</summary>
        public string Validate() =>
            manualSlotCount < 1 || manualSlotCount > MaxManualSlots ? $"수동 저장 슬롯 수는 1~{MaxManualSlots}개여야 합니다." : null;
    }
}
