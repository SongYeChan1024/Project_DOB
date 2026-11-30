// AnimatorParams — 캐릭터 애니메이터 하나에 상태 값을 넣는다. 그 이름의 파라미터가 있을 때만 넣는다.
// 호출자: PlayerMovementController(Speed), FirstGuestPlateView(Carrying), GuestAgent(Seated·Talking).
// 상태  : 대상 애니메이터, 처음 한 번 읽은 파라미터 이름 해시 목록.
// 의사코드 (김언호 2026-11-29, 이슈 #64 6번):
//   값을 넣을 때 애니메이터가 없거나 꺼져 있거나 컨트롤러가 없으면 건너뛴다.
//   파라미터 목록은 애니메이터가 초기화된 뒤 처음 한 번 읽어 둔다. 목록에 없는 이름이면 건너뛴다(모델·컨트롤러 교체 대비, 경고 없음).
using System.Collections.Generic;
using UnityEngine;

namespace DOB.Manager
{
    /// <summary>애니메이터 파라미터가 있을 때만 값을 넣는다. 없는 모델에서도 이동·서빙·응대는 그대로다.</summary>
    internal sealed class AnimatorParams
    {
        private readonly Animator animator;
        private HashSet<int> names;

        public AnimatorParams(Animator animator) => this.animator = animator;

        /// <summary>대상 애니메이터. 없으면 null.</summary>
        public Animator Animator => animator;

        public void Set(int hash, float value)
        {
            if (Has(hash)) animator.SetFloat(hash, value);
        }

        public void Set(int hash, bool value)
        {
            if (Has(hash)) animator.SetBool(hash, value);
        }

        private bool Has(int hash)
        {
            if (!animator || !animator.isActiveAndEnabled || !animator.runtimeAnimatorController)
                return false;
            if (names == null)
            {
                // 초기화 전에는 parameters가 비어 있으므로 목록을 만들지 않고 다음에 다시 본다.
                if (!animator.isInitialized)
                    return false;
                names = new HashSet<int>();
                foreach (var parameter in animator.parameters)
                    names.Add(parameter.nameHash);
            }
            return names.Contains(hash);
        }
    }
}
