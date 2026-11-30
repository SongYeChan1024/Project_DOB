// =====================================================================
// SeatUpgrades — 가진 좌석 수와 가진 자리 소품 (순수 C#)
// 호출자 : EconomyManager(하루를 열 때 저장값으로 만들고, 구매 대금이 성공한 뒤에만 AddSeat·AddProp, 화면용 읽기)
//          FirstGuestKitchen(EconomyManager를 거쳐 EffectAt — 탐험 판정의 자리 효과)
// 호출   : SeatUpgradeRules(시작·최대 좌석 수, 좌석 가격, 소품 표)
// 상태   : 가진 좌석 수, 가진 소품 id(산 순서)
// 의사코드:
//   생성(기준, 저장 좌석 수, 저장 소품) — 좌석 수가 없으면 시작 좌석 수. 시작 ~ 최대 밖이면 범위 안으로 맞춘다.
//                소품은 기준표에 있는 id만 한 번씩 남기고 모르는 id는 버린다.
//   NextSeatPrice — 최대 미만이면 가격 목록[가진 수 − 시작], 다 가졌으면 null.
//   PropPrice(id) — 기준표에 있고, 아직 없고, 💡 그 자리를 이미 가졌을 때만 가격. 아니면 null(팔지 않음).
//   AddSeat·AddProp — 대금이 나간 뒤에만 부른다. 살 수 없는 상태면 아무것도 바꾸지 않고 false.
//   EffectAt(자리 인덱스, 0부터) — 열린 자리이고 그 자리 소품을 가졌으면 효과 이름, 아니면 null. 자리 하나에 효과 하나다.
//   Offers — 화면이 읽을 소품 목록(id·자리·효과·가격·소유·지금 살 수 있는지). 기준표 순서.
// 💡 "소품은 그 자리를 가진 뒤에만 산다"는 백엔드 가안이다(송예찬 확인 전). PropPrice의 한 줄 조건이다.
// =====================================================================
using System;
using System.Collections.Generic;
using DOB.Define;

namespace DOB.Systems
{
    /// <summary>화면이 읽는 소품 한 줄.</summary>
    public readonly struct SeatPropOffer
    {
        /// <summary>소품 id(외형 EffectProp_{id}의 이름).</summary>
        public readonly string Id;
        /// <summary>붙는 자리 번호(1부터).</summary>
        public readonly int Seat;
        /// <summary>효과 이름.</summary>
        public readonly string Effect;
        /// <summary>가격(금화).</summary>
        public readonly int Price;
        /// <summary>이미 가졌는지.</summary>
        public readonly bool Owned;
        /// <summary>지금 팔 수 있는 상태인지(안 가졌고 그 자리를 가짐). 금화·준비 단계는 보지 않는다.</summary>
        public readonly bool ForSale;

        public SeatPropOffer(string id, int seat, string effect, int price, bool owned, bool forSale)
        {
            Id = id;
            Seat = seat;
            Effect = effect;
            Price = price;
            Owned = owned;
            ForSale = forSale;
        }
    }

    /// <summary>가진 좌석 수와 가진 자리 소품. 대금은 EconomyManager가 먼저 처리한다.</summary>
    public sealed class SeatUpgrades
    {
        private readonly SeatUpgradeRules rules;
        private readonly List<string> owned = new List<string>();

        /// <summary>가진 좌석 수(시작 ~ 최대).</summary>
        public int OwnedSeats { get; private set; }
        /// <summary>가질 수 있는 최대 좌석 수.</summary>
        public int MaxSeats => rules.MaxSeats;
        /// <summary>가진 소품 id(산 순서).</summary>
        public IReadOnlyList<string> OwnedProps => owned;

        /// <param name="savedSeats">저장의 가진 좌석 수. 없으면 시작 좌석 수.</param>
        /// <param name="savedProps">저장의 가진 소품 id. 기준표에 없는 id는 버린다.</param>
        public SeatUpgrades(SeatUpgradeRules rules, int? savedSeats, IEnumerable<string> savedProps)
        {
            this.rules = rules ? rules : throw new ArgumentNullException(nameof(rules));
            OwnedSeats = Math.Max(rules.StartSeats, Math.Min(rules.MaxSeats, savedSeats ?? rules.StartSeats));
            if (savedProps != null)
                foreach (string id in savedProps)
                    if (rules.TryGetProp(id, out _) && !owned.Contains(id))
                        owned.Add(id);
        }

        /// <summary>다음 좌석 가격(금화). 다 가졌으면 null.</summary>
        public int? NextSeatPrice => OwnedSeats < rules.MaxSeats ? rules.SeatPrices[OwnedSeats - rules.StartSeats] : (int?)null;

        /// <summary>그 소품의 가격(금화). 모르거나 이미 가졌거나 자리를 아직 가지지 않았으면 null.</summary>
        public int? PropPrice(string id) =>
            rules.TryGetProp(id, out var prop) && !owned.Contains(id) && prop.seat <= OwnedSeats ? prop.price : (int?)null;

        /// <summary>좌석 하나를 더한다. 다 가졌으면 false.</summary>
        public bool AddSeat()
        {
            if (NextSeatPrice == null)
                return false;
            OwnedSeats++;
            return true;
        }

        /// <summary>소품을 더한다. 지금 팔 수 없는 소품이면 false.</summary>
        public bool AddProp(string id)
        {
            if (PropPrice(id) == null)
                return false;
            owned.Add(id);
            return true;
        }

        /// <summary>그 자리(0부터)에 앉은 손님이 받는 효과 이름. 열린 자리가 아니거나 소품이 없으면 null.</summary>
        public string EffectAt(int seatIndex)
        {
            if (seatIndex < 0 || seatIndex >= OwnedSeats)
                return null;
            foreach (var prop in rules.Props)
                if (prop.seat == seatIndex + 1 && owned.Contains(prop.id))
                    return prop.effect;
            return null;
        }

        /// <summary>화면용 소품 목록(기준표 순서).</summary>
        public IReadOnlyList<SeatPropOffer> Offers
        {
            get
            {
                var list = new List<SeatPropOffer>();
                foreach (var prop in rules.Props)
                    list.Add(new SeatPropOffer(prop.id, prop.seat, prop.effect, prop.price, owned.Contains(prop.id), PropPrice(prop.id) != null));
                return list;
            }
        }
    }
}
