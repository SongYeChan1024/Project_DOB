// 손님 명부의 한 줄. 손님 ID에 고정된 신원과 날을 넘겨 보관하는 누적 호감·영구 거절·복귀 일차·방문 수를 담는다.
// GuestLedger가 마감 정산에서 만들고 바꾸며, 저장(FirstServiceSaveData)과 그날 명단 구성(DailyRoster)이 같은 데이터를 읽는다.
// 만든 뒤에는 값을 바꾸지 않는다. 바뀌면 GuestLedger가 새 줄로 갈아 끼운다.
// 입맛 태그는 신원과 함께 한 번 정해 고정한다(TasteDraw). 스키마 4 이전 저장에는 없어서 GuestLedger가 처음 읽을 때 채운다.
// 방문 수는 스키마 11에서 더했다 (김언호 2026-11-30). 마감 정산이 그날 온 손님마다 1을 더한다. 스키마 10 이하 저장에는 없어서 1번 방문으로 읽는다.
// 싫어하는 맛은 스키마 14에서 더했다 (김언호 2026-12-02, disliked-taste). 입맛과 같이 TasteDraw가 한 번 정해 고정하고,
//   스키마 13 이하 저장에는 없어서(null) GuestLedger가 읽을 때 같은 규칙으로 채운다. 사본(WithState·WithTastes)도 그대로 넘긴다.
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace DOB.Define
{
    /// <summary>손님 한 명의 고정 신원과 장기 상태.</summary>
    [DataContract]
    public sealed class GuestRecord
    {
        [DataMember(Name = "guestId")] public string GuestId { get; private set; }
        [DataMember(Name = "name")] public string Name { get; private set; }
        /// <summary>종족. 대사 규칙 에셋의 한글 이름과 대응한다.</summary>
        [DataMember(Name = "race")] public string Race { get; private set; }
        /// <summary>직업. 대사 규칙 에셋의 한글 이름과 대응한다.</summary>
        [DataMember(Name = "job")] public string Job { get; private set; }
        /// <summary>개인 취약점 축. 없으면 null.</summary>
        [DataMember(Name = "weakness")] public string Weakness { get; private set; }
        /// <summary>누적 호감(점). 0 이상 상한 이하.</summary>
        [DataMember(Name = "affinity")] public int Affinity { get; private set; }
        /// <summary>영구 거절 여부. 참이면 다시 오지 않는다.</summary>
        [DataMember(Name = "rejected")] public bool Rejected { get; private set; }
        /// <summary>다시 올 수 있는 첫 일차. 1 이상.</summary>
        [DataMember(Name = "returnDay")] public int ReturnDay { get; private set; }
        // 이전 스키마 저장에는 없어서 null로 읽힌다.
        [DataMember(Name = "tastes")] private string[] tastes;
        // 스키마 10 이하 저장에는 없어서 null로 읽힌다.
        [DataMember(Name = "visits")] private int? visits;
        // 스키마 13 이하 저장에는 없어서 null로 읽힌다. 빈 배열은 「정했는데 없음」(개수 0)이다.
        [DataMember(Name = "dislikes")] private string[] dislikes;

        /// <summary>입맛 태그 두 개(맛 표현). 아직 정하지 않았으면 빈 목록.</summary>
        public IReadOnlyList<string> Tastes => tastes ?? System.Array.Empty<string>();
        /// <summary>싫어하는 맛(맛 표현). 좋아하는 맛과 겹치지 않는다. 아직 정하지 않았으면 빈 목록.</summary>
        public IReadOnlyList<string> Dislikes => dislikes ?? System.Array.Empty<string>();
        /// <summary>싫어하는 맛을 이미 정했는지. 이전 스키마 저장이면 거짓이다.</summary>
        public bool HasDislikes => dislikes != null;
        /// <summary>마지막 마감 정산까지의 방문 수(회). 오늘 방문은 마감 정산 전까지 들어가지 않는다. 스키마 10 이하 저장이면 1.</summary>
        public int Visits => visits ?? 1;

        public GuestRecord(string guestId, string name, string race, string job, string weakness,
            int affinity = 0, bool rejected = false, int returnDay = 1, string[] tastes = null, int? visits = null, string[] dislikes = null)
        {
            this.dislikes = dislikes;
            GuestId = guestId;
            Name = name;
            Race = race;
            Job = job;
            Weakness = weakness;
            Affinity = affinity;
            Rejected = rejected;
            ReturnDay = returnDay;
            this.tastes = tastes;
            this.visits = visits;
        }

        /// <summary>장기 상태를 바꾼 사본. 신원과 입맛·싫어하는 맛은 그대로 두고, 방문 수는 주면 바꾸고 생략하면 그대로 둔다.</summary>
        public GuestRecord WithState(int affinity, bool rejected, int returnDay, int? visitCount = null) =>
            new GuestRecord(GuestId, Name, Race, Job, Weakness, affinity, rejected, returnDay, tastes, visitCount ?? visits, dislikes);

        /// <summary>입맛 태그만 바꾼 사본.</summary>
        public GuestRecord WithTastes(string[] newTastes) =>
            new GuestRecord(GuestId, Name, Race, Job, Weakness, Affinity, Rejected, ReturnDay, newTastes, visits, dislikes);

        /// <summary>싫어하는 맛만 바꾼 사본.</summary>
        public GuestRecord WithDislikes(string[] newDislikes) =>
            new GuestRecord(GuestId, Name, Race, Job, Weakness, Affinity, Rejected, ReturnDay, tastes, visits, newDislikes);

        /// <summary>그 일차에 올 수 있는지. 영구 거절이 아니고 복귀 일차가 됐으면 참.</summary>
        public bool CanVisitOn(int day) => !Rejected && ReturnDay <= day;
    }
}
