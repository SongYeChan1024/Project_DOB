using System;
using System.Collections.Generic;
using System.Linq;
using DOB.Define;

namespace DOB.Systems
{
    /// <summary>실제 식당에 입장할 연습 손님과 그 방문을 함께 뽑는다. 명부·화면·주방은 같은 신원을 쓴다.</summary>
    public static class TutorialGuestRoster
    {
        public const int Count = 3;

        public static List<(GuestRecord Guest, GuestDialogueVisit Visit)> Draw(GuestArrivalPool pool, GuestDialogueRules rules,
            KitchenRules kitchen, MarketRules market, Random random, TasteRules tastes, Func<string, string, string, string> portraitOf)
        {
            var result = new List<(GuestRecord, GuestDialogueVisit)>(Count);
            var names = new HashSet<string>();
            for (int i = 0; i < Count; i++)
            {
                // 대사·위험은 기존 첫날/1층 규칙을 쓴다. 같은 방문을 입장 시점에 다시 추첨하지 않는다.
                var guest = pool.DrawIdentity(DailyRoster.NewId(random), 1, random, names);
                names.Add(guest.Name);
                var input = new GuestVisitInput
                {
                    Day = 1, Floor = 1, GuestId = guest.GuestId, VisitId = DailyRoster.NewId(random),
                    GuestName = guest.Name, Race = guest.Race, Job = guest.Job, PersonalWeakness = guest.Weakness,
                    PortraitId = portraitOf?.Invoke(guest.Name, guest.Race, guest.Job)
                };
                var visit = i == 0 ? DrawGuidedVisit(pool, rules, input, random, kitchen, market, portraitOf)
                    : GuestDialogueGenerator.Generate(rules, input, random);
                if (guest.Race != visit.Race || guest.Job != visit.Job)
                    guest = new GuestRecord(guest.GuestId, guest.Name, visit.Race, visit.Job, guest.Weakness);
                result.Add((tastes ? TasteDraw.Fill(tastes, guest) : guest, visit));
            }
            return result;
        }

        private static GuestDialogueVisit DrawGuidedVisit(GuestArrivalPool pool, GuestDialogueRules rules, GuestVisitInput input,
            Random random, KitchenRules kitchen, MarketRules market, Func<string, string, string, string> portraitOf)
        {
            // 양념 한 칸. 무양념 또는 오늘 가진 양념 하나를 기본 레시피에 더한 실제 보호량을 구한다.
            var seasonings = new string[] { null }.Concat(market.Spices.Where(s => s.startStock > 0).Select(s => s.id)).ToArray();
            var dishes = (from recipe in kitchen.Recipes where recipe.startUnlocked
                from spice in seasonings
                select ExpeditionJudge.PerAxis(axis => RecipeJudge.Protection(recipe, market, spice, axis))).ToArray();
            var visit = GuestDialogueGenerator.Generate(rules, input, random);
            if (CanGuide(visit, dishes)) return visit;

            // 뽑힌 원고가 막히면 같은 이름에 다른 종족·직업을 하나씩 시험한다. 후보가 잘못돼도 끝없이 재추첨하지 않는다.
            var alternatives = from race in pool.Races from job in pool.Jobs
                select (race, job);
            foreach (var (race, job) in alternatives.OrderBy(_ => random.Next()).ToArray())
            {
                input.Race = race;
                input.Job = job;
                input.PortraitId = portraitOf?.Invoke(input.GuestName, race, job);
                visit = GuestDialogueGenerator.Generate(rules, input, random);
                if (CanGuide(visit, dishes)) return visit;
            }
            throw new InvalidOperationException("첫 손님의 대사 단서와 발견 위험을 충족할 수 있는 연습용 기본 요리 조합이 없습니다.");
        }

        private static bool CanGuide(GuestDialogueVisit visit, int[][] dishes)
        {
            if (!visit.Clues.Any(c => c.Channel == DialogueClueChannel.Dialogue)) return false;
            // 직업의 음수 보정을 관찰하지 않고 앉혀도 풀려야 한다. 같은 원인의 다른 표현은 한 번만 센다.
            var causes = visit.Clues.Where(c => c.Channel != DialogueClueChannel.News && c.Delta > 0)
                .GroupBy(c => c.CauseId).Select(g => g.First());
            var needs = ExpeditionJudge.PerAxis(axis => causes.Where(c => c.Axis == axis).Sum(c => c.Delta));
            return dishes.Any(dish => dish.Zip(needs, (protection, need) => protection >= need).All(covered => covered));
        }

    }
}
