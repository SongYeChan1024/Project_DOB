// expedition-loot-by-grade · floor-loot-data: 귀환 보상 기준의 읽기 기본값, 검증 오류, 실제 에셋 값(기획 제안 #81 표).
using DOB.Define;
using NUnit.Framework;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

namespace DOB.Tests
{
    public sealed class ExpeditionRewardsTests
    {
        private const string AssetPath = "Assets/_DOB/08.Data/SO_ExpeditionRewards.asset";
        // 1층과 2층, 대성공·성공 줄이 있는 올바른 기준. 테스트마다 한 칸씩 망가뜨린다.
        private const string ValidJson =
            "{\"giftAffinityMin\":9," +
            "\"grades\":[{\"grade\":0,\"materials\":3,\"rareMin\":2,\"rareMax\":3},{\"grade\":1,\"materials\":2,\"rareMin\":0,\"rareMax\":1}]," +
            "\"floors\":[{\"floor\":1,\"materials\":[\"숲버섯\",\"들풀\"],\"rareMaterial\":\"숲 송로\"}," +
            "{\"floor\":2,\"materials\":[\"물이끼\"],\"rareMaterial\":\"반딧불 이끼\"}]}";

        /// <summary>JSON 값을 넣은 기준을 만든다. 쓰고 나면 DestroyImmediate로 지운다.</summary>
        internal static ExpeditionRewards FromJson(string json)
        {
            var rewards = ScriptableObject.CreateInstance<ExpeditionRewards>();
            JsonUtility.FromJsonOverwrite(json, rewards);
            return rewards;
        }

        private static string ValidateJson(string json)
        {
            var rewards = FromJson(json);
            try { return rewards.Validate(); }
            finally { Object.DestroyImmediate(rewards); }
        }

        [Test]
        public void AValidTableHasNoErrorAndMissingRowsReadAsNothing()
        {
            var rewards = FromJson(ValidJson);
            try
            {
                Assert.That(rewards.Validate(), Is.Null);
                var failure = rewards.AmountsOf(ExpeditionGrade.Failure);
                Assert.That((failure.materials, failure.rareMin, failure.rareMax), Is.EqualTo((0, 0, 0)), "줄이 없는 등급은 0");
                Assert.That(rewards.Materials(9), Is.Empty, "등록되지 않은 층의 일반 재료");
                Assert.That(rewards.RareMaterial(9), Is.Null, "등록되지 않은 층의 희귀 재료");
                Assert.That(rewards.Materials(2), Is.EqualTo(new[] { "물이끼" }));
            }
            finally { Object.DestroyImmediate(rewards); }
        }

        [TestCase("\"floor\":2,", "\"floor\":1,", "두 번")]
        [TestCase("\"grade\":1,", "\"grade\":0,", "두 번")]
        [TestCase("[\"물이끼\"]", "[\"\"]", "빈 재료")]
        [TestCase("\"materials\":2,", "\"materials\":-1,", "0 이상")]
        [TestCase("\"rareMin\":0,", "\"rareMin\":-1,", "0 이상")]
        [TestCase("\"rareMin\":2,\"rareMax\":3", "\"rareMin\":3,\"rareMax\":2", "최소가 최대")]
        [TestCase("[\"물이끼\"]", "[\"들풀\"]", "겹칩니다")]
        [TestCase("\"반딧불 이끼\"", "\"물이끼\"", "겹칩니다")]
        [TestCase("\"숲 송로\"", "\"숲버섯\"", "겹칩니다")]
        public void EachBrokenRowIsReported(string from, string to, string message)
        {
            string broken = ValidJson.Replace(from, to);
            Assert.That(broken, Is.Not.EqualTo(ValidJson), from);
            Assert.That(ValidateJson(broken), Does.Contain(message));
        }

#if UNITY_EDITOR
        [Test]
        public void TheProjectAssetMatchesTheProposalTables()
        {
            var rewards = AssetDatabase.LoadAssetAtPath<ExpeditionRewards>(AssetPath);
            Assert.That(rewards, Is.Not.Null);
            Assert.That(rewards.Validate(), Is.Null);
            Assert.That(rewards.GiftAffinityMin, Is.EqualTo(9));

            // floor-loot-data 명세의 다섯 층 표(#81). 이름은 글자·띄어쓰기까지 같아야 한다.
            var floors = new (int floor, string[] materials, string rare)[]
            {
                (1, new[] { "슬라임 젤리", "숲버섯", "들풀", "숲 당근" }, "숲 송로"),
                (2, new[] { "물이끼", "박쥐 날개", "푸른곰팡이" }, "반딧불 이끼"),
                (3, new[] { "용암 고추", "불도마뱀 꼬리" }, "화산 소금"),
                (4, new[] { "서리 베리", "얼음 가재", "달빛 서리꽃" }, "서리 수정"),
                (5, new[] { "심연 먹물" }, "심연 진주"),
            };
            foreach (var (floor, materials, rare) in floors)
            {
                Assert.That(rewards.Materials(floor), Is.EqualTo(materials), floor + "층 일반 재료");
                Assert.That(rewards.RareMaterial(floor), Is.EqualTo(rare), floor + "층 희귀 재료");
            }
            Assert.That(rewards.Materials(6), Is.Empty);

            // 등급별 수량 표: 대성공 3 · 2~3, 성공 2 · 0~1, 간신히 돌아옴·부상 0.
            var expected = new (ExpeditionGrade grade, int materials, int min, int max)[]
            {
                (ExpeditionGrade.GreatSuccess, 3, 2, 3),
                (ExpeditionGrade.Success, 2, 0, 1),
                (ExpeditionGrade.Failure, 0, 0, 0),
                (ExpeditionGrade.GreatFailure, 0, 0, 0),
            };
            foreach (var (grade, materials, min, max) in expected)
            {
                var amounts = rewards.AmountsOf(grade);
                Assert.That((amounts.materials, amounts.rareMin, amounts.rareMax), Is.EqualTo((materials, min, max)), grade.ToString());
            }
        }
#endif
    }
}
