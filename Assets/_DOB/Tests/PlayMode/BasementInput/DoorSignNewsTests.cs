#if UNITY_EDITOR
// 입구 문패 종이 맨 위 「오늘의 소식」 띠 (#114 이변 후속, 홍준우 시안 B).
// 의사코드: 문패 프리팹만 띄워 소식이 있는 날 · 없는 날을 그린다.
//   있는 날 — 「오늘의 소식 + 문장」, 그 위험 아이콘, 테두리는 위험 색(PrepPalette)
//   없는 날 — 흐린 「오늘은 별다른 소식이 없어요」, 아이콘 숨김
using System.Collections;
using DOB.UI;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DOB.Tests
{
    public sealed class DoorSignNewsTests
    {
        private GameObject screen;
        private DoorSignView view;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            screen = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_DOB/03.Prefabs/UI/PF_DoorSign.prefab"));
            view = screen.GetComponentInChildren<DoorSignView>(true);
            view.gameObject.SetActive(true);
            yield return null;
        }

        [TearDown]
        public void TearDown() => Object.Destroy(screen);

        private Transform Band => screen.transform.Find("Content/DoorSign/Paper/NewsBand");

        [UnityTest]
        public IEnumerator TheNewsBandShowsTheEventInItsRiskColorAndOtherwiseAQuietLine()
        {
            view.Show(new PrepViewData { news = "1층 슬라임 숲 — 오늘은 안개가 혀끝을 아리게 한대.", newsRisk = "독" });
            yield return null;
            Assert.That(Band.Find("Text").GetComponent<TMP_Text>().text, Does.Contain("오늘의 소식").And.Contain("1층 슬라임 숲"));
            var icon = Band.Find("Icon").GetComponent<Image>();
            Assert.That(icon.enabled && icon.sprite && icon.sprite.name == "T_UI_IconPoison", Is.True, "독 아이콘");
            Assert.That(Band.GetComponent<Image>().color, Is.EqualTo(PrepPalette.For("독")), "테두리는 위험 색");

            view.Show(new PrepViewData());
            yield return null;
            Assert.That(Band.Find("Text").GetComponent<TMP_Text>().text, Does.Contain("오늘은 별다른 소식이 없어요").And.Not.Contain("오늘의 소식"));
            Assert.That(Band.Find("Icon").GetComponent<Image>().enabled, Is.False);
        }
    }
}
#endif
