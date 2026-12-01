#if UNITY_EDITOR
// guest-appearance 명세: 종족·직업 → 외형 프리팹 표(08.Data/SO_GuestBodyCatalog)의 찾기 규칙과,
// 손님 후보(SO_GuestArrivalPool)가 뽑을 수 있는 모든 조합이 표에 있는지 확인한다.
using DOB.Define;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DOB.Tests
{
    public sealed class GuestBodyCatalogTests
    {
        private const string CatalogPath = "Assets/_DOB/08.Data/SO_GuestBodyCatalog.asset";

        private static GuestBodyCatalog Catalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<GuestBodyCatalog>(CatalogPath);
            Assert.That(catalog, Is.Not.Null, CatalogPath);
            return catalog;
        }

        [Test]
        public void FindReturnsThePrefabOfTheSameRaceAndJobOnly()
        {
            var catalog = Catalog();
            Assert.That(catalog.Find("엘프", "광부").name, Is.EqualTo("PF_Guest_Elf_Miner"));
            // 첫날 손님 외형을 쓰는 세 조합도 표의 줄이다 (PR #78 이기혁 지정).
            Assert.That(catalog.Find("인간", "마법사").name, Is.EqualTo("PF_Guest_Tutorial01"));
            Assert.That(catalog.Find("하플링", "사제").name, Is.EqualTo("PF_Guest_Tutorial02"));
            Assert.That(catalog.Find("인간", "전사").name, Is.EqualTo("PF_Guest_Tutorial03"));
            Assert.That(catalog.Find("인간", "요리사"), Is.Null, "표에 없는 조합");
            Assert.That(catalog.Find("광부", "엘프"), Is.Null, "종족·직업 자리가 바뀐 이름");
            Assert.That(catalog.Find("", "광부"), Is.Null);
            Assert.That(catalog.Find("엘프", null), Is.Null);
            Assert.That(catalog.Entries.Length, Is.EqualTo(30));
        }

        // 이름 후보에 하루·보리·솔이 있고 종족·직업은 따로 뽑힌다. 이름이 같아도 종족·직업이 다르면 고정 손님 외형을 쓰지 않는다.
        [Test]
        public void AFixedGuestNameWithAnotherRaceAndJobGetsThatRaceAndJobsLook()
        {
            var portraits = Resources.Load<GuestPortraitCatalog>(GuestPortraitCatalog.ResourceName);
            Assert.That(portraits.PortraitIdOf("하루"), Is.EqualTo("Haru"), "이름만 넘기면 이름으로");
            Assert.That(portraits.PortraitIdOf("하루", "인간", "마법사"), Is.EqualTo("Haru"));
            Assert.That(portraits.PortraitIdOf("다온", "인간", "마법사"), Is.EqualTo("Haru"), "무작위 인간 마법사는 같은 외형");
            Assert.That(portraits.PortraitIdOf("하루", "엘프", "광부"), Is.EqualTo(portraits.PortraitIdOf("다온", "엘프", "광부")));
            Assert.That(portraits.PortraitIdOf("하루", "엘프", "광부"), Is.Not.EqualTo("Haru"));
        }

        [Test]
        public void EveryRaceAndJobTheArrivalPoolCanDrawHasAPrefab()
        {
            var catalog = Catalog();
            var pool = Resources.Load<GuestArrivalPool>(GuestArrivalPool.ResourceName);
            Assert.That(pool.Races.Count * pool.Jobs.Count, Is.EqualTo(30), "전제: 종족 5 × 직업 6");
            foreach (var race in pool.Races)
                foreach (var job in pool.Jobs)
                    Assert.That(catalog.Find(race, job), Is.Not.Null, $"{race} {job} 외형");
        }
    }
}
#endif
