// =====================================================================
// FloorEventDraw — 그날의 이변(층 하나 · 위험 축 하나)을 정한다 (순수 C#, 상태 없음, 기획 4-3 「오늘의 이변」)
// 호출자 : GuestManager(PrepareDay에서 하루에 한 번. 열린 층 수는 그날 아침 시작 때의 값)
// 의사코드:
//   Pick(일차, 열린 층 수, 층 기준, 대사 규칙, 그날 시드)
//     — 층 기준·대사 규칙이 없으면 예외.
//     — 그 일차에 쓸 수 있는 이변 원인(조건이 이변이고 일차 ≥ 첫 적용일)이 없으면 없음. 첫 적용일은 원인 데이터가 정한다.
//     — 층 기준에 층이 없으면 없음(기준 데이터 검증에서 먼저 걸러진다).
//     — 난수 = new Random(그날 시드 XOR 고정 문자열의 FNV-1a 해시).
//     — 0 ≤ r < 1을 뽑아 r ≥ 이변 확률이면 없음. 확률 0이면 항상 없음, 1이면 항상 있음.
//     — 층 = 1 ~ 열린 층 수(1 ~ 층 기준의 층 수로 맞춤)에서 균등.
//     — 후보 축 = 그 층의 위험 축 중 쓸 수 있는 이변 원인이 있는 축. 없으면 없음. 있으면 균등으로 하나.
//     — 그 축 이변 원인(같은 축이 여럿이면 데이터 순서의 첫째)의 소식 문장으로 FloorEvent를 만든다.
// 💡 확률 60%(SO_FloorProgress), 층 균등, 그 층이 원래 가진 축 중 균등은 김언호 가안·사용자 결정이며 송예찬 확인 전이다.
// GuestManager의 공용 난수를 쓰지 않는 이유: 소비 순서가 바뀌면 방문 ID가 밀려 영업 중 저장 복원이 깨진다(FloorDraw와 같은 이유).
// 그날 시드와 열린 층 수만으로 정해지므로 같은 일차 시작 저장을 다시 열면 같은 이변이 나온다. 그래서 이변은 저장하지 않는다.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Linq;
using DOB.Define;

namespace DOB.Systems
{
    /// <summary>그날의 이변을 정한다. 같은 입력이면 같은 결과다.</summary>
    public static class FloorEventDraw
    {
        // 그날 시드에 섞을 고정 문자열. 바꾸면 같은 저장의 이변이 달라진다.
        private const string SeedSalt = "floor-event";

        /// <summary>그날의 이변. 생기지 않는 날이면 null.</summary>
        /// <param name="day">일차(1부터).</param>
        /// <param name="openFloors">그날 아침 시작 때 열려 있던 층 수. 1 ~ 층 기준의 층 수로 맞춘다.</param>
        /// <param name="floors">층 이름·위험 축과 이변 확률(SO_FloorProgress).</param>
        /// <param name="dialogue">이변 원인의 축·첫 적용일·소식 문장(SO_GuestDialogueRules).</param>
        /// <param name="daySeed">그 일차의 난수 시드.</param>
        public static FloorEvent Pick(int day, int openFloors, FloorProgressRules floors, GuestDialogueRules dialogue, int daySeed)
        {
            if (!floors) throw new ArgumentNullException(nameof(floors));
            if (!dialogue) throw new ArgumentNullException(nameof(dialogue));
            var causes = dialogue.Causes.Where(c => c != null && c.condition == DialogueCondition.Event && day >= c.firstDay).ToList();
            if (causes.Count == 0 || floors.FloorCount == 0)
                return null;
            var random = new Random(daySeed ^ TasteDraw.Seed(SeedSalt));
            if (random.NextDouble() >= floors.EventChance)
                return null;
            int floor = random.Next(Math.Clamp(openFloors, 1, floors.FloorCount)) + 1;
            List<string> axes = floors.AxesOf(floor).Where(axis => causes.Any(c => c.axis == axis)).ToList();
            if (axes.Count == 0)
                return null;
            string chosen = axes[random.Next(axes.Count)];
            var cause = causes.First(c => c.axis == chosen);
            return new FloorEvent(floor, chosen, cause.news ?? string.Empty, cause.causeId);
        }
    }
}
