// FirstGuestPlateView — 완성 접시와 들고 있는 접시의 외형을 보이고, 플레이어 애니메이터에 접시를 들었는지 넣는다.
// 호출: Unity 생명주기. 참조: FirstGuestKitchen(IsCarrying·CarriedDishId·화구 상태와 요리 id·PlateSpotAt, 읽기 전용).
// 가진 상태: 자리마다(든 접시 1 + 화구별 완성 접시) 만든 외형 루트와 그 요리 id, 요리 id → 접시 프리팹 표. 주문·접시 소유 상태는 주방이 소유한다.
// 의사코드 (김언호 2026-11-29, 이슈 #64 6번):
//   매 프레임 자리마다 보일 요리 id를 정한다. 든 접시 자리 = 들고 있는 접시의 요리(없으면 숨김), 화구 i 자리 = 그 화구가 완성이면
//   그 요리(아니면 숨김). 요리 id가 바뀐 자리만 외형을 새로 만든다: 표에 프리팹이 있으면 그 프리팹, 없으면 기본 도형(접시 + 빵 모양, partMaterial URP 재질에 색만 입힘 — 0.5.2 빌드 분홍 접시).
//   든 접시는 플레이어의 접시 기준점(carryAnchor) 아래, 완성 접시는 주방이 알려 주는 자리(픽업대 PlatePoint, 없으면 화구) 아래에 붙인다.
//   식당이 내려가 자리와 함께 외형이 사라지면 다음에 다시 만든다. 애니메이터 Carrying = 들고 있음(파라미터가 없으면 건너뜀).
using System;
using System.Collections.Generic;
using DOB.UI;
using UnityEngine;

namespace DOB.Manager
{
    /// <summary>완성·들고 있는 접시 외형을 요리 id에 맞춰 보인다. 상태를 바꾸지 않고 보이기만 전환한다.</summary>
    public sealed class FirstGuestPlateView : MonoBehaviour
    {
        /// <summary>요리 id와 그 접시 외형 프리팹.</summary>
        [Serializable]
        public struct DishVisual
        {
            public string dishId;
            public GameObject prefab;
        }

        /// <summary>접시 상태를 알려 주는 첫 손님 주방.</summary>
        [SerializeField] private FirstGuestKitchen kitchen;

        /// <summary>플레이어의 접시 기준점(Anchors/PlatePoint). 든 접시 외형은 이 로컬 좌표 아래에 붙는다.</summary>
        [SerializeField] private Transform carryAnchor;

        /// <summary>요리 id → 접시 프리팹. 없는 요리는 기본 도형으로 보인다.</summary>
        [SerializeField] private DishVisual[] dishes = Array.Empty<DishVisual>();

        /// <summary>프리팹이 없는 요리의 기본 도형(접시 + 빵 모양)에 쓸 URP 재질. 색은 도형마다 따로 입힌다.</summary>
        [SerializeField] private Material partMaterial;

        // 아트 프리팹이 없는 요리의 임시 외형 크기·색이다. 판정·경제와 무관한 표시용 값이다.
        private static readonly Vector3 PlateScale = new Vector3(0.36f, 0.015f, 0.36f);
        private static readonly Vector3 BreadScale = new Vector3(0.22f, 0.1f, 0.16f);
        private static readonly Vector3 BreadOffset = new Vector3(0f, 0.06f, 0f);
        private static readonly Color PlateColor = new Color(0.92f, 0.9f, 0.85f);
        private static readonly Color BreadColor = new Color(0.72f, 0.47f, 0.22f);

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int CarryingId = Animator.StringToHash("Carrying");

        private sealed class Slot
        {
            public GameObject Root;
            public string DishId;
            public GameObject Prefab;
        }

        private readonly Slot carried = new Slot();
        private readonly List<Slot> ready = new List<Slot>();
        private AnimatorParams pose;

        private void OnEnable()
        {
            if (kitchen == null || carryAnchor == null)
            {
                Debug.LogError("[DOB] FirstGuestPlateView: kitchen 또는 carryAnchor가 연결되지 않았습니다.", this);
                enabled = false;
                return;
            }
            pose ??= new AnimatorParams(carryAnchor.root.GetComponentInChildren<Animator>(true));
            // 재활성화 직후 이전 표시에 기대지 않고 현재 상태로 다시 맞춘다.
            Refresh();
        }

        private void Update() => Refresh();

        private void Refresh()
        {
            Show(carried, kitchen.IsCarrying ? kitchen.CarriedDishId ?? string.Empty : null, carryAnchor, "FirstGuestPlateVisual");
            pose.Set(CarryingId, kitchen.IsCarrying);
            var burners = (IKitchenBurners)kitchen;
            int count = burners.Count;
            while (ready.Count < count)
                ready.Add(new Slot());
            for (int i = 0; i < ready.Count; i++)
            {
                bool done = i < count && burners.StateAt(i) == BurnerState.Done;
                Show(ready[i], done ? burners.DishIdAt(i) ?? string.Empty : null, done ? kitchen.PlateSpotAt(i) : null, "ReadyPlate_" + (i + 1));
            }
        }

        // dishId가 null이면 숨긴다. 요리·표의 프리팹이 바뀌었거나 외형이 사라졌으면(자리와 함께 파괴) 새로 만든다.
        private void Show(Slot slot, string dishId, Transform spot, string rootName)
        {
            if (dishId == null || !spot)
            {
                if (slot.Root) slot.Root.SetActive(false);
                return;
            }
            var prefab = PrefabOf(dishId);
            if (!slot.Root || slot.DishId != dishId || slot.Prefab != prefab || slot.Root.transform.parent != spot)
            {
                if (slot.Root) Destroy(slot.Root);
                slot.Root = Build(prefab, spot, rootName);
                slot.DishId = dishId;
                slot.Prefab = prefab;
            }
            slot.Root.SetActive(true);
        }

        private void OnDisable()
        {
            // 비활성화된 뷰가 접시를 남겨 두지 않도록 숨긴다. 외형은 재사용을 위해 유지한다.
            if (carried.Root) carried.Root.SetActive(false);
            foreach (var slot in ready)
                if (slot.Root) slot.Root.SetActive(false);
            if (pose != null) pose.Set(CarryingId, false);
        }

        private void OnDestroy()
        {
            // 외형은 다른 오브젝트 아래에 있어 이 오브젝트와 함께 사라지지 않으므로 직접 정리한다.
            if (carried.Root) Destroy(carried.Root);
            foreach (var slot in ready)
                if (slot.Root) Destroy(slot.Root);
        }

        private GameObject Build(GameObject prefab, Transform parent, string rootName)
        {
            var root = new GameObject(rootName);
            root.SetActive(false);
            root.transform.SetParent(parent, false);
            if (prefab)
            {
                Instantiate(prefab, root.transform, false);
                return root;
            }
            CreatePart(PrimitiveType.Cylinder, "Plate", root.transform, Vector3.zero, PlateScale, PlateColor, partMaterial);
            CreatePart(PrimitiveType.Sphere, "Bread", root.transform, BreadOffset, BreadScale, BreadColor, partMaterial);
            return root;
        }

        private GameObject PrefabOf(string dishId)
        {
            foreach (var dish in dishes)
                if (dish.prefab && dish.dishId == dishId)
                    return dish.prefab;
            return null;
        }

        private static void CreatePart(PrimitiveType type, string name, Transform parent, Vector3 localPosition, Vector3 localScale, Color color, Material material)
        {
            var part = GameObject.CreatePrimitive(type);
            part.name = name;

            // 접시 외형이 캐릭터 이동·상호작용 판정에 끼어들지 않도록 충돌체를 즉시 끄고 제거한다.
            var collider = part.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }

            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localRotation = Quaternion.identity;
            part.transform.localScale = localScale;

            // 공유 머티리얼을 복제하지 않고 렌더러별 색만 지정한다.
            // CreatePrimitive의 기본 재질은 빌드(URP)에서 셰이더가 빠져 분홍으로 보이므로 연결된 URP 재질로 바꾼다.
            var renderer = part.GetComponent<Renderer>();
            if (material) renderer.sharedMaterial = material;
            var block = new MaterialPropertyBlock();
            block.SetColor(BaseColorId, color);
            block.SetColor(ColorId, color);
            renderer.SetPropertyBlock(block);
        }
    }
}
