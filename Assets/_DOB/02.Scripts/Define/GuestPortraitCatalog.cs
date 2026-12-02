// =====================================================================
// GuestPortraitCatalog — 손님 외형 목록 (응대 초상 · 컨디션 레이어 · 식당 3D 모델)
// 역할   : 외형 하나마다 기본 초상과 컨디션 레이어(개인 취약점 축 · 지침), 식당에 세울 3D 프리팹을 묶어 둔다.
//          컨디션 레이어는 기본 초상과 같은 크기의 투명 그림이라 기본 초상 위 같은 자리에 겹쳐 쓴다.
//          손님 외형(초상·3D 모델)의 유일한 출처다. 종족·직업별 외형 표는 따로 두지 않는다 (김언호 2026-12-02).
// 호출자 : FirstGuestDialogue가 Resources에서 이름(ResourceName)으로 읽어 초상을 고른다.
//          GuestManager가 방문을 만들 때 PortraitIdOf로 초상 id를 방문에 싣고 (김언호 2026-11-29, 이슈 #64 11번),
//          손님을 세울 때 Find로 3D 프리팹을 고른다(찾지 못하면 기본 템플릿). ServiceHudPresenter가 초상 id로 주문표 얼굴을 찾는다.
// 상태   : 없음 (인스펙터에서 넣은 목록만 가진다)
// 의사코드 (이기혁 2026-11-30, 무작위 손님 외형 연결):
//   Find(이름, 종족, 직업) — 1) 이름이 같은 항목(하루·보리·솔 같은 고정 손님)이 있으면 그 항목.
//                               (김언호 2026-12-02) 종족·직업을 함께 넘겼으면 그것도 같아야 한다. 이름 후보에 하루·보리·솔이 있고
//                               종족·직업은 따로 뽑혀, 무작위 「하루, 드워프 광부」가 인간 마법사 외형으로 나왔다. 이름만 넘기면 이름만 본다.
//                            2) 없으면 종족·직업이 둘 다 같은 항목. 이름이 정해진 항목도 후보다
//                               (무작위 인간 마법사는 하루와 같은 외형을 쓴다 — 3D 모델이 하나뿐이라서).
//                            3) 둘 다 없으면 찾지 못함. 화면은 그림 없이, 손님은 기본 템플릿으로 연다.
//   PortraitIdOf — Find로 고른 항목의 portraitId. 비어 있으면 null이라 주문표·보고가 얼굴 칸을 숨긴다.
//   EntryOfPortrait(id) — 저장된 초상 id로 항목을 다시 찾는다 (주문표·보고는 방문의 초상 id만 가진다).
// =====================================================================
using System;
using UnityEngine;

namespace DOB.Define
{
    [CreateAssetMenu(menuName = "DOB/손님 초상 목록", fileName = ResourceName)]
    public sealed class GuestPortraitCatalog : ScriptableObject
    {
        public const string ResourceName = "SO_GuestPortraitCatalog";
        /// <summary>지침 레이어의 상태 이름. 개인 취약점은 규칙 자산의 축 이름(독 · 열 · 냉기 · 어둠 · 함정)을 그대로 쓴다.</summary>
        public const string TiredCondition = "지침";

        /// <summary>상태 하나에 대응하는 컨디션 레이어.</summary>
        [Serializable]
        public struct ConditionLayer
        {
            /// <summary>개인 취약점 축 이름 또는 TiredCondition.</summary>
            public string condition;
            /// <summary>기본 초상과 같은 크기의 투명 레이어 그림.</summary>
            public Sprite sprite;
            [Tooltip("그림 좌상단 기준 클릭 영역 중심 (0~1)")]
            public Vector2 hitCenter;
            [Tooltip("그림 너비·높이에 대한 클릭 영역 크기 (0~1)")]
            public Vector2 hitSize;
        }

        /// <summary>외형 하나의 초상·모델 묶음.</summary>
        [Serializable]
        public struct Entry
        {
            /// <summary>고정 손님 이름 (예: 하루). 무작위 손님용 외형은 비워 둔다.</summary>
            public string guestName;
            /// <summary>손님 종족 (손님 후보 목록의 값, 예: 인간). 이름이 없을 때 직업과 함께 고르는 기준.</summary>
            public string race;
            /// <summary>손님 직업 (손님 후보 목록의 값, 예: 마법사).</summary>
            public string job;
            /// <summary>주문표·귀환 보고가 쓰는 초상 id (그림 T_UI_Portrait_{id}, 예: Haru, Elf_Miner). 비어 있으면 얼굴 칸을 숨긴다.</summary>
            public string portraitId;
            /// <summary>항상 맨 아래에 보이는 기본 초상.</summary>
            public Sprite basePortrait;
            [Tooltip("기본 초상 좌상단 기준 0~1 좌표. 종족 특징을 누르는 영역")]
            public Rect raceTarget;
            [Tooltip("반대쪽 귀 등 같은 단서의 두 번째 영역. 없으면 비운다.")]
            public Rect secondRaceTarget;
            [Tooltip("기본 초상 좌상단 기준 0~1 좌표. 직업 장비를 누르는 영역")]
            public Rect jobTarget;
            public ConditionLayer[] conditions;
            /// <summary>식당에 세울 손님 프리팹 (PF_Guest 배리언트). 비어 있으면 씬의 기본 손님 템플릿을 쓴다.</summary>
            public GameObject model;
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();

        public Entry[] Entries => entries;

        /// <summary>이름이 같은 항목(종족·직업을 넘겼으면 그것도 같아야 함), 없으면 종족·직업이 같은 항목을 찾는다.</summary>
        public bool Find(string guestName, string race, string job, out Entry found)
        {
            bool nameOnly = string.IsNullOrEmpty(race) || string.IsNullOrEmpty(job);
            if (!string.IsNullOrEmpty(guestName))
                foreach (var entry in entries)
                    if (entry.guestName == guestName && (nameOnly || entry.race == race && entry.job == job))
                    {
                        found = entry;
                        return true;
                    }
            if (!string.IsNullOrEmpty(race) && !string.IsNullOrEmpty(job))
                foreach (var entry in entries)
                    if (entry.race == race && entry.job == job)
                    {
                        found = entry;
                        return true;
                    }
            found = default;
            return false;
        }

        /// <summary>이름이 같은 손님의 초상 id. 목록에 없거나 비어 있으면 null.</summary>
        public string PortraitIdOf(string guestName) => PortraitIdOf(guestName, null, null);

        /// <summary>이름, 없으면 종족·직업으로 고른 외형의 초상 id. 찾지 못했거나 비어 있으면 null.</summary>
        public string PortraitIdOf(string guestName, string race, string job) =>
            Find(guestName, race, job, out var entry) && !string.IsNullOrEmpty(entry.portraitId) ? entry.portraitId : null;

        /// <summary>초상 id가 같은 항목을 찾는다.</summary>
        public bool EntryOfPortrait(string portraitId, out Entry found)
        {
            if (!string.IsNullOrEmpty(portraitId))
                foreach (var entry in entries)
                    if (entry.portraitId == portraitId)
                    {
                        found = entry;
                        return true;
                    }
            found = default;
            return false;
        }
    }
}
