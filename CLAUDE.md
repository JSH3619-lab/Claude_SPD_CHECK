# DDR5 SPD Checker — 프로젝트 규칙 (CLAUDE.md)

**참조 표준:** `JESD400-5C_DDR5.pdf` / `JEDEC ID_2025 (1).pdf`  
**핵심 가정:** `.sp5` 파일명 = Part Number (정확하다고 가정)

---

## 1. 작업 진행 규칙 (必守)

> **명시적 승인 없이 파일 생성·수정·삭제 금지.**

1. 새 기능·변경은 **계획 텍스트 제시 → 승인 → 코드 작성** 순서.
2. 기존 파일 수정 시 변경 범위 먼저 명시.
3. **양쪽 경로 모두 수정 필수:** 워크트리(`.claude/worktrees/...`)에만 수정하면 `C:\JSH_Folder\PGM\SPD_Check_PGM`에 반영 안 됨. 항상 main 경로 직접 수정 또는 머지.
4. **빌드 명령:** `dotnet build C:\JSH_Folder\PGM\SPD_Check_PGM\SPD_Checker\SPD_Checker.csproj -c Debug`

### 1-1. 버전·커밋·빌드 (2026-10-22~, TFTP64·RamosPartGenerator·DRAM_SLT_PGM과 통일)

- **버전 (SemVer)**: MAJOR = 기존 판정·파일 형식 호환 깨짐 (예: v2.0 SID 도입으로 PASS→FAIL) / MINOR = 기능·화면·명령 추가 / PATCH = 수정·문구·기존 규칙 보완. 기능 추가·보완·삭제 시 반드시 올린다.
- **단일 출처**: csproj 4개 값 `<Version>`·`<AssemblyVersion>`·`<FileVersion>`·`<InformationalVersion>`를 **`SPD_Checker.csproj`와 `SPD_Studio.Cli\SPD_Studio.Cli.csproj` 둘 다 같은 값**으로. 창 제목·exe 속성·시작 로그는 `Application.ProductVersion`(InformationalVersion)에서 자동 반영 — 코드에 버전 문자열을 쓰지 않는다.
- **CHANGELOG**: 루트 `CHANGELOG.md` 맨 위에 `## X.Y.Z - YYYY-MM-DD` 절 추가 + 아래 Phase 표에 `Ver` 행.
- **커밋**: `feat:`/`fix:`/`chore:` + 한국어 제목, 버전이 오른 커밋은 끝에 `(vX.Y.Z)`. 커밋 후 태그 `vX.Y.Z`. **커밋·태그는 사용자 확인 후, 원격 push(커밋·태그)는 별도 승인 후에만.**
- **빌드·exe**: 코드 변경 배치 끝에 두 exe를 `publish\`에 단일 exe(self-contained, 런타임 불필요)로 재빌드한다(문서만 변경 시 제외). 사용자는 이 exe로 직접 확인한다.
  - `dotnet publish SPD_Checker\SPD_Checker.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish` → `publish\SPD_Studio.exe`
  - 같은 옵션으로 `SPD_Studio.Cli\SPD_Studio.Cli.csproj` → `publish\SPD_Studio.Cli.exe` (GUI와 같은 `publish\rules.json` 공유)
  - 확인: exe 속성(파일 버전)·창 제목이 올린 버전과 일치

---

## 2. 에이전트 모델 운영 전략

| 상황 | 모델 |
|------|------|
| 파일 탐색, 단순 검색 | `haiku` |
| 일반 코딩, 버그 수정 | `sonnet` (기본) |
| 복잡한 설계, 규격 해석 | `opus` |

---

## 3. 개발 Phase 현황

| Phase | 항목 | 상태 |
|-------|------|------|
| 예외 | 파일 확장자 / Module Mfr 라우팅 / 접미사 처리 | ✅ 완료 |
| 1 | Part Number 검증 (파일명 vs Byte 521~550) | ✅ 완료 |
| 2 | Manufacturer ID 검증 (Module Mfr / DRAM Mfr) | ✅ 완료 |
| 3 | DRAM Type / Module Type / Die Density / I/O Width / Bank Groups / VDD | ✅ 완료 |
| 3 | tCKAVGmin / tAA / tRCD / tRP (Speed 코드 기반 타이밍 검증) | ✅ 완료 |
| 3 | Module Rank / Module Density (계산값 비교) | ✅ 완료 |
| 4 | CRC-16 검증 (Byte 0~509 → Byte 510~511, poly=0x1021) | ✅ 완료 |
| XMP | XMP 3.0 검증 (6000 이상 속도 코드 파트: CM/CQ/CR/CS) | ✅ 완료 |
| Fix | FAIL 항목 자동 수정 (Save as _FIXED / Overwrite 2가지 모드) | ✅ 완료 |
| SID | PID→SID 변환 (`SpdParser.BuildSid`) — 파일명=PID, Byte 521~550=SID. Check 대조·Fix 기입 모두 SID 기준. Check 모드 `🔧 FAIL 일괄수정` 버튼(다량 파일 ApplyFixes 일괄, 덮어쓰기/_FIXED 선택). Editor도 SID 기준 대조 + Part Info 상단 PID/SID 2줄 라벨 + Key Bytes 풀 SID 표시 | ✅ 완료 (→ part_number_parsing.md) |
| AutoGen | 체계 검증 (`SpdParser.ValidatePartSystem`) — 자리별 허용값 화이트리스트 + Purchaser 규칙(자사=금지/외주=필수) 위반 시 생성 차단. 파일명 `-TN` 디폴트 부착(`EnsureGradeSuffix`) | ✅ 완료 (→ part_number_parsing.md) |
| Ver | v2.0 (AssemblyVersion 2.0.0.0 + UI 전 화면) — SID 검증 도입으로 기존 PASS→FAIL 호환성 변경(major bump) | ✅ 완료 |
| Ver | v2.1 (AssemblyVersion 2.1.0.0 + UI 전 화면) — DRAM Mfr G/S→Samsung(80/CE) 매핑 변경 + Check 모드 선택 수정(체크박스) 기능 | ✅ 완료 |
| Editor | SPD Editor / Auto-Gen 3-mode 구조 — E-0~E-7 + E-3.5 모두 완료 (LaunchForm / Hex Grid + 실시간 검증 / Auto-Fix / Save·Load / Auto-Gen / Mode 드롭다운 + FAIL 점프 / Part Info Form 입력 + 조합 검증) | ✅ 완료 (→ phase_editor_autogen.md) |
| UI/UX | LaunchForm 버튼 줄 넘침 제거 (창 720px, Panel 기반 버튼) / AutoGen 폴더 경로 영속 저장 (autogen_settings.cfg) / Editor 초기화 버튼 (↩ 마지막 로드·저장 상태로 복원) | ✅ 완료 |
| UI/UX | Editor Key Bytes 상태 아이콘 색상 표시 (✓ 초록 / ✗ 빨강, RichTextBox 전환) | ✅ 완료 |
| Verify | 검증 이력 저장 — Save Verified 버튼 / SHA256 해시 기반 중복 감지 / **파일 복사 없이** verification_log.csv 이력만 (소스 폴더에 직접, 날짜 포함) | ✅ 완료 |
| Logging | 시스템 로그 — `%LOCALAPPDATA%\SPD_Studio\logs\app_YYYYMMDD.log` / INFO·WARN·ERROR·FATAL 4단계 / 7일 자동 삭제 / 전역 예외 핸들러 | ✅ 완료 |
| Stepping | DRAM Stepping(Byte 554) 자동 유도 — `SpdParser.BuildDramStepping` (CompGen=Die Gen 글자 → ASCII, 삼성B=95·하이닉스M=FF 벤더 예외). Check 검증 + Fix/Auto-Gen 기입 + Editor 표시. CRC 범위 밖이라 재계산 불필요 (→ jesd400_bytes.md) | ✅ 완료 |
| Hub/PMIC | SPD Hub(194~197)·PMIC(198~201) 고정값 검증 — ANPEC API2201-B24=`0B10 8000` / APW8502=`0B10 8244`. 과거 삼성 stale값(86 32/80 B3) → Check FAIL, Fix 자동 교정(CRC 범위 안이라 재계산). 전 파트 공통 고정 상수, 완전 일치 판정. Editor 표시 (→ jesd400_bytes.md) | ✅ 완료 |
| Rules | 규칙 설정 — 식별값(Module/DRAM Mfr, SPD Hub, PMIC) `rules.json` 외부화 + 읽기전용 뷰어(시작화면 `⚙ 규칙`, 전 모드 `Mode▾`). 편집은 rules.json 직접(재실행 반영). 인앱 편집기는 미구현(YAGNI). 향후: 인앱 편집/파트별 예외/타이밍 외부화 | ✅ 완료(P1 뷰어·P2 외부화) |
| Perf | Check Run 병렬화 — 파일 검사 16개 동시(네트워크 지연 겹침). 네트워크 드라이브 154개 3776→2337ms. `[PERF]` 로그(검사·읽기/그리드 분리). 결과·순서 불변 | ✅ 완료 |
| Ver | v2.2 — SID에서 Purchaser 제거 (2026-09-09 영업 공지, D5·D4 공통). 기존 `…BH` 등 SID는 레거시(PN FAIL → Fix 재기입) | ✅ 완료 (→ part_number_parsing.md) |
| DDR4 | v2.3 — DDR4 Check/Fix (`Ddr4Checker`/`Ddr4Fixer`, 파일명 HEAD[2]='4' 분기, PGM 골격 유지). Writer 장비 `.txt`(공백 Hex 16/줄 LF) 읽기·저장. 신형(TAIL[5..6]=WE/TD)만 검증, 구형=레거시 Skip. 512B / MTB+FTB 타이밍(nCK 판정) / tRFC 다이별 / CRC 2구간 / Stepping 00 고정 / Hub·PMIC 없음 | ✅ 완료 (→ ddr4_spd_bytes.md) |
| RDIMM | v2.4 — DIMM `R`(Byte3=01, Byte235=32 ECC) / Density 3G·6G·DG / Bank 8 / Speed CA(JEDEC 6000B, XMP 없음) / 자사 특수코드 Purchaser 오인식 수정 / SID 색상=PCB 코드 실제 색 / **Hub·PMIC·TS·RCD = Special Code 1 × DIMM 기준**(`RulesConfig.ResolveBom`, rules.json `identity.bom`). 미등록 조합(Table 1 등)=Skip | ✅ 완료 (→ part_number_parsing.md) |
| Ver | v2.5 — 프로그램명 `DDR5 SPD Studio` → **`SPD Studio`** (D4·D5·RDIMM 통합). Editor BOM 판정: 파일명 PID의 SID가 Byte 521~550과 같을 때만 PID로 SC1 판정(`GetBomPid`, Check·Auto-Fix 공통). RDIMM 템플릿 `TPL_RBG58A2_WM` / `TPL_RCG54A2_WM` (SPD_DATA\Templates, S/N 00) | ✅ 완료 |
| Ver | v2.6 — Rev.32.1 DDP/럽쳐: Comp `A`=x8(x4→x8) / Die `X`=16Gb DDP·`Y`=32Gb DDP → DDR4 Byte 6=`91`(DDP)·`00`(SDP) 판정·Fix. DDR5 `X` 차단, `Y` 보류(Skip). Generator 정렬: Purchaser는 외주+V/H/A/0만 소비, RDIMM·Comp는 SC1 우선, Table 1은 외주만 | ✅ 완료 (→ ddr4_spd_bytes.md) |
| CLI | v2.7 — 헤드리스 CLI `SPD_Studio.Cli` (DRAM_Part_Agent 도구 호출용, 로직 공유·GUI 무변경). `check`/`fix --pid --out`/`autogen` + `--dry-run`·`--json`, 종료 코드 0/1/2. fix는 출력 파일 존재 시 거부(원본 덮어쓰기 없음). DDR4 생성 경로 = 레거시 원본 + 신규 PID Fix | ✅ 완료 (→ CHANGELOG.md) |
| Editor | v2.7 — Editor DDR4 지원: Byte 2=`0C` 분기, 512B·DDR4 Key Byte 25그룹·2구간 CRC·`.txt` 열기/저장. 검증·Auto-Fix는 파일명 PID 기준(SID로는 DDR4 위치 파싱 불가). DDR4 Part Info 편집은 비활성 | ✅ 완료 |
| Ver | v2.7.0 — PCB `C`(Rev.32.2) + CLI + Editor DDR4. 버전 단일 출처(csproj 4값) + `CHANGELOG.md` + 버전·커밋·빌드 규칙(§1-1) 도입 | ✅ 완료 |
| Ver | v2.9.0 — 업체 요청 SID 목록(`rules.json` `sidOverride`, ZM Nanya 임가공 → RM 라벨 PN 2건) | ✅ 완료 (→ CHANGELOG.md) |
| Ver | v2.9.1 — `sidOverride` 0Y 전용 항목(0Y 붙은 PID 먼저 조회) + Repair 1차 `RMRDBG58A2P-SPWYSWM1SR`·`0Y` ERP 영업코드 2건 | ✅ 완료 (→ CHANGELOG.md) |
| Ver | v2.9.2 — 모듈 용량 코드 `RG`(24GB)·`SG`(48GB)·`TG`(96GB) 허용 (3G·6G 는 옛 파일 검사용 유지) | ✅ 완료 (→ CHANGELOG.md) |
| Ver | v2.8.0 — 생성기 specs 코드표 정렬: Speed 자리 판독(WP→CP 오판 수정) + WP + XM·ZM 임가공 + IC Brand V·P·Y·Z + PCB D + Comp Test·SMT·Test 확장 + 템플릿 4개 | ✅ 완료 (→ CHANGELOG.md) |

### XMP 3.0 검증 항목 (Phase XMP 세부)

| 항목 | 내용 |
|------|------|
| ID | Byte 640~642 고정값 확인 |
| Profiles Enabled | CM=0x01(P1만), CQ/CR/CS=0x03(P1+P2) |
| Global CRC | Byte 640~701 → Byte 702~703 |
| P1/P2 VPP / VDD / VDDQ | Bank 코드 기반 전압값 확인 |
| P1/P2 tCKAVGmin / tAAmin / tRCDmin / tRPmin | 속도 코드 기반 타이밍 확인 |
| P1/P2 CL Mask | 목표 CL 비트 SET 확인 |
| P1/P2 Name String | "RM-[DataRate]-[CL]-[tRCD]-[tRAS]" 교차 검증 |
| P1/P2 Profile CRC | 각 프로파일 64byte CRC-16 확인 |
| P2 속도 | CQ→CM / CR→CQ / CS→CR (한 단계 낮은 속도) |

---

## 4. 기술 스택

- **언어:** C# / **프레임워크:** .NET / **UI:** WinForms
- **배포:** .exe 단독 실행 (별도 런타임 설치 불필요)

---

## 5. 폴더 구조

```
C:\JSH_Folder\PGM\SPD_Check_PGM\
├── CLAUDE.md
├── CHANGELOG.md                     ← 버전별 변경 이력 (§1-1)
├── publish\                         ← 배포 단일 exe (SPD_Studio.exe / SPD_Studio.Cli.exe / rules.json)
├── SPD_Studio.Cli\                  ← 헤드리스 CLI (Program.cs, SPD_Checker.csproj 참조)
├── JESD400-5C_DDR5.pdf
├── JEDEC ID_2025 (1).pdf
├── .claude\
│   ├── settings.local.json          ← Bash/PowerShell 자동 승인 설정
│   └── docs\
│       ├── part_number_parsing.md   ← 파트 넘버 파싱 규칙 + Speed 코드 표
│       ├── jesd400_bytes.md         ← JESD400-5C Byte 위치 + JEDEC ID 전체 참조
│       ├── phase4_crc.md            ← Phase 4 CRC 설계 (구현 가이드 포함)
│       ├── xmp_bytes.md             ← Intel XMP 3.0 전체 Byte 위치 참조
│       ├── ddr4_spd_bytes.md        ← DDR4 SPD (JESD21-C Annex L R30) Byte 위치 + 확정 기준
│       └── phase_editor_autogen.md  ← Editor / Auto-Gen 기획 + 진행 현황
└── SPD_Checker\
    ├── SPD_Checker.csproj
    ├── Program.cs
    ├── MainForm.cs
    ├── Forms\
    │   ├── LaunchForm.cs            ← 모드 선택 화면 (Check / Editor / Auto-Gen)
    │   ├── SpdEditorForm.cs         ← SPD Editor (Hex Grid + 검증 + Auto-Fix + 초기화)
    │   ├── AutoGenForm.cs           ← Auto-Gen (QR → 골든샘플 자동 생성, 폴더 영속 저장)
    │   ├── ModeDropdown.cs          ← 모드 전환 드롭다운
    │   └── HudTooltipForm.cs        ← Key Byte 툴팁 HUD
    ├── Logic\
    │   ├── SpdChecker.cs            ← 핵심 검증 로직
    │   ├── SpdFixer.cs              ← FAIL 항목 자동 수정 로직
    │   ├── SpdParser.cs             ← 공유 타입·파싱·CRC·템플릿명 조립·SID·Special Code 1
    │   ├── Ddr4Checker.cs           ← DDR4 검증 (기대값 함수 — Ddr4Fixer 공유)
    │   ├── Ddr4Fixer.cs             ← DDR4 자동 수정 + .txt 직렬화
    │   ├── RulesConfig.cs           ← rules.json 식별값 + BOM(SC1×DIMM) 규칙
    │   ├── SpdAutoGen.cs            ← Auto-Gen 생성 로직
    │   ├── VerificationLogger.cs    ← 검증 이력 저장 (SHA256·CSV·Verified/ 복사)
    │   └── AppLogger.cs             ← 시스템 로그 (%LOCALAPPDATA%\SPD_Studio\logs\)
    └── Models\
        ├── CheckResult.cs
        └── SpdInfo.cs
```

---

## 6. 개발 주의사항 (반복 실수 방지)

- **타입 명시:** `new[] { (0x07, 0x25, "RAmos") }` → `new (byte, byte, string)[] { ... }` 로 명시 안 하면 CS1950 에러
- **타이밍 변환 공식:** `nCK = TRUNCATE((ps × 997 / tCK_ps + 1000) / 1000)`
- **CL 보정:** CL만 홀수 결과 시 +1 (짝수 보정)
- **타이밍 비교:** ps 단위 직접 비교, ±1ps 오차 허용
- **Fix 로직:** CRC는 반드시 모든 바이트 수정 마지막에 재계산 (JEDEC CRC → XMP Global CRC → XMP Profile CRC 순)
- **Module Density Fix 불가:** 단독 바이트 없음, Die Density/IO Width/Rank 3개 바이트에서 파생되므로 Fix 대상 제외
- **internal 접근자:** SpdFixer.cs가 SpdChecker의 내부 타입(PartFields, SpeedSpec 등) 사용 — 동일 어셈블리 내 `internal` 선언 필수
- **Auto-Gen 템플릿명:** `TPL_{DIMM}{Density}{Bank}{IO}{Die}{Rank}_{Speed}.sp5` — Sourcing(RM/TM/CM/BM)·DRAM Type(R)·DRAM Mfr 제외 (모두 ApplyFixes로 자동 치환). 예: `TPL_DAG58A1_WM.sp5`
- **Auto-Gen 폴더 설정:** `autogen_settings.cfg` (앱 실행 경로)에 저장·복원. `AutoGenForm` 생성자에서 `LoadSavedFolder()` 호출
- **Editor 초기화 버튼:** `_originalData` 스냅샷(로드/저장 시 갱신)을 `_data`에 복사. `_dirty=false` 후 `SyncGridFromData()` + `RefreshDisplay()`
- **VerificationLogger:** SHA256 해시로 파일 동일성 판단. 동일 해시 → 스킵. 동일 파일명+다른 해시 → 수정된 파일로 신규 행 추가. **파일 복사 안 함** — PASS/FAIL/INCOMPLETE 전부 CSV 이력에만 기록. INCOMPLETE = SKIP 1개 이상.
- **verification_log.csv:** 검증 대상 파일과 **같은 소스 폴더에 직접** 생성(Verified/ 폴더 없음). 컬럼: FileName, SHA256, CheckDate(날짜+시각), OverallResult, Pass/Fail/SkipCount. 엑셀에서 바로 열림.
- **AppLogger 로그 위치:** `%LOCALAPPDATA%\SPD_Studio\logs\app_YYYYMMDD.log` (사용자 본인 폴더라 권한 이슈 없음). 7일 경과 자동 삭제. `Program.Main` 시작 시 `AppLogger.Init()` 호출 + 전역 예외 핸들러 2개(`Application.ThreadException` / `AppDomain.UnhandledException`) 등록 → 모든 미처리 예외 FATAL 기록 후 다이얼로그에 로그 위치 안내.
- **로그 기록 정책:** 정상 클릭(Browse/Clear/Filter 등)은 로그 안 함. 결과 행위(Run/Save/Load/AutoFix/CRC/AutoGen)는 INFO. 사용자 실수(파일 미선택 Run / 작업자 미입력 AutoGen 등)는 WARN. 시스템 예외는 ERROR + stack trace. Hex 셀 편집 오타는 빈도 너무 높아 스킵.
- **rules.json (식별 규칙 외부 설정):** exe 경로에 위치. 값 변경 시 **파일 직접 편집**(hex 문자열, 예: `"spdHub": "0B 10 80 00"`) 후 **재실행** → `⚙ 규칙` 뷰어로 확인. 파일 없으면 기본값(현재 하드코딩 값)으로 자동 생성. **파싱/hex 오류 시 크래시 없이 기본값으로 동작 + WARN 로그**(`RulesConfig.Init` 폴백; 손상된 편집본은 덮어쓰지 않고 보존). SpdChecker/SpdFixer가 상수 대신 이 값 참조.
- **Check Run 병렬:** `Worker_DoWork`가 `Parallel.For`(최대 16)로 파일 검사. `CheckFile`은 정적·무상태(RulesConfig 읽기전용)라 스레드 안전. 결과는 완료 후 파일 순서대로 그리드 일괄 반영(SuspendLayout). 성능 저하 체감 시 `[PERF]` 로그로 검사 vs 그리드 시간 확인.

---

@.claude/docs/part_number_parsing.md
@.claude/docs/jesd400_bytes.md
@.claude/docs/phase4_crc.md
@.claude/docs/xmp_bytes.md
@.claude/docs/phase_editor_autogen.md
@.claude/docs/ddr4_spd_bytes.md
