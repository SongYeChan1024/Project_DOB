// 프리팹의 PlayerInput이 활성화한 Player 맵에서 이동·상호작용·수첩(Tab)을 읽는다.
using DOB.Manager;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DOB.Input
{
    /// <summary>프로젝트의 기존 WASD 이동, E 상호작용, Tab 수첩 바인딩을 사용한다.</summary>
    [DefaultExecutionOrder(-140), DisallowMultipleComponent, RequireComponent(typeof(PlayerInput))]
    public sealed class BasementPlayerInput : FirstGuestControls
    {
        private PlayerInput playerInput;
        private InputAction move;
        private InputAction interact;
        private InputAction notebook;

        private void OnEnable()
        {
            playerInput = GetComponent<PlayerInput>();
            var actions = playerInput.actions;
            move = actions?.FindAction("Player/Move");
            interact = actions?.FindAction("Player/Interact");
            notebook = actions?.FindAction("Player/Notebook");
            if (move == null || interact == null || notebook == null)
                Debug.LogError("[DOB] 플레이어의 PlayerInput에 Player/Move·Interact·Notebook을 연결하세요.", this);
        }

        // 수첩은 월드 응대 컴포넌트가 꺼진 아침 보고에서도 같은 Player/Notebook 액션을 쓴다.
        private void Update()
        {
            if (NotebookPressed && Keyboard.current?.escapeKey.wasPressedThisFrame != true)
                UIManager.ToggleNotebook();
        }

        /// <inheritdoc/>
        public override Vector2 Move => isActiveAndEnabled && playerInput.inputIsActive && move != null ? move.ReadValue<Vector2>() : Vector2.zero;
        /// <inheritdoc/>
        public override bool InteractPressed => isActiveAndEnabled && playerInput.inputIsActive && interact != null && interact.WasPressedThisFrame();
        /// <inheritdoc/>
        public override bool NotebookPressed => isActiveAndEnabled && playerInput.inputIsActive && notebook != null && notebook.WasPressedThisFrame();
    }
}
