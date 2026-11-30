// SeatUpgradeTests — 좌석·자리 소품 기준(SO_SeatUpgrades)의 검증과 가진 좌석·소품 상태(SeatUpgrades)를 확인한다 (seat-upgrades·seat-effects 명세).
// 의사코드: 잘못된 기준은 JSON으로 덮어쓴 임시 에셋으로 하나씩 만들어 Validate가 오류를 내는지 본다.
//           상태 테스트는 실제 에셋(시작 3석, 30·70·100금, 💡 소품 40금)으로 가격·구매 가능 여부·보정·자리 효과를 본다.
using System.Linq;
using DOB.Define;
using DOB.Systems;
using NUnit.Framework;
using UnityEngine;

namespace DOB.Tests
{
    public sealed class SeatUpgradeTests
    {
        private SeatUpgradeRules made;

        [TearDown]
        public void TearDown()
        {
            if (made) Object.DestroyImmediate(made);
        }

        private static SeatUpgradeRules Asset() => SeatUpgradeRules.Load();

        private SeatUpgradeRules Make(string props, string prices = "[30,70,100]", int start = 3)
        {
            made = ScriptableObject.CreateInstance<SeatUpgradeRules>();
            JsonUtility.FromJsonOverwrite($"{{\"startSeats\":{start},\"seatPrices\":{prices},\"props\":[{props}]}}", made);
            return made;
        }

        private static string Prop(string id, int seat, string effect = "해독", int price = 40) =>
            $"{{\"id\":\"{id}\",\"seat\":{seat},\"effect\":\"{effect}\",\"price\":{price}}}";

        [Test]
        public void TheSeatAssetIsValidAndPairsEachSeatWithItsPlacedProp()
        {
            var rules = Asset();
            Assert.That(rules, Is.Not.Null, "Resources/SO_SeatUpgrades");
            Assert.That(rules.Validate(), Is.Null);
            Assert.That((rules.StartSeats, rules.MaxSeats), Is.EqualTo((3, 6)));
            Assert.That(rules.SeatPrices, Is.EqualTo(new[] { 30, 70, 100 }));
            // 식당 외형 EffectProp_{id}(Restaurant.unity, 2026-11-30 확인)와 기획 4-5 효과.
            Assert.That(rules.Props.Select(p => (p.id, p.seat, p.effect)), Is.EqualTo(new[]
            {
                ("Curtain", 1, "내열"), ("HerbPot", 2, "해독"), ("GlowLamp", 3, "야광"),
                ("Stove", 4, "방한"), ("Sofa", 5, "활력"), ("Booth", 6, "감각")
            }));
            Assert.That(rules.Props.All(p => p.price == 40), Is.True, "💡 소품 40금");
        }

        [Test]
        public void ValidateRejectsDuplicateSeatsUnknownEffectsBadPricesAndSeatsOutOfRange()
        {
            Assert.That(Make(Prop("A", 1) + "," + Prop("B", 2)).Validate(), Is.Null, "정상");
            Assert.That(Make(Prop("A", 1) + "," + Prop("B", 1)).Validate(), Is.Not.Null, "한 자리에 소품 둘");
            Assert.That(Make(Prop("A", 1) + "," + Prop("A", 2)).Validate(), Is.Not.Null, "id 중복");
            Assert.That(Make(Prop("A", 1, "날기")).Validate(), Is.Not.Null, "모르는 효과");
            Assert.That(Make(Prop("A", 1, price: 0)).Validate(), Is.Not.Null, "소품 가격 0");
            Assert.That(Make(Prop("A", 1), "[30,0]").Validate(), Is.Not.Null, "좌석 가격 0");
            Assert.That(Make(Prop("A", 7)).Validate(), Is.Not.Null, "최대 좌석(6) 밖");
            Assert.That(Make(Prop("A", 0)).Validate(), Is.Not.Null, "자리 0");
            Assert.That(Make(Prop("A", 1), start: 0).Validate(), Is.Not.Null, "시작 좌석 0");
        }

        [Test]
        public void SeatsOpenInOrderAndPropsSellOnlyForOwnedSeatsOnce()
        {
            var seats = new SeatUpgrades(Asset(), null, null);
            Assert.That((seats.OwnedSeats, seats.MaxSeats, seats.NextSeatPrice), Is.EqualTo((3, 6, (int?)30)));
            Assert.That(seats.PropPrice("HerbPot"), Is.EqualTo(40), "시작 자리의 소품");
            Assert.That(seats.PropPrice("Stove"), Is.Null, "💡 아직 없는 4번 자리의 소품");
            Assert.That(seats.PropPrice("Ghost"), Is.Null, "기준표에 없는 소품");

            Assert.That(seats.AddSeat() && seats.OwnedSeats == 4 && seats.NextSeatPrice == 70, Is.True);
            Assert.That(seats.PropPrice("Stove"), Is.EqualTo(40), "자리를 사면 그 소품을 판다");
            Assert.That(seats.AddProp("Stove"), Is.True);
            Assert.That(seats.PropPrice("Stove"), Is.Null, "가진 소품");
            Assert.That(seats.AddProp("Stove"), Is.False);
            Assert.That(seats.OwnedProps, Is.EqualTo(new[] { "Stove" }));

            Assert.That(seats.AddSeat() && seats.AddSeat(), Is.True);
            Assert.That((seats.OwnedSeats, seats.NextSeatPrice), Is.EqualTo((6, (int?)null)));
            Assert.That(seats.AddSeat(), Is.False, "6석에서 더 사지 못한다");
            Assert.That(seats.OwnedSeats, Is.EqualTo(6));
        }

        [Test]
        public void SavedValuesAreClampedAndUnknownPropsDropped()
        {
            Assert.That(new SeatUpgrades(Asset(), 99, null).OwnedSeats, Is.EqualTo(6), "최대 위");
            Assert.That(new SeatUpgrades(Asset(), 1, null).OwnedSeats, Is.EqualTo(3), "시작 아래");
            var seats = new SeatUpgrades(Asset(), 4, new[] { "Ghost", "Curtain", "Curtain", null, "Stove" });
            Assert.That(seats.OwnedProps, Is.EqualTo(new[] { "Curtain", "Stove" }), "모르는 id·중복은 버린다");
        }

        [Test]
        public void AnOwnedPropGivesItsEffectOnlyToItsOpenSeat()
        {
            var seats = new SeatUpgrades(Asset(), 3, new[] { "HerbPot", "Stove" });
            Assert.That(seats.EffectAt(1), Is.EqualTo("해독"), "2번 자리 약초 화분");
            Assert.That(seats.EffectAt(0), Is.Null, "소품을 사지 않은 1번 자리");
            Assert.That(seats.EffectAt(3), Is.Null, "가진 소품이어도 열리지 않은 4번 자리");
            Assert.That(seats.EffectAt(-1), Is.Null, "자리 없음");
            var offers = seats.Offers;
            Assert.That(offers.Select(o => o.Id), Is.EqualTo(new[] { "Curtain", "HerbPot", "GlowLamp", "Stove", "Sofa", "Booth" }));
            var herb = offers[1];
            Assert.That((herb.Seat, herb.Effect, herb.Price, herb.Owned, herb.ForSale), Is.EqualTo((2, "해독", 40, true, false)));
            var curtain = offers[0];
            Assert.That((curtain.Owned, curtain.ForSale), Is.EqualTo((false, true)));
            Assert.That(offers[4].ForSale, Is.False, "5번 자리를 아직 가지지 않음");
        }
    }
}
