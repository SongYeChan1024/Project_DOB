// ServiceRoster — 본영업 하루의 방문 명단. 예정 수, 입장 일정, 입구 줄, 방문별 단계·대기 시간·종료 방식을 소유한다.
// 호출자: GuestManager(입장·대기 Δ, 방문 등록), FirstGuestService(응대·안내·착석 요청), GameManager(서빙·파견, 마감 판정).
// 호출  : 없음. 방문이 끝나면 VisitEnded로 주방(주문 취소)·손님 이동(퇴장)에 알린다.
// 상태  : 예정 수, 입장한 수, 다음 입장까지 남은 시간, 미뤄 둔 입장 여부, 방문 목록, 파견한 손님 ID 집합.
// 의사코드:
//   생성 — 기준값을 검사하고(잘못되면 예외) 호출자가 정한 예정 수를 받는다(음수면 예외). 생략하면 기준값의 1일차 인원이다.
//          누가 몇 명 오는지는 DailyRoster가 정하고 여기서는 계산하지 않는다. 예정 수가 0이면 열자마자 모든 방문이 끝난 상태다.
//          첫 방문은 입장 시계가 기준값의 첫 입장 대기만큼 흐른 뒤 입장할 수 있다.
//   Tick(Δ) — 서빙 전(입구 대기·맞이·안내·착석) 방문의 지금 구간 대기 시간을 Δ만큼 늘리고, 지금 구간이 한도에 이른 방문을
//             대기 이탈로 끝낸다. 앞 구간 = 입장 → 「따라오세요」, 뒤 구간 = 「따라오세요」 → 서빙 (2026-11-27 팀 결정).
//             아직 입장할 방문이 남았고 미뤄 둔 입장이 없으면 간격을 Δ만큼 줄이고, 0 이하가 되면 입장을 하나 미뤄 둔다.
//   CanAdmit/Admit — 미뤄 둔 입장이 있고 입구 줄에 자리가 있을 때만 새 방문 ID를 등록한다. 등록하면 다음 간격을
//             주입받은 난수로 최소~최대 사이에서 뽑는다. 줄이 차 있으면 자리가 날 때까지 기다린다.
//   단계 요청 — 방문 ID로 입구 대기 → 응대 → 안내 → 착석 → 서빙됨 순서만 허용한다. 응대를 닫으면 입구 대기로 돌아가고 앞 구간은 이어진다.
//             안내(「따라오세요」)가 받아들여지면 앞 구간을 그 값으로 고정하고 뒤 구간을 0부터 센다.
//             서빙할 때 대기 점수와 호출자가 정한 입맛 점수·싫어하는 맛을 먹었는지를 한 번 기록한다(WaitScoreNow와 같은 계산).
//   조회 — WaitScoreNow: 지금 서빙하면 받을 대기 점수 = 반올림((앞 구간 점수 + 뒤 구간 점수) ÷ 2), 구간 점수 = max(0, 시작 − floor(구간/간격)).
//          앞 구간 중이면 뒤 구간은 0초로 본다. PatienceLeft: 대기 이탈까지 남은 시간 max(0, 한도 − 지금 구간). 상태를 바꾸지 않는다.
//   TryEnd — 파견은 서빙된 방문, 돌려보냄은 응대 중인 방문, 대기 이탈은 서빙 전(입구 대기·맞이·안내·착석) 방문만 한 번 끝낸다.
//             없는 ID·이미 끝난 방문은 거절하고 아무것도 바꾸지 않는다. 파견이면 손님 ID를 서빙 인원 집합에 넣는다.
//   AllEnded — 예정 방문이 모두 입장했고 모두 끝났을 때만 true.
//   복원(수동 저장 불러오기) — GuestManager가 같은 시드로 저장된 입장 수만큼 AdmitRestored로 다시 등록한 뒤(입장 간격 난수도 같은 순서로 쓴다)
//             Restore로 방문별 단계·대기·점수·종료와 입장 시계를 덮어쓴다. 종료 알림은 보내지 않는다.
//             응대 중이던 방문은 응대를 닫은 것과 같게 입구 대기로 되돌리고 앞 구간만 잇는다(💡 응대 화면은 저장하지 않는다).
//             안내 중이던 방문은 안내 단계·「따라오세요」·뒤 구간을 그대로 잇는다(데모 검수 4번, 2026-12-03). 동행·좌석 이동은 FirstGuestService가 되살린다.
//             「따라오세요」 기록이 없는 스키마 7 이하의 안내 중 방문은 예전처럼 입구 대기로 되돌린다.
using System;
using System.Collections.Generic;
using DOB.Define;

namespace DOB.Systems
{
    /// <summary>명단 안의 방문 하나. 단계·시간은 ServiceRoster만 바꾼다.</summary>
    public sealed class ServiceVisit
    {
        internal ServiceVisit(string visitId, string guestId)
        {
            VisitId = visitId;
            GuestId = guestId;
        }

        public string VisitId { get; }
        public string GuestId { get; }
        public ServiceVisitStage Stage { get; internal set; } = ServiceVisitStage.AtEntrance;
        public ServiceVisitEnd End { get; internal set; } = ServiceVisitEnd.None;
        /// <summary>앞 구간 대기 시간(초): 입장부터 「따라오세요」까지. 맞이 대화 시간을 포함한다.</summary>
        public float FrontWaitSeconds { get; internal set; }
        /// <summary>뒤 구간 대기 시간(초): 「따라오세요」부터 서빙까지. 안내·착석 대기 시간을 포함한다.</summary>
        public float BackWaitSeconds { get; internal set; }
        /// <summary>「따라오세요」가 받아들여져 뒤 구간을 세는 중인지.</summary>
        public bool Followed { get; internal set; }
        /// <summary>지금 구간의 대기 시간(초). 떠나는 판정에 쓴다.</summary>
        public float WaitSeconds => Followed ? BackWaitSeconds : FrontWaitSeconds;
        /// <summary>서빙 시점에 확정한 대기 점수(두 구간 점수의 반올림 평균). 서빙 전에는 null.</summary>
        public int? WaitScore { get; internal set; }
        /// <summary>서빙 시점에 확정한 입맛 점수(−2·0·+2). 서빙 전·서빙 없이 끝난 방문은 null.</summary>
        public int? TasteScore { get; internal set; }
        /// <summary>서빙한 접시에 손님이 싫어하는 맛이 들었는지. 퇴장 표정에 쓴다. 서빙 전·서빙 없이 끝난 방문은 거짓.</summary>
        public bool AteDisliked { get; internal set; }
    }

    /// <summary>하루 영업의 방문 명단. 일차마다 새로 만든다.</summary>
    public sealed class ServiceRoster
    {
        private readonly ServiceRosterSettings settings;
        private readonly Random random;
        private readonly List<ServiceVisit> visits = new List<ServiceVisit>();
        private readonly HashSet<string> servedGuests = new HashSet<string>();
        private bool arrivalDue;
        private readonly bool tutorial;

        /// <summary>기준값과 주입받은 난수로 새 영업 명단을 연다. 기준값이 잘못되면 ArgumentException.</summary>
        /// <param name="planned">그날 예정 방문 수(명). 0 이상. 생략하면 기준값의 1일차 인원.</param>
        public ServiceRoster(ServiceRosterSettings settings, Random random, int? planned = null, bool tutorial = false)
        {
            if (!settings) throw new ArgumentNullException(nameof(settings));
            string error = settings.Validate();
            if (error != null) throw new ArgumentException(error, nameof(settings));
            if (planned < 0) throw new ArgumentOutOfRangeException(nameof(planned));
            this.settings = settings;
            this.random = random ?? throw new ArgumentNullException(nameof(random));
            this.tutorial = tutorial;
            Planned = planned ?? settings.BaseGuests;
            NextArrivalSeconds = tutorial ? 0f : settings.FirstArrivalSeconds;
        }

        /// <summary>방문 ID, 종료 방식 순서로 방문이 끝난 순간 한 번 알린다.</summary>
        public event Action<string, ServiceVisitEnd> VisitEnded;

        /// <summary>그날 예정 방문 수. 영업 중에는 바뀌지 않는다.</summary>
        public int Planned { get; }
        /// <summary>지금까지 입장한 방문 수.</summary>
        public int Entered => visits.Count;
        /// <summary>다음 입장까지 남은 입장 시계(초). 입장이 미뤄졌거나 남은 예정이 없으면 0.</summary>
        public float NextArrivalSeconds { get; private set; }
        /// <summary>입장한 순서의 방문 목록.</summary>
        public IReadOnlyList<ServiceVisit> Visits => visits;
        /// <summary>입구에서 맞이를 기다리는 방문 수.</summary>
        public int QueueCount => visits.FindAll(v => v.Stage == ServiceVisitStage.AtEntrance).Count;
        /// <summary>미뤄 둔 입장이 있고 입구 줄에 자리가 있다.</summary>
        public bool CanAdmit => ArrivalDue && (tutorial || QueueCount < settings.QueueCapacity);
        /// <summary>입장이 하나 미뤄져 있다(줄 자리가 나면 들어온다).</summary>
        public bool ArrivalDue => tutorial
            ? Entered < Planned && (Entered == 0 || visits[0].End == ServiceVisitEnd.Dispatched)
            : arrivalDue;
        /// <summary>예정 방문이 모두 입장했고 모두 끝났다.</summary>
        public bool AllEnded => Entered == Planned && visits.TrueForAll(v => v.Stage == ServiceVisitStage.Ended);
        /// <summary>그날 서빙 후 파견한 서로 다른 손님 수.</summary>
        public int ServedGuestCount => servedGuests.Count;

        /// <summary>방문 ID로 찾는다. 없으면 null.</summary>
        public ServiceVisit Find(string visitId) => string.IsNullOrEmpty(visitId) ? null : visits.Find(v => v.VisitId == visitId);

        /// <summary>입장·대기 시계가 허용한 경과 시간만 받는다. 정지 중이면 0을 넘긴다.</summary>
        public void Tick(float arrivalAndWaitDelta)
        {
            if (tutorial) return; // 연습 중에는 입장 순서를 서빙으로 열고, 대기 시간과 이탈을 세지 않는다.
            float delta = arrivalAndWaitDelta > 0f && !float.IsInfinity(arrivalAndWaitDelta) ? arrivalAndWaitDelta : 0f;
            for (int i = 0; i < visits.Count; i++)
            {
                var visit = visits[i];
                if (!IsWaiting(visit.Stage))
                    continue;
                if (visit.Followed) visit.BackWaitSeconds += delta;
                else visit.FrontWaitSeconds += delta;
                if (visit.WaitSeconds >= settings.LeaveAfterSeconds)
                    Finish(visit, ServiceVisitEnd.WaitedOut);
            }

            if (arrivalDue || Entered >= Planned)
                return;
            NextArrivalSeconds = Math.Max(0f, NextArrivalSeconds - delta);
            if (NextArrivalSeconds == 0f)
                arrivalDue = true;
        }

        /// <summary>미뤄 둔 입장 하나를 새 방문으로 등록한다. 줄이 차 있거나 ID가 비었거나 중복이면 거절한다.</summary>
        public bool Admit(string visitId, string guestId)
        {
            if (!CanAdmit || string.IsNullOrEmpty(visitId) || string.IsNullOrEmpty(guestId) || Find(visitId) != null)
                return false;
            visits.Add(new ServiceVisit(visitId, guestId));
            arrivalDue = false;
            if (!tutorial && Entered < Planned)
                NextArrivalSeconds = (float)(settings.ArrivalMinSeconds
                    + random.NextDouble() * (settings.ArrivalMaxSeconds - settings.ArrivalMinSeconds));
            return true;
        }

        /// <summary>저장 복원용. 줄·입장 시계와 관계없이 방문을 등록하고 Admit과 같은 순서로 다음 간격 난수를 쓴다. 중복·빈 ID는 거절한다.</summary>
        public bool AdmitRestored(string visitId, string guestId)
        {
            if (Entered >= Planned || string.IsNullOrEmpty(visitId) || string.IsNullOrEmpty(guestId) || Find(visitId) != null)
                return false;
            visits.Add(new ServiceVisit(visitId, guestId));
            arrivalDue = false;
            if (Entered < Planned)
                NextArrivalSeconds = (float)(settings.ArrivalMinSeconds
                    + random.NextDouble() * (settings.ArrivalMaxSeconds - settings.ArrivalMinSeconds));
            return true;
        }

        /// <summary>저장된 방문 상태와 입장 시계로 덮어쓴다. 저장의 방문이 등록된 방문과 순서·ID가 다르면 아무것도 바꾸지 않고 false.</summary>
        public bool Restore(RosterProgress progress)
        {
            if (progress == null || progress.Visits.Count != visits.Count)
                return false;
            for (int i = 0; i < visits.Count; i++)
                if (progress.Visits[i].VisitId != visits[i].VisitId || progress.Visits[i].GuestId != visits[i].GuestId)
                    return false;
            for (int i = 0; i < visits.Count; i++)
            {
                var saved = progress.Visits[i];
                var visit = visits[i];
                // 스키마 7 이하의 안내 중 방문은 「따라오세요」 기록이 없어 예전처럼 입구 대기로 되돌린다.
                bool interrupted = saved.Stage == ServiceVisitStage.Greeting || (saved.Stage == ServiceVisitStage.Guided && !saved.Followed);
                visit.Stage = interrupted ? ServiceVisitStage.AtEntrance : saved.Stage;
                visit.End = saved.End;
                visit.FrontWaitSeconds = saved.FrontWaitSeconds;
                visit.BackWaitSeconds = interrupted ? 0f : saved.BackWaitSeconds;
                visit.Followed = !interrupted && saved.Followed;
                visit.WaitScore = saved.WaitScore;
                visit.TasteScore = saved.TasteScore;
                visit.AteDisliked = saved.AteDisliked;
                if (saved.End == ServiceVisitEnd.Dispatched)
                    servedGuests.Add(visit.GuestId);
            }
            NextArrivalSeconds = progress.NextArrivalSeconds;
            arrivalDue = progress.ArrivalDue;
            return true;
        }

        /// <summary>입구에서 기다리던 방문의 응대를 연다. Tick을 받으면 응대 중에도 앞 구간 대기 시간이 흐른다
        /// (본영업에서는 응대 클로즈업 동안 GameManager가 Tick에 0을 넘겨 멈춘다, F2).</summary>
        public bool TryBeginGreeting(string visitId) => Move(visitId, ServiceVisitStage.AtEntrance, ServiceVisitStage.Greeting);

        /// <summary>안내·돌려보냄 없이 응대를 닫으면 입구 대기로 돌아간다.</summary>
        public bool TryCancelGreeting(string visitId) => Move(visitId, ServiceVisitStage.Greeting, ServiceVisitStage.AtEntrance);

        /// <summary>응대에서 동행(「따라오세요」)을 수락했다. 앞 구간을 고정하고 뒤 구간을 0부터 센다.</summary>
        public bool TryGuide(string visitId)
        {
            if (!Move(visitId, ServiceVisitStage.Greeting, ServiceVisitStage.Guided))
                return false;
            var visit = Find(visitId);
            visit.Followed = true;
            visit.BackWaitSeconds = 0f;
            return true;
        }

        /// <summary>안내한 방문이 의자에 앉았다. 뒤 구간은 그대로 이어진다.</summary>
        public bool TrySeat(string visitId) => Move(visitId, ServiceVisitStage.Guided, ServiceVisitStage.Seated);

        /// <summary>착석한 방문에 서빙했다. 대기 시간을 멈추고 그 시점의 대기 점수와 입맛 점수를 기록한다.</summary>
        /// <param name="tasteScore">TasteJudge가 정한 입맛 점수. 모르면 null(정산에서 0).</param>
        /// <param name="ateDisliked">접시에 손님이 싫어하는 맛이 들었는지.</param>
        public bool TryServe(string visitId, int? tasteScore = null, bool ateDisliked = false)
        {
            if (!Move(visitId, ServiceVisitStage.Seated, ServiceVisitStage.Served))
                return false;
            var visit = Find(visitId);
            visit.WaitScore = WaitScoreNow(visit);
            visit.TasteScore = tasteScore;
            visit.AteDisliked = ateDisliked;
            return true;
        }

        /// <summary>지금까지의 대기 시간으로 서빙하면 받을 대기 점수(점). 0 이상.</summary>
        public int WaitScoreNow(ServiceVisit visit)
        {
            if (visit == null) throw new ArgumentNullException(nameof(visit));
            int front = SegmentScore(visit.FrontWaitSeconds);
            int back = SegmentScore(visit.Followed ? visit.BackWaitSeconds : 0f);
            // 두 구간 점수의 평균을 반올림한다(0.5는 올림, 2026-11-27 결정). 둘 다 0 이상이라 정수 산술로 충분하다.
            return (front + back + 1) / 2;
        }

        private int SegmentScore(float seconds) =>
            Math.Max(0, settings.WaitStartScore - (int)Math.Floor(seconds / settings.ScoreStepSeconds));

        private static bool IsWaiting(ServiceVisitStage stage) =>
            stage == ServiceVisitStage.AtEntrance || stage == ServiceVisitStage.Greeting
            || stage == ServiceVisitStage.Guided || stage == ServiceVisitStage.Seated;

        /// <summary>대기 이탈까지 지금 구간에서 남은 대기 시간(초). 0 이상. 서빙 뒤에는 대기 시간이 늘지 않는다.</summary>
        public float PatienceLeft(ServiceVisit visit)
        {
            if (visit == null) throw new ArgumentNullException(nameof(visit));
            return Math.Max(0f, settings.LeaveAfterSeconds - visit.WaitSeconds);
        }

        /// <summary>방문을 한 번 끝낸다. 종료 방식에 맞지 않는 단계, 없는 ID, 이미 끝난 방문은 거절한다.</summary>
        public bool TryEnd(string visitId, ServiceVisitEnd end)
        {
            var visit = Find(visitId);
            if (visit == null || (tutorial && (end == ServiceVisitEnd.WaitedOut
                || end == ServiceVisitEnd.SentHome && visit == visits[0])))
                return false;
            bool allowed;
            switch (end)
            {
                case ServiceVisitEnd.Dispatched: allowed = visit.Stage == ServiceVisitStage.Served; break;
                case ServiceVisitEnd.SentHome: allowed = visit.Stage == ServiceVisitStage.Greeting; break;
                case ServiceVisitEnd.WaitedOut: allowed = IsWaiting(visit.Stage); break;
                default: allowed = false; break;
            }
            if (allowed)
                Finish(visit, end);
            return allowed;
        }

        private bool Move(string visitId, ServiceVisitStage from, ServiceVisitStage to)
        {
            var visit = Find(visitId);
            if (visit == null || visit.Stage != from)
                return false;
            visit.Stage = to;
            return true;
        }

        private void Finish(ServiceVisit visit, ServiceVisitEnd end)
        {
            visit.Stage = ServiceVisitStage.Ended;
            visit.End = end;
            if (end == ServiceVisitEnd.Dispatched)
                servedGuests.Add(visit.GuestId);
            VisitEnded?.Invoke(visit.VisitId, end);
        }
    }
}
