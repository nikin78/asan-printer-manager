# Asan Printer Manager 작업 규칙

- 모든 응답은 한국어로 작성합니다. 작업 시작 시 `git status`, `git pull --ff-only`, `HANDOFF.md`를 확인합니다.
- 앱은 Windows 10 / 11용 .NET Framework 4.8 `AnyCPU` `WinExe`입니다. Release에는 외부 DLL 없이 `dist/AsanPrinterManager_v2.0.0.exe`와 `dist/SHA256SUMS.txt`를 게시합니다.
- `VERSION`, 앱 프로젝트, `Properties/AssemblyInfo.cs`의 버전을 동기화합니다. `scripts/*.ps1`은 Windows PowerShell 5.1 호환 UTF-8 BOM과 CRLF를 유지합니다.

## 운영 안전

- 개발 PC에서 실제 인쇄, Spooler·프린터·포트·레지스트리·USB 장치 변경을 금지합니다. 단위·GUI 테스트는 모의 게이트웨이와 테스트 전용 폴더를 사용합니다.
- 백업은 읽기 전용으로 설정을 수집합니다. 가상 프린터는 백업과 복원에서 제외하며, 오프라인·오류 상태는 USB 직결 프린터만 백업합니다.
- 표준 복원의 레지스트리 정책은 Spooler 중지 후 적용하고 `finally`에서 서비스를 복구합니다. `0x0800u` 비트만 해제하며 특수 USB 장비의 양방향 설정은 보호합니다.
- 특수·라벨 프린터는 PCL6 자동 전환과 일괄 테스트 인쇄에서 제외합니다. Zebra는 반자동 위저드, SEWOO TE201 등은 수동 설정 안내를 사용합니다. EPSON TM-T88 LPT는 드라이버 설치·백업·복원에서 제외합니다.
- 비대화형 `PrintUIEntry`에는 `/q`를 유지합니다. SMB 연결에 Windows API를 사용하며 `net.exe` 파싱과 `cmdkey.exe` 호출을 금지합니다. 사내 IPv4 대역을 코드에 고정하지 않습니다.
- 사내 IP·비밀번호·PC 관리번호·Machine SID·실명은 공개 파일에서 제외합니다. 런타임 오류 로그는 민감값을 마스킹합니다. `dist/`, `bin/`, `obj/`, 로컬 설정·로그·백업 패키지는 커밋하지 않습니다.

## 검증과 배포

- `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1`로 경고를 오류로 처리하는 Release 빌드, 단위·WinForms 테스트, 실행 파일 기동·읽기 전용 스모크를 검증합니다.
- `Invoke-ScriptAnalyzer -Path .\scripts -Recurse -Severity Error,Warning` 결과가 0건인지 확인합니다.
- GUI 디자인·UX를 변경할 때는 `.agents/skills/asan-desktop-ui/`와 로컬 전역 사본을 최신화하고, 실제 렌더링과 최소 창 크기 레이아웃을 확인합니다.
- 릴리스 전 코드, 픽스처, 문서, 이미지와 릴리스 노트를 감사합니다. `HANDOFF.md`에 완료 작업과 다음 과제를 기록하고 주 브랜치와 주석 태그를 일반 푸시합니다.
- GitHub Release에는 `.exe`와 `SHA256SUMS.txt`를 함께 게시합니다. v1 PowerShell 애플리케이션은 기존 Git 태그에서 확인할 수 있습니다.
