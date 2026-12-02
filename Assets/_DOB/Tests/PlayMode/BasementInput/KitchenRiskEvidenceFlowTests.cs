#if UNITY_EDITOR
// 실제 단골 주문을 열어 빈 냄비 → 해독 효과만 → 사제 보정 0 → 층과 사제 상쇄 순서로 주방 비교 줄을 검증한다.
using System.Collections;
using System.Linq;
using DOB.Define;
using DOB.Manager;
using DOB.Systems;
using DOB.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DOB.Tests
{
    public sealed partial class BasementFirstDayTests
    {
        [UnityTest]
        public IEnumerator KitchenOpensOnlyKnownEvidenceIncludingZero()
        {
            var priest = new GuestRecord("g1", "하루", "인간", "사제", null, returnDay: 2);
            new FirstServiceSaveStore(directory).SavePreparation(FirstServiceSaveSlot.Auto, 2, 100, Garlic(2), guests: new[] { priest });
            yield return ContinueToService(2);
            var s = FindScene();
            yield return Until(() => s.Guests.Agents.Count == 1 && s.Guests.Agents[0].Move == GuestAgent.Movement.Queued, "사제 입장");
            var guest = s.Guests.Agents[0];
            yield return GreetAndSeat(s, guest, 0);
            Place(s.Player, s.Layout.Kitchen.position);
            yield return Retry(s.Service.TryInteract, "주방 E");
            yield return null;
            var view = Object.FindAnyObjectByType<KitchenView>();
            var list = view.GuideArea(KitchenGuidePart.Card);
            Assert.That(UIManager.KitchenOrders.OrderId, Is.EqualTo(guest.VisitId));
            Assert.That(UIManager.KitchenOrders.KnownCauses, Is.Empty);
            Assert.That(list.Cast<Transform>().Any(t => t.gameObject.activeSelf), Is.False, "미발견 + 빈 냄비");

            yield return AddPantryItem("IngredientScroll", "T_UI_IngFlour");
            yield return AddPantryItem("IngredientScroll", "T_UI_IngFlour");
            yield return AddPantryItem("SpiceScroll", "T_UI_SpiceGarlic");
            yield return null;
            Transform Row(string label) => list.Cast<Transform>().Single(t => t.gameObject.activeSelf &&
                t.Find("Name") && t.Find("Name").GetComponent<TMP_Text>().text == label);
            var effect = Row("해독");
            Assert.That(effect.Find("Risk").GetComponent<TMP_Text>().text, Is.EqualTo("-"));
            Assert.That(effect.Find("Effect").GetComponent<TMP_Text>().text, Does.Contain("■"));
            Assert.That(effect.Find("Verdict").GetComponent<TMP_Text>().text, Is.Empty);
            Assert.That(effect.GetComponent<Button>(), Is.Null);
            Assert.That(list.Find("RiskEvidence"), Is.Null, "미발견 위험의 상세 항목을 만들지 않는다");

            UIManager.CloseKitchen();
            var blessing = guest.Visit.Clues.Single(c => c.Condition == DialogueCondition.Job);
            Assert.That(guest.Visit.Discover(blessing.Key), Is.True);
            yield return Retry(s.Service.TryInteract, "주방 다시 열기");
            yield return null;
            var zero = Row("독");
            Assert.That(zero.Find("Risk").GetComponent<TMP_Text>().text, Is.EqualTo("0칸"));
            Assert.That(zero.Find("Verdict").GetComponent<TMP_Text>().text, Is.EqualTo("충분"));
            var details = list.Find("RiskEvidence").GetComponent<TMP_Text>();
            Assert.That(details.gameObject.activeSelf, Is.False);
            Canvas.ForceUpdateCanvases();
            float collapsed = list.rect.height;
            yield return Click(zero.name);
            Canvas.ForceUpdateCanvases();
            Assert.That(details.isActiveAndEnabled, Is.True);
            Assert.That(details.text, Is.EqualTo("직업 · 사제  -1"));
            Assert.That(details.rectTransform.rect.width, Is.Positive);
            Assert.That(details.rectTransform.rect.height, Is.Positive);
            Assert.That(list.rect.height, Is.GreaterThan(collapsed));
            yield return Click(zero.name);
            Canvas.ForceUpdateCanvases();
            Assert.That(details.gameObject.activeSelf, Is.False);
            Assert.That(list.rect.height, Is.EqualTo(collapsed).Within(0.1f));

            UIManager.CloseKitchen();
            Assert.That(guest.Visit.RememberCause("floor.1.poison"), Is.True);
            yield return Retry(s.Service.TryInteract, "층 지식을 반영한 주방");
            yield return null;
            zero = Row("독");
            Assert.That(zero.Find("Risk").GetComponent<TMP_Text>().text, Is.EqualTo("0칸"));
            yield return Click(zero.name);
            Assert.That(list.Find("RiskEvidence").GetComponent<TMP_Text>().text.Split('\n'),
                Is.EqualTo(new[] { "직업 · 사제  -1", "던전 · 1층 독  +1" }));
        }
    }
}
#endif
