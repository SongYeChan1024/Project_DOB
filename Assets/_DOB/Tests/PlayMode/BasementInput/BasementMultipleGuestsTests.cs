#if UNITY_EDITOR
// 여러 손님 통합 테스트 — 실제 Title → 새 게임 경로에서 손님 여러 명의 입장·응대·서빙·대기 이탈·정지 사유·마감을 확인한다.
// 의사코드: 테스트 기준값으로 손님 수·간격·줄·대기 한도를 줄인다. 손님마다 줄 옆에 플레이어를 세우고 E와 같은
// TryInteract로 맞이·좌석 안내·주방을 진행하며, 응대 화면 버튼은 실제 포인터 클릭으로 누른다.
using System.Collections;
using System.Linq;
using System.Reflection;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using DOB.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DOB.Tests
{
    /// <summary>통합 테스트용 영업 손님 기준값을 GuestManager에 넣고 뺀다.</summary>
    internal static class TestGuestRoster
    {
        public static void Use(int guests, float arrivalSeconds = 1f, int queue = 3, float leaveAfter = 600f, float scoreStep = 10f)
        {
            Clear();
            var settings = ScriptableObject.CreateInstance<ServiceRosterSettings>();
            JsonUtility.FromJsonOverwrite(
                $"{{\"firstArrivalSeconds\":0,\"baseGuests\":{guests},\"arrivalMinSeconds\":{arrivalSeconds},\"arrivalMaxSeconds\":{arrivalSeconds}," +
                $"\"queueCapacity\":{queue},\"waitStartScore\":2,\"scoreStepSeconds\":{scoreStep},\"leaveAfterSeconds\":{leaveAfter}}}", settings);
            GuestManager.SettingsOverride = settings;
            // 손님 흐름 테스트는 외형 목록을 이름 없이 종족·직업으로만 찾는다(AssertBodiesMatchVisits가 같은 규칙으로 대조).
            // 이름까지 쓰는 실제 외형 고르기는 RandomGuestStandsAsTheCatalogModelForItsRaceAndJob이 따로 확인한다.
            GuestManager.TemplateOnlyOverride = true;
            // 2일차 이후 기대값(위험·등급·대사·방문 ID)이 💡 오늘의 이변 확률에 흔들리지 않게 끈다. 이변을 보는 테스트는 Use 뒤에 다시 켠다.
            GuestManager.NoFloorEventOverride = true;
        }

        /// <summary>씬의 호감·입소문 기준 대신 JSON으로 덮어쓴 기준을 쓴다. 적지 않은 값은 💡 시험값(기본값)이다.</summary>
        public static AffinityRules UseAffinityRules(string json)
        {
            var rules = ScriptableObject.CreateInstance<AffinityRules>();
            JsonUtility.FromJsonOverwrite(json, rules);
            RelationshipManager.RulesOverride = rules;
            return rules;
        }

        /// <summary>데모 엔딩 기준(서빙 인원)만 바꾼 하루 기준을 쓴다.</summary>
        public static void UseDemoEnding(int servedGuests)
        {
            var settings = ScriptableObject.CreateInstance<DayCycleSettings>();
            JsonUtility.FromJsonOverwrite("{\"demoEndingServedGuests\":" + servedGuests + "}", settings);
            GameManager.SettingsOverride = settings;
        }

        public static void Clear()
        {
            if (GameManager.SettingsOverride)
                Object.DestroyImmediate(GameManager.SettingsOverride);
            GameManager.SettingsOverride = null;
            if (GuestManager.SettingsOverride)
                Object.DestroyImmediate(GuestManager.SettingsOverride);
            GuestManager.SettingsOverride = null;
            GuestManager.TemplateOnlyOverride = false;
            GuestManager.NoFloorEventOverride = false;
            if (RelationshipManager.RulesOverride)
                Object.DestroyImmediate(RelationshipManager.RulesOverride);
            RelationshipManager.RulesOverride = null;
            if (GuestManager.PortraitsOverride)
                Object.DestroyImmediate(GuestManager.PortraitsOverride);
            GuestManager.PortraitsOverride = null;
        }
    }

    public sealed partial class BasementFirstDayTests
    {
        private sealed class Dining
        {
            public FirstGuestService Service;
            public FirstGuestKitchen Kitchen;
            public GuestManager Guests;
            public RestaurantLayout Layout;
            public BasementHud Hud;
            public CharacterController Player;
        }

        private static ClueRecord TestClue(string key) =>
            new ClueRecord("clue-guest", "인간", "전사", "1층", key, "젖은 장화", "냉기", 1, "wet", 0, 0);

        private static Dining FindScene() => new Dining
        {
            Service = Object.FindAnyObjectByType<FirstGuestService>(),
            Kitchen = Object.FindAnyObjectByType<FirstGuestKitchen>(),
            Guests = Object.FindAnyObjectByType<GuestManager>(),
            Layout = Object.FindAnyObjectByType<RestaurantLayout>(),
            Hud = Object.FindAnyObjectByType<BasementHud>(),
            Player = SceneManager.GetSceneByName(BasementComposition.BaseScene).GetRootGameObjects()
                .Single(obj => obj.name == "RuntimeCharacters").transform.Find("PF_Player").GetComponent<CharacterController>()
        };

        // guest-look-catalog: 입장한 손님마다 그 방문의 종족·직업에 대응하는 외형 목록의 모델에서 생성되었는지(이름 = 프리팹_입장 순번).
        private static void AssertBodiesMatchVisits(Dining s)
        {
            var looks = Resources.Load<GuestPortraitCatalog>(GuestPortraitCatalog.ResourceName);
            for (int i = 0; i < s.Guests.Agents.Count; i++)
            {
                var agent = s.Guests.Agents[i];
                var prefab = looks.Find(null, agent.Visit.Race, agent.Visit.Job, out var entry) ? entry.model : null;
                Assert.That(prefab, Is.Not.Null, $"{agent.Visit.Race} {agent.Visit.Job} 외형이 목록에 있다");
                Assert.That(agent.name, Is.EqualTo(prefab.name + "_" + (i + 1)), $"{agent.Visit.Race} {agent.Visit.Job} 외형으로 입장");
            }
        }

        [UnityTest]
        public IEnumerator ThreeGuestsArriveAndEndAsServedSentHomeAndWaitedOut()
        {
            // 첫 손님의 맞이·조리·식사·방명록이 끝난 뒤에 셋째가 대기 한도에 닿아야 한다. 게임 시간이 프레임 단위로 흘러(SetUp) 25초로는 순서가 뒤집혔다.
            TestGuestRoster.Use(guests: 3, leaveAfter: 60f);
            yield return StartFromTitle();
            var s = FindScene();
            var roster = s.Guests.Roster;
            Assert.That(roster.Planned, Is.EqualTo(3));
            yield return Until(() => s.Guests.Agents.Count == 3 && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued),
                "세 손님이 간격을 두고 입장해 줄에 선다");
            var served = s.Guests.Agents[0];
            var sentHome = s.Guests.Agents[1];
            var waitedOut = s.Guests.Agents[2];
            Assert.That(s.Guests.Agents.Select(a => a.VisitId).Distinct().Count(), Is.EqualTo(3));
            AssertBodiesMatchVisits(s);
            // guest-leave-reason: 퇴장 사유는 명단이 확정한 종료 방식 그대로다. 기다리는 동안은 None.
            var moods = UIManager.GuestMoods;
            Assert.That(Enumerable.Range(0, 3).Select(moods.EndAt), Has.All.EqualTo(ServiceVisitEnd.None), "줄에서 기다리는 손님");

            yield return Greet(s, sentHome);
            yield return Click("SendHomeButton");
            yield return Click("YesButton");
            Assert.That(roster.Find(sentHome.VisitId).End, Is.EqualTo(ServiceVisitEnd.SentHome));
            Assert.That((moods.StateAt(1), moods.ReactionAt(1), moods.EndAt(1)),
                Is.EqualTo((GuestMoodState.Leaving, TasteReaction.Dislike, ServiceVisitEnd.SentHome)), "돌려보낸 손님");

            yield return GreetAndSeat(s, served, 0);
            yield return CookAndServe(s, served);
            yield return Until(() => served.Move == GuestAgent.Movement.ToStairs, "식사한 손님이 계단으로 감");
            Assert.That(moods.EndAt(0), Is.EqualTo(ServiceVisitEnd.Dispatched), "식사 후 떠남");
            yield return Until(() => roster.Find(waitedOut.VisitId).End == ServiceVisitEnd.WaitedOut, "세 번째 손님 대기 이탈");
            Assert.That((moods.StateAt(2), moods.ReactionAt(2), moods.EndAt(2)),
                Is.EqualTo((GuestMoodState.Leaving, TasteReaction.Dislike, ServiceVisitEnd.WaitedOut)), "기다리다 떠난 손님");
            yield return Until(() => !waitedOut.gameObject.activeSelf, "대기 이탈한 손님이 문으로 나감");

            yield return Until(() => ClosingReached(), "방명록 완성 후 마감");
            Assert.That(BasementComposition.Current.Game.Phase, Is.EqualTo(DayPhase.Closing));
            Assert.That(roster.AllEnded, Is.True);
            Assert.That(roster.Find(served.VisitId).End, Is.EqualTo(ServiceVisitEnd.Dispatched));
            Assert.That(roster.Find(served.VisitId).WaitScore, Is.Not.Null);
            Assert.That(roster.ServedGuestCount, Is.EqualTo(1));
            CollectionAssert.AreEqual(new[] { served.VisitId }, TodaysGuestbook().Entries.Select(e => e.VisitId).ToArray(), "돌려보낸·기다리다 떠난 손님은 방명록에 글이 없다");
            Assert.That(Object.FindAnyObjectByType<SettlementManager>().TodayResults.Single().VisitId, Is.EqualTo(served.VisitId));
        }

        // guest-look-catalog: 외형 목록에 대응 외형이 없으면 기본 외형(꺼 둔 PF_Guest의 복제)으로 입장하고,
        // 종족·직업 조합마다 오류를 한 번만 남기며 입장·응대·서빙·퇴장·마감은 그대로 진행한다.
        [UnityTest]
        public IEnumerator GuestsWithoutABodyEnterAsTheDefaultAndTheServiceStillCloses()
        {
            TestGuestRoster.Use(guests: 3);
            GuestManager.PortraitsOverride = ScriptableObject.CreateInstance<GuestPortraitCatalog>();
            var missing = new System.Collections.Generic.List<string>();
            var others = new System.Collections.Generic.List<string>();
            Application.LogCallback record = (message, stack, type) =>
            {
                if (type != LogType.Error && type != LogType.Exception) return;
                (message.Contains("손님 외형 목록에") ? missing : others).Add(message);
            };
            // 외형 없음 오류는 의도한 결과라 실패로 보지 않고 직접 센다. 그 밖의 오류는 others로 실패시킨다.
            LogAssert.ignoreFailingMessages = true;
            Application.logMessageReceived += record;
            try
            {
                yield return StartFromTitle();
                var s = FindScene();
                yield return Until(() => s.Guests.Agents.Count == 3 && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued), "세 손님 입장");
                for (int i = 0; i < 3; i++)
                    Assert.That(s.Guests.Agents[i].name, Is.EqualTo("PF_Guest_" + (i + 1)), "기본 외형으로 입장");
                var combos = s.Guests.Agents.Select(a => a.Visit.Race + " " + a.Visit.Job).Distinct().ToArray();
                Assert.That(missing.Count, Is.EqualTo(combos.Length), "조합마다 한 번만");
                foreach (var combo in combos)
                    Assert.That(missing.Count(m => m.Contains("「" + combo + "」")), Is.EqualTo(1), combo);

                // 1일차 첫 손님은 돌려보낼 수 없으므로 둘째·셋째를 돌려보내고 첫 손님에게 서빙한다.
                foreach (var guest in new[] { s.Guests.Agents[1], s.Guests.Agents[2] })
                {
                    yield return Greet(s, guest);
                    yield return Click("SendHomeButton");
                    yield return Click("YesButton");
                }
                yield return GreetAndSeat(s, s.Guests.Agents[0], 0);
                yield return CookAndServe(s, s.Guests.Agents[0]);
                yield return Until(() => ClosingReached(), "기본 외형 손님만으로도 마감");
                Assert.That(missing.Count, Is.EqualTo(combos.Length), "같은 손님이 움직여도 오류가 늘지 않는다");
                Assert.That(others, Is.Empty, "그 밖의 오류 없음");
            }
            finally
            {
                Application.logMessageReceived -= record;
                LogAssert.ignoreFailingMessages = false;
            }
        }

        [UnityTest]
        public IEnumerator PlatesOnlyGoToTheirOwnSeatAndEveryDispatchedVisitIsReportedNextMorning()
        {
            TestGuestRoster.Use(guests: 2);
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 2 && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued), "두 손님 입장");
            var first = s.Guests.Agents[0];
            var second = s.Guests.Agents[1];
            yield return GreetAndSeat(s, first, 0);
            yield return GreetAndSeat(s, second, 2);

            // 먼저 앉은 손님의 주문부터 굽는다. 그 접시를 다른 손님 자리에 내면 거절되고 접시는 계속 든다.
            yield return CookAndCarry(s);
            Place(s.Player, s.Layout.GetSeat(2).position);
            Assert.That(s.Service.TryInteract(), Is.False, "다른 손님 자리 서빙");
            Assert.That(s.Kitchen.IsCarrying, Is.True);
            Place(s.Player, s.Layout.GetSeat(0).position);
            Assert.That(s.Service.TryInteract(), Is.True, "접시 주인 자리 서빙");
            var settlement = Object.FindAnyObjectByType<SettlementManager>();
            Assert.That(settlement.TodayResults.Single().VisitId, Is.EqualTo(first.VisitId), "그 방문의 탐험 결과만 기록");

            yield return CookAndServe(s, second);
            Assert.That(s.Kitchen.GarlicStock, Is.Zero, "두 주문이 마늘 2개를 나눠 쓴다");
            Assert.That(s.Guests.Roster.ServedGuestCount, Is.EqualTo(2));
            yield return Until(() => ClosingReached(), "두 손님 파견 후 마감");
            yield return EndDayByGuestbook();
            yield return Until(() => ReadyDay(2), "2일차 로드");
            var reports = Object.FindAnyObjectByType<SettlementManager>().Reports;
            CollectionAssert.AreEquivalent(new[] { first.VisitId, second.VisitId }, reports.Select(r => r.VisitId).ToArray(),
                "파견한 방문 수만큼 아침 보고");
        }

        // 무작위 손님은 종족·직업에 맞는 외형 프리팹으로 서고, 초상 id와 애니메이터(앉기)가 그 외형을 따른다 (이기혁 2026-11-30).
        [UnityTest]
        public IEnumerator RandomGuestStandsAsTheCatalogModelForItsRaceAndJob()
        {
            TestGuestRoster.Use(guests: 1);
            GuestManager.TemplateOnlyOverride = false;
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "손님 입장");
            var guest = s.Guests.Agents[0];
            var catalog = Resources.Load<GuestPortraitCatalog>(GuestPortraitCatalog.ResourceName);
            Assert.That(catalog.Find(guest.Visit.GuestName, guest.Visit.Race, guest.Visit.Job, out var entry), Is.True,
                $"{guest.Visit.Race} {guest.Visit.Job} 외형이 목록에 있다");
            Assert.That(entry.model, Is.Not.Null);
            Assert.That(guest.name, Does.StartWith(entry.model.name), "목록의 외형 프리팹으로 세운다");
            Assert.That(guest.Animator, Is.Not.Null, "외형 모델의 애니메이터를 쓴다");
            Assert.That(guest.Visit.PortraitId, Is.EqualTo(entry.portraitId), "주문표·보고 얼굴도 같은 외형");
            yield return GreetAndSeat(s, guest, 0);
            yield return Until(() => guest.Move == GuestAgent.Movement.Seated, "자리에 앉음");
            yield return null; // 애니메이터 값은 다음 프레임 갱신에서 들어간다
            Assert.That(guest.Animator.GetBool("Seated"), Is.True, "앉으면 앉은 자세");
        }

        [UnityTest]
        public IEnumerator IngredientChoiceAndPauseBothStopEveryClock()
        {
            TestGuestRoster.Use(guests: 2, arrivalSeconds: 100f);
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "첫 손님 입장");
            var guest = s.Guests.Agents[0];
            yield return GreetAndSeat(s, guest, 0);
            yield return StartCooking(s);
            var book = (OrderBook)typeof(FirstGuestKitchen).GetField("book", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(s.Kitchen);
            var visit = s.Guests.Roster.Find(guest.VisitId);

            // 요리 화면을 연 동안 조리·대기·입장 시계가 모두 멈추고, 닫으면 멈춘 값에서 이어진다 (F2, 2026-12-02 화면 정지).
            Assert.That(UIManager.OpenKitchen(0), Is.True);
            yield return null;
            float wait = visit.WaitSeconds, arrival = s.Guests.Roster.NextArrivalSeconds, cooking = book.Cooking.RemainingSeconds;
            yield return new WaitForSeconds(0.5f);
            Assert.That(book.Cooking.RemainingSeconds, Is.EqualTo(cooking), "재료 선택 중 조리 정지");
            Assert.That(visit.WaitSeconds, Is.EqualTo(wait), "재료 선택 중 대기 정지");
            Assert.That(s.Guests.Roster.NextArrivalSeconds, Is.EqualTo(arrival), "재료 선택 중 입장 정지");
            Assert.That(Time.timeScale, Is.EqualTo(1f), "게임 시간 배율은 그대로");
            UIManager.CloseKitchen();
            yield return new WaitForSeconds(0.3f);
            Assert.That(book.Cooking.RemainingSeconds, Is.LessThan(cooking), "닫으면 조리가 이어진다");
            Assert.That(visit.WaitSeconds, Is.GreaterThan(wait), "닫으면 대기가 이어진다");
            Assert.That(s.Guests.Roster.NextArrivalSeconds, Is.LessThan(arrival), "닫으면 입장 간격이 이어진다");

            yield return Press(Key.Escape);
            Assert.That(Time.timeScale, Is.Zero);
            wait = visit.WaitSeconds;
            arrival = s.Guests.Roster.NextArrivalSeconds;
            cooking = book.Cooking.RemainingSeconds;
            for (int i = 0; i < 10; i++)
                yield return null;
            Assert.That(book.Cooking.RemainingSeconds, Is.EqualTo(cooking), "일시 정지 중 조리 정지");
            Assert.That(visit.WaitSeconds, Is.EqualTo(wait), "일시 정지 중 대기 정지");
            Assert.That(s.Guests.Roster.NextArrivalSeconds, Is.EqualTo(arrival), "일시 정지 중 입장 정지");
            yield return Press(Key.Escape);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
        }

        // expedition-loot: 영업 중 수동 저장 뒤 마감한 전리품과, 그 저장을 불러와 같은 서빙 결과로 다시 마감한 전리품이 같다.
        // 등급은 손님마다 무작위라, 어느 등급이든 던전 재료 3개가 나오게 씬의 보상 기준만 바꿔 빈 전리품끼리 비교하지 않게 한다.
        [UnityTest]
        public IEnumerator ClosingAgainFromAManualSaveDuringServiceGivesTheSameLoot()
        {
            TestGuestRoster.Use(guests: 2);
            var rewards = ScriptableObject.CreateInstance<ExpeditionRewards>();
            JsonUtility.FromJsonOverwrite("{\"giftAffinityMin\":9,\"grades\":[" +
                "{\"grade\":0,\"materials\":3},{\"grade\":1,\"materials\":3},{\"grade\":2,\"materials\":3},{\"grade\":3,\"materials\":3}]," +
                "\"floors\":[{\"floor\":1,\"materials\":[\"슬라임 젤리\",\"숲버섯\",\"들풀\",\"숲 당근\"],\"rareMaterial\":\"숲 송로\"}]}", rewards);
            try
            {
                yield return StartFromTitle();
                UseRewards(rewards);
                var s = FindScene();
                yield return Until(() => s.Guests.Agents.Count == 2 && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued), "두 손님 입장");
                foreach (var (agent, seat) in new[] { (s.Guests.Agents[0], 0), (s.Guests.Agents[1], 2) })
                {
                    yield return GreetAndSeat(s, agent, seat);
                    yield return CookAndServe(s, agent);
                }
                // 두 손님 모두 서빙한 직후(마감 정산 전)를 수동 저장한다.
                BasementComposition.Current.Game.SaveManual();
                yield return Until(() => ClosingReached(), "마감");
                yield return EndDayByGuestbook();
                yield return Until(() => ReadyDay(2), "2일차");
                var first = Object.FindAnyObjectByType<SettlementManager>().Reports.ToDictionary(r => r.VisitId, r => r.Loot.ToArray());
                Assert.That(first.Count, Is.EqualTo(2));
                Assert.That(first.Values.Select(loot => loot.Length), Has.All.EqualTo(3));

                // 자동 슬롯을 지워 이어하기가 영업 중 수동 저장을 고르게 한다.
                foreach (string file in System.IO.Directory.GetFiles(directory, "autosave.json*"))
                    System.IO.File.Delete(file);
                yield return LoadTitle();
                yield return Click("ContinueButton");
                yield return Until(() => ReadyDay(1), "수동 저장으로 1일차 영업 복원");
                UseRewards(rewards);
                CollectionAssert.AreEquivalent(first.Keys, Object.FindAnyObjectByType<SettlementManager>().TodayResults.Select(r => r.VisitId),
                    "같은 서빙 결과가 복원된다");
                yield return Until(() => ClosingReached(), "다시 마감");
                yield return EndDayByGuestbook();
                yield return Until(() => ReadyDay(2), "다시 2일차");
                var second = Object.FindAnyObjectByType<SettlementManager>().Reports;
                Assert.That(second.Count, Is.EqualTo(2));
                foreach (var report in second)
                    Assert.That(report.Loot, Is.EqualTo(first[report.VisitId]), "다시 마감해도 같은 전리품 " + report.VisitId);
            }
            finally
            {
                Object.DestroyImmediate(rewards);
            }
        }

        // 지금 열린 하루의 정산 Manager가 쓰는 보상 기준을 바꾼다(씬 직렬화 참조).
        private static void UseRewards(ExpeditionRewards rewards)
        {
            var serialized = new UnityEditor.SerializedObject(Object.FindAnyObjectByType<SettlementManager>());
            serialized.FindProperty("rewards").objectReferenceValue = rewards;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // ── 입소문: 1일차 방문 호감이 2일차 예정 인원을 정한다 ──

        [UnityTest]
        public IEnumerator WellServedGuestsBringMoreGuestsNextDayAndTheReloadedSaveAgrees()
        {
            // 대기 점수가 2점에 머물도록 점수 간격을 길게 두고, 방문 최대를 4로 낮춘다.
            // 탐험 등급과 입맛(−2~+2)은 손님마다 무작위라 고정할 수 없으므로, 테스트 기준에서는 모든 등급을 +3으로 두어 방문당 3점 이상(75% 문턱)이 되게 한다.
            TestGuestRoster.Use(guests: 3, scoreStep: 600f);
            // 대실패한 손님이 부상으로 쉬면 다음 날 인원이 달라지므로 이 테스트에서는 휴식 일수를 0으로 둔다.
            var rules = TestGuestRoster.UseAffinityRules("{\"visitMaxPoints\":4,\"greatSuccessPoints\":3,\"successPoints\":3,\"failurePoints\":3,\"greatFailurePoints\":3,\"injuryRestDays\":0}");
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 3 && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued), "세 손님 입장");
            var agents = s.Guests.Agents.ToArray();
            var firstDay = agents.Select(a => a.GuestId + ":" + a.Visit.GuestName).ToArray();
            var firstDayBodies = agents.ToDictionary(a => a.GuestId, BodyOf);
            int[] seats = { 0, 2, 0 };
            for (int i = 0; i < agents.Length; i++)
            {
                yield return GreetAndSeat(s, agents[i], seats[i]);
                yield return CookAndServe(s, agents[i]);
            }
            yield return Until(() => ClosingReached(), "세 손님 파견 후 마감");

            var grades = Object.FindAnyObjectByType<SettlementManager>().TodayResults.Select(r => r.Grade).ToArray();
            Assert.That(grades.Length, Is.EqualTo(3));
            Assert.That(s.Guests.Roster.Visits.Select(v => v.WaitScore), Has.All.EqualTo(2), "전제: 대기 점수 2");
            var tastes = s.Guests.Roster.Visits.Select(v => v.TasteScore).ToArray();
            Assert.That(tastes, Has.All.Not.Null, "서빙한 방문마다 입맛 점수가 기록된다");
            int sum = grades.Sum(g => 2 + rules.GradePoints(g)) + tastes.Sum(t => t.Value);
            int expected = AffinityJudge.ExtraGuests(rules, sum, 3);
            Assert.That(expected, Is.GreaterThanOrEqualTo(2), "방문 최대 4 × 3명 = 12점, 방문당 3점 이상이면 75% 문턱까지 도달");

            yield return EndDayByGuestbook();
            yield return Until(() => ReadyDay(2), "2일차 로드");
            Assert.That(Object.FindObjectsByType<GuestAgent>(FindObjectsInactive.Include, FindObjectsSortMode.None), Is.Empty,
                "다음 날 영업 전에는 어제 손님 오브젝트가 남지 않는다");
            var relationship = Object.FindAnyObjectByType<RelationshipManager>();
            Assert.That(relationship.WordOfMouthBonus, Is.EqualTo(expected));
            Assert.That(relationship.YesterdayTally, Is.EqualTo((sum, 3)));
            var yesterday = relationship.YesterdayAffinities.Select(a => (a.VisitId, a.Total)).ToArray();
            CollectionAssert.AreEqual(agents.Select(a => a.VisitId), yesterday.Select(a => a.VisitId), "방문마다 기록 하나, 정산 순서");
            yield return OpenServiceAndExpectPlanned(3 + expected);
            // 잘 대접한 전날 손님 셋이 같은 손님 ID·이름으로 다시 오고, 나머지는 입소문 신규다.
            Assert.That(relationship.Guests.Count, Is.EqualTo(3));
            Assert.That(relationship.Guests.All(g => !g.Rejected && g.Affinity >= 3 && g.ReturnDay == 2), Is.True);
            var secondDay = RosterKey();
            CollectionAssert.IsSubsetOf(firstDay, secondDay.Select(k => k.Substring(0, k.LastIndexOf('/'))).ToArray(), "재방문 손님의 ID·이름 유지");
            Assert.That(secondDay.Length, Is.EqualTo(3 + expected));
            // 재방문 손님은 명부의 종족·직업 그대로라 어제와 같은 외형으로 온다.
            var guests = Object.FindAnyObjectByType<GuestManager>();
            yield return Until(() => guests.Agents.Count >= 3, "2일차 손님 셋 입장");
            AssertBodiesMatchVisits(FindScene());
            var secondDayBodies = guests.Agents.Take(3).Select(a => a.GuestId + ":" + BodyOf(a)).ToArray();
            foreach (var agent in guests.Agents.Where(a => firstDayBodies.ContainsKey(a.GuestId)))
                Assert.That(BodyOf(agent), Is.EqualTo(firstDayBodies[agent.GuestId]), "재방문 손님은 어제와 같은 외형");

            // 2일차 시작 자동 저장을 이어하기로 다시 불러와도 같은 기록과 예정 인원을 얻는다.
            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(2), "이어하기로 2일차 진입");
            relationship = Object.FindAnyObjectByType<RelationshipManager>();
            Assert.That(relationship.WordOfMouthBonus, Is.EqualTo(expected));
            CollectionAssert.AreEqual(yesterday, relationship.YesterdayAffinities.Select(a => (a.VisitId, a.Total)).ToArray());
            yield return OpenServiceAndExpectPlanned(3 + expected);
            CollectionAssert.AreEqual(secondDay, RosterKey(), "같은 스냅샷이면 신규 손님의 신원과 전체 입장 순서가 같다");
            guests = Object.FindAnyObjectByType<GuestManager>();
            yield return Until(() => guests.Agents.Count >= 3, "다시 불러온 2일차 손님 셋 입장");
            CollectionAssert.AreEqual(secondDayBodies, guests.Agents.Take(3).Select(a => a.GuestId + ":" + BodyOf(a)).ToArray(),
                "같은 스냅샷이면 같은 손님이 같은 순서로 같은 외형으로 입장한다");
        }

        // 생성된 손님 이름(외형 프리팹_입장 순번)에서 외형 프리팹 이름만 뗀다.
        private static string BodyOf(GuestAgent agent) => agent.name.Substring(0, agent.name.LastIndexOf('_'));

        // 그날 명단을 입장 순서대로 「손님ID:이름/종족·직업」으로 적는다.
        private static string[] RosterKey() => Object.FindAnyObjectByType<GuestManager>().TodaysGuests
            .Select(g => g.GuestId + ":" + g.Name + "/" + g.Race + "·" + g.Job).ToArray();

        [UnityTest]
        public IEnumerator SendingEveryoneHomeRejectsThemAndTheNextDayKeepsTheMinimum()
        {
            TestGuestRoster.Use(guests: 2);
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 2 && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued), "두 손님 입장");
            var sentHome = s.Guests.Agents.Select(a => a.GuestId).ToArray();
            foreach (var guest in s.Guests.Agents.ToArray())
            {
                yield return Greet(s, guest);
                yield return Click("SendHomeButton");
                yield return Click("YesButton");
            }
            yield return Until(() => ClosingReached(), "모두 돌려보낸 뒤 마감");
            yield return EndDayByGuestbook();
            yield return Until(() => ReadyDay(2), "2일차 로드");
            var relationship = Object.FindAnyObjectByType<RelationshipManager>();
            Assert.That(relationship.YesterdayAffinities.Count, Is.EqualTo(2), "돌려보낸 방문도 기록은 남는다");
            Assert.That(relationship.YesterdayTally, Is.EqualTo((-8, 2)), "돌려보낸 방문도 입소문 N에 1명·S에 −4로 한 번씩 들어간다 (2026-11-25 확정)");
            Assert.That(relationship.WordOfMouthBonus, Is.Zero);
            // 처음 온 손님을 돌려보내면 누적 −4로 영구 거절된다. 다시 오는 손님도 입소문 신규도 없으므로 💡 최소 인원(1명)만 온다.
            Assert.That(relationship.Guests.Select(g => (g.GuestId, g.Rejected)), Is.EquivalentTo(sentHome.Select(id => (id, true))));
            Assert.That(relationship.GuestsComingToday, Is.Empty);
            yield return OpenServiceAndExpectPlanned(1);
            CollectionAssert.DoesNotContain(sentHome, Object.FindAnyObjectByType<GuestManager>().TodaysGuests.Single().GuestId, "돌려보낸 손님은 다시 오지 않는다");
            // 아침에 연 정산 장부에도 돌려보낸 두 손님이 「돌려보냈어요」 한 줄씩 남는다 (#82 PR 1 홍준우 인계 → 영업만 정산)
            var rows = Object.FindAnyObjectByType<ReturnReportView>(FindObjectsInactive.Include).transform.Find("Content/Settlement/Paper/Ledger/Viewport/Rows");
            Assert.That(rows.Cast<Transform>().Where(r => r.gameObject.activeSelf).Select(r => r.Find("Dish/Text").GetComponent<TMPro.TMP_Text>().text),
                Is.EqualTo(new[] { "돌려보냈어요", "돌려보냈어요" }));
        }

        // 아침 보고를 넘기고 영업을 시작해 명단이 열리면 예정 방문 수를 확인한다.
        private IEnumerator OpenServiceAndExpectPlanned(int planned)
        {
            yield return ConfirmMorningReport();
            yield return OpenDoorAndStartService();
            var guests = Object.FindAnyObjectByType<GuestManager>();
            yield return Until(() => guests.Roster != null, "영업 명단 열림");
            Assert.That(guests.Roster.Planned, Is.EqualTo(planned));
        }

        // 줄 방향의 옆에 서서 그 손님만 가장 가깝게 만든 뒤 응대를 연다. 줌아웃 중이면 E가 거절되므로 될 때까지 다시 누른다.
        private IEnumerator Greet(Dining s, GuestAgent guest)
        {
            var back = s.Layout.GuestEntrance.position - s.Layout.GreetingPoint.position;
            back.y = 0f;
            var side = Vector3.Cross(Vector3.up, back.normalized);
            if (side.sqrMagnitude < 0.01f) side = Vector3.right;
            yield return Until(() => !s.Hud.Dialogue.BlocksWorldInput, "이전 응대 닫힘");
            Place(s.Player, guest.transform.position + side * .9f);
            yield return Retry(s.Service.TryInteract, "손님 맞이 E");
            yield return Until(DialogueReady, "응대 화면 입력 가능");
            Assert.That(s.Guests.Roster.Find(guest.VisitId).Stage, Is.EqualTo(ServiceVisitStage.Greeting));
        }

        private IEnumerator GreetAndSeat(Dining s, GuestAgent guest, int seatIndex)
        {
            yield return Greet(s, guest);
            yield return Click("FollowButton");
            yield return Until(() => !s.Hud.Dialogue.BlocksWorldInput, "동행 시작");
            var seat = s.Layout.GetSeat(seatIndex);
            Place(s.Player, seat.position + Vector3.back * .6f);
            yield return Until(() => Vector3.Distance(guest.transform.position, seat.position) < 1.6f, "손님이 자리 근처에 도착");
            yield return Retry(s.Service.TryInteract, "자리 안내 E");
            yield return Until(() => guest.Move == GuestAgent.Movement.Seated, "착석");
        }

        private IEnumerator StartCooking(Dining s)
        {
            Place(s.Player, s.Layout.Kitchen.position);
            yield return Retry(s.Service.TryInteract, "주방 E");
            // E는 등록된 요리 화면을 연다. 화면 조작 대신 화면이 쓰는 같은 요청으로 굽고 닫는다.
            Assert.That(UIManager.IsKitchenOpen, Is.True, "주방 E는 요리 화면을 연다");
            var orders = UIManager.KitchenOrders;
            Assert.That(orders.TryStartCooking(orders.OrderId, BreadFlour(), GarlicIfStocked(orders), null), Is.EqualTo(CookStartResult.Started));
            UIManager.CloseKitchen();
            yield return null;
        }

        private IEnumerator CookAndCarry(Dining s)
        {
            yield return StartCooking(s);
            yield return Until(() => s.Service.MealGuidance().Contains("접시 들기"), "조리 완료");
            Assert.That(s.Service.TryInteract(), Is.True, "접시 들기");
            Assert.That(s.Kitchen.IsCarrying, Is.True);
        }

        private IEnumerator CookAndServe(Dining s, GuestAgent guest)
        {
            yield return CookAndCarry(s);
            Place(s.Player, s.Service.SeatOf(guest.VisitId).position);
            Assert.That(s.Service.TryInteract(), Is.True, "서빙");
        }

        // 마늘이 있으면 하나 넣고, 없으면 양념 없이 굽는다.
        private static string GarlicIfStocked(IKitchenOrders orders) => orders.StockOf("garlic") > 0 ? "garlic" : null;

        [UnityTest]
        public IEnumerator AManualSaveDuringServiceResumesTheSameVisitsSeatAndCooking()
        {
            TestGuestRoster.Use(guests: 2);
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 2 && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued), "두 손님 입장");
            var first = s.Guests.Agents[0];
            var second = s.Guests.Agents[1];
            yield return GreetAndSeat(s, first, 0);
            yield return CookAndServe(s, first);
            yield return GreetAndSeat(s, second, 2);
            yield return StartCooking(s);

            // found-clues·daily-income: 수동 저장은 그날 찾은 단서와 그때까지의 그날 수입을 진행에 담는다. 저장 뒤에 찾은 단서는 불러오면 없다.
            var relationship = Object.FindAnyObjectByType<RelationshipManager>();
            var economy = Object.FindAnyObjectByType<EconomyManager>();
            Assert.That(relationship.RecordClue(TestClue("line:saved")), Is.True);
            int income = economy.TodayIncome;
            Assert.That(income, Is.GreaterThan(0), "첫 손님 서빙 대금");

            // 같은 프레임에서 저장하고 값을 적어 둔다(시계가 흐르기 전).
            BasementComposition.Current.Game.SaveManual();
            Assert.That(relationship.RecordClue(TestClue("line:unsaved")), Is.True);
            var cooking = s.Kitchen.Orders.Single(o => o.State == FirstGuestOrderState.Cooking);
            Assert.That(cooking.VisitId, Is.EqualTo(second.VisitId));
            float remaining = cooking.RemainingSeconds;
            int gold = s.Kitchen.Gold, garlic = s.Kitchen.GarlicStock;
            var visits = s.Guests.Roster.Visits.Select(v => v.VisitId).ToArray();

            yield return LoadTitle();
            yield return ContinueWithoutReplayingCues(() => ReadyDay(1) && FindScene().Kitchen.Orders.Count > 0,
                "수동 저장의 영업 진행 복원", SoundCue.GuestEntered, SoundCue.CookFinished, SoundCue.Served, SoundCue.GoldEarned);
            AssertBgm("Service");
            s = FindScene();
            CollectionAssert.AreEqual(visits, s.Guests.Roster.Visits.Select(v => v.VisitId).ToArray(), "같은 방문 ID로 이어진다");
            Assert.That(s.Guests.Roster.Find(visits[0]).End, Is.EqualTo(ServiceVisitEnd.Dispatched));
            Assert.That(s.Guests.Find(visits[0]) == null || !s.Guests.Find(visits[0]).gameObject.activeSelf, Is.True, "떠난 손님은 다시 보이지 않는다");
            var seated = s.Guests.Find(visits[1]);
            Assert.That((seated.Move, seated.SeatIndex), Is.EqualTo((GuestAgent.Movement.Seated, 2)), "앉아 있던 손님은 같은 자리");
            var order = s.Kitchen.Orders.Single(o => o.VisitId == visits[1]);
            Assert.That(order.State, Is.EqualTo(FirstGuestOrderState.Cooking));
            Assert.That(order.RemainingSeconds, Is.LessThanOrEqualTo(remaining).And.GreaterThan(remaining - 1f), "조리 남은 시간 이어짐");
            yield return null;
            Assert.That(Object.FindAnyObjectByType<KitchenManager>().ShownCooking(0).State, Is.EqualTo(BurnerState.Cooking), "불러온 조리는 화구 연출도 조리 중");
            Assert.That((s.Kitchen.Gold, s.Kitchen.GarlicStock), Is.EqualTo((gold, garlic)));
            relationship = Object.FindAnyObjectByType<RelationshipManager>();
            economy = Object.FindAnyObjectByType<EconomyManager>();
            CollectionAssert.AreEqual(new[] { "line:saved" }, relationship.TodaysClues.Select(c => c.Key).ToArray(), "저장 뒤에 찾은 단서는 없다");
            Assert.That(NotebookRecord.Session.Has("clue-guest", "line:saved"), Is.True, "불러온 하루의 수첩에 그날 단서가 다시 적힌다");
            Assert.That(NotebookRecord.Session.Has("clue-guest", "line:unsaved"), Is.False);
            Assert.That(economy.TodayIncome, Is.EqualTo(income), "그날 수입은 저장 시점 값에서 잇는다(복원은 수입 아님)");

            // 이어서 서빙하고 마감하면 앞서 파견한 방문은 한 번만 정산된다.
            Place(s.Player, s.Layout.Kitchen.position);
            yield return Until(() => s.Service.MealGuidance().Contains("접시 들기"), "조리 완료");
            Assert.That(s.Service.TryInteract(), Is.True, "접시 들기");
            Place(s.Player, s.Service.SeatOf(visits[1]).position);
            Assert.That(s.Service.TryInteract(), Is.True, "서빙");
            Assert.That(economy.TodayIncome - income, Is.EqualTo(s.Kitchen.Gold - gold).And.GreaterThan(0), "불러와 이어 번 대금만 더한다");
            yield return Until(() => ClosingReached(), "마감");
            CollectionAssert.AreEquivalent(visits, Object.FindAnyObjectByType<SettlementManager>().TodayResults.Select(r => r.VisitId));
            Assert.That(s.Guests.Roster.ServedGuestCount, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator AManualSaveDuringTheMorningReportKeepsWhatWasReceivedAndPaysEachReportOnce()
        {
            // FeatureManagerMap 「저장 · F13」 보고 A·B 사례 2·3.
            var a = new VisitResult("guest-a", "visit-a", "하루", 1, "구운 빵", true, new[] { 0, 0, 0, 0, 0, 0 }, ExpeditionGrade.Success, new[] { "들풀", "들풀" });
            var b = new VisitResult("guest-b", "visit-b", "바람", 1, "구운 빵", true, new[] { 0, 0, 0, 0, 0, 0 }, ExpeditionGrade.Success, new[] { "숲버섯" });
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 59, Garlic(1), null, new[] { a, b });
            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(2), "2일차 아침");
            var settlement = Object.FindAnyObjectByType<SettlementManager>();
            // 보고 화면이 첫 보고 A를 펼치면서 확정한다(#69). B는 아직 펼치지 않았다.
            yield return Until(() => settlement.IsReportConfirmed("visit-a"), "보고 화면이 A를 확정");
            Assert.That(settlement.IsReportConfirmed("visit-b"), Is.False);
            BasementComposition.Current.Game.SaveManual();
            Assert.That(settlement.ConfirmReport("visit-b"), Is.EqualTo(ReportConfirmResult.Confirmed), "저장 뒤 B까지 받는다");

            yield return LoadTitle();
            yield return ContinueWithoutReplayingCues(() => ReadyDay(2), "수동 저장으로 2일차 아침", SoundCue.ReportStamped);
            settlement = Object.FindAnyObjectByType<SettlementManager>();
            var economy = Object.FindAnyObjectByType<EconomyManager>();
            Assert.That(BasementComposition.Current.Game.Phase, Is.EqualTo(DayPhase.MorningReport));
            AssertBgm("ReturnReport");
            Assert.That((settlement.IsReportConfirmed("visit-a"), settlement.IsReportConfirmed("visit-b")), Is.EqualTo((true, false)));
            Assert.That((economy.Materials.Count("들풀"), economy.Materials.Count("숲버섯")), Is.EqualTo((2, 0)), "A만 받은 재고");
            // seen-materials(설계 1 확인): 아침에 확정해 얻은 새 재료는 진행 칸 없이도 불러올 때 보고 재확정으로 기록에 다시 남는다.
            CollectionAssert.AreEqual(new[] { "들풀" }, economy.SeenMaterials.ToArray());
            Assert.That(settlement.IsNewMaterial("들풀"), Is.True, "판별은 일차 시작 기록 기준이라 불러와도 처음 얻는 재료");
            yield return ConfirmMorningReport();
            CollectionAssert.AreEqual(new[] { "들풀", "숲버섯" }, economy.SeenMaterials.ToArray());
            Assert.That((economy.Materials.Count("들풀"), economy.Materials.Count("숲버섯")), Is.EqualTo((2, 1)), "B는 한 번만 더해진다");
            // 층 진행도 보고마다 한 번씩: 1층 성공 A·B 두 번으로 2층이 열리고, A가 1층의 미확인 축(독·체력)을 공개했다.
            Assert.That(settlement.OpenFloors, Is.EqualTo(2), "다시 불러와도 A를 두 번 세지 않는다");
            Assert.That(settlement.FloorOutcomeOf("visit-a").Revealed, Is.EqualTo(new[] { "독", "체력" }));
            Assert.That((settlement.FloorOutcomeOf("visit-b").Revealed.Count, settlement.FloorOutcomeOf("visit-b").OpenedFloor), Is.EqualTo((0, (int?)2)));

            // 준비 단계에서 저장하고 불러오면 준비 단계에서 이어지고 다시 받지 않는다.
            BasementComposition.Current.Game.SaveManual();
            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(2), "수동 저장으로 2일차 준비");
            economy = Object.FindAnyObjectByType<EconomyManager>();
            Assert.That(BasementComposition.Current.Game.Phase, Is.EqualTo(DayPhase.Preparation));
            AssertBgm("Preparation");
            Assert.That((economy.Materials.Count("들풀"), economy.Materials.Count("숲버섯")), Is.EqualTo((2, 1)));
        }

        [UnityTest]
        public IEnumerator SpicesBoughtInPreparationAndFloorProgressCarryToTheNextDay()
        {
            // shop-economy·floor-progress 명세: 준비 단계에서 산 양념과 아침 보고의 층 진행이 정산을 거쳐 다음 일차 자동 슬롯에 남는다.
            TestGuestRoster.Use(guests: 1);
            var report = new VisitResult("guest-a", "visit-a", "하루", 1, "구운 빵", true, new[] { 0, 0, 0, 0, 1, 0 }, ExpeditionGrade.Success, new string[0]);
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 59, Garlic(1), null, new[] { report });
            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(2), "2일차 아침");
            var economy = Object.FindAnyObjectByType<EconomyManager>();
            var salt = new System.Collections.Generic.Dictionary<string, int> { ["salt"] = 2 };
            AssertBgm("ReturnReport");
            Assert.That(economy.Buy(salt).Result, Is.EqualTo(PurchaseResult.MarketClosed), "아침 보고 중에는 시장이 닫혀 있다");
            yield return ConfirmMorningReport();
            AssertBgm("Preparation");
            var bought = economy.Buy(salt);
            Assert.That((bought.Result, bought.Gold, economy.SpiceCount("salt")), Is.EqualTo((PurchaseResult.Purchased, 55, 2)));
            Assert.That(FindScene().Kitchen.Gold, Is.EqualTo(55), "주방은 경제의 금화를 그대로 본다");

            yield return OpenDoorAndStartService();
            AssertBgm("Service");
            Assert.That(economy.Buy(salt).Result, Is.EqualTo(PurchaseResult.MarketClosed), "영업 중 구매");
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "손님 입장");
            yield return GreetAndSeat(s, s.Guests.Agents[0], 0);
            yield return CookAndServe(s, s.Guests.Agents[0]);
            int goldAfterService = economy.Gold;
            Assert.That(goldAfterService, Is.GreaterThan(55));
            yield return Until(() => ClosingReached(), "마감");
            AssertBgm("Close");
            yield return EndDayByGuestbook();
            yield return Until(() => ReadyDay(3), "3일차");

            Assert.That(new FirstServiceSaveStore(directory).TryLoad(FirstServiceSaveSlot.Auto, out var next), Is.True);
            Assert.That((next.Day, next.Gold), Is.EqualTo((3, goldAfterService)));
            Assert.That(next.Spices.Single(x => x.Id == "salt").Count, Is.EqualTo(2), "산 소금(영업에서 쓰지 않음)");
            Assert.That((next.Floors.OpenFloors, next.Floors.DeepestWins), Is.EqualTo((1, 1)));
            Assert.That(next.Floors.Revealed.Single().Axes, Is.EqualTo(new[] { "독", "체력" }), "부족했던 체력부터, 남은 칸은 독");
            Assert.That(Object.FindAnyObjectByType<EconomyManager>().SpiceCount("salt"), Is.EqualTo(2), "다음 날 경제가 저장된 양념으로 열린다");
            Assert.That(Object.FindAnyObjectByType<SettlementManager>().IsRiskRevealed(1, "체력"), Is.True);
        }

        [UnityTest]
        public IEnumerator TheDemoEndingKeepsTheDayStartAndReplayingItOverwritesNoSlot()
        {
            TestGuestRoster.Use(guests: 1);
            TestGuestRoster.UseDemoEnding(1);
            yield return StartFromTitle();
            yield return ServeTheOnlyGuestAndSettle();
            yield return Until(() => BasementComposition.Current.Game.Phase == DayPhase.DemoEnding, "데모 엔딩");
            yield return null;
            AssertBgm("Close");
            Assert.That(UnityEngine.Object.FindAnyObjectByType<DOB.UI.ServiceHudView>().GetComponent<CanvasGroup>().alpha, Is.Zero, "데모 엔딩 위로 영업 HUD가 보이지 않는다");
            var saves = new FirstServiceSaveStore(directory);
            Assert.That(saves.TryLoad(FirstServiceSaveSlot.DemoComplete, out var demo), Is.True, "엔딩을 본 일차의 시작 보관");
            Assert.That((demo.Day, demo.Gold, demo.Progress), Is.EqualTo((1, 50, (DayProgress)null)));
            Assert.That(saves.TryLoad(FirstServiceSaveSlot.Auto, out var auto) && auto.Day == 2, Is.True, "정산은 평소처럼 다음 일차를 자동 저장");
            string autosave = System.IO.Path.Combine(directory, "autosave.json");
            byte[] autoBytes = System.IO.File.ReadAllBytes(autosave);

            // 데모 완료 슬롯으로 그 하루를 다시 플레이하면 마감 뒤 다음 일차 없이 끝나고 어떤 슬롯도 바뀌지 않는다.
            yield return LoadTitle();
            Assert.That(BasementComposition.EnterDay(demo), Is.True);
            yield return Until(() => ReadyDay(1), "데모 완료 슬롯으로 1일차");
            // 데모 완료 슬롯 다시 하기는 1일차여도 준비 없이 영업으로 바로 연다(문 열기 없음).
            Assert.That(BasementComposition.Current.Game.Phase, Is.EqualTo(DayPhase.Service), "완료 슬롯 재플레이는 영업 직행");
            Assert.That(FindScene().Kitchen.Gold, Is.EqualTo(50));
            Assert.Throws<System.IO.IOException>(() => BasementComposition.Current.Game.SaveManual());
            // ESC 저장을 고르면 칸 목록 대신 데모 다시 하기 전용 안내가 나온다 (manual-save-notice).
            yield return Press(Key.Escape);
            yield return Click("Save");
            Assert.That(PauseMenuText(), Does.Contain("데모 다시 하기에서는 저장할 수 없어요"));
            Assert.That(FindActiveButton("SaveSlot1"), Is.Null, "칸을 고르지 않는다");
            yield return Press(Key.Escape);
            Assert.That(BasementPauseMenu.IsPaused, Is.False);
            yield return ServeTheOnlyGuestAndSettle();
            yield return Until(() => BasementComposition.Current.Game.Phase == DayPhase.DemoEnding, "다시 플레이한 하루도 엔딩");
            CollectionAssert.AreEqual(autoBytes, System.IO.File.ReadAllBytes(autosave), "자동 슬롯 그대로");
            Assert.That(System.IO.File.Exists(System.IO.Path.Combine(directory, "manual.json")), Is.False);
            Assert.That(BasementComposition.Current.Game.Day, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator TheSaveMenuSaysWhenTheSaveIsFromAndTheSlotsSayWhatTheyHold()
        {
            // manual-save-notice 명세 (이슈 #64 10번): 영업 중은 지금 진행, 마감은 다음 일차 시작. 슬롯·불러오기·타이틀 복귀도 저장 시점을 말한다.
            TestGuestRoster.Use(guests: 1);
            yield return StartFromTitle();
            yield return Press(Key.Escape);
            yield return Click("Save");
            Assert.That(PauseMenuText(), Does.Contain("지금 진행(1일차 영업 중)을 저장합니다"));
            Assert.That(PauseMenuText(), Does.Not.Contain("일차 시작 시점부터"));
            yield return Click("SaveSlot1");

            yield return Click("Load");
            Assert.That(PauseMenuText(), Does.Contain("1일차 영업 중"), "수동 칸은 누른 시점의 단계");
            Assert.That(PauseMenuText(), Does.Contain("1일차 시작"), "자동 칸은 일차 시작");
            yield return Click("Manual");
            Assert.That(PauseMenuText(), Does.Contain("1일차 영업 중(으)로 돌아갑니까"));
            yield return Click("CancelLoad");
            yield return Click("Back");
            yield return Click("Exit");
            Assert.That(PauseMenuText(), Does.Contain("가장 최근 저장인 1일차 영업 중부터"));
            yield return Click("CancelExit");
            yield return Press(Key.Escape);
            Assert.That(BasementPauseMenu.IsPaused, Is.False);

            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "손님 입장");
            yield return GreetAndSeat(s, s.Guests.Agents[0], 0);
            yield return CookAndServe(s, s.Guests.Agents[0]);
            yield return Until(() => ClosingReached(), "마감");
            Assert.That(BasementComposition.Current.Game.Phase, Is.EqualTo(DayPhase.Closing));
            yield return Press(Key.Escape);
            yield return Click("Save");
            Assert.That(PauseMenuText(), Does.Contain("오늘 영업을 정산하고 2일차 시작을 저장합니다"));
            yield return Press(Key.Escape);
            yield return Press(Key.Escape);
        }

        // ESC 메뉴에 지금 보이는 글(제목·안내·단추)을 모은다.
        private static string PauseMenuText() => string.Join("\n", Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None)
            .Where(t => t.isActiveAndEnabled && t.GetComponentInParent<PauseMenuView>()).Select(t => t.text));

        private IEnumerator ServeTheOnlyGuestAndSettle()
        {
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "손님 입장");
            yield return GreetAndSeat(s, s.Guests.Agents[0], 0);
            yield return CookAndServe(s, s.Guests.Agents[0]);
            yield return Until(() => ClosingReached(), "마감");
            yield return EndDayByGuestbook();
        }

        [UnityTest]
        public IEnumerator ServiceScreenFeedsReadTheRealOrdersBurnerMoodsAndPrompt()
        {
            // service-presentation-feeds 명세: 화면 Presenter 없이 UIManager에 연결된 제공자 값을 직접 읽는다.
            TestGuestRoster.Use(guests: 2);
            yield return StartFromTitle();
            var s = FindScene();
            var status = UIManager.ServiceStatus;
            var burners = UIManager.KitchenBurners;
            var orders = UIManager.KitchenOrders;
            var moods = UIManager.GuestMoods;
            var prompt = UIManager.InteractionPrompt;
            Assert.That(new object[] { status, burners, orders, moods, prompt }, Has.All.Not.Null, "영업 중 다섯 제공자 연결");
            Assert.That(status.Day, Is.EqualTo(1));
            yield return Until(() => s.Guests.Agents.Count == 2 && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued), "두 손님 입장");
            var first = s.Guests.Agents[0];
            var second = s.Guests.Agents[1];
            Assert.That(status.GuestsArrived, Is.EqualTo(2));
            Assert.That(moods.StateAt(0), Is.EqualTo(GuestMoodState.Waiting));
            Assert.That(moods.PatienceLeftAt(0), Is.InRange(0.01f, 1f));
            Assert.That(moods.WaitScoreAt(0), Is.EqualTo(s.Guests.Roster.WaitScoreNow(s.Guests.Roster.Find(first.VisitId))));

            yield return GreetAndSeat(s, first, 0);
            yield return GreetAndSeat(s, second, 2);
            Assert.That(status.OrderCount, Is.EqualTo(2));
            Assert.That((status.OrderIdAt(0), status.OrderIdAt(1)), Is.EqualTo((first.VisitId, second.VisitId)), "착석 순서");
            Place(s.Player, s.Layout.Kitchen.position);
            Assert.That((prompt.Target, prompt.Action), Is.EqualTo((s.Layout.Kitchen, "재료 확인")));

            yield return StartCooking(s);
            Assert.That((status.StateAt(0), status.StateAt(1)), Is.EqualTo((OrderTicketState.Cooking, OrderTicketState.Waiting)));
            Assert.That((burners.Count, burners.StateAt(0), burners.DishIdAt(0), burners.CookSecondsAt(0)), Is.EqualTo((1, BurnerState.Cooking, "Bread", 6f)), "시작 화구는 한 칸");
            Assert.That(orders.OrderId, Is.EqualTo(first.VisitId), "빈 화구가 없으면 조리 중이 대기보다 먼저");
            int garlic = orders.StockOf("garlic");
            Assert.That(orders.TryStartCooking(second.VisitId, BreadFlour(), GarlicIfStocked(orders), null), Is.EqualTo(CookStartResult.BurnerBusy));
            Assert.That(orders.TryPickUp(first.VisitId), Is.EqualTo(PickUpResult.NotCooked));
            Assert.That((orders.StockOf("garlic"), status.HeldOrderId), Is.EqualTo((garlic, (string)null)), "거절이면 그대로");

            yield return Until(() => burners.StateAt(0) == BurnerState.Done, "완성");
            Assert.That((orders.OrderId, orders.State), Is.EqualTo((first.VisitId, (FirstGuestOrderState?)FirstGuestOrderState.Ready)));
            Assert.That(prompt.Action, Is.EqualTo("접시 들기"));
            Assert.That(orders.TryPickUp(first.VisitId), Is.EqualTo(PickUpResult.PickedUp));
            Assert.That((status.HeldOrderId, status.HeldDishId), Is.EqualTo((first.VisitId, "Bread")));
            Assert.That(orders.TryPickUp(first.VisitId), Is.EqualTo(PickUpResult.AlreadyHolding));
            Assert.That(orders.TryStartCooking(second.VisitId, BreadFlour(1), GarlicIfStocked(orders), null), Is.EqualTo(CookStartResult.WrongIngredients));
            Assert.That(s.Kitchen.Orders.Single(o => o.VisitId == second.VisitId).State, Is.EqualTo(FirstGuestOrderState.Waiting));
            Assert.That(orders.TryStartCooking(second.VisitId, BreadFlour(), GarlicIfStocked(orders), null), Is.EqualTo(CookStartResult.Started), "접시를 들면 칸이 빈다");

            int gold = status.Gold;
            // 요리 화면의 예상 대금은 화면이 다루는 주문(둘째 손님) 기준이라, 서빙하는 첫 손님의 대금은 같은 식으로 따로 구한다.
            var market = MarketRules.Load();
            int price = PriceJudge.Payment(market, 8, s.Guests.FlavorScoreFor(market, s.Guests.Roster.Find(first.VisitId).GuestId, "구운 빵", new[] { "마늘" }), 1);
            Assert.That(orders.Preview(second.VisitId, BreadFlour(), "garlic", null).Price, Is.EqualTo(PriceJudge.Payment(market, 8, s.Guests.FlavorScoreFor(market, s.Guests.Roster.Find(second.VisitId).GuestId, "구운 빵", new[] { "마늘" }), 1)));
            var seat = s.Service.SeatOf(first.VisitId);
            Place(s.Player, seat.position);
            Assert.That((prompt.Target, prompt.Action), Is.EqualTo((seat, "서빙")));
            Assert.That(s.Service.TryInteract(), Is.True, "[E] 표시와 같은 판정으로 실제 서빙");
            Assert.That(status.Gold, Is.EqualTo(gold + price));
            Assert.That((status.OrderCount, status.OrderIdAt(0), status.HeldOrderId), Is.EqualTo((1, second.VisitId, (string)null)));
            Assert.That(moods.StateAt(0), Is.EqualTo(GuestMoodState.Served));
            yield return Until(() => moods.StateAt(0) != GuestMoodState.Served, "기쁨 표정 시간이 지남");
            Assert.That(moods.StateAt(0), Is.EqualTo(GuestMoodState.Leaving).Or.EqualTo(GuestMoodState.None));
            int taste = s.Guests.Roster.Find(first.VisitId).TasteScore ?? 0;
            // 싫어하는 맛이 마늘 구운 빵에 들었으면 입맛 점수와 관계없이 싫음이다(disliked-taste). 무작위 손님이라 둘 다 나올 수 있다.
            bool disliked = s.Guests.DislikesOf(s.Guests.Roster.Find(first.VisitId).GuestId)
                .Intersect(TasteJudge.DishFlavors(Resources.Load<TasteRules>(TasteRules.ResourceName), "구운 빵", new[] { "마늘" })).Any();
            Assert.That(moods.ReactionAt(0), Is.EqualTo(disliked ? TasteReaction.Dislike
                : taste > 0 ? TasteReaction.Like : taste < 0 ? TasteReaction.Dislike : TasteReaction.Neutral));

            yield return LoadTitle();
            Assert.That(new object[] { UIManager.ServiceStatus, UIManager.KitchenBurners, UIManager.KitchenOrders, UIManager.GuestMoods, UIManager.InteractionPrompt },
                Has.All.Null, "영업이 꺼지면 모두 해제");
        }

        [UnityTest]
        public IEnumerator ServedMoodStopsForPauseAndBehindTheKitchenScreen()
        {
            // served-mood-timer 명세 (PR #58): 서빙 기쁨 표정은 ESC에서 멈춘다. 화면 정지(F2, 2026-12-02): 요리 화면 뒤에서도 멈추고 닫으면 이어진다.
            // 손님 이동은 화면이 열린 동안 멈춘다.
            TestGuestRoster.Use(guests: 2);
            yield return StartFromTitle();
            var s = FindScene();
            var moods = UIManager.GuestMoods;
            yield return Until(() => s.Guests.Agents.Count == 2 && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued), "두 손님 입장");
            var first = s.Guests.Agents[0];
            var queued = s.Guests.Agents[1];
            yield return GreetAndSeat(s, first, 0);
            yield return CookAndServe(s, first);
            Assert.That(moods.StateAt(0), Is.EqualTo(GuestMoodState.Served));
            float moodSeconds = s.Guests.ServedMoodSeconds;

            yield return Press(Key.Escape);
            Assert.That(Time.timeScale, Is.Zero);
            yield return new WaitForSecondsRealtime(moodSeconds + 0.5f);
            Assert.That(moods.StateAt(0), Is.EqualTo(GuestMoodState.Served), "일시 정지 중에는 표정 시간이 멈춘다");
            yield return Press(Key.Escape);
            Assert.That(Time.timeScale, Is.GreaterThan(0f));

            Assert.That(UIManager.OpenKitchen(0), Is.True);
            yield return null;
            Vector3 queuedAt = queued.transform.position, leavingAt = first.transform.position;
            yield return new WaitForSeconds(moodSeconds + 0.5f);
            Assert.That(UIManager.IsKitchenOpen, Is.True, "요리 화면이 열린 채");
            Assert.That(moods.StateAt(0), Is.EqualTo(GuestMoodState.Served), "요리 화면 뒤에서는 표정 시간이 멈춘다");
            Assert.That(Vector3.Distance(queued.transform.position, queuedAt), Is.LessThan(0.01f), "줄 선 손님은 움직이지 않는다");
            Assert.That(Vector3.Distance(first.transform.position, leavingAt), Is.LessThan(0.01f), "떠나는 손님도 움직이지 않는다");
            UIManager.CloseKitchen();
            yield return Until(() => moods.StateAt(0) != GuestMoodState.Served, "닫으면 표정 시간이 이어진다");
        }

        [UnityTest]
        public IEnumerator ASentHomeGuestLeavesDispleased()
        {
            TestGuestRoster.Use(guests: 2);
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 2 && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued), "두 손님 입장");
            // 1일차 첫 손님은 돌려보낼 수 없으므로 둘째 손님을 돌려보낸다.
            yield return Greet(s, s.Guests.Agents[1]);
            Assert.That(UIManager.InteractionPrompt.Target, Is.Null, "대화 중에는 대상이 없다");
            yield return Click("SendHomeButton");
            yield return Click("YesButton");
            var moods = UIManager.GuestMoods;
            Assert.That((moods.StateAt(1), moods.ReactionAt(1)), Is.EqualTo((GuestMoodState.Leaving, TasteReaction.Dislike)));
            Assert.That(moods.EndAt(1), Is.EqualTo(ServiceVisitEnd.SentHome));
            // 떠난 이유별 한마디 (홍준우 2026-11-30, #85 EndAt): 돌려보낸 손님은 맛 소감 대신 돌려보냄 문장
            yield return Until(() => Object.FindObjectsByType<GuestBubbleView>()
                .Any(b => b.GetComponentsInChildren<TMPro.TMP_Text>().Any(t => t.text.Contains("오늘은 그냥 갈게요"))), "돌려보냄 한마디");
        }

        // screen-time-pause (F2, 2026-12-02): 맞이 대화 중에는 대기 시간이 멈춰 한도를 넘겨 열어 두어도 떠나지 않는다(2026-11-27 맞이 중 대기 이탈을 대체).
        // 「따라오세요」를 고르면 이탈 시계가 0부터 다시 시작하고, 줌아웃이 끝난 뒤부터 흐른다.
        [UnityTest]
        public IEnumerator AGuestBeingGreetedNeverWaitsOutAndFollowingRestartsTheLeaveClock()
        {
            // 둘째 손님은 이 테스트 동안 들어오지 않게 간격을 길게 둔다.
            const float leaveAfter = 12f;
            TestGuestRoster.Use(guests: 2, arrivalSeconds: 120f, leaveAfter: leaveAfter);
            yield return StartFromTitle();
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "첫 손님 줄 섬");
            var guest = s.Guests.Agents[0];
            var visit = s.Guests.Roster.Find(guest.VisitId);
            yield return Greet(s, guest);
            float greetedAt = visit.FrontWaitSeconds;
            // 맞이를 시작했을 때 남은 대기보다 오래 응대 화면을 열어 둔다.
            yield return new WaitForSeconds(leaveAfter - greetedAt + 0.5f);
            Assert.That(visit.End, Is.EqualTo(ServiceVisitEnd.None), "맞이 중에는 떠나지 않는다");
            Assert.That(visit.FrontWaitSeconds, Is.EqualTo(greetedAt), "맞이 중에는 앞 구간이 멈춘다");
            Assert.That(s.Hud.Dialogue.BlocksWorldInput, Is.True, "응대 화면이 그대로 열려 있다");

            yield return Click("FollowButton");
            Assert.That((visit.Followed, visit.WaitSeconds), Is.EqualTo((true, 0f)), "따라오세요에서 이탈 시계가 0부터");
            Assert.That(s.Service.IsCloseUp, Is.True, "줌아웃 중");
            yield return null;
            Assert.That(visit.WaitSeconds, Is.Zero, "줌아웃이 끝날 때까지는 멈춘다");
            yield return Until(() => !s.Service.IsCloseUp, "줌아웃 끝");
            yield return Until(() => visit.WaitSeconds > 0f, "줌아웃 뒤 이탈 시계가 흐른다");
            Assert.That(visit.End, Is.EqualTo(ServiceVisitEnd.None));
        }

        // kitchen-burners: 시작 1칸, 준비 단계에서만 💡 금화 60으로 두 번째 화구를 산다. 산 화구는 수동 저장을 불러와도 남고, 영업에서 두 칸이 된다.
        [UnityTest]
        public IEnumerator ASecondBurnerIsBoughtInPreparationAndSurvivesAManualSave()
        {
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 70, Garlic(1));
            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(2), "이어하기로 2일차 진입");
            var game = BasementComposition.Current.Game;
            var economy = Object.FindAnyObjectByType<EconomyManager>();
            Assert.That((game.OwnedBurners, game.NextBurnerPrice), Is.EqualTo((1, (int?)60)));
            Assert.That(game.TryBuyBurner(), Is.EqualTo(PurchaseResult.MarketClosed), "아침 보고 중에는 살 수 없다");
            yield return ConfirmMorningReport();
            Assert.That(game.Phase, Is.EqualTo(DayPhase.Preparation));
            var layout = Object.FindAnyObjectByType<RestaurantLayout>();
            Assert.That(layout.BurnerVisual(1).gameObject.activeSelf, Is.False, "사기 전 두 번째 화구 외형은 숨김");
            Assert.That(game.TryBuyBurner(), Is.EqualTo(PurchaseResult.Purchased));
            Assert.That(layout.BurnerVisual(1).gameObject.activeSelf, Is.True, "사면 바로 보인다");
            Assert.That((game.OwnedBurners, economy.Gold, game.NextBurnerPrice), Is.EqualTo((2, 10, (int?)null)));
            Assert.That(game.TryBuyBurner(), Is.EqualTo(PurchaseResult.NotForSale), "최대 화구");
            Assert.That(economy.Gold, Is.EqualTo(10));

            game.SaveManual();
            yield return LoadTitle();
            yield return Click("ContinueButton");
            yield return Until(() => ReadyDay(2), "수동 저장 이어하기");
            game = BasementComposition.Current.Game;
            Assert.That((game.Phase, game.OwnedBurners), Is.EqualTo((DayPhase.Preparation, 2)), "산 화구는 불러와도 남는다");
            layout = Object.FindAnyObjectByType<RestaurantLayout>();
            Assert.That(Enumerable.Range(0, 2).All(i => layout.BurnerVisual(i).gameObject.activeSelf), Is.True, "불러오면 두 화구 외형이 보인다");
            yield return OpenDoorAndStartService();
            yield return Until(() => UIManager.KitchenBurners != null, "영업 화구 표시 연결");
            Assert.That(UIManager.KitchenBurners.Count, Is.EqualTo(2));
            Assert.That(UIManager.KitchenBurners.BurnerAt(1).position, Is.Not.EqualTo(UIManager.KitchenBurners.BurnerAt(0).position), "두 칸의 표시 위치가 겹치지 않는다");
            Assert.That(UIManager.KitchenBurners.BurnerAt(1), Is.SameAs(layout.BurnerVisual(1)), "두 번째 화구 배지는 두 번째 화구 외형 위치");
        }

        [UnityTest]
        public IEnumerator OpeningTheTitleSelectsItsOwnMusic()
        {
            yield return LoadTitle();
            Assert.That(AssertBgm("Title").clip.name, Is.EqualTo("BGM_Title"));
        }

        // 의사코드: Additive 조합에서 영업 클립을 확인 → 같은 영업 단계 재요청은 재시작하지 않음 → 타이틀 복귀 시 같은 소스에서 타이틀 곡 재생.
        // 성공 결과별 효과음 횟수와 ESC 일시 정지 음량도 검사한다.
        [UnityTest]
        public IEnumerator SoundsFollowOnlySuccessesAndEachSceneKeepsOneBgm()
        {
            var played = new System.Collections.Generic.List<SoundCue>();
            void Record(SoundCue cue) => played.Add(cue);
            int Count(SoundCue cue) => played.Count(c => c == cue);
            SoundManager.Played += Record;
            try
            {
                TestGuestRoster.Use(guests: 2);
                yield return StartFromTitle();
                var source = AssertBgm("Service");
                var s = FindScene();
                yield return Until(() => s.Guests.Agents.Count == 2 && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued), "두 손님 입장");
                Assert.That(Count(SoundCue.GuestEntered), Is.EqualTo(2));

                yield return GreetAndSeat(s, s.Guests.Agents[0], 0);
                yield return CookAndCarry(s);
                Assert.That(Count(SoundCue.CookFinished), Is.EqualTo(1));
                Place(s.Player, s.Layout.GetSeat(2).position);
                Assert.That(s.Service.TryInteract(), Is.False, "빈 자리 서빙");
                Assert.That((Count(SoundCue.Served), Count(SoundCue.GoldEarned)), Is.EqualTo((0, 0)), "실패한 서빙은 소리 없음");
                Place(s.Player, s.Layout.GetSeat(0).position);
                Assert.That(s.Service.TryInteract(), Is.True);
                Assert.That((Count(SoundCue.Served), Count(SoundCue.GoldEarned)), Is.EqualTo((1, 1)));

                float bgm = GameSettings.GetVolume(GameSettings.Volume.Bgm);
                yield return Press(Key.Escape);
                Assert.That(Time.timeScale, Is.Zero);
                yield return null;
                Assert.That(SoundManager.BgmVolume, Is.EqualTo(bgm * SoundCatalog.Load().PauseBgmScale).Within(1e-4f));
                yield return Press(Key.Escape);
                yield return null;
                Assert.That(SoundManager.BgmVolume, Is.EqualTo(bgm).Within(1e-4f));
                Assert.That(SoundCatalog.Load().Validate(), Is.Null);
                source.Pause();
                int pausedSample = source.timeSamples;
                SoundManager.PlayPhaseBgm(DayPhase.Service);
                Assert.That(source.isPlaying, Is.False, "같은 단계 재요청으로 소스를 다시 틀지 않는다");
                Assert.That(source.timeSamples, Is.EqualTo(pausedSample), "재생 위치를 보존한다");
                source.UnPause();
                yield return LoadTitle();
                Assert.That(AssertBgm("Title"), Is.SameAs(source), "씬 전환 전과 같은 소스를 쓴다");
                Assert.That(source.clip.name, Is.EqualTo("BGM_Title"), "영업곡을 타이틀 전용곡으로 교체한다");
            }
            finally
            {
                SoundManager.Played -= Record;
            }
        }

        // 이어하기 버튼부터 저장된 주문·보고가 돌아올 때까지 이전 방문과 보상에서 이미 울린 효과음을 기록한다.
        private static IEnumerator ContinueWithoutReplayingCues(System.Func<bool> restored, string step, params SoundCue[] pastCues)
        {
            var played = new System.Collections.Generic.List<SoundCue>();
            SoundManager.Played += played.Add;
            try
            {
                yield return Click("ContinueButton");
                yield return Until(restored, step);
            }
            finally
            {
                SoundManager.Played -= played.Add;
            }
            Assert.That(played.Where(cue => pastCues.Contains(cue)), Is.Empty, step + " 중에 이전 성공음을 되풀이하지 않는다");
        }

        private static AudioSource AssertBgm(string expectedTrack)
        {
            var managers = Object.FindObjectsByType<SoundManager>(FindObjectsSortMode.None);
            Assert.That(managers.Length, Is.EqualTo(1), "씬을 함께 열어도 SoundManager는 하나다");
            var sources = managers[0].GetComponents<AudioSource>();
            Assert.That(sources.Count(source => source.loop), Is.EqualTo(1), "반복 재생하는 BGM 소스");
            Assert.That(sources.Count(source => !source.loop), Is.EqualTo(1), "효과음 전용 소스");
            var bgm = sources.Single(source => source.loop);
            Assert.That(SoundManager.CurrentTrack, Is.EqualTo(expectedTrack));
            var clip = SoundCatalog.Load().TrackClip(expectedTrack);
            Assert.That(clip, Is.Not.Null, expectedTrack);
            Assert.That(bgm.clip, Is.EqualTo(clip), "BGM 소스에 연결된 클립");
            return bgm;
        }

        // 부수 효과가 있는 요청은 성공할 때까지 프레임마다 한 번씩만 보낸다.
        private static IEnumerator Retry(System.Func<bool> request, string step)
        {
            float deadline = Time.realtimeSinceStartup + 40f;
            bool done = false;
            while (!(done = request()) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(done, Is.True, step);
        }
    }
}
#endif
