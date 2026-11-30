// =====================================================================
// GuestBodyCatalog — 손님 종족·직업별 3D 외형 프리팹 표 (08.Data/SO_GuestBodyCatalog)
// 역할   : 줄마다 종족 이름·직업 이름·외형 프리팹을 묶는다. 고르는 규칙은 같은 이름 찾기 하나뿐이다.
//          첫날 손님 외형을 쓰는 조합(인간 마법사 등)도 코드 분기가 아니라 표의 줄이다.
// 호출자 : GuestManager가 손님을 입장시킬 때 방문 원고의 종족·직업으로 Find를 부른다(인스펙터 연결).
// 상태   : 없음 (인스펙터에서 넣은 줄만 가진다)
// 의사코드: Find(종족, 직업) — 둘 중 하나라도 비었으면 null.
//           줄을 위에서부터 보며 종족·직업이 모두 같고 프리팹이 비어 있지 않은 첫 줄의 프리팹을 돌려준다. 없으면 null.
// 비고   : Define은 Manager를 참조할 수 없어 프리팹 칸은 GameObject다. 이동 컴포넌트(GuestAgent)는 생성하는 쪽이 붙인다.
// =====================================================================
using System;
using UnityEngine;

namespace DOB.Define
{
    [CreateAssetMenu(menuName = "DOB/손님 외형 표", fileName = "SO_GuestBodyCatalog")]
    public sealed class GuestBodyCatalog : ScriptableObject
    {
        /// <summary>종족·직업 한 조합의 외형.</summary>
        [Serializable]
        public struct Entry
        {
            /// <summary>손님 후보(SO_GuestArrivalPool)의 종족 이름과 같은 글자 (예: 엘프).</summary>
            public string race;
            /// <summary>손님 후보의 직업 이름과 같은 글자 (예: 광부).</summary>
            public string job;
            /// <summary>입장할 때 생성할 외형 프리팹(03.Prefabs/Characters/PF_Guest_*).</summary>
            public GameObject prefab;
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();

        public Entry[] Entries => entries;

        /// <summary>종족·직업이 모두 같은 줄의 외형 프리팹. 이름이 비었거나 표에 없으면 null.</summary>
        public GameObject Find(string race, string job)
        {
            if (string.IsNullOrEmpty(race) || string.IsNullOrEmpty(job))
                return null;
            foreach (var entry in entries)
                if (entry.race == race && entry.job == job && entry.prefab)
                    return entry.prefab;
            return null;
        }
    }
}
