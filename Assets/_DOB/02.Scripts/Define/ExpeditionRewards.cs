// 귀환 보상 기준값. SettlementManager가 하루를 열 때 Validate로 확인하고, 마감 정산 때 VisitResultLog.WithGifts에 그대로 넘긴다.
// 던전 재료: 성공·대성공이면 다녀온 층의 일반 재료를 등급별 개수만큼 받는다. 누적 호감·영구 거절과 무관하다(기획 제안 #81).
// 희귀 재료: 정산 뒤 누적 개인 호감이 기준 이상이고 영구 거절이 아니면 그 층의 희귀 재료를 등급별 범위 안의 개수만큼 더 받는다.
// 기준 9는 확정값(2026-11-25 사용자 정정)이다. 등급별 수량(성공 2 · 0~1, 대성공 3 · 2~3, 간신히 돌아옴·부상 0)은 #81 시험안이며 송예찬 확정 전이다.
// 💡 뽑기 방식(중복 허용 무작위·범위 안 균등)과 영구 거절 손님의 던전 재료 지급은 김언호 가안이다.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DOB.Define
{
    /// <summary>한 층에서 나오는 던전 재료 목록.</summary>
    [Serializable]
    public struct FloorLoot
    {
        /// <summary>층 번호. 1부터.</summary>
        public int floor;
        /// <summary>그 층의 일반 재료(던전 재료) 이름. 희귀 재료는 넣지 않는다.</summary>
        public string[] materials;
        /// <summary>그 층의 희귀 재료 이름. 없으면 비워 둔다.</summary>
        public string rareMaterial;
    }

    /// <summary>한 탐험 등급에서 받는 재료 개수. 줄이 없는 등급은 모두 0이다.</summary>
    [Serializable]
    public struct GradeLoot
    {
        /// <summary>탐험 등급.</summary>
        public ExpeditionGrade grade;
        /// <summary>다녀온 층의 일반 재료에서 뽑는 던전 재료 개수(개, 0 이상).</summary>
        public int materials;
        /// <summary>자격이 있는 손님이 받는 희귀 재료 개수의 최소(개, 0 이상, 포함).</summary>
        public int rareMin;
        /// <summary>자격이 있는 손님이 받는 희귀 재료 개수의 최대(개, 최소 이상, 포함).</summary>
        public int rareMax;
    }

    /// <summary>희귀 재료 자격 호감, 등급별 수량, 층별 재료 목록.</summary>
    [CreateAssetMenu(menuName = "DOB/귀환 보상 기준", fileName = "SO_ExpeditionRewards")]
    public sealed class ExpeditionRewards : ScriptableObject
    {
        /// <summary>희귀 재료 자격이 생기는 누적 개인 호감(점, 이상).</summary>
        [SerializeField, Min(0)] private int giftAffinityMin = 9;
        /// <summary>등급별 던전 재료 개수와 희귀 재료 개수 범위. 등급마다 한 줄.</summary>
        [SerializeField] private GradeLoot[] grades = Array.Empty<GradeLoot>();
        /// <summary>층별 일반 재료와 희귀 재료. 층마다 한 줄.</summary>
        [SerializeField] private FloorLoot[] floors = Array.Empty<FloorLoot>();

        /// <summary>희귀 재료 자격이 생기는 누적 개인 호감(점, 이상).</summary>
        public int GiftAffinityMin => giftAffinityMin;

        /// <summary>그 등급의 수량. 줄이 없는 등급은 모두 0.</summary>
        public GradeLoot AmountsOf(ExpeditionGrade grade)
        {
            foreach (var entry in grades)
                if (entry.grade == grade)
                    return entry;
            return new GradeLoot { grade = grade };
        }

        /// <summary>층의 일반 재료 이름. 등록되지 않은 층은 빈 목록.</summary>
        public IReadOnlyList<string> Materials(int floor)
        {
            foreach (var entry in floors)
                if (entry.floor == floor)
                    return entry.materials ?? Array.Empty<string>();
            return Array.Empty<string>();
        }

        /// <summary>층의 희귀 재료 이름. 등록되지 않았으면 null.</summary>
        public string RareMaterial(int floor)
        {
            foreach (var entry in floors)
                if (entry.floor == floor)
                    return entry.rareMaterial;
            return null;
        }

        /// <summary>기준값의 첫 문제를 설명하는 문장. 문제가 없으면 null.</summary>
        public string Validate()
        {
            var seenGrades = new HashSet<ExpeditionGrade>();
            foreach (var entry in grades)
            {
                if (!seenGrades.Add(entry.grade)) return $"등급 {entry.grade} 줄이 두 번 있습니다.";
                if (entry.materials < 0 || entry.rareMin < 0 || entry.rareMax < 0) return $"등급 {entry.grade}의 개수는 0 이상이어야 합니다.";
                if (entry.rareMin > entry.rareMax) return $"등급 {entry.grade}의 희귀 재료 최소가 최대보다 큽니다.";
            }

            var seenFloors = new HashSet<int>();
            // 재료 이름 → 처음 나온 층. 두 층·일반과 희귀 양쪽에 같은 이름이 있으면 보고 화면과 재고에서 구분할 수 없다.
            var names = new Dictionary<string, int>();
            foreach (var entry in floors)
            {
                if (!seenFloors.Add(entry.floor)) return $"{entry.floor}층 줄이 두 번 있습니다.";
                foreach (string material in entry.materials ?? Array.Empty<string>())
                {
                    if (string.IsNullOrEmpty(material)) return $"{entry.floor}층에 빈 재료 이름이 있습니다.";
                    if (names.TryGetValue(material, out int floor)) return $"재료 「{material}」이 {floor}층과 {entry.floor}층에 겹칩니다.";
                    names.Add(material, entry.floor);
                }
                if (string.IsNullOrEmpty(entry.rareMaterial))
                    continue;
                if (names.TryGetValue(entry.rareMaterial, out int other)) return $"희귀 재료 「{entry.rareMaterial}」이 {other}층 재료와 겹칩니다.";
                names.Add(entry.rareMaterial, entry.floor);
            }
            return null;
        }
    }
}
