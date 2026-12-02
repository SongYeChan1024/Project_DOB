// UI 씬이 소유한 화면·버튼을 한곳에 묶고, 게임 베이스는 로드 완료 뒤 이 참조로 입력을 연결한다.
using DOB.UI;
using UnityEngine;
using UnityEngine.UI;

namespace DOB.Manager
{
    /// <summary>첫 영업 화면에서 월드 서비스와 주방이 사용할 직렬화 참조.</summary>
    [DisallowMultipleComponent]
    public sealed class BasementHud : MonoBehaviour
    {
        [SerializeField] private Text guidance;
        [SerializeField] private FirstGuestDialogue dialogue;
        [SerializeField] private Text receipt;
        /// <summary>하루 진행 화면(아침 보고·준비·방명록). 같은 추상 View를 상속한 실제 화면 프리팹을 BasementUI에서 이 자리에 연결한다.</summary>
        [Header("하루 진행 화면"), SerializeField] private MorningReportView morningReport;
        [SerializeField] private PreparationView preparation;
        [SerializeField] private GuestbookView guestbook;
        /// <summary>데모 엔딩 화면 (PF_DemoEnding). 비어 있으면 엔딩 때 바로 타이틀로 간다.</summary>
        [SerializeField] private DemoEndingView demoEnding;

        public MorningReportView MorningReport => morningReport;
        public PreparationView Preparation => preparation;
        public GuestbookView Guestbook => guestbook;
        public DemoEndingView DemoEnding => demoEnding;
        /// <summary>하루 진행 화면 세 개가 모두 연결됐는지. GameManager.Prepare가 확인한다.</summary>
        public bool HasDayFlowViews => morningReport && preparation && guestbook;

        public Text Guidance => guidance;
        public FirstGuestDialogue Dialogue => dialogue;
        public Text Receipt => receipt;

        public bool IsReady => guidance && dialogue && receipt;
    }
}
