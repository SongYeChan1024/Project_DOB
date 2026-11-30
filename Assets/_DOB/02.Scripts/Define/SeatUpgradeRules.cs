// =====================================================================
// SeatUpgradeRules — 좌석 늘리기 가격과 자리 소품 표 (08.Data/Resources/SO_SeatUpgrades)
// 호출자 : EconomyManager(불러오기·검증), SeatUpgrades(가진 좌석 수 범위·다음 좌석 가격·소품 가격·자리 효과)
// 의사코드: 값은 인스펙터에서만 정한다.
//   좌석   — 시작 좌석 수, 다음 좌석마다의 가격 목록. 목록 길이가 더 살 수 있는 좌석 수이고, 최대 좌석 수 = 시작 + 목록 길이.
//            좌석은 1번부터 정해진 순서로 열린다(플레이어가 자리를 고르지 않는다).
//   소품   — 줄마다 id(식당 외형 EffectProp_{id}와 같은 이름)·붙는 자리(1부터)·효과 이름·가격. 한 자리에 소품 하나.
//   TryGetProp(id) — id로 소품 한 줄을 찾는다. 없으면 false.
//   Validate — 시작 좌석 1 이상, 좌석 가격 1 이상, 소품 id가 비거나 겹치지 않음, 자리가 겹치지 않고 1 ~ 최대 좌석 수 안,
//              효과 이름이 RiskAxes.AxisOfEffect로 위험 축을 찾을 수 있음, 소품 가격 1 이상. 첫 오류를 돌려준다.
// 💡 소품 가격·시작 소유 없음은 백엔드 가안(송예찬 확인 전). 좌석 가격은 기획 4-9, 자리-소품 짝은 아트 배치와 기획 4-5를 옮긴 것이다.
// =====================================================================
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DOB.Define
{
    /// <summary>자리에 고정된 효과 소품 한 줄.</summary>
    [Serializable]
    public struct SeatPropEntry
    {
        /// <summary>저장·요청에 쓰는 영문 id. 식당 외형 EffectProp_{id}의 이름과 같다.</summary>
        public string id;
        /// <summary>소품이 붙는 자리 번호(1부터).</summary>
        public int seat;
        /// <summary>그 자리에 앉은 손님이 받는 효과 이름(해독·내열·방한·야광·활력·감각).</summary>
        public string effect;
        /// <summary>가격(금화).</summary>
        public int price;
    }

    /// <summary>시작 좌석 수, 다음 좌석 가격, 자리 소품 표.</summary>
    [CreateAssetMenu(menuName = "DOB/좌석·소품 기준", fileName = ResourceName)]
    public sealed class SeatUpgradeRules : ScriptableObject
    {
        public const string ResourceName = "SO_SeatUpgrades";

        /// <summary>새 게임의 좌석 수(개).</summary>
        [SerializeField, Min(1)] private int startSeats = 1;
        /// <summary>시작 다음 좌석부터 하나씩 살 때의 가격(금화). 길이가 더 살 수 있는 좌석 수.</summary>
        [SerializeField] private int[] seatPrices = Array.Empty<int>();
        [SerializeField] private SeatPropEntry[] props = Array.Empty<SeatPropEntry>();

        public int StartSeats => startSeats;
        /// <summary>가질 수 있는 최대 좌석 수 = 시작 + 살 수 있는 좌석 수.</summary>
        public int MaxSeats => startSeats + (seatPrices?.Length ?? 0);
        public IReadOnlyList<int> SeatPrices => seatPrices ?? Array.Empty<int>();
        public IReadOnlyList<SeatPropEntry> Props => props ?? Array.Empty<SeatPropEntry>();

        /// <summary>Resources의 좌석·소품 기준. 없으면 null.</summary>
        public static SeatUpgradeRules Load() => Resources.Load<SeatUpgradeRules>(ResourceName);

        /// <summary>id의 소품 한 줄. 없으면 false.</summary>
        public bool TryGetProp(string id, out SeatPropEntry entry)
        {
            foreach (var prop in Props)
                if (prop.id == id)
                {
                    entry = prop;
                    return true;
                }
            entry = default;
            return false;
        }

        /// <summary>기준값 오류. 문제가 없으면 null.</summary>
        public string Validate()
        {
            if (startSeats < 1) return "시작 좌석 수는 1 이상이어야 합니다.";
            foreach (int price in SeatPrices)
                if (price < 1) return "좌석 가격은 1 이상이어야 합니다.";
            var ids = new HashSet<string>();
            var seats = new HashSet<int>();
            foreach (var prop in Props)
            {
                if (string.IsNullOrWhiteSpace(prop.id) || !ids.Add(prop.id)) return "소품 id가 비었거나 겹칩니다.";
                if (prop.seat < 1 || prop.seat > MaxSeats) return $"{prop.id}의 자리 {prop.seat}가 1 ~ {MaxSeats} 밖입니다.";
                if (!seats.Add(prop.seat)) return $"{prop.seat}번 자리에 소품이 둘 이상입니다.";
                if (RiskAxes.AxisOfEffect(prop.effect) == null) return $"{prop.id}의 효과 {prop.effect}를 알 수 없습니다.";
                if (prop.price < 1) return $"{prop.id}의 가격은 1 이상이어야 합니다.";
            }
            return null;
        }
    }
}
