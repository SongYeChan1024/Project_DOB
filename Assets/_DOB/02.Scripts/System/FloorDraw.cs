// =====================================================================
// FloorDraw — 손님 방문의 목적지 층을 정한다 (순수 C#, 상태 없음, 이슈 #82 PR 4)
// 호출자 : GuestManager(방문을 만들 때. 열린 층 수는 GameManager가 넘긴 읽기 함수, 비중은 SO_FloorProgress)
// 의사코드:
//   Pick(열린 층 수, 가장 깊은 층 비중, 그날 시드, 손님 ID)
//     — 손님 ID가 비었으면 예외. 비중이 1보다 작으면 예외(기준 데이터 검증에서 먼저 걸러진다).
//     — 열린 층이 1 이하면 난수 없이 1층.
//     — 난수 = new Random(그날 시드 XOR 손님 ID의 FNV-1a 해시). 손님마다 따로 만든다.
//     — 0 ≤ r < (열린 층 수 − 1) + 비중에서 하나를 뽑아, r < 열린 층 수 − 1이면 r + 1층, 아니면 가장 깊은 층.
// 💡 목적지는 입장 때 추첨하고 재방문 손님도 올 때마다 새로 뽑는다(김언호 가안, 송예찬 확인 전).
// 손님은 하루에 한 번만 오므로 (그날 시드, 손님 ID)면 그날 방문이 하나로 정해지고, 방문 ID를 만들기 전에 정할 수 있다.
// GuestManager의 공용 난수를 쓰지 않는 이유: 소비 순서가 바뀌면 방문 ID가 밀려 영업 중 저장 복원이 깨지고 1층만 열린 하루도 달라진다.
// 그날 다른 손님의 수·입장 순서와 관계없이 같은 손님은 같은 층으로 간다.
// =====================================================================
using System;

namespace DOB.Systems
{
    /// <summary>열린 층 중 하나를 손님의 목적지로 정한다. 가장 깊은 열린 층에 비중을 더 준다.</summary>
    public static class FloorDraw
    {
        /// <summary>그 손님의 목적지 층(1 ~ 열린 층 수). 같은 입력이면 같은 결과다.</summary>
        /// <param name="openFloors">열린 층 수. 1 이하면 1층.</param>
        /// <param name="deepestWeight">열린 가장 깊은 층의 비중(1 이상). 나머지 열린 층은 각각 1.</param>
        /// <param name="daySeed">그 일차의 난수 시드.</param>
        /// <param name="guestId">손님 ID. 비어 있으면 예외.</param>
        public static int Pick(int openFloors, int deepestWeight, int daySeed, string guestId)
        {
            if (string.IsNullOrEmpty(guestId)) throw new ArgumentException("손님 ID가 비었습니다.", nameof(guestId));
            if (deepestWeight < 1) throw new ArgumentOutOfRangeException(nameof(deepestWeight), "가장 깊은 층 비중은 1 이상이어야 합니다.");
            if (openFloors <= 1)
                return 1;
            int shallower = openFloors - 1;
            int r = new Random(daySeed ^ TasteDraw.Seed(guestId)).Next(shallower + deepestWeight);
            return r < shallower ? r + 1 : openFloors;
        }
    }
}
