# 변경 이력 (CHANGELOG)

본 프로젝트는 **시맨틱 버저닝([SemVer 2.0.0](https://semver.org/lang/ko/))** (`v주.부.수정`)을 따릅니다.
* `MAJOR(주)`: 구조 전면 개편·호환성 변경
* `MINOR(부)`: 현장 기능 추가·신규 특수 장비 지원
* `PATCH(수정)`: 버그 수정·문구/안정성 개선
* `-beta.N`: 현장 E2E 테스트 검증 전 사전 배포판

---

## [v1.0.0-beta.7] - 2026-12-03

* 표준 설정 일괄 수정에서 양방향 지원을 해제할 때 발생하던 숫자 변환 오류를 해결했습니다. 프린터 속성의 다른 비트는 그대로 유지합니다.
* Print Spooler 중지가 확인된 뒤에만 설정을 적용합니다. 작업이 실패해도 원래 실행 중이던 서비스의 재시작을 확인하고 복구에 실패하면 알립니다.
* 적용이 실패한 프린터나 포트의 이름, 설정 항목, 오류 원인을 기록하고 나머지 항목을 계속 처리합니다. 오류 신고에는 표준 설정 오류가 선택됩니다.

## [v1.0.0-beta.6] - 2026-11-28

### 재귀 심층 코드 리뷰 기능 버그 수정 (Fixed)
* **Win32 네이티브 프린터 삭제 권한 버그 수정 (`DeleteLocalPrinterNative`):** `OpenPrinterW` 요청 권한이 `PRINTER_ACCESS_ADMINISTER`(`0x00000004`)만 설정되어 `DeletePrinter()` 호출 시 `ERROR_ACCESS_DENIED(5)`로 실패할 수 있던 문제를 **`PRINTER_ALL_ACCESS`(`0x000F000C`)**로 수정했습니다.
* **다중 호스트 동일 공유명(`kyoceraf`/`samsungm`) 거짓 성공 충돌 수정 (`Add-SharedPrinterConnectionSafe`):** 서로 다른 호스트 PC가 같은 공유명을 사용할 때 기존 호스트의 공유 프린터 때문에 신규 호스트 연결 실패가 성공으로 오판되어 Win 11 `LOCAL_UNC` 우회 복원이 누락되던 버그를 **호스트(`ServerName`) + 공유명(`ShareName`) 동시 일치 검증**으로 수정했습니다.
* **Win 11 Point-and-Print 우회 복원 시 기본 프린터 유실 수정 (`Invoke-PrinterRestoreEngine`):** 공유 프린터가 `LOCAL_UNC` 로컬 큐(`$localQueueName`)로 자동 우회 복원된 경우에도 원래 기본 프린터였다면 새 로컬 큐 이름으로 기본 프린터가 정상 지정되도록 매핑(`$renamedQueueMap`)을 추가했습니다.
* **비대화형 `PrintUIEntry /Xs` 팝업 멈춤 방지 (`/q`) 및 정적 검증 확대:** `Set-PrinterPropsSafe`와 `Complete-Sip30mPostInstall`의 `PrintUIEntry /Xs` 호출에 `/q`를 추가해 백그라운드 Runspace 모달 창 멈춤을 차단하고, `scripts/verify_static.ps1` CHK-4가 모든 비대화형 `PrintUIEntry` (`/Ss`, `/Sr`, `/Xs`, `/if`, `/ia`, `/in`, `/dl`, `/dn`, `/dd`)의 `/q`를 강제 검증하도록 강화했습니다.
* **손상 환경 폴백 정밀도 향상:**
  * `Get-PnpUtilDriverBlocks`의 `oem*.inf` 폴백이 `Provider = %Token%` 간접 참조를 `[Strings]` 섹션(따옴표/비따옴표 및 영문·한글 우선순위)에서 실제 제조사명으로 해석하도록 보강했습니다.
  * `Send-AsanBugReport`의 USB 바코드 장치 수집에 WMI 손상 시 `Get-BrokenBarcodeUsbDevices` (`pnputil`) 폴백을 추가하고, 한국어 `pnputil` 상태 키워드(`사용 안 함`/`오류`)를 확장했습니다.
  * `Get-PrinterPortSafe` 레지스트리 폴백의 `:` 콜론 중복 키를 정규화하고, 탭 2 특수장비 전환 시(`Update-Tab2SpecialSelection`) `SIP-30M 설정 마무리` 버튼 토글 직후 도우미 패널 높이를 즉시 재계산하도록 보강했습니다.

### 전 저장소 정적 분석(`PSScriptAnalyzer`) 경고 0건 정리 (Changed)
* `scripts/build_single_bat.ps1`: 미사용 잔여 변수 `$injectedPwCount` 제거 (`PSUseDeclaredVarsMoreThanAssignments`).
* `src/02`~`04`: WinForms 이벤트 핸들러 12곳의 `param($sender, $e)`를 `param($ctrl, $e)`로 통일해 PowerShell 자동 변수(`$Sender`) 경고 제거 (`PSAvoidAssignmentToAutomaticVariable`).
* `src/01b`~`04` & `scripts/`: 비승인 동사 함수 17개를 PowerShell 표준 승인 동사(`Get-Verb`)로 일괄 정비(`Extract-*`→`Select-*`, `Ensure-SpoolerRunning`→`Start-SpoolerSafe`, `Ensure-*`→`Initialize-*`, `Clean-*`/`Normalize-*`→`Format-*`, `Build-*`→`New-*`, `Score-*`→`Measure-*`, `Apply-*`→`Set-*`, `Drain-*`→`Receive-*`, `Render-*`→`Update-*`, `Load-*`→`Import-*`) (`PSUseApprovedVerbs`).
* 미사용 매개변수 2건 정리: `Invoke-PrinterRestoreEngine`의 `$PcIp`를 복원 스테이징 진행 로그에 활용하고, 원격 서버 탐색이 영구 폐지된 `Find-LocalSpecialInstaller`/`Get-SpecialPrinterAssistantInfo`의 잔여 `-SkipRemoteProbe` 스위치를 제거했습니다 (`PSReviewUnusedParameter`).

---

## [v1.0.0-beta.5] - 2026-11-28

### 기종·OS 전수 호환성 보강 및 기능 버그 수정 (Fixed — 망분리 9,803대 전 기종·Win 10 초기 빌드~Win 11 24H2·골든 이미지 손상 완벽 대응)
* **구형 Windows 10 초기 빌드(`1507` Build 10240 / `1511` Build 10586) 및 손상된 `pnputil` 완벽 호환:**
  * 2015~2016년 도입 노후 PC(`HP ProDesk 600 G1/G2` 등)의 Windows PowerShell `5.0` 환경에서 기동이 차단되지 않도록 `#Requires -Version 5.0`으로 호환 범위를 확대했습니다.
  * `pnputil /enum-drivers`·`/export-driver` 미지원 구형 빌드 및 PnP DB 손상 환경을 위해 레거시 `pnputil -e`·`-i -a` 폴백과 `%SystemRoot%\INF\oem*.inf` 헤더 직접 파싱, 스풀러 `InfPath` 기반 `DriverStore\FileRepository` 패키지 직접 복사 폴백(`Export-DriverPackageFallback`)을 구현했습니다.
* **스풀러 큐 생성·변경 거짓 성공(`rundll32 PrintUIEntry ExitCode=0`) 원천 차단 + 네이티브 `winspool.drv` 쓰기 API 도입:**
  * `AsanWin32.NativeApi`에 `AddLocalPrinterNative`(`AddPrinterW`), `DeleteLocalPrinterNative`(`OpenPrinterW`/`DeletePrinter`), `AddPrinterConnectionNative`(`AddPrinterConnectionW`), `DeletePrinterConnectionNative`, `SetDefaultPrinterNative`(`SetDefaultPrinterW`)를 추가하고, 프린터 추가·공유 연결·속성/이름 변경 후 반드시 `Get-LocalPrintersSafe`로 실제 스풀러 등록을 재검증하도록 보강했습니다(`PrintUIEntry /if` 호출 시 실제 드라이버 `/f <InfPath>` 전달 포함).
* **Windows 11(`22H2`~`24H2`) 공유 프린터 차단 자동 우회 및 SMB 진단 강화:**
  * Windows 11에서 구형 PC 공유 프린터 연결 시 흔히 발생하는 RPC/Point-and-Print 오류(`0x0000011b` / `0x00000709` / `0x00000bcb`)를 막기 위해 `RpcUseNamedPipeProtocol=1` 호환 정책을 자동 적용하고, 원격 드라이버 다운로드 실패 시 **로컬 포트(`\\IP\공유명`) + 로컬 x64 드라이버 방식으로 자동 우회 복원**하도록 개선했습니다.
  * Windows 11 `24H2` 게스트 공유 차단(`Win32=1272`) 및 구형 SMB1 호스트(`Win32=384`) 오류 코드의 한국어 안내를 추가했습니다.
* **망분리 가상 네트워크 어댑터 오인식 차단 · 골든 이미지 서비스 자가 복구 · PCIe LPT/USB 보강:**
  * 사내망 미연결 상태에서 망분리 VM/가상 스위치(`vEthernet`, `VMnet`, `VirtualBox`, `Mirage`, `Goodus` 등 게이트웨이·사내 DNS 없는 가상 어댑터)의 내부 IP가 사내 IP로 오인되지 않도록 필터링했습니다.
  * 골든 이미지 복제 중 `Spooler` 서비스가 `Disabled`로 잠겼거나 인쇄 작업 교착으로 멈춘 경우 자동으로 시작 유형 복구 및 교착 프로세스 정리 후 재기동합니다.
  * 신형 교체 PC(`Dell Pro Tower` / `HP Elite Tower G9`)의 PCIe 패럴렐 카드에서 장치명에 `(LPT1)`이 표기되지 않아도 커널 `DEVICEMAP\PARALLEL PORTS`를 상시 병행 조회해 정확히 감지하며, WMI 손상 시에도 `pnputil /enum-devices`로 USB 바코드 재인식이 작동하도록 보강했습니다.

### 현장 UX 개선 (Changed)
* **새 PC에서 빈 백업(`0대`) 오조작 덮어쓰기 방지:** 백업할 프린터가 `0대`인 깨끗한 새 PC에서 실행했을 때 `"0대가 모두 정상"` 대신 `'2. 새 PC 복원' 탭 이용` 안내 배너를 띄우고, 실수로 백업을 눌렀을 때 확인 창을 띄워 기존 백업 덮어쓰기 사고를 예방합니다.
* **탭 2 백업 검색 바로가기 & 기종별 도우미 정돈 & 원클릭 탭 전환:** `1단계` 드롭다운 펼침 폭(`500px`)을 넓히고 바로 옆에 **`서버 검색`** 바로가기 버튼을 추가했으며, `SIP-30M 설정 마무리` 버튼은 진료카드 장비 선택 시에만 노출해 도우미 영역을 깔끔하게 정돈했습니다. 복원이 이상 없이 완료되면 엔터 한 번으로 **`3. 출력 확인` 탭으로 바로 이동**할 수 있습니다.

---

## [v1.0.0-beta.4] - 2026-11-28

### 버그 수정 · 현장 호환성 대폭 강화 (Fixed — 병원 PC 클래스 오류 및 서버 접속 실패 근본 해결)
* **병원 Windows 10 / 11 PC `클래스 오류(잘못된 클래스입니다 / 0x80041010)` 원천 차단:**
  * 병원 배포용 골든 이미지 PC에서 WMI/CIM 클래스(`Win32_Printer`, `Win32_TCPIPPrinterPort`, `MSFT_Printer`, `MSFT_NetAdapter`, `Win32_PnPEntity` 등)가 손상되어 프린터 스캔 및 초기 환경 확인이 중단되던 문제를 근본 해결했습니다.
  * **네이티브 스풀러·레지스트리 엔진 도입:** `AsanWin32.NativeApi`(C# 5.0)에 `winspool.drv` `EnumPrintersW`/`GetDefaultPrinterW`와 `netapi32.dll` `NetUserModalsGet`(로컬 Machine SID), `EnumDiskSharesEx`를 추가하고, 프린터·TCP/IP 포트·드라이버·OS 버전·네트워크 어댑터(`.NET NetworkInterface` + 커널 라우팅 역추적)·LPT 포트를 모두 **WMI 없이 동작하는 네이티브/레지스트리 1순위**로 전환했으며, 복원 시 `PrintManagement` cmdlet 실패 시에도 `PrintUIEntry` 및 레지스트리 폴백으로 완주하도록 보강했습니다. *(전 WMI/CDXML 명령 강제 예외 시뮬레이션 테스트 통과)*
* **사내 백업 서버(`172.25.152.232`) 접속 실패 원인 4종 전면 수정:**
  * ① 네트워크 어댑터 WMI 조회 실패(`NO_IP`) 시 서버 445 포트 확인 자체를 건너뛰던 게이트를 제거하고 항상 직접 연결을 확인하도록 수정.
  * ② 이미 윈도우 세션에서 열려 있는 공유 접근 권한을 먼저 재사용해 불필요한 세션 충돌(`Win32=1219`) 방지.
  * ③ 기존 `172.25.152.232\admin` 단일 포맷 강제 및 `IPC$` 선행 성공 조건을 제거하고, **공유 폴더 직접 연결(`백업 작업` / `백업폴더`) + 다중 계정 포맷(`admin` → `172.25.152.232\admin` → `.\admin`) + 디스크 공유 자동 탐색**으로 개선.
  * ④ 인증 실패 시 상세 Win32 진단 코드를 하단 로그에 기록하도록 보강.

### 사용 편의성 · 문서 개선 (Changed)
* **별도 설정 파일(`secrets.local.json`) 없이 단일 `.bat` 즉시 실행:** 현장 조작 번거로움과 파일명·인코딩 실수를 없애기 위해 기본 공용 계정(`admin` + 공용 암호 3종)을 단일 실행 파일에 기본 내장하여 GitHub Releases에서 **`Asan_Printer_Manager.bat` 파일 1개만 내려받으면 즉시 서버에 자동 연결**되도록 개선했습니다. *(암호 변경 대비용 `서버 로그인` 버튼 및 선택적 외부 설정 오버라이드 기능은 유지)*
* **`README.md` 및 `HANDOFF.md` 쉬운 사용자 중심 개편:** 비개발자·초보 작업자도 3분 안에 따라 할 수 있도록 전문 용어를 걷어내고 다운로드부터 3단계 사용법·예외 대처·기종별 가이드를 쉬운 문장으로 전면 재작성했습니다.

---

## [v1.0.0-beta.3] - 2026-11-25

### 보안 강화 (Security — 안 A 적용 및 현장 잔존물 차단)
* **Git 저장소 평문 암호 완전 제거 (안 A):** `src/`·`scripts/`·문서 전반에서 병원 공용 암호 평문을 제거하고, 로컬 비추적 `secrets.local.json`에서 `scripts/build_single_bat.ps1` 빌드 시점에만 주입하도록 전환(`secrets.local.example.json` 템플릿 제공, `dist/*.bat` `.gitignore` 처리).
* **교체 PC 내 백업 서버 관리자 자격증명 영구 저장 제거:** `Connect-AsanBackupServer`에서 `WriteDomainCredential`(`Persist=2`) 호출을 제거하고 세션 연결만 사용하며, 프로그램 종료(`FormClosing`) 시 `Disconnect-AllHostSessions`로 백업 서버 SMB 세션을 즉시 해제.
* **`%TEMP%` 스테이징 `.bat` 자동 삭제 및 인스턴스 분리:** `00_bootstrap.bat`이 인스턴스별 임시 스테이징 파일(`AsanMgr_Staged_*.bat`)과 로그(`AsanPrinterMgr_Startup_*.log`)를 사용하고 종료 시 자가 삭제하여 `%TEMP%` 평문 잔존 및 중복 실행 오류를 동시 해소.
* **버그 리포트 민감정보 마스킹 강화:** `HostCredCache` 세션 암호 포함 마스킹, 3글자 미만 문자열 오탐 방지(IP/JSON 훼손 차단), `TargetPrinter`/`LoadedBackupSource`/최종 텍스트·JSON 전면 마스킹 및 서버 전송 실패 사유(`FallbackNote`) 표시.

### 추가 · 개선 (Added / Changed — 약제팀 `ZT411` 골든 이미지 로컬 정책 반영)
* **약제팀 `Zebra ZT411-203dpi ZPL` 기존 PC 복원 최우선 + 골든 이미지 로컬 폴백 전환:**
  * 접근 계정 미확인 원격 서버(`\\172.23.2.130\driver`) 탐색을 완전 제거하고, 모든 골든 이미지 공통 로컬 경로(`C:\Users\admin\드라이버(win10_x64)\AMIS 3.0 장비\ZT411 (약국용 신형라벨프린터)`)의 사전 압축 해제 드라이버(`ZD8-6-5-26125\ZDesigner.inf`, `zd86526125-certified.exe`)와 용지별 설정 파일(`.drx`/`.drs`)을 자동 탐색하도록 전환(`ZD410`/`ZD411`·`PrnInst.exe` 엄격 제외).
  * 복원 시 **기존 PC 추출 드라이버(`PrintBrm`/`ExportedDrivers`) + `.dat`/`.reg` 설정을 최우선** 적용(`-PreExistingDrivers`/`-PreferExportedFirst`)하고, 부득이하게 골든 이미지 로컬 드라이버로 대체 복원되었거나 백업 설정이 미확인된 경우 요약 팝업·배너·도우미에서 **인쇄 기본 설정 마무리 필요** 경고를 자동 표시.
* **런타임 외부 `secrets.local.json` 자동 로드 · 수동 `서버 로그인` UI · 암호 미포함 GitHub Release 배포 체계 도입:**
  * **외부 설정 런타임 자동 로드 (`Import-RuntimeSecretsIfPresent`):** 암호가 포함되지 않은 배포용 `.bat` 실행 시 실행 파일과 같은 폴더(`OriginalScriptPath` 기준) 또는 `ASAN_SECRETS_FILE` 경로의 `secrets.local.json`을 읽기 전용(Zero-USB-Write)으로 자동 로드해 재빌드 없이 무인 서버 연결 지원.
  * **사내 백업 서버 수동 로그인 (`Show-ServerLoginDialog` / `Connect-AsanBackupServerWithCred`):** 백업 서버(`172.25.152.232:445`)는 도달 가능하나 암호가 미설정·불일치인 경우 상단 배지가 **`▲ 서버 로그인 필요`**로 표시되고 **`서버 로그인`** 버튼이 자동 노출. 입력한 계정은 현재 메모리 세션(`$global:AsanCtx.RuntimePasswords`)에만 유지되며, 버그 리포트 `[REDACTED]` 자동 마스킹 및 종료 시 즉시 해제.
  * **GitHub Releases 안전 배포:** 실암호 0바이트(`-AllowPlaceholderBuild`)로 검증된 `Asan_Printer_Manager.bat` + `secrets.local.example.json` + `SHA256SUMS.txt`를 Pre-release(`v1.0.0-beta.3`)로 게시.
* **전 탭 여백·패딩 통일 (`New-PaddedTextBoxPanel`) 및 공용 GUI 디자인 스킬(`.agents/skills/asan-desktop-ui`) 도입·동기화:**
  * **테두리 텍스트박스 붙음 현상 전면 해소:** WinForms 기본 `TextBox(FixedSingle)`에서 글자가 테두리에 1px로 붙는 문제를 래퍼 패널 패턴(`New-PaddedTextBoxPanel`: 외곽 `FixedSingle` + 내부 균일 패딩 + `TextBox(BorderStyle=None)`)으로 해결해 WPP 해제 안내, 오류 리포트 메모, 하단 상세 로그, 탭 2 주의사항 배너(`TxtNotes`)·공유/특수 도우미 체크리스트(`TxtAuthInfo`/`TxtSpecChecklist`), 탭 4 미리보기(`TxtPreview`) 전부에 균일 여백 적용.
  * **그리드·카드·배너 여백 스케일 통일:** 전 탭 `DataGridView` 헤더 `34px`/행 `32px`/셀·헤더 패딩 `(8, 2, 8, 2)` 확대 및 `1040×720` 가로 스크롤 방지 열 너비 최적화(`<= 930px`), 상단 헤더/메타 바/하단 바 좌우 `16px` 정렬, 탭 1·탭 3 상단 배너(`40px` + `4px` 좌측 포인트 바 + 좌우 `12px`) 통일, 탭 2 `1단계` 카드(`65px`) 및 극소 화면(`960×640`+WPP) 동적 압축(`Update-Tab2HelperHeightSafe`) 균형 조정.
  * **아산병원 툴 공용 Antigravity GUI 디자인 스킬 제작·전역 설치:** `.agents/skills/asan-desktop-ui/`(`SKILL.md` + `references/winforms_ps51_patterns.md`)를 제작·전역 스킬(`~/.gemini/config/skills/asan-desktop-ui`) 설치하고, 향후 GUI 디자인·여백·UX 변경 시 공용 스킬도 함께 동기화하도록 `AGENTS.md` §5 규칙에 반영.
* **비활성 버튼 직관성 · 사유 툴팁 · 네트워크 표기 명확화 · 자동 오류 리포트 안내(온·오프라인):**
  * **비활성 버튼 시인성 + 사유 툴팁:** WinForms 기본 비활성 회색 텍스트(`GrayText`) 한계를 GDI+ `Paint`로 해결해 비활성 버튼을 점선 테두리·연한 무채색·비굵은 글씨로 즉시 구분되게 개선하고, WinForms 비활성 컨트롤 툴팁 미발동 제약을 부모 컨테이너 `MouseMove`/`GetChildAtPoint` 라우팅(`Register-DisabledTooltipTree`)으로 해결해 모든 비활성 버튼에 마우스를 올리면 비활성 사유가 실시간 툴팁으로 표시되도록 구현.
  * **작업 중 오류 자동 리포트 구성 안내(온·오프라인 대응):** `Invoke-ErrorWithAutoReportPrompt`를 전 탭 비동기 오류 경로(환경 진단·백업·복원·인증·SIP-30M·USB 재인식·표준 설정·스풀러 초기화·서버 정리/삭제)에 통합해 오류 발생 시 리포트를 자동 구성해 전송(온라인) 또는 로컬 `C:\_AsanPrtOffline\_Reports` 저장(오프라인) 여부를 즉시 안내하고, 로컬 저장 완료 시 폴더 열기까지 연결.
  * **네트워크 상태 표기 직관화:** 모호한 `오프라인` 표현을 **`사내망 미연결`** / **`사내망 연결 · 서버 미응답`** / **`사내망 · 서버 연결됨`** 및 `네트워크 미확인` 상태로 명확화.
  * **재귀 UX 보강:** 표(그리드) 잘린 셀 전체 내용 툴팁, 탭 2 `1단계` 드롭다운 선택 즉시 로드(`SelectionChangeCommitted`)·`3단계` 배지·접힌 도우미 건수 배지, 탭 4 행 더블클릭 즉시 로드·검색어 `지우기` 버튼, `SID 복사` 즉각 피드백(`복사됨` 1.5초 표시 + 하단 상태 바 안내) 추가.
* **고시인성 아산 그린·오렌지 UI/UX 및 상용 UX 라이팅 개편 (저작권 로고 제외 · 구 PC Win 10/11 공용 지원):**
  * **저작권 리스크 제거:** 병원 공식 로고 PNG를 완전히 제외하고 순수 GDI+로 직접 그린 자체 프린터 심볼 배지·앱 아이콘만 사용.
  * **고시인성 시각 계층 강화:** 딥 아산 그린(`#005658`) 상단 헤더 + 2px 아산 오렌지 포인트 바 + 딥 틸(`#0B4F51`) 흰 글씨 표 헤더 + 대비가 선명한 테두리 보조 버튼(`#8EA5A4`) + `1단계`/`2단계` 컬러 배지 + 5색 상태 구분(`정상`/`WSD 전환`/`특수 장비`/`확인 필요`/`인증 오류`) + 비활성 버튼 자동 흐림(`EnabledChanged`) + 기본 접힘 상세 로그 및 툴팁(`ToolTip`) 적용.
  * **구 PC Windows 10/11 공용 지원:** `PrinterBackup.json`·`Migration_Report.txt`·탭 2 원본 요약에 `SourceOsName`/`SourceOsBuild`/`SourceIsWin11` 기록 추가, 기동 시 `IsWin11`만으로 무조건 복원 탭에 보내지 않고 **서버 자동 매칭 백업 존재 여부**에 따라 백업/복원 탭을 자동 선택하도록 개선 + 탭 1 최초 진입 시 지연 자동 스캔 추가, 전 화면 `(Win 10)`/`(Win 11)` 고정 표기 제거.
  * **상용 소프트웨어 기준 UX 라이팅 정비:** `※`, `★`, `▶`, `[버튼]` 괄호, 과도한 괄호 단문 표기를 제거하고 행동 동사 중심의 간결한 버튼과 정중한 안내 문구(`~해 주세요`)로 전면 정비.
* **코어 모듈 5분할 유지보수 개편 (무손실, 단일 `.bat` 배포 유지):** 약 4,900줄의 `src/01_core.ps1`을 `01a_ctx_win32.ps1` / `01b_net_diag.ps1` / `01c_driver_inf.ps1` / `01d_backup_restore.ps1` / `01e_special_report_snapshot.ps1`로 비공백 코드 0줄 차이 무손실 분할하고, `verify_static.ps1`에 `src/` 미등록 파일 감지를 추가하며, `README.md`·`docs/E2E_TEST_CHECKLIST_v16.md`의 ZT411 로컬 정책 및 `%TEMP%` 자가 삭제 안내를 최신 코드와 동기화.
* **자동 검증 스위트 고도화:** `verify_static.ps1`에 `src/`·`scripts/` 인코딩/CRLF 전수 검사, `src/`↔`dist/` SHA-256 동기화, 안 A 비밀 분리, AST 기반 `Show-AsanMessageBox` 외부 직접 `MessageBox::Show` 0건 검증, 탭 4 베어 Runspace(`$previewScript`) 사용자 함수 호출 금지 검사 추가; `smoke_test_local.ps1`에 다국어 INF·`Provider=%Token%` 간접 참조 해석·5일 정리 NTFS 타임스탬프·TM-T88 포트 분기·ZT411 골든 이미지 정책·`@($null)` 고스트 행·플레이스홀더 호환 동적 마스킹 단위테스트 확장.

### 버그 수정 (Fixed — P0/P1 전면 패치 및 재귀 코드 리뷰 Round 1~3 완료)
* **재귀 코드 리뷰 Round 4 심층 버그 17건 전면 패치:**
  * `00_bootstrap.bat`: WOW64(32비트) 실행 시 64비트 PowerShell에서 `Sysnative\cmd.exe` 호출로 UAC 승격이 100% 실패하던 버그 수정(`System32\cmd.exe` 사용).
  * `01a`~`01c`: 스크립트 로드 직후 `%TEMP%\AsanPrinterMgr_*.ps1` 평문 즉시 삭제, `EnumPrintSharesEx` `NetApiBufferFree` `finally` 해제, `Disconnect-AllHostSessions` 드라이브 매핑 해제 및 `Connect-SharedHostSmart` 백업 서버 영구 자격증명 저장 차단 가드, `Test-UncSharePrinterAlive`·`Resolve-WsdPrinterInfo` `NetShareEnum`/인증 오류(`AuthOrSidConflict`) 은폐 수정 및 WSD Stage 1 IP 확정 시 Stage 3 오염 차단, `'신도리코'→'RICOH'` 오인식(`(?<!신도)리코`, `Fuji(?!tsu)`), Zebra `203dpi` 숫자 줄기 오판(`ZD410`↔`ZT411` 오매칭 차단), 한글 병동명(`52병동`) 모델 줄기 오인 및 v4 `Class Driver` 모델명 폐기 수정, `Get-DriverStorePrinterInfFiles` `break` 제거(`oemsetup.inf`/`zdesigner.inf` 다중 패키지 누락 해소), INF `"%Token%"` 따옴표 토큰 및 `[Strings] ; 주석` 파싱 보강.
  * `01d`~`01e`: `Add-PrinterPort` `-SNMP 0`(`0x80070057`) 전면 실패 버그 제거, 기존 `LOCAL_UNC` 포트 존재 시 Case C 인증 우회(거짓 성공) 차단, `PrintBrm -r` 고아 `SEWOO_TE201`/`EPSON_TMT88_LPT` 드라이버 격리 삭제, `Invoke-AsanStandardPolicyAtomic` Spooler 중지 재시도·레지스트리 직접 참조 USB 바코드 양방향 100% 보호·`.reg` 실패 결과 반환(`ZT411`/`SIP-30M` 연동), 온라인 원자적 업로드 실패 시 `_OLD_` 롤백 차단 수정(`$movedToOld`), GUID 임시 경로 분리 및 USB 손상 ZIP 삭제, `-SkipPrintBrm` 시 ZT411 원본 드라이버 우선순위 보존, 5일 정리 SMB 오류 Fail-Closed·`ReparsePoint`/직계 경로 가드, `Protect-ReportSensitiveText` JSON 이스케이프 변형 마스킹 및 `Get-InstalledPrintersVerifyInfo` 빈 포트 가드.
  * `scripts/`: `build_single_bat.ps1 -AllowPlaceholderBuild` 실암호 강제 주입 버그 및 `CHANGE_ME_` 예제 암호 차단, `verify_static.ps1` 부트스트랩 원라이너 실대조·코어→GUI 호출·`$work` 내 `$script:*` 참조 감지, `smoke_test_local.ps1` 회귀 단위테스트 및 WPP+탭 2 `960×640` 레이아웃 감사 확장.
* **재귀 코드 리뷰 Round 1~3 전량 반영 (`[FIX-NOW]` 0건):**
  * `00_bootstrap.bat`: `"%%SELF%%"`·`"%CMD_EXE%"` 인용 정규화, `ASAN_PARENT_CLEANUP` 이중 삭제 방지, 오류 시 `pause` 후 자가 삭제.
  * `01_core.ps1`: `Connect-SharedHostSmart` 중복 가드 제거, `Invoke-PrinterBackupEngine` 원자적 교체 실패 시 `_OLD_` 기존 백업 유실 차단(target 부재 시 롤백 1회 시도 + `$swapped -and (Test-Path target)`일 때만 `_OLD_` 삭제 + 최초 백업 `robocopy /MIR` 폴백), `Resolve-WsdPrinterInfo` 전역 3단계(UUID→완전일치→부분일치) 및 `UMB\UMB` 누락 수정, `Build-InfIndexCache` `Provider=%Token%` 간접 참조 해석, Case A `$isSharedConnection` 판정 상단 이동 및 MS 범용 드라이버 교체 가드 추가.
  * GUI(`02`~`04`): `Show-AsanMessageBox` 전면 전환, `PollTimer` 외곽 `catch` UI 영구 잠금 해소 및 `FormClosing` 확인 팝업 중 재진입 차단, 탭 2 `BtnSpecInstall`/`BtnSpecProps` `-RegisterBusy` 및 중앙 상태 동기화, 탭 4 비동기 미리보기 `Ok` 캐싱 가드·예외 UI 복구·`RetiredPreviews` 비차단 `Dispose`·검색 150ms 디바운스·탭 이탈/`FormClosing` 선중단.
* **USB 바코드 자동 재인식 오탐 및 `SEWOO_TE201` 격리 우회 수정:** 정상 `USB 인쇄 지원`(`PNPClass=USB`) 및 범용 `VID_0525` 오제거를 차단하고 실제 오류/미지정 상태의 검증된 바코드 VID(`0A5F`, `1504`)만 표적 재인식; 백업 시 `SEWOO_TE201` INF 추출을 제외하고 복원 5단계 USB 선등록도 해당 제조사 INF만 선별 적용; 신규 포트 생성/오류 해제로 성공 판정 정확화.
* **복원 4·5단계 안정화:** 선설치된 Win 11 `SEWOO_TE201` 보호(`$wasPreExisting`), USB 포트 미할당 시 타 프린터 포트 중복 매핑 금지 및 Case A 실패 기록(`[실패 항목만 재시도]` 정상 활성화), 오프라인 공유 호스트 거짓 성공 차단, Spooler 중지/재시작 `try/finally` 및 상태 대기(`Stop-SpoolerSafe`), INF 인덱스 `DriverStore`/`LocalPrt` 지연(Lazy) 구축.
* **네트워크 외부망 오판 수정:** `Test-AsanNetworkAndServer`가 일반 게이트웨이 Ping만으로 `IntranetOnly`를 반환하던 버그 수정(사내 DNS `10.71.1.5` 응답 또는 NIC DNS 설정 검증).
* **5일 경과 정리 데이터 유실 버그 수정:** NTFS 디렉터리 타임스탬프 대신 `PrinterBackup.json`/`PrinterBackup.printerExport` 최신 수정 시각(`Get-BackupEffectiveWriteTime`)과 비반올림 일수 기준으로 통일.
* **`EPSON_TMT88_LPT` 포트 분기 및 `LPT2`/`LPT3` 안내:** `LPT` 포트일 때만 무드라이버 격리 적용(USB/네트워크 TM-T88 보호) 및 `LPT1` 미감지 시 타 LPT 포트(`LPT2`/`LPT3`) 번호 변경 안내 표시.
* **다국어 INF 파싱 & `PrintUIEntry` / `.reg` / USB 복사 오류 감지 수정:** `Get-InfDisplayNames` 영문/한글 `[Strings]` 우선순위 적용 + `pnputil` `3010` 성공 허용, `PrintUIEntry /Ss` 실제 파일 생성/크기 기반 판정, `.reg` 치환 실패 시 잘못된 원본 키 import 차단, 오프라인 ZIP USB 복사 실존/크기 검증.
* **기타 P1 안정화:** `DeleteDomainCredential`에 `Domain:target=` 삭제 추가, WSD UUID 우선 매칭, `@($null)` 고스트 행/배너 방어, 버그 리포트 메모 `AcceptsReturn=$true`, 복원 중 `RestoreRows` 스냅샷 복사, DPI 125~150% 대응 `FlowLayoutPanel` 전환, 탭 4 단건 삭제 `_` 시스템 폴더 가드, `FormClosing` 비동기 강제 중단 데드락 방지.

---

## [v1.0.0-beta.2] - 2026-11-24

### 추가 (Added)
* **버그/오류 리포트함 (`_PRTBAK\_REPORTS`) 기능:**
  * 상단 헤더에 **`[오류/버그 리포트]`** 버튼 상시 배치 및 백업/복원 실패 시 원클릭 리포트 전송 제안 연동.
  * 앱 버전·OS·IP·`Machine SID`·WPP·망 상태·설치 프린터/TCP 포트/장치관리자 `LPT`·`USB` 바코드 장치·실시간 로그를 자동 수집하여 `_PRTBAK\_REPORTS\<일시>_<PC>_<IP>\`에 `BugReport_Summary.txt` + `BugReport_Detail.json`으로 저장(오프라인 시 `C:\_AsanPrtOffline\_Reports\` 자동 폴백).
  * 전송 전 공용 암호 3종 및 입력 비밀번호를 `[REDACTED]`로 자동 마스킹.
* **USB 바코드 프린터 소프트웨어 자동 재인식 (`Invoke-UsbBarcodeAutoReenumerate`):**
  * 새 Win 11 PC에서 `ZD410`/`BIXOLON` 등 USB 바코드 장비가 **`지정되지 않음`** 상태로 묶여 있을 때, 복원 중 추출 INF 선등록 후 `pnputil /remove-device` → `/scan-devices`로 물리적 USB 재연결 없이 프린터 승격을 자동 시도하고, 실패 시에만 1회 물리 재연결을 안내.
  * 탭 2 특수 프린터 도우미에 수동 **`[USB 재인식]`** 원클릭 버튼 추가.
* **약제팀 `Zebra ZT410/ZT411` TCP/IP 라벨 프린터 반(半)일반 자동 복원:**
  * `ZEBRA_ZT411` 전용 프로파일 추가 — TCP/IP 연결된 ZT411은 포트·드라이버·인쇄 기본 설정(`.dat`/`.reg`)을 일반 네트워크 프린터처럼 자동 복원(불필요한 수동 도우미 자동 펼침 제외), 단 안전을 위해 PCL6 전환 및 일괄 테스트 인쇄 제외는 유지.

### 개선 및 버그 수정 (Fixed / Changed)
* `_PRTBAK` 목록 조회(`Get-ServerBackupEntries`) 및 5일 경과 정리(`Remove-OldServerBackups`)에서 `_` 접두어 시스템 폴더(`_REPORTS` 등)와 마커 없는 폴더를 완전 격리.
* `Import-RewrittenPrinterRegFile`의 `[regex]::Replace` `$` 치환 안전 이스케이프 보강 및 `Complete-Sip30mPostInstall` 따옴표 이스케이프 통일.
* `PrintBrm -b/-r` 및 `PrintUIEntry /Ss·/Sr` 비정상 종료 시 경고 로그/노트 기록으로 현장 진단 가시성 강화.

---

## [v1.0.0-beta.1] - 2026-11-24

> 초기 내부 CLI 프로토타입(v1~v15.2)을 WinForms GUI 4탭 구조로 전면 재설계한 첫 공식 베타 배포판입니다. *(내부 설계 기준: v16.0 마스터 명세서)*

### 주요 기능 (Added)
* **단일 실행 파일 배포 (`dist/Asan_Printer_Manager.bat`):** 외부 의존성(Python 등) 0개, Zero-USB-Write `%TEMP%` 자가 스테이징, WOW64 64비트(`Sysnative`) 강제 전환, URL-Safe Base64 UAC 승격, 비정상 종료(`RC != 99`) GUI 오류 팝업 가드.
* **WinForms 4탭 비동기 GUI:** `1. 백업 (Win 10)` · `2. 복원 (Win 11)` · `3. 검증/테스트` · `4. 서버 관리` + OS별 자동 진입, `Alt+1~4`/`F5` 단축키, DPI/해상도 반응형 `Dock + New-RightFlowStrip` 레이아웃, MTA 자식 Runspace 비동기 실행.
* **환경·보안·네트워크 사전 진단:** Windows 11 보호 인쇄 모드(WPP 로컬/GPO) 감지·복원 차단·해제 안내, 전체 IPv4 대역·다중 NIC 우선순위 선택, `Machine SID` 추출, 3상태 망/서버 판정(`Online`/`IntranetOnly`/`Offline`).
* **정밀 백업 · 지연 검증 · 6단계 복원:**
  * 가상 프린터 자동 제외, TCP/IP·공유 3종 암호 무인 인증(`AsanWin32.NativeApi` P/Invoke)·SetupAPI 기반 WSD IP/모델명 추출.
  * WIA 스캐너 3분류 + `twain_32` 감지.
  * 온라인 서버(`_PRTBAK` 안전 가드 `robocopy /MIR`) + 오프라인 ZIP(`C:\_AsanPrtOffline` & 쓰기 가능 USB 동시 복사) → 온라인 새 PC 자동 지연 검증.
  * 골든 가상 프린터 보존 사후 정제, 모델 줄기/와일드카드 2패스 드라이버 해결(+ 삼성 UPD 3 최후 폴백 경고), Spooler 중지 상태 원자적 SNMP/양방향/`.reg` 적용, `-SkipPrintBrm` 실패 항목 정밀 재시도.
* **특수/라벨 프린터 현장 대응:**
  * `SIP-30M` 진료카드 2단계 반자동 마무리, `Sewoo SLK-TE201` Win 11 전용 설치(체크 잠금·구형 격리), `Zebra ZD410/411` & `BIXOLON SLP-TX220` USB 직결 양방향 유지 및 체크리스트.
  * **`EPSON TM-T88VI` (LPT1 무드라이버 유선 직결):** 드라이버/설정 백업·복원 완전 제외 및 `PrintBrm` 유입 시 자동 격리 삭제, 장치관리자 `LPT1` 포트 인식 상태 자동 조회·안내(`Get-DeviceManagerLptPorts`).
* **자동 빌드 및 검증 체계 (`scripts/`):** `build_single_bat.ps1`, `verify_static.ps1`(6대 자동 정적 검증), `smoke_test_local.ps1`(비파괴 로컬 GUI 스모크 테스트).

### 검증 상태
* 6대 자동 정적 검증 (`verify_static.ps1`): **ALL 6/6 PASS**
* 비파괴 로컬 스모크 테스트 (`smoke_test_local.ps1`): **ALL 3/3 PASS**
* Win 10 ↔ Win 11 현장 E2E 통합 테스트 (`docs/E2E_TEST_CHECKLIST_v16.md`): **예정 (통과 후 `v1.0.0` 정식 릴리스 전환)**
