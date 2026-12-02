using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DOB.UI
{
    /// <summary>수첩 뒤 화면을 닫지 않고 입력만 가린다. 닫힌 프레임의 Esc·클릭도 아래로 넘기지 않는다.</summary>
    internal sealed class NotebookOverlay
    {
        private static NotebookOverlay active;
        private static int closedFrame = -1;
        internal static bool BlocksUnderlyingInput => active != null || closedFrame == Time.frameCount;

        private readonly Canvas notebook;
        private readonly Dictionary<CanvasGroup, (bool interactable, bool raycasts)> covered = new();
        private GameObject previousFocus;
        private int rootCount;
        private bool closing;

        internal NotebookOverlay(Canvas notebook) => this.notebook = notebook;

        internal void Open(Transform pages)
        {
            closing = false;
            if (active != this)
            {
                previousFocus = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
                active = this;
            }
            // 식당 응대는 200, 연습 안내는 400이다. 수첩의 전체 화면 덮개가 둘보다 앞에서 포인터를 받는다.
            notebook.sortingOrder = 410;
            CoverCanvases();
            if (EventSystem.current)
            {
                GameObject focus = null;
                foreach (var button in pages.GetComponentsInChildren<Button>())
                    if (button.IsInteractable()) { focus = button.gameObject; break; }
                EventSystem.current.SetSelectedGameObject(focus);
            }
        }

        private void CoverCanvases()
        {
            var scene = notebook.gameObject.scene;
            rootCount = scene.rootCount;
            foreach (var root in scene.GetRootGameObjects())
            foreach (var other in root.GetComponentsInChildren<Canvas>(true))
            {
                if (!other.isRootCanvas || other == notebook || notebook.transform.IsChildOf(other.transform)) continue;
                var group = other.GetComponent<CanvasGroup>();
                if (!group) group = other.gameObject.AddComponent<CanvasGroup>();
                if (covered.ContainsKey(group)) continue;
                covered.Add(group, (group.interactable, group.blocksRaycasts));
                group.interactable = false;
                group.blocksRaycasts = false;
            }
        }

        internal void Close()
        {
            if (active != this) return;
            closing = true;
            closedFrame = Time.frameCount;
        }

        internal void LateUpdate()
        {
            if (active != this) return;
            if (closing) Release();
            else if (rootCount != notebook.gameObject.scene.rootCount) CoverCanvases(); // 줌인 뒤 늦게 생성된 응대 화면
        }

        internal void Release()
        {
            if (active != this) return;
            active = null;
            foreach (var pair in covered)
            {
                if (!pair.Key) continue;
                pair.Key.interactable = pair.Value.interactable;
                pair.Key.blocksRaycasts = pair.Value.raycasts;
            }
            covered.Clear();
            if (EventSystem.current)
            {
                bool valid = previousFocus && previousFocus.activeInHierarchy
                    && (!previousFocus.TryGetComponent<Selectable>(out var control) || control.IsInteractable());
                EventSystem.current.SetSelectedGameObject(valid ? previousFocus : null);
            }
            previousFocus = null;
        }
    }
}
