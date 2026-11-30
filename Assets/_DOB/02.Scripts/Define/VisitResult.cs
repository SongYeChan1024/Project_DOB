// 서빙 때 확정한 한 방문의 탐험 결과. VisitResultLog가 만들고(전리품은 마감 정산 때 WithLoot로 채운 사본), 저장(FirstServiceSaveData)과 귀환 보고(ReturnReportLog),
// 보고 화면이 같은 데이터를 읽는다. 만든 뒤에는 값을 바꾸지 않는다.
// (김언호 2026-11-29, 이슈 #64 11·12번, 저장 스키마 9) 보고 화면이 손님과 층을 설명할 값을 선택 항목으로 싣는다.
//   서빙 때 방문에서 종족·직업·초상 id·방문 시작 때 누적 호감을, 층 기준에서 층 이름을 받는다(VisitReportDetails).
//   손님 한마디는 원고 데이터가 생기면 싣고, 지금은 비운다. 🔴 단골 기준값도 정해지면 같은 방식으로 더한다.
//   스키마 8 이하 저장에는 없는 항목이라 null로 읽힌다. 화면은 null이면 그 줄을 비운다.
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace DOB.Define
{
    /// <summary>귀환 보고 확정 요청의 결과.</summary>
    public enum ReportConfirmResult
    {
        /// <summary>전리품을 재고에 반영하고 처리됨으로 바꿨다.</summary>
        Confirmed,
        /// <summary>이미 처리한 보고라 아무것도 바꾸지 않았다.</summary>
        AlreadyConfirmed,
        /// <summary>현재 일차의 보고 목록에 없는 방문이다.</summary>
        NotFound
    }

    /// <summary>귀환 보고가 손님과 층을 설명하는 데 쓰는 값. 모두 선택이며 없으면 null.</summary>
    public sealed class VisitReportDetails
    {
        public string Race, Job, FloorName, PortraitId, Remark;
        /// <summary>그날 정산 전 누적 호감(점).</summary>
        public int? AffinityBefore;
    }

    /// <summary>한 방문의 처방과 탐험 결과. 축별 부족은 RiskAxes.All 순서다.</summary>
    [DataContract]
    public sealed class VisitResult
    {
        [DataMember(Name = "guestId")] public string GuestId { get; private set; }
        [DataMember(Name = "visitId")] public string VisitId { get; private set; }
        [DataMember(Name = "guestName")] public string GuestName { get; private set; }
        /// <summary>목적지 층. 1부터.</summary>
        [DataMember(Name = "floor")] public int Floor { get; private set; }
        /// <summary>낸 요리의 이름.</summary>
        [DataMember(Name = "dish")] public string Dish { get; private set; }
        [DataMember(Name = "usedSeasoning")] public bool UsedSeasoning { get; private set; }
        [DataMember(Name = "shortfalls")] private int[] shortfalls;
        // Unity의 Mono JSON 직렬화기에서 enum 표현이 달라지지 않도록 숫자로 저장한다.
        [DataMember(Name = "grade")] private int grade;
        [DataMember(Name = "loot")] private string[] loot;
        // 이 두 항목이 없던 저장도 읽을 수 있게 필수로 두지 않는다. 없으면 null이다.
        [DataMember(Name = "risks")] private int[] risks;
        [DataMember(Name = "protections")] private int[] protections;
        // 스키마 9: 보고 설명 항목. 없으면 쓰지 않고, 이전 저장에서는 null로 읽힌다.
        [DataMember(Name = "race", EmitDefaultValue = false)] public string Race { get; private set; }
        [DataMember(Name = "job", EmitDefaultValue = false)] public string Job { get; private set; }
        /// <summary>다녀온 층의 이름 (층 기준 SO_FloorProgress의 값).</summary>
        [DataMember(Name = "floorName", EmitDefaultValue = false)] public string FloorName { get; private set; }
        /// <summary>초상 id (그림 T_UI_Portrait_{id}). 정해지지 않은 손님은 null.</summary>
        [DataMember(Name = "portraitId", EmitDefaultValue = false)] public string PortraitId { get; private set; }
        /// <summary>이 방문을 정산하기 전 누적 호감(점). 보고 화면의 어제 위치. 이전 저장이면 null.</summary>
        [DataMember(Name = "affinityBefore", EmitDefaultValue = false)] public int? AffinityBefore { get; private set; }
        /// <summary>손님 한마디. 원고 데이터가 없으면 null.</summary>
        [DataMember(Name = "remark", EmitDefaultValue = false)] public string Remark { get; private set; }

        /// <summary>RiskAxes.All 순서의 축별 부족 칸 수.</summary>
        public IReadOnlyList<int> Shortfalls => shortfalls;
        /// <summary>RiskAxes.All 순서의 그날 실제 위험 칸 수. 기록되지 않은 방문이면 null.</summary>
        public IReadOnlyList<int> Risks => risks;
        /// <summary>RiskAxes.All 순서의 요리·양념이 막은 칸 수. 기록되지 않은 방문이면 null.</summary>
        public IReadOnlyList<int> Protections => protections;
        public ExpeditionGrade Grade => (ExpeditionGrade)grade;
        /// <summary>전리품으로 받을 던전 재료 이름. 같은 재료가 여러 번 들어갈 수 있다. 서빙 시점에는 비어 있고 마감 정산 때 정한다.</summary>
        public IReadOnlyList<string> Loot => loot;

        public VisitResult(string guestId, string visitId, string guestName, int floor, string dish, bool usedSeasoning,
            int[] shortfalls, ExpeditionGrade grade, string[] loot, int[] risks = null, int[] protections = null,
            VisitReportDetails details = null)
        {
            Race = details?.Race;
            Job = details?.Job;
            FloorName = details?.FloorName;
            PortraitId = details?.PortraitId;
            AffinityBefore = details?.AffinityBefore;
            Remark = details?.Remark;
            this.risks = risks;
            this.protections = protections;
            GuestId = guestId;
            VisitId = visitId;
            GuestName = guestName;
            Floor = floor;
            Dish = dish;
            UsedSeasoning = usedSeasoning;
            this.shortfalls = shortfalls;
            this.grade = (int)grade;
            this.loot = loot;
        }

        /// <summary>전리품만 바꾼 사본. 원본은 그대로 둔다.</summary>
        public VisitResult WithLoot(string[] newLoot)
        {
            var copy = (VisitResult)MemberwiseClone();
            copy.loot = newLoot;
            return copy;
        }
    }
}
