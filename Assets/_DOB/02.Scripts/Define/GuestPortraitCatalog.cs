// =====================================================================
// GuestPortraitCatalog — 응대 화면에 쓰는 손님 초상 그림 목록
// 역할   : 손님 이름별 기본 초상과 컨디션 레이어(개인 취약점 축 · 지침)를 묶어 둔다. 고르는 규칙은 없다.
//          컨디션 레이어는 기본 초상과 같은 크기의 투명 그림이라 기본 초상 위 같은 자리에 겹쳐 쓴다.
// 호출자 : FirstGuestDialogue가 Resources에서 이름(ResourceName)으로 읽어 초상을 고른다.
//          GuestManager가 방문을 만들 때 PortraitIdOf로 초상 id를 방문에 싣는다 (김언호 2026-11-29, 이슈 #64 11번).
//          이름이 같은 항목의 portraitId를 돌려주고, 없으면 null이라 주문표·보고가 얼굴 칸을 숨긴다.
// 상태   : 없음 (인스펙터에서 넣은 그림 목록만 가진다)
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
        }

        /// <summary>손님 한 명의 초상 묶음.</summary>
        [Serializable]
        public struct Entry
        {
            /// <summary>표시 이름과 같은 손님 이름 (예: 하루).</summary>
            public string guestName;
            /// <summary>주문표·귀환 보고가 쓰는 초상 id (그림 T_UI_Portrait_{id}, 예: Haru). 비어 있으면 얼굴 칸을 숨긴다.</summary>
            public string portraitId;
            /// <summary>항상 맨 아래에 보이는 기본 초상.</summary>
            public Sprite basePortrait;
            public ConditionLayer[] conditions;
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();

        public Entry[] Entries => entries;

        /// <summary>이름이 같은 손님의 초상 id. 목록에 없거나 비어 있으면 null.</summary>
        public string PortraitIdOf(string guestName)
        {
            foreach (var entry in entries)
                if (entry.guestName == guestName && !string.IsNullOrEmpty(entry.portraitId))
                    return entry.portraitId;
            return null;
        }
    }
}
