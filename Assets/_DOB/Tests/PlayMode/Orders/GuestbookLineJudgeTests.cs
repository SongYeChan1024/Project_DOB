// GuestbookLineJudgeTests — 손님 입맛과 접시 맛으로 방명록 한 줄을 고르는 규칙 (#105 입맛별 방명록 대사표)
// 의사코드: 실제 대사표(SO_GuestbookLines)로 기획 표 「고소하고 달콤한 맛을 좋아하는 손님의 네 가지 반응」을 그대로 기대값으로 적고 비교한다.
//   - 둘 다 맞음 / 고소만 / 달콤만 / 둘 다 빠짐
//   - 입맛 기준(SO_TasteRules)의 맛 표현 13종이 모두 대사표에 있고 빈 문장이 없다.
//   - 표에 없는 입맛 · 입맛 없음이면 null (호출자가 기존 맛 소감을 쓴다).
using System.Collections.Generic;
using System.Linq;
using DOB.Define;
using DOB.Systems;
using NUnit.Framework;
using UnityEngine;

namespace DOB.Tests
{
    public sealed class GuestbookLineJudgeTests
    {
        private static readonly string[] SavoryAndSweet = { "고소", "달콤" };

        private static string Line(params string[] dish) =>
            GuestbookLineJudge.Line(GuestbookLines.Load(), SavoryAndSweet, new HashSet<string>(dish));

        [Test]
        public void TheFourReactionsOfASavoryAndSweetGuestMatchThePlanningTable()
        {
            Assert.That(Line("고소", "달콤", "담백"), Is.EqualTo("씹을수록 구수해서 좋았어. 끝에 살짝 단맛이 남는 게 좋더라."), "둘 다");
            Assert.That(Line("고소", "담백"), Is.EqualTo("씹을수록 구수해서 좋았어. 단맛까지 살짝 돌면 딱 내 취향이야."), "고소만");
            Assert.That(Line("달콤", "시원"), Is.EqualTo("끝에 살짝 단맛이 남는 게 좋더라. 구수한 맛까지 났으면 더 좋았을 거야."), "달콤만");
            Assert.That(Line("담백"), Is.EqualTo("난 오늘 건 별로였어. 씹을수록 구수한 게 좋아."), "없음");
        }

        [Test]
        public void EveryTasteHasThreeLinesAndUnknownTastesFallBack()
        {
            var lines = GuestbookLines.Load();
            Assert.That(lines, Is.Not.Null, "Resources/SO_GuestbookLines");
            Assert.That(lines.Validate(), Is.Null);
            var flavors = Resources.Load<TasteRules>(TasteRules.ResourceName).Flavors;
            Assert.That(flavors.Where(f => lines.Find(f) == null), Is.Empty, "입맛 후보마다 방명록 문장");
            Assert.That(GuestbookLineJudge.Line(lines, new[] { "없는 맛" }, new HashSet<string>()), Is.Null);
            Assert.That(GuestbookLineJudge.Line(lines, new string[0], new HashSet<string> { "고소" }), Is.Null);
        }
    }
}
