// 프리팹의 PlayerInput이 활성화한 Player 맵에서 이동과 상호작용을 읽는다. 수첩(Tab)은 연결된 키보드에서 읽는다.
using DOB.Manager;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DOB.Input
{
    /// <summary>프로젝트의 기존 WASD 이동과 E 상호작용 바인딩을 사용한다.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(PlayerInput))]
    public sealed class BasementPlayerInput : FirstGuestControls
    {
        private PlayerInput playerInput;
        private InputAction move;
        private InputAction interact;

        private void OnEnable()
        {
            playerInput = GetComponent<PlayerInput>();
            var actions = playerInput.actions;
            move = actions?.FindAction("Player/Move");
            interact = actions?.FindAction("Player/Interact");
            if (move == null || interact == null)
                Debug.LogError("[DOB] 플레이어의 PlayerInput에 Player/Move와 Player/Interact를 연결하세요.", this);
        }

        /// <inheritdoc/>
        public override Vector2 Move => isActiveAndEnabled && playerInput.inputIsActive && move != null ? move.ReadValue<Vector2>() : Vector2.zero;
        /// <inheritdoc/>
        public override bool InteractPressed => isActiveAndEnabled && playerInput.inputIsActive && interact != null && interact.WasPressedThisFrame();
        /// <inheritdoc/>
        public override bool NotebookPressed => isActiveAndEnabled && playerInput.inputIsActive && PairedKeyboard() is Keyboard keyboard
            && keyboard.tabKey.wasPressedThisFrame;

        // shortcut: 입력 액션 자산(홍준우 담당)에 Notebook 액션이 없어 이 플레이어에 연결된 키보드의 Tab을 직접 읽는다. 액션이 생기면 그 액션으로 바꾼다.
        private Keyboard PairedKeyboard()
        {
            foreach (var device in playerInput.devices)
                if (device is Keyboard keyboard)
                    return keyboard;
            return null;
        }
    }
}
