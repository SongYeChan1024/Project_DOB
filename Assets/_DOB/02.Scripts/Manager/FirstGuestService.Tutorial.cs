// FirstGuestService.Tutorial — 0일차 연습 전용 단계 잠금과 안내 대상 조회. 메인 파일은 이 파일의 훅만 부른다.
// 호출자: 총괄(SetTutorialMode·TryGetTutorialGuide·TutorialOrdinal), FirstGuestService(CanSendHome·NearestQueued·RequestFollow 훅).
// 의사코드 (송예찬 2026-12-02):
//   튜토리얼 모드에서는 그날 입장 순서 0·1·2번 방문이 연습 손님이다.
//   첫 손님이 착석하기 전(입구·맞이·안내 단계)에는 그 손님만 맞이할 수 있고 돌려보내기를 숨긴다.
//   첫 손님의 ‘따라오세요’는 대사 단서가 있으면 하나 이상, 외형 단서가 있으면 하나 이상 찾은 뒤에만 받는다(없는 쪽은 건너뛴다).
//   TryGetTutorialGuide: 첫 손님은 입구의 손님 → 대사창 전체 → 초상 → 따라오세요 → 가장 가까운 빈 자리 순으로 강조한다.
//   둘째 손님은 응대 화면에서 입력 없이 기준 시간이 지나고 외형 단서를 못 찾았을 때만 초상을 강조한다. 셋째와 주방·서빙 구간은 없음.
//   판정은 방문 원고의 실제 발견 기록(IsDiscovered)과 명단 단계로 한다.
using DOB.Define;
using DOB.Systems;
using UnityEngine;

namespace DOB.Manager
{
    public sealed partial class FirstGuestService
    {
        /// <summary>0일차 둘째 손님에게 외형 강조를 띄우기까지 입력 없이 기다리는 시간(초). 💡 가안, 첫영업장면연출 「손님 2 · 같이 하기」.</summary>
        [Min(0.1f), SerializeField] private float tutorialIdleHintSeconds = 15f;
        private bool tutorialMode;

        // 0일차 연습은 첫 손님만 돌려보내기를 막는다(🟡 노션 카드 01 E3 해석 확인 전). 연습이 아니면 null(본영업 규칙).
        private bool? TutorialSendHome => tutorialMode ? !(greeting && greeting == TutorialAgent(0)) : (bool?)null;

        /// <summary>마감 안내용: 식당의 방명록 물건. 식당이 연결되지 않았으면 null.</summary>
        public Transform GuestbookObject => layout ? layout.Guestbook : null;

        // 첫 손님이 앉기 전에는 그 손님만 맞이한다.
        private bool TutorialBlocksGreeting(GuestAgent agent) => FirstGuestLocked && agent != TutorialAgent(0);

        // 첫 손님은 실제로 단서를 찾아야 안내를 받는다. 해당 단서가 없는 경로는 건너뛴다. 막지 않으면 null.
        private string TutorialFollowBlock()
        {
            if (!greeting || greeting != TutorialAgent(0) || greeting.Visit == null) return null;
            if (Unfound(greeting.Visit, DialogueClueChannel.Dialogue)) return "먼저 손님의 말에서 단서가 될 말을 찾아 눌러 보세요.";
            if (Unfound(greeting.Visit, DialogueClueChannel.Observation)) return "손님의 장비와 표정도 살펴보세요.";
            return null;
        }

        /// <summary>0일차 연습 모드를 켜고 끈다. 총괄이 영업을 열기 전에 부른다.</summary>
        public void SetTutorialMode(bool on) => tutorialMode = on;
        public bool IsTutorialMode => tutorialMode;
        /// <summary>연습 첫 손님(그날 첫 입장)의 방문 ID. 연습 모드가 아니거나 아직 입장 전이면 null.</summary>
        public string TutorialFirstVisitId => TutorialAgent(0) is GuestAgent a && a ? a.VisitId : null;
        /// <summary>지금 응대 화면이 다루는 방문 ID. 응대 중이 아니면 null.</summary>
        public string GreetingVisitId => greeting ? greeting.VisitId : null;
        /// <summary>연습 손님 순번(입장 순서 0·1·2). 연습 모드가 아니거나 연습 손님이 아니면 -1.</summary>
        public int TutorialOrdinal(string visitId)
        {
            if (!tutorialMode || !guests || string.IsNullOrEmpty(visitId)) return -1;
            for (int i = 0; i < guests.Agents.Count && i < 3; i++)
                if (guests.Agents[i] && guests.Agents[i].VisitId == visitId) return i;
            return -1;
        }
        private GuestAgent TutorialAgent(int ordinal) =>
            tutorialMode && guests && ordinal < guests.Agents.Count ? guests.Agents[ordinal] : null;
        // 첫 손님이 아직 앉기 전이면 단계 잠금 중이다.
        private bool FirstGuestLocked => TutorialAgent(0) is GuestAgent first && first && Roster?.Find(first.VisitId) is ServiceVisit v
            && (v.Stage == ServiceVisitStage.AtEntrance || v.Stage == ServiceVisitStage.Greeting || v.Stage == ServiceVisitStage.Guided);

        // 그 경로의 단서가 있는데 하나도 못 찾았다. 단서가 없으면(무위험·외형 보정 없음) 막지 않는다.
        private static bool Unfound(GuestDialogueVisit visit, DialogueClueChannel channel)
        {
            bool any = false;
            foreach (var clue in visit.Clues)
            {
                if (clue.Channel != channel) continue;
                if (visit.IsDiscovered(clue.Key)) return false;
                any = true;
            }
            return any;
        }

        /// <summary>
        /// 0일차 안내가 지금 강조할 대상과 하단 문구. 월드 대상(손님·자리) 또는 화면 대상(대사창·초상·버튼) 중 하나를 채운다.
        /// 연습 모드가 아니거나 강조할 것이 없으면(셋째 손님, 주방·서빙 구간, 줌·전환 중) false.
        /// </summary>
        public bool TryGetTutorialGuide(out Transform world, out RectTransform ui, out string text)
        {
            world = null; ui = null; text = null;
            if (!tutorialMode || !layout || Roster == null || KitchenIsOpen?.Invoke() == true)
                return false;
            if (greeting)
            {
                var visit = greeting.Visit;
                if (visit == null || !dialogue.IsVisitOpen) return false;
                int ordinal = TutorialOrdinal(greeting.VisitId);
                if (ordinal == 0)
                {
                    if (Unfound(visit, DialogueClueChannel.Dialogue))
                    {
                        ui = dialogue.DialogueArea;
                        text = "손님 말 속 단서로 탐험에서 만날 위험을 짐작해요. 단서가 될 말을 눌러 보세요.";
                    }
                    else if (Unfound(visit, DialogueClueChannel.Observation))
                    {
                        ui = dialogue.PortraitArea;
                        text = "차림새에도 위험을 짐작할 단서가 있어요. 장비와 표정을 살펴보세요.";
                    }
                    else
                    {
                        ui = dialogue.FollowArea;
                        text = "찾은 단서는 수첩에 남아 요리를 고를 때 써요. ‘따라오세요’를 눌러 주세요.";
                    }
                }
                else if (ordinal == 1 && dialogue.IdleSeconds >= tutorialIdleHintSeconds && Unfound(visit, DialogueClueChannel.Observation))
                {
                    ui = dialogue.PortraitArea;
                    text = "차림새에도 위험을 짐작할 단서가 있어요. 장비와 표정을 살펴보세요.";
                }
                return ui;
            }
            if (!FirstGuestLocked || zoomTimer > 0f) return false;
            var first = TutorialAgent(0);
            if (following && following == first)
            {
                world = NearestFreeSeat();
                text = "빈 자리로 이동해 E를 누르세요.";
                return world;
            }
            if (first.Move == GuestAgent.Movement.Queued && Roster.Find(first.VisitId).Stage == ServiceVisitStage.AtEntrance)
            {
                world = first.transform;
                text = Near(player, first.transform, interactionRange) ? "E를 눌러 손님을 맞이하세요." : "WASD로 입구의 손님에게 다가가세요.";
                return true;
            }
            return false;
        }

        // 플레이어에게 가장 가까운 열린 빈 자리. 없으면 null.
        private Transform NearestFreeSeat()
        {
            Transform best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < layout.TotalSeats; i++)
            {
                var seat = layout.GetSeat(i);
                if (!seat || layout.IsOccupied(i)) continue;
                float d = (seat.position - player.position).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = seat; }
            }
            return best;
        }
    }
}
