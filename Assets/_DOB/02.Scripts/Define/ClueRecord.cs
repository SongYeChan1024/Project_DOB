// 저장용 단서 한 줄 (스키마 11, 김언호 2026-11-30). 응대 화면에서 찾은 단서를 수첩이 다시 적는 데 필요한 값을 그대로 담는다.
// 화면의 FoundClue(UI 계층)와 일대일이지만, System이 UI를 참조할 수 없어 저장용으로 따로 둔다. 변환은 FirstGuestDialogue(Manager)가 한다.
// 종족·직업·층 이름은 찾은 시점의 값이다. 나중에 데이터 이름이 바뀌어도 수첩은 찾았던 대로 보인다.
// 찾은 곳·도감 대상은 UI enum(ClueSource·ClueRecordTarget)의 정수 값이다. Mono JSON 직렬화기에서 표현이 달라지지 않게 숫자로 저장한다.
// 의사코드:
//   생성 — 손님 ID·종족·직업·층 이름·단서 구분 이름·표시 글자·위험·변화량·원인·찾은 곳·도감 대상을 받아 그대로 보관한다. 만든 뒤 바꾸지 않는다.
//   검증은 저장(FirstServiceSaveData)이 한다: 손님 ID와 단서 구분 이름이 비면 유효하지 않은 저장이다.
using System;
using System.Runtime.Serialization;

namespace DOB.Define
{
    /// <summary>찾은 단서 하나의 저장 형식. ClueLog가 순서대로 보관하고 저장에 싣는다.</summary>
    [DataContract]
    public sealed class ClueRecord
    {
        /// <summary>단서를 찾은 손님 ID.</summary>
        [DataMember(Name = "guestId")] public string GuestId { get; private set; }
        /// <summary>찾은 때 손님의 종족(종족 도감 이름).</summary>
        [DataMember(Name = "race")] public string Race { get; private set; }
        /// <summary>찾은 때 손님의 직업(직업 도감 이름).</summary>
        [DataMember(Name = "job")] public string Job { get; private set; }
        /// <summary>찾은 때 손님의 목적지 이름(층 도감 이름, 예: 1층 슬라임 숲).</summary>
        [DataMember(Name = "floor")] public string Floor { get; private set; }
        /// <summary>손님 안에서 단서를 구분하는 이름. 같은 손님의 같은 key는 한 번만 보관한다.</summary>
        private string key;
        [DataMember(Name = "key")] public string Key { get => key; private set => key = NormalizeKey(value); }
        /// <summary>태그에 보일 글자.</summary>
        [DataMember(Name = "tag")] public string Tag { get; private set; }
        /// <summary>위험 이름. 모르면 비어 있다.</summary>
        [DataMember(Name = "risk")] public string Risk { get; private set; }
        /// <summary>위험 칸 변화량.</summary>
        [DataMember(Name = "delta")] public int Delta { get; private set; }
        /// <summary>단서를 만든 원인 id. 없으면 null.</summary>
        [DataMember(Name = "cause")] public string Cause { get; private set; }
        /// <summary>찾은 곳(UI ClueSource의 정수 값).</summary>
        [DataMember(Name = "source")] public int Source { get; private set; }
        /// <summary>도감 기록 대상(UI ClueRecordTarget의 정수 값).</summary>
        [DataMember(Name = "recordTo")] public int RecordTo { get; private set; }

        /// <summary>방문별 키가 없던 당일 저장에서 손님과 발견 당시 목적지를 대조한다.</summary>
        public bool MatchesVisit(string guestId, int floor)
        {
            string label = floor + "층";
            return GuestId == guestId && (Floor == label || Floor?.StartsWith(label + " ", StringComparison.Ordinal) == true);
        }

        /// <summary>옛 수첩에서 대사로 직접 누른 표현임을 출처(Line=0)와 원인·표현 키로 확인한다.</summary>
        public bool IsDialogueExpression => Source == 0 && !string.IsNullOrEmpty(Cause) && !string.IsNullOrEmpty(Tag) &&
            Key == Cause + "/Dialogue/" + Tag;

        /// <summary>초상 단서는 원인마다 하나다. 예전 저장에서 설명까지 붙인 키도 같은 단서로 읽는다.</summary>
        public static string NormalizeKey(string value)
        {
            const string channel = "/Observation/";
            int split = value?.IndexOf('/') ?? -1;
            return split > 0 && value.IndexOf(channel, split, StringComparison.Ordinal) == split
                ? value.Substring(0, split + channel.Length - 1) : value;
        }

        public ClueRecord(string guestId, string race, string job, string floor, string key, string tag, string risk, int delta,
            string cause, int source, int recordTo)
        {
            GuestId = guestId;
            Race = race;
            Job = job;
            Floor = floor;
            Key = key;
            Tag = tag;
            Risk = risk;
            Delta = delta;
            Cause = cause;
            Source = source;
            RecordTo = recordTo;
        }
    }
}
