// 게임 기능이 없는 초기 계층도 어셈블리 참조를 검증할 수 있도록 설명 메타데이터만 선언한다.
[assembly: System.Reflection.AssemblyDescription("DOB UI layer")]
// 통합 테스트가 응대 수첩의 같은 원인 묶기(GuestDialogueView.GroupByCause)를 직접 확인할 수 있게 한다.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("DOB.BasementInputTests")]
