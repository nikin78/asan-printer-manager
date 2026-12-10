# Asan Printer Manager

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20%C2%B7%20.NET%20Framework%204.8-006769)](https://github.com/nikin78/asan-printer-manager)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](./LICENSE)
[![Latest Release](https://img.shields.io/github/v/release/nikin78/asan-printer-manager?label=Latest%20Release)](https://github.com/nikin78/asan-printer-manager/releases/latest)

Windows 10 / 11 환경에서 프린터·포트·드라이버 설정을 Read-Only로 백업하고, 대상 PC에 일괄 복원하는 단일 `WinExe`(.NET Framework 4.8) 도구입니다.

---

## 빠른 시작 (3단계)

1. [최신 릴리스](https://github.com/nikin78/asan-printer-manager/releases/latest)에서 `AsanPrinterManager_v2.0.1.exe`를 내려받습니다.
2. 실행 파일을 더블클릭하고 Windows 관리자 권한 확인을 완료합니다. 창이 열리면 프린터 조회가 시작됩니다.
3. **1. 백업**에서 저장 위치를 고릅니다. 대상 PC의 **2. 복원**에서 백업과 복원할 프린터를 확인합니다.

---

## 워크플로우 및 화면 구성

```mermaid
flowchart LR
    A["기존 PC 실행<br/>(Windows 10 / 11)"] --> B["1. 백업 (Read-Only)<br/>물리 프린터 스캔 · WSD 표준화"]
    B --> C["서버 또는 로컬 저장<br/>(@프린터백업_PC_IP_일시)"]
    C --> D["대상 PC 실행<br/>2. 복원 자동 탐색"]
    D --> E["일반 프린터 일괄 복원<br/>(SNMP=0 · 양방향 OFF)"]
    D --> F["Zebra 위저드 / 특수장비 카드<br/>(Non-modal 단계별 안내)"]
```

![GUI Overview](./docs/images/gui_overview.svg)

---

## 기능 요약

| 구분 | 동작 방식 | 비고 |
| :--- | :--- | :--- |
| **일반 프린터** | 포트·드라이버·DEVMODE 일괄 자동 복원 | Kyocera → Samsung → 기타 순 정렬, 복원 후 `SNMP=0` · 양방향 `OFF` 원자적 적용 |
| **Zebra 바코드/라벨** | 4단계 Non-modal 반자동 위저드 | PnP USB 큐 승격 감지, v5(`.drs`) / v8·v10(`.drx`) 경로 안내, `[적용]` 단계 강조 |
| **특수장비 (Display)** | Read-Only 기본 설정 요약 카드 | 억지 자동 복원 차단, 용지·DPI·`PrinterDriverData` 조회 및 1클릭 복사 |
| **가상 프린터 제외** | 백업·복원 양방향 원천 차단 | PDF·XPS·Fax·OneNote·`PORTPROMPT:` 등 제외 후 하단 1줄 요약으로 접기 |
| **무인 오류 로깅** | 전역 예외·실패 자동 마스킹 저장 | 별도 제출 폼 없이 상태바에 `오류 로그 자동 백업됨` + `폴더 열기` 표시 |

---

## SHA-256 무결성 검증

아래 명령으로 내려받은 실행 파일의 SHA-256을 확인하고 같은 릴리스에서 제공하는 `SHA256SUMS.txt` 값과 대조합니다.

```powershell
Get-FileHash .\AsanPrinterManager_v2.0.1.exe -Algorithm SHA256
```

---

## 빌드 및 테스트

Windows PowerShell 5.1 환경에서 .NET Framework 4.8 단일 `WinExe` 빌드와 단위·GUI 비파괴 테스트를 실행합니다.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
```

빌드는 `dist/`에 실행 파일과 검증용 해시를 저장합니다. 비파괴 스모크는 실제 프린터 동작 없이 첫 화면 표시와 읽기 전용 복사본 실행을 확인합니다.

사내 서버 주소·공유 경로·계정 설정은 실행 파일과 같은 폴더의 `secrets.local.json`(참고: [secrets.local.example.json](./secrets.local.example.json)) 또는 `ASAN_*` 환경 변수로 실행 시점에 주입합니다.

---

## 주의사항 및 면책

본 소프트웨어는 MIT 라이선스 하에 "있는 그대로(AS-IS)" 제공되며, 작성자는 사용으로 인한 직접적·간접적 손해에 대해 책임을 지지 않습니다.
프린터 드라이버 및 스풀러 변경 전 백업 패키지와 대상 환경을 확인하시기 바랍니다.

* 버그 및 개선 제보: [GitHub Issues](https://github.com/nikin78/asan-printer-manager/issues)
* 라이선스: [LICENSE](./LICENSE)
