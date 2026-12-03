# Asan Printer Manager

Windows PC 교체 시 프린터 설정과 드라이버를 백업·복원하고 출력을 확인하는 도구입니다.

[![Latest Release](https://img.shields.io/badge/Latest%20Release-v1.0.0--beta.7-006769)](https://github.com/nikin78/asan-printer-manager/releases/tag/v1.0.0-beta.7) [![MIT License](https://img.shields.io/badge/License-MIT-006769)](LICENSE) [![Platform Windows 10/11 · PowerShell 5.1](https://img.shields.io/static/v1?label=Platform&message=Windows%2010%2F11%20%C2%B7%20PowerShell%205.1&color=005658)](#요구-환경-및-검증)

## 빠른 시작

1. [최신 프리릴리즈](https://github.com/nikin78/asan-printer-manager/releases/tag/v1.0.0-beta.7)에서 `Asan_Printer_Manager.bat`를 내려받습니다.
2. 기존 PC에서 `.bat`를 더블클릭하고 Windows 관리자 권한 요청을 승인합니다. 새 PC에서도 같은 파일을 실행합니다.
3. **기존 PC 백업 → 새 PC 복원 → 출력 확인** 순서로 진행합니다.

서버 연결 시 서버 백업, 미연결 시 로컬 ZIP을 사용합니다. 읽기 전용 USB에서도 실행되며 ZIP을 USB에 복사하려면 쓰기 권한이 필요합니다.

## 사용법

```mermaid
flowchart LR
    A["1. 기존 PC 백업<br/>프린터 진단 · 서버 또는 ZIP 백업"] --> B["2. 새 PC 복원<br/>백업 불러오기 · 선택 항목 설치"]
    B --> C["3. 출력 확인<br/>표준 설정 일괄 수정 · 테스트 인쇄"]
```

| 탭 | 핵심 동작 |
| --- | --- |
| **1. 기존 PC 백업** | `다시 스캔`으로 장비 상태를 확인하고 `서버에 백업하기` 또는 `ZIP 파일로 저장`을 선택합니다. |
| **2. 새 PC 복원** | 서버 백업을 `불러오기`로 읽거나 `ZIP 파일 열기`를 사용합니다. 목록에서 대상을 골라 `선택 항목 복원하기`를 누릅니다. |
| **3. 출력 확인** | `표준 설정 일괄 수정`으로 설정을 적용하고 `선택 프린터 테스트 인쇄`로 출력을 확인합니다. |
| **4. 서버 관리** | 서버 백업을 검색해 `복원 탭으로 불러오기`를 누르거나 오래된 백업을 정리합니다. |

![출력 확인 탭 예시. 더미 프린터와 표준 설정 일괄 수정 버튼이 표시된 WinForms 미리보기](docs/images/gui_overview.svg)

## 주요 기능

| 대상 | 지원 범위 |
| --- | --- |
| 네트워크 프린터 | TCP/IP·Windows 공유 백업 및 복원, WSD 포트 진단 및 TCP/IP 전환 |
| 스캐너 | 선택한 WIA 드라이버 백업·복원, TWAIN 장비 감지 및 수동 확인 안내 |
| LPT·특수 장비 | LPT 포트 인식 확인 및 모델별 복원 안내. EPSON TM-T88 LPT는 포트 인식만 확인 |
| 표준 설정 | 표준 TCP/IP 포트의 SNMP와 일반 프린터 양방향 지원 해제. USB 직결 특수 프린터의 양방향 지원 유지 |
| 오류 리포트 | 비밀번호를 가린 진단 보고서를 서버에 전송하거나 로컬에 저장 |

## 요구 환경 및 검증

- Windows 10/11, Windows PowerShell 5.1, 관리자 권한. 배포 `.bat`는 별도 설치나 공개 CLI 옵션 없이 실행합니다.
- `SHA256SUMS.txt`의 값과 아래 명령 출력이 일치하는지 확인합니다.

```powershell
Get-FileHash .\Asan_Printer_Manager.bat -Algorithm SHA256
```

개발자는 저장소 루트의 Windows PowerShell 5.1에서 순서대로 실행합니다.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build_single_bat.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\verify_static.ps1; if ($LASTEXITCODE -eq 0) { powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\smoke_test_local.ps1 -MockOnly }
```

## 운영 주의 및 제보

- 복원은 프린터 큐·포트·드라이버를 변경할 수 있습니다. 표준 설정 적용은 Print Spooler를 일시 중지하고 인쇄 레지스트리를 변경한 뒤, 실행 중이던 서비스를 재시작합니다.
- [GitHub Issues](https://github.com/nikin78/asan-printer-manager/issues)에 재현 순서와 내장 `오류 신고`의 로컬 보고서를 첨부해 주세요. 공개 전에 IP, PC 정보, 공유 경로 등 내부 정보는 지워 주세요.

소프트웨어는 있는 그대로 제공되며 보증이 없습니다.<br>
사용에 따른 손해에 대한 책임은 [MIT License](LICENSE)의 조건을 따릅니다.

[변경 이력](CHANGELOG.md)
