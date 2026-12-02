#if UNITY_EDITOR
// guest-look-catalog 명세: 손님 외형의 유일한 출처인 외형 목록(Resources/SO_GuestPortraitCatalog)의 찾기 규칙과,
// 손님 후보(SO_GuestArrivalPool)가 뽑을 수 있는 모든 조합에 모델이 있는지 확인한다.
// 종족·직업별 외형 표(SO_GuestBodyCatalog)를 지우며 옮겨 온 테스트라 기대 프리팹은 그 표와 같다.
using DOB.Define;
using NUnit.Framework;
using UnityEngine;

namespace DOB.Tests
{
    public sealed class GuestPortraitCatalogTests
    {
        private static GuestPortraitCatalog Catalog()
        {
            var catalog = Resources.Load<GuestPortraitCatalog>(GuestPortraitCatalog.ResourceName);
            Assert.That(catalog, Is.Not.Null, GuestPortraitCatalog.ResourceName);
            return catalog;
        }

        // 이름 없이 종족·직업으로 찾은 줄의 모델. 찾지 못하면 null.
        private static GameObject ModelOf(GuestPortraitCatalog catalog, string race, string job) =>
            catalog.Find(null, race, job, out var entry) ? entry.model : null;

        [Test]
        public void FindReturnsThePrefabOfTheSameRaceAndJobOnly()
        {
            var catalog = Catalog();
            Assert.That(ModelOf(catalog, "엘프", "광부").name, Is.EqualTo("PF_Guest_Elf_Miner"));
            // 첫날 손님 외형을 쓰는 세 조합도 목록의 줄이다 (PR #78 이기혁 지정).
            Assert.That(ModelOf(catalog, "인간", "마법사").name, Is.EqualTo("PF_Guest_Tutorial01"));
            Assert.That(ModelOf(catalog, "하플링", "사제").name, Is.EqualTo("PF_Guest_Tutorial02"));
            Assert.That(ModelOf(catalog, "인간", "전사").name, Is.EqualTo("PF_Guest_Tutorial03"));
            Assert.That(ModelOf(catalog, "인간", "요리사"), Is.Null, "목록에 없는 조합");
            Assert.That(ModelOf(catalog, "광부", "엘프"), Is.Null, "종족·직업 자리가 바뀐 이름");
            Assert.That(ModelOf(catalog, "", "광부"), Is.Null);
            Assert.That(ModelOf(catalog, "엘프", null), Is.Null);
        }

        // 이름 후보에 하루·보리·솔이 있고 종족·직업은 따로 뽑힌다. 이름이 같아도 종족·직업이 다르면 고정 손님 외형을 쓰지 않는다.
        [Test]
        public void AFixedGuestNameWithAnotherRaceAndJobGetsThatRaceAndJobsLook()
        {
            var portraits = Catalog();
            Assert.That(portraits.PortraitIdOf("하루"), Is.EqualTo("Haru"), "이름만 넘기면 이름으로");
            Assert.That(portraits.PortraitIdOf("하루", "인간", "마법사"), Is.EqualTo("Haru"));
            Assert.That(portraits.PortraitIdOf("다온", "인간", "마법사"), Is.EqualTo("Haru"), "무작위 인간 마법사는 같은 외형");
            Assert.That(portraits.PortraitIdOf("하루", "엘프", "광부"), Is.EqualTo(portraits.PortraitIdOf("다온", "엘프", "광부")));
            Assert.That(portraits.PortraitIdOf("하루", "엘프", "광부"), Is.Not.EqualTo("Haru"));
        }

        // 옛 표의 「줄 수 30」 검사를 대신한다. 모델이 빈 줄이 생기면 그 조합 손님이 기본 외형으로 나오므로 여기서 막는다.
        [Test]
        public void EveryRaceAndJobTheArrivalPoolCanDrawHasAPrefab()
        {
            var catalog = Catalog();
            var pool = Resources.Load<GuestArrivalPool>(GuestArrivalPool.ResourceName);
            Assert.That(pool.Races.Count * pool.Jobs.Count, Is.EqualTo(30), "전제: 종족 5 × 직업 6");
            foreach (var race in pool.Races)
                foreach (var job in pool.Jobs)
                    Assert.That(ModelOf(catalog, race, job), Is.Not.Null, $"{race} {job} 외형");
        }
    }
}
#endif
