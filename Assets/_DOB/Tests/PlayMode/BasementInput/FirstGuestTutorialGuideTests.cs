#if UNITY_EDITOR
// 0일차 응대 안내 통합 테스트 — 실제 Title → 새 게임 식당에서 연습 모드를 켜고 첫·둘째·셋째 손님의 단계 잠금과 강조 대상을 확인한다.
// 의사코드: 손님 3명을 줄에 세운다. 첫 손님은 입구 강조 → 다른 손님 맞이 차단 → 응대에서 돌려보내기 숨김 →
//   대사 단서 전 ‘따라오세요’ 거절·대사창 강조 → 외형 단서 전 거절·초상 강조 → 따라오세요 강조 → 빈 자리 강조 → 착석.
//   둘째 손님은 돌려보내기가 보이고, 입력 없이 15초가 지나기 전에는 강조가 없으며 지나면 초상을 강조한다(외형 단서가 있을 때).
//   셋째 손님은 15초가 지나도 강조가 없다. 단서는 실제 포인터 클릭으로 찾는다.
using System.Collections;
using System.Linq;
using DOB.Define;
using DOB.Manager;
using DOB.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        [UnityTest]
        public IEnumerator TutorialGuideLocksTheFirstGuestHintsTheSecondAfterIdleAndLeavesTheThirdAlone()
        {
            TestGuestRoster.Use(guests: 3);
            yield return StartFromTitle();
            var s = FindScene();
            s.Service.SetTutorialMode(true);
            yield return Until(() => s.Guests.Agents.Count == 3 && s.Guests.Agents.All(a => a.Move == GuestAgent.Movement.Queued),
                "세 손님이 줄에 선다");
            var first = s.Guests.Agents[0];
            var second = s.Guests.Agents[1];
            var third = s.Guests.Agents[2];
            Assert.That(new[] { first, second, third }.Select(a => s.Service.TutorialOrdinal(a.VisitId)), Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(s.Service.TutorialFirstVisitId, Is.EqualTo(first.VisitId));

            // 첫 손님: 입구의 손님을 강조하고, 앉기 전에는 다른 손님을 맞이할 수 없다.
            Assert.That(s.Service.TryGetTutorialGuide(out var world, out var ui, out _), Is.True);
            Assert.That(world, Is.EqualTo(first.transform));
            // 줄 간격 0.9·반경 1.35라 둘째 옆은 첫 손님도 반경 안이다. 첫 손님과 1.8 떨어진 셋째 옆에 선다(둘째·셋째만 반경 안).
            var back = s.Layout.GuestEntrance.position - s.Layout.GreetingPoint.position;
            back.y = 0f;
            var side = Vector3.Cross(Vector3.up, back.normalized);
            if (side.sqrMagnitude < 0.01f) side = Vector3.right;
            Place(s.Player, third.transform.position + side * .9f);
            yield return null;
            Assert.That(s.Service.IsNearPlayer(first.transform), Is.False, "첫 손님은 반경 밖");
            s.Service.TryInteract();
            yield return null;
            Assert.That(new[] { first, second, third }.Select(a => s.Guests.Roster.Find(a.VisitId).Stage),
                Has.All.EqualTo(ServiceVisitStage.AtEntrance), "첫 손님이 앉기 전 둘째·셋째 맞이 차단");
            Assert.That(s.Hud.Dialogue.BlocksWorldInput, Is.False);

            yield return Greet(s, first);
            Assert.That(FindActiveButton("SendHomeButton"), Is.Null, "첫 손님은 돌려보내기 숨김");
            var view = Object.FindAnyObjectByType<GuestDialogueView>();
            var line = view.GetComponentsInChildren<TMP_Text>(true).Single(t => t.name == "DialogueText");
            var spoken = first.Visit.Clues.Where(c => c.Channel == DialogueClueChannel.Dialogue).ToList();
            var looks = first.Visit.Clues.Where(c => c.Channel == DialogueClueChannel.Observation).ToList();
            if (spoken.Count > 0)
            {
                Assert.That(s.Service.TryGetTutorialGuide(out _, out ui, out _), Is.True);
                Assert.That(ui, Is.EqualTo(s.Hud.Dialogue.DialogueArea), "대사 단서 전: 대사창 전체");
                yield return Click("FollowButton");
                yield return null;
                Assert.That(s.Guests.Roster.Find(first.VisitId).Stage, Is.EqualTo(ServiceVisitStage.Greeting), "대사 단서 전 안내 거절");
                yield return ClickPhrase(line, spoken[0].Text);
                yield return Until(() => first.Visit.IsDiscovered(spoken[0].Key), "대사 단서 클릭 기록");
            }
            if (looks.Count > 0)
            {
                Assert.That(s.Service.TryGetTutorialGuide(out _, out ui, out _), Is.True);
                Assert.That(ui, Is.EqualTo(s.Hud.Dialogue.PortraitArea), "외형 단서 전: 초상");
                yield return Click("FollowButton");
                yield return null;
                Assert.That(s.Guests.Roster.Find(first.VisitId).Stage, Is.EqualTo(ServiceVisitStage.Greeting), "외형 단서 전 안내 거절");
                yield return ClickClue(view.GetComponentsInChildren<ClueTooltip>().First(m => m.isActiveAndEnabled));
                yield return Until(() => looks.Any(c => first.Visit.IsDiscovered(c.Key)), "외형 단서 클릭 기록");
            }
            Assert.That(s.Service.TryGetTutorialGuide(out _, out ui, out _), Is.True);
            Assert.That(ui, Is.EqualTo(s.Hud.Dialogue.FollowArea), "단서를 찾은 뒤: 따라오세요");
            yield return Click("FollowButton");
            yield return Until(() => !s.Hud.Dialogue.BlocksWorldInput, "동행 시작");
            yield return Until(() => s.Service.TryGetTutorialGuide(out world, out _, out _) && world, "빈 자리 강조");
            Assert.That(Enumerable.Range(0, s.Layout.TotalSeats).Any(i => s.Layout.GetSeat(i) == world), Is.True, "강조 대상은 실제 자리");
            var seat = s.Layout.GetSeat(0);
            Place(s.Player, seat.position + Vector3.back * .6f);
            yield return Until(() => Vector3.Distance(first.transform.position, seat.position) < 1.6f, "손님이 자리 근처에 도착");
            yield return Retry(s.Service.TryInteract, "자리 안내 E");
            yield return Until(() => first.Move == GuestAgent.Movement.Seated, "착석");

            // 둘째 손님: 돌려보내기 허용, 15초 무입력 전에는 강조 없음.
            yield return Greet(s, second);
            Assert.That(FindActiveButton("SendHomeButton"), Is.Not.Null, "둘째 손님은 돌려보내기 보임");
            Assert.That(s.Service.TryGetTutorialGuide(out _, out _, out _), Is.False, "둘째 손님 응대 직후 강조 없음");
            bool secondLooks = second.Visit.Clues.Any(c => c.Channel == DialogueClueChannel.Observation);
            yield return Until(() => s.Hud.Dialogue.IdleSeconds >= 14f, "14초 무입력");
            Assert.That(s.Service.TryGetTutorialGuide(out _, out _, out _), Is.False, "15초 전 강조 없음");
            yield return Until(() => s.Hud.Dialogue.IdleSeconds >= 15.1f, "15초 무입력");
            Assert.That(s.Service.TryGetTutorialGuide(out _, out ui, out _), Is.EqualTo(secondLooks), "15초 뒤 외형 단서가 있으면 강조");
            if (secondLooks)
                Assert.That(ui, Is.EqualTo(s.Hud.Dialogue.PortraitArea), "둘째 손님 강조는 초상");
            Debug.Log($"[DOB 테스트] 둘째 손님 외형 단서 {(secondLooks ? "있음 — 초상 강조 확인" : "없음 — 강조 없음 확인")}");
            yield return Click("CloseButton");
            yield return Until(() => !s.Hud.Dialogue.BlocksWorldInput, "둘째 응대 닫힘");

            // 셋째 손님: 15초가 지나도 강조 없음.
            yield return Greet(s, third);
            yield return Until(() => s.Hud.Dialogue.IdleSeconds >= 16f, "셋째 16초 무입력");
            Assert.That(s.Service.TryGetTutorialGuide(out _, out _, out _), Is.False, "셋째 손님은 무힌트");
        }
    }
}
#endif
