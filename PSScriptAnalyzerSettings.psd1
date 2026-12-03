@{
    Severity = @('Error', 'Warning')
    ExcludeRules = @(
        # 코어 컨텍스트는 GUI와 자식 Runspace가 공유하는 저장소 규약입니다.
        'PSAvoidGlobalVars'
        # 레거시 Windows API 탐지 및 대체 경로는 실패 시 다음 경로로 진행합니다.
        'PSAvoidUsingEmptyCatchBlock'
        # 빌드 및 검증 스크립트는 결과를 콘솔에 표시합니다.
        'PSAvoidUsingWriteHost'
        # WinForms 이벤트 및 비동기 완료 콜백은 공통 시그니처를 사용합니다.
        'PSReviewUnusedParameter'
        # 시스템 변경의 확인과 진행은 WinForms 작업 진입점이 담당합니다.
        'PSUseShouldProcessForStateChangingFunctions'
        # 목록을 반환하는 코어 함수의 기존 이름을 유지합니다.
        'PSUseSingularNouns'
    )
}
