using System;
using System.Collections;
using System.IO;
using System.Linq;
using DOB.UI;
using DOB.Systems;
using UnityEngine;

namespace DOB.Manager
{
    /// <summary>연습 전용 additive 씬이 소유하는 진행. 본영업으로 진입하면 씬과 함께 사라진다.</summary>
    [DisallowMultipleComponent]
    public sealed class TutorialManager : MonoBehaviour
    {
        private BasementHud dayHud;
        private FirstGuestService service;
        private FirstGuestKitchen kitchen;
        private SettlementManager reportSettlement;
        private bool leavingTutorial;

        internal void Connect(GameManager game, BasementHud hud, FirstGuestService guestService, FirstGuestKitchen guestKitchen)
        {
            dayHud = hud;
            service = guestService;
            kitchen = guestKitchen;
            hud.BeginTutorialGuide(game, service, kitchen);
        }

        internal void MarkStarted(FirstServiceSaveStore saves)
        {
            try { saves.MarkTutorialSeen(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("[DOB] 연습 시작 여부를 기록하지 못했습니다. " + e.Message, this);
            }
        }

        // 마감 방명록을 닫으면 방금 파견한 손님으로 실제 귀환 화면을 채운다.
        // 연습 장부는 메모리 안에서만 다음 아침이 된다. 결재 후 여는 본영업은 새 재고와 명부를 쓴다.
        internal void OpenReports(DayCycle cycle, GuestManager guests, RelationshipManager relationship, SettlementManager settlement,
            EconomyManager economy, int daySeed, float guestbookWriteSeconds)
        {
            reportSettlement = settlement;
            var results = settlement.TodayResults;
            var (affinities, bonus) = relationship.SettleDay(guests.Roster.Visits, results, guests.TodaysGuests);
            var reports = settlement.SettledResults(relationship.FindGuest, daySeed);
            economy.BeginDay(economy.Gold, economy.Spices.All(), economy.Materials.All(), economy.TodayIncome,
                economy.SeenMaterials, economy.OwnedSeats, economy.OwnedProps.ToArray());
            settlement.BeginDay(reports, economy.Materials, settlement.FloorSnapshot, economy.DayStartSeenMaterials);
            relationship.BeginDay(guestbookWriteSeconds, affinities, bonus, relationship.Guests,
                pastGuestbook: relationship.Guestbook.Archive(), savedClues: relationship.Clues);
            service.enabled = false;
            kitchen.enabled = false;
            cycle.TryOpenTutorialReports();
        }

        internal void FinishReport()
        {
            if (leavingTutorial) return;
            leavingTutorial = true;
            reportSettlement.ConfirmAllReports();
            StartCoroutine(EnterFirstDayAfterStamp());
        }

        private IEnumerator EnterFirstDayAfterStamp()
        {
            if (dayHud.MorningReport is ReturnReportView report)
                while (report && report.IsStamping) yield return null;
            if (BasementComposition.EnterDay(null)) yield break;

            // 전환을 시작할 수 없으면 같은 보고를 다시 열어 결재를 재시도할 수 있다.
            leavingTutorial = false;
            dayHud.MorningReport.Show(new MorningReportData(0, kitchen.Gold, kitchen.GarlicStock));
        }
    }
}
