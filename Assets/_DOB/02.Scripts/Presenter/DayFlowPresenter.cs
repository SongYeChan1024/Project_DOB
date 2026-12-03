// =====================================================================
// DayFlowPresenter — 하루 단계와 아침보고·준비·방명록 화면을 잇는다 (순수 C#, GameManager가 만들고 Dispose)
// 호출자 : GameManager (생성, Dispose)
// 호출   : DayCycle.TryComplete, MorningReportView·PreparationView·GuestbookView (Show, Hide)
// 상태   : 연결된 DayCycle·GuestbookLog·화면과 표시값 조회 함수. 게임 상태는 갖지 않는다.
// 의사코드:
//   생성     — 단계 변경·화면 입력·입구 문패 [문 열기]를 구독한다.
//   단계 변경 — 아침보고면 보고 화면, 준비면 준비 화면을 보이고 나머지는 숨긴다.
//   보고 확인 — DayCycle에 아침보고 완료를 요청한다. 중복 클릭은 DayCycle이 거절한다.
//   영업 시작 — 준비 화면 버튼이나 입구 문패 [문 열기] 모두 준비 완료로 요청한다.
//   방명록   — (김언호 2026-11-29, 이슈 #64 2번 💡 송예찬 확정 전) 글이 완성돼도 저절로 띄우지 않는다.
//             방명록 물건 E(ShowGuestbook)에 지난 날의 글과 오늘 완성된 글을 방문 순서대로 보인다(2026-11-30 누적). 닫기를 누르면 숨긴다. 시계는 멈추지 않는다.
//   Dispose  — 구독을 모두 풀고 화면을 숨긴다. 화면을 다시 열어도 중복 구독하지 않는다.
// 화면 교체: 각 View의 상속 클래스를 바꿔 BasementHud에 연결하면 이 클래스는 그대로 쓴다.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Linq;
using DOB.Define;
using DOB.Systems;
using DOB.UI;

namespace DOB.Manager
{
    /// <summary>하루 진행 입력을 DayCycle 요청으로 옮기고 결과를 화면에 표시한다. 규칙은 계산하지 않는다.</summary>
    public sealed class DayFlowPresenter : IDisposable
    {
        private readonly DayCycle cycle;
        private readonly GuestbookLog guestbook;
        private readonly MorningReportView report;
        private readonly PreparationView preparation;
        private readonly GuestbookView guestbookView;
        private readonly Func<(int Gold, int GarlicStock)> stock;
        private readonly Action finishTutorialReport;
        private readonly bool isFirstBusinessPreparation;
        private readonly List<GuestbookLineData> lines = new List<GuestbookLineData>();
        // 방명록을 이미 쓴 손님 (오래된 글부터 훑어 처음 나온 글은 첫 방문, 그 뒤는 재방문). 단골은 🔴 기준값이 정해지면 나눈다
        private readonly HashSet<string> writers = new HashSet<string>();

        /// <param name="stock">화면에 보일 현재 금화·재고. 값의 소유자(주방)에게서 읽는다.</param>
        public DayFlowPresenter(DayCycle cycle, GuestbookLog guestbook, MorningReportView report, PreparationView preparation,
            GuestbookView guestbookView, Func<(int Gold, int GarlicStock)> stock, Action finishTutorialReport = null,
            bool isFirstBusinessPreparation = false)
        {
            this.cycle = cycle ?? throw new ArgumentNullException(nameof(cycle));
            this.guestbook = guestbook ?? throw new ArgumentNullException(nameof(guestbook));
            this.report = report;
            this.preparation = preparation;
            this.guestbookView = guestbookView;
            this.finishTutorialReport = finishTutorialReport;
            this.isFirstBusinessPreparation = isFirstBusinessPreparation;
            this.stock = stock ?? throw new ArgumentNullException(nameof(stock));

            cycle.PhaseChanged += OnPhaseChanged;
            report.Confirmed += OnReportConfirmed;
            preparation.StartRequested += OnStartRequested;
            guestbookView.Closed += guestbookView.Hide;
            UIManager.StartBusinessRequested += OnStartRequested;
            report.Hide();
            preparation.Hide();
            guestbookView.Hide();
        }

        private void OnPhaseChanged(DayPhase phase)
        {
            var (gold, garlic) = stock();
            // 보고 · 엔딩 화면 위로 영업 HUD가 비치지 않게 한다 (홍준우 2026-11-30, #77 사후 확인)
            UIManager.IsDayScreenShown = phase is DayPhase.MorningReport or DayPhase.DemoEnding;
            if (phase == DayPhase.MorningReport) report.Show(new MorningReportData(cycle.Day, gold, garlic));
            else report.Hide();
            if (phase == DayPhase.Preparation) preparation.Show(new PreparationData(cycle.Day, gold, garlic, isFirstBusinessPreparation));
            else preparation.Hide();
            // 마감: 방명록을 E로 열어 보고 닫으면 하루가 끝난다(#79). 그 방법을 안내 띠로 알린다 (홍준우 2026-11-30)
            if (phase == DayPhase.Closing) preparation.ShowClosing(cycle.Day);
        }

        // 중복 클릭·다른 단계의 요청은 DayCycle이 거절하므로 결과를 따로 처리하지 않는다.
        private void OnReportConfirmed()
        {
            if (finishTutorialReport != null && cycle.Phase == DayPhase.MorningReport)
            {
                report.Hide(); // 실제 결재 도장은 연출이 끝나면 닫힌다.
                finishTutorialReport();
                return;
            }
            cycle.TryComplete(DayPhase.MorningReport, out _);
        }
        private void OnStartRequested() => cycle.TryComplete(DayPhase.Preparation, out _);

        /// <summary>방명록 물건 상호작용. 지난 날의 글과 오늘 완성된 글을 방명록 화면에 보인다.</summary>
        public void ShowGuestbook()
        {
            lines.Clear();
            writers.Clear();
            foreach (var entry in guestbook.Past)
                lines.Add(Line(entry.GuestId, entry.GuestName, entry.Line, entry.Day ?? 0, !writers.Add(entry.GuestId)));
            foreach (var entry in guestbook.Entries)
                if (entry.IsComplete)
                    lines.Add(Line(entry.GuestId, entry.GuestName, entry.Line, cycle.Day, !writers.Add(entry.GuestId)));
            guestbookView.Show(lines, cycle.Day);
        }

        // 이름에 마우스를 올리면 보일 종족 · 직업 · 누적 호감 (명부에 있는 손님만. 오늘 처음 온 손님은 마감 정산 전까지 이름만)
        private static GuestbookLineData Line(string guestId, string name, string line, int day, bool returning)
        {
            var record = UIManager.Relationship ? UIManager.Relationship.FindGuest(guestId) : null;
            string raceJob = record == null ? null : string.Join(" · ", new[] { record.Race, record.Job }.Where(s => !string.IsNullOrEmpty(s)));
            return new GuestbookLineData(name, line, day, string.IsNullOrEmpty(raceJob) ? null : raceJob, record?.Affinity ?? -1, returning);
        }

        public void Dispose()
        {
            cycle.PhaseChanged -= OnPhaseChanged;
            UIManager.StartBusinessRequested -= OnStartRequested;
            UIManager.IsDayScreenShown = false;
            // 씬 종료 중이면 화면이 먼저 파괴됐을 수 있다.
            if (report) { report.Confirmed -= OnReportConfirmed; report.Hide(); }
            if (preparation) { preparation.StartRequested -= OnStartRequested; preparation.Hide(); }
            if (guestbookView) { guestbookView.Closed -= guestbookView.Hide; guestbookView.Hide(); }
        }
    }
}
