// =====================================================================
// ReturnReportData — 아침 귀환 보고 화면에 보여 줄 표시 데이터
// 역할   : 화면이 그릴 값만 담는다. 결과 등급 · 부족 칸 · 전리품 · 호감 · 수첩 기록 · 그날 일러스트 등급은
//          모두 백엔드(SettlementManager · RelationshipManager)가 정해서 넘긴다. 화면은 계산하지 않는다.
// 호출자 : ReturnReportPresenter가 채워서 ReturnReportView.ShowReport에 넘긴다.
// 상태   : 없음 (읽기 전용 값 묶음)
// =====================================================================
using System;
using UnityEngine;

namespace DOB.UI
{
    /// <summary>귀환 결과 등급 (기획 4-3: 부족 합 0 · 1 · 2 · 3 이상 = 대성공 · 성공 · 간신히 · 부상).
    /// 이름 순서는 백엔드 ExpeditionGrade(GreatSuccess · Success · Failure · GreatFailure)와 같게 둔다.</summary>
    public enum ReturnResult { GreatSuccess, Success, Failure, GreatFailure }

    /// <summary>아침 귀환 보고 화면 전체.</summary>
    [Serializable]
    public sealed class ReturnReportViewData
    {
        /// <summary>그날 총합 점수 등급 1~5 (1이 가장 높음). 왼쪽 큰 일러스트를 고른다. 0이면 일러스트 없음.</summary>
        public int illustrationTier;
        /// <summary>돌아온 손님 (돌아온 순서). 비면 "어젯밤 던전에 간 손님이 없어요".</summary>
        public ReturnGuestData[] guests = Array.Empty<ReturnGuestData>();
        /// <summary>[최종 정산]을 누르면 뜨는 전날 정산 창 (시안 27 · 28). null이면 정산 창 없이 바로 확인한다.</summary>
        public DaySettlementData settlement;
    }

    /// <summary>전날 정산 창에 보여 줄 값. 모두 Presenter가 받은 값을 글자로 옮긴 것이고 화면은 계산하지 않는다.
    /// 어제 영업 중에 알게 된 것만 담는다 (탐험 등급 · 위험 · 재료 · 층 · 던전 호감은 아침 귀환 보고에서만).
    /// 값이 없는 칸(null · 0)은 숨긴다.</summary>
    [Serializable]
    public sealed class DaySettlementData
    {
        /// <summary>정산하는 날 (어제). 예: 1 → 「1일차 영업 정산」</summary>
        public int day;
        /// <summary>예: 어제 영업을 정리했어요 · 손님 4명이 다녀갔어요</summary>
        public string summary;
        /// <summary>어젯밤 손님들 (온 순서). 돌려보낸 · 기다리다 떠난 손님도 한 줄씩.</summary>
        public SettleGuestData[] guests = Array.Empty<SettleGuestData>();
        /// <summary>입소문으로 오늘 오는 새 손님 수. 모르면 -1 (카드를 비운다).</summary>
        public int newGuests = -1;
        /// <summary>어제 방명록에 새로 남은 글 수. 모르면 -1.</summary>
        public int guestbookNew = -1;
        /// <summary>어제 번 금화 · 지금 가진 금화 (예: +31 · 81). 둘 다 null이면 금화 칸을 숨긴다.</summary>
        public string goldEarned;
        public string goldNow;
    }

    /// <summary>정산 장부 한 줄: 어젯밤 손님 한 명을 영업 중에 본 그대로.</summary>
    [Serializable]
    public sealed class SettleGuestData
    {
        public string name;
        /// <summary>예: 인간 · 마법사 · 1층으로 출발 (출발하지 않은 손님은 층 없이).</summary>
        public string sub;
        public Sprite face;
        /// <summary>대접한 요리 이름 · 그림 · 양념을 넣었는지. 서빙하지 않았으면 dish가 null.</summary>
        public string dish;
        public Sprite dishIcon;
        public bool seasoned;
        /// <summary>서빙하지 않고 끝난 이유 (돌려보냈어요 · 기다리다 떠났어요). 서빙했으면 null.</summary>
        public string notServed;
        /// <summary>영업 호감 내역: 기다림 · 입맛(서빙 안 했으면 null) · 영업 합(던전 점수 제외).</summary>
        public int wait;
        public int? taste;
        public int service;
    }

    /// <summary>손님 한 명의 보고 (기획 4-7).</summary>
    [Serializable]
    public sealed class ReturnGuestData
    {
        public string guestId;
        public string visitId;
        public string name;
        /// <summary>얼굴 일러스트. 없으면 빈 칸 테두리만.</summary>
        public Sprite face;
        /// <summary>예: 인간 · 마법사</summary>
        public string raceJob;
        /// <summary>예: 1층 슬라임 숲에 다녀왔어요</summary>
        public string trip;
        public ReturnResult result;
        /// <summary>손님 한마디 (가장 모자랐던 축을 손님 말로).</summary>
        public string line;
        /// <summary>위험 축마다 결과. 돌발 줄도 여기에 함께 (surprise).</summary>
        public AxisResultData[] axes = Array.Empty<AxisResultData>();
        /// <summary>가져온 재료 (결과 등급만큼). 부상이면 비움.</summary>
        public LootData[] loot = Array.Empty<LootData>();
        /// <summary>수첩에 적은 층 이름 (예: 1층 슬라임 숲). 새로 적은 게 없으면 비움.</summary>
        public string noteFloor;
        /// <summary>수첩에 새로 적은 층 위험 (최대 두 축, 모자랐던 축 먼저).</summary>
        public NoteAxisData[] noteAxes = Array.Empty<NoteAxisData>();
        /// <summary>이번 방문 호감 변화 (예: +3).</summary>
        public int affectionDelta;
        /// <summary>예: 대기 +1 · 맛 +1 · 던전 +1</summary>
        public string affectionWhy;
        /// <summary>예: 단골까지 6</summary>
        public string affectionNext;
        /// <summary>다음 목표까지 채운 비율 0~1 (막대).</summary>
        public float affectionRatio;
        /// <summary>이번 방문 전(어제) 막대 비율 0~1. 모르면 -1 (막대가 오늘 값에서 시작).</summary>
        public float affectionBefore = -1f;
    }

    /// <summary>위험 한 축의 결과 줄.</summary>
    [Serializable]
    public sealed class AxisResultData
    {
        /// <summary>독 · 열 · 냉기 · 어둠 · 체력 · 함정</summary>
        public string risk;
        /// <summary>모자란 칸 수 (백엔드 VisitResult.Shortfalls). 0이면 "막아냈다".</summary>
        public int shortfall;
        /// <summary>그날 실제 위험 칸 수 · 요리로 막은 칸 수. 모르면 -1 (칸 그림을 숨김).</summary>
        public int need = -1;
        public int have = -1;
        /// <summary>돌발 줄이면 설명 (예: 돌발 · 활력 여유로 버텼다). 보통 줄은 비움.</summary>
        public string surprise;
        /// <summary>돌발 줄에서 막아냈는지 (보통 줄은 shortfall로 판단).</summary>
        public bool surpriseHeld;
    }

    /// <summary>가져온 재료 하나.</summary>
    [Serializable]
    public sealed class LootData
    {
        public string id;
        public string name;
        public Sprite icon;
        /// <summary>같은 재료를 받은 개수. 2 이상이면 칸 오른쪽 아래에 ×N.</summary>
        public int count = 1;
        /// <summary>처음 얻은 재료면 "신규" 표시.</summary>
        public bool isNew;
    }

    /// <summary>수첩에 새로 적은 층 위험 하나.</summary>
    [Serializable]
    public sealed class NoteAxisData
    {
        public string risk;
        public int amount;
    }
}
