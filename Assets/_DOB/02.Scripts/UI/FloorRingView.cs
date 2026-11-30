// =====================================================================
// FloorRingView — 바닥에 눕힌 작은 물결 고리 (준비 · 마감 단계 「다음에 갈 곳」, 시안 바닥원 ②)
// 역할   : 정해 준 바닥 위치에 금빛 고리를 그린다. 가운데 고리는 숨 쉬듯 밝아졌다 흐려지고,
//          옅은 고리가 바깥으로 퍼졌다 사라지기를 되풀이한다. 위치만 받고 무엇을 가리키는지는 모른다.
// 호출자 : PrepGuideView (ShowAt · Hide)
// 상태   : 고리 그림 두 장(가운데 · 퍼지는 고리), 켜진 뒤 흐른 시간
//
// 의사코드
// [처음]   둥근 고리 그림을 코드로 한 번 만든다 (아트 리소스 없이). 고리 두 장을 바닥에 눕혀 둔다
// [ShowAt] 바닥 위치(y는 바닥 바로 위)로 옮기고 켠다
// [매 프레임] 가운데 고리: 밝기 = 기본 + 숨쉬기(주기 pulseSeconds)
//            퍼지는 고리: 0 → 1 진행에 따라 크기 1 → spreadScale, 밝기 1 → 0 (주기 pulseSeconds)
// [Hide]   끈다
// =====================================================================
using UnityEngine;

namespace DOB.UI
{
    /// <summary>바닥의 작은 물결 고리. 표시만 한다.</summary>
    public sealed class FloorRingView : MonoBehaviour
    {
        /// <summary>고리 지름 (m).</summary>
        [SerializeField] private float diameter = 0.7f;
        /// <summary>퍼지는 고리가 가장 커질 때의 배율.</summary>
        [SerializeField] private float spreadScale = 1.9f;
        /// <summary>숨쉬기 · 퍼짐 한 번의 시간 (초).</summary>
        [SerializeField] private float pulseSeconds = 1.5f;
        /// <summary>고리 색 (식당 등불과 맞춘 금빛).</summary>
        [SerializeField] private Color color = new Color32(255, 214, 120, 255);
        /// <summary>바닥에서 띄우는 높이 (m). 바닥과 겹쳐 깜빡이지 않게.</summary>
        [SerializeField] private float lift = 0.02f;

        private static Sprite ringSprite;
        private SpriteRenderer core, wave;
        private float time;

        private void Awake()
        {
            core = Layer("Core", 0);
            wave = Layer("Wave", -1);
            gameObject.SetActive(false);
        }

        /// <summary>바닥 위치에 고리를 켠다.</summary>
        public void ShowAt(Vector3 floorPoint)
        {
            transform.position = new Vector3(floorPoint.x, floorPoint.y + lift, floorPoint.z);
            if (!gameObject.activeSelf) time = 0f;
            gameObject.SetActive(true);
        }

        public void Hide() => gameObject.SetActive(false);

        private void Update()
        {
            time += Time.unscaledDeltaTime;
            float k = Mathf.Repeat(time / pulseSeconds, 1f);
            float breathe = 0.5f + 0.5f * Mathf.Sin(k * Mathf.PI * 2f);
            core.color = WithAlpha(0.65f + 0.35f * breathe);
            wave.transform.localScale = Vector3.one * (diameter * Mathf.Lerp(1f, spreadScale, k));
            wave.color = WithAlpha(0.6f * (1f - k) * (1f - k));
        }

        private Color WithAlpha(float a) => new Color(color.r, color.g, color.b, color.a * a);

        // 바닥에 눕힌 고리 한 장 (스프라이트 1 단위 = 지름)
        private SpriteRenderer Layer(string layerName, int order)
        {
            var go = new GameObject(layerName);
            go.transform.SetParent(transform, false);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = Vector3.one * diameter;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = RingSprite();
            sr.sortingOrder = order;
            return sr;
        }

        // 128px 고리: 반지름 0.77~0.93 사이가 진하고 안 · 밖으로 부드럽게 빛이 번진다
        private static Sprite RingSprite()
        {
            if (ringSprite) return ringSprite;
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "FloorRing" };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float band = Mathf.Clamp01(1f - Mathf.Abs(r - 0.85f) / 0.085f);
                float glow = Mathf.Clamp01(1f - Mathf.Abs(r - 0.85f) / 0.25f) * 0.5f;
                float a = Mathf.Clamp01(band + glow);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            ringSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            return ringSprite;
        }
    }
}
