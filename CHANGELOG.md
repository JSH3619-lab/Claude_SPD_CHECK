# Changelog

SPD Studio(GUI `SPD_Studio.exe`) / SPD Studio CLI(`SPD_Studio.Cli.exe`) 변경 이력. 최신이 맨 위.
버전 규칙은 `CLAUDE.md` "버전·커밋·빌드" 절. v2.6 이전 이력은 `git log`와 `CLAUDE.md` Phase 표 참조.

## 2.9.2 - 2026-12-02

모듈 용량 코드 `RG`·`SG`·`TG` 허용 (파트 체계 변경, 생성기 1.6.14)

- `RG` = 24GB, `SG` = 48GB, `TG` = 96GB. 숫자 `3G`·`6G`는 LP 3GB·6GB와 ERP Product Den.·MID에서 구분이 안 돼 모듈에서는 더 쓰지 않음
- `3G`·`6G`는 옛 파일 검사용으로 남김 (`ZMRR6G54H1D` 등)
- 체계 허용 목록(SpdParser)·Module Density 대응표(SpdChecker)·Editor Density 콤보에 추가

## 2.9.1 - 2026-11-30

`sidOverride`에 0Y(Retest) 전용 항목 허용

- 지금까지 Check·Fix는 파일명에서 0Y를 떼고 SID를 찾아서 0Y와 원래 파트가 같은 SID를 썼음. ERP가 0Y 영업코드를 원래 파트와 다르게 준 경우 맞출 수 없었음
- 0Y 붙은 PID가 `sidOverride`에 있으면 그 SID를 먼저 씀(Check·Fix·Editor). 목록에 없으면 이전과 같음
- 항목 2개 추가 (ERP 영업코드 기준, Repair 1차): `RMRDBG58A2P-SPWYSWM1SR` → `RMRDBG58A2P-SPRRWMB`, `RMRDBG58A2P-SPWYSWM1SR0Y` → `RMRDBG58A2P-SPYYWMB`
- `publish\rules.json`에 `sidOverride` 키를 새로 넣음(ZM 2건 포함 4건). 현장 PC의 rules.json에 이 키가 없으면 코드 기본값(같은 4건) 사용
- 회귀: 212 D5 227개 결과 변화 없음(PASS 151·FAIL 62·INCOMPLETE 14, `SPWYSWM1SR` 원래 파트 항목 포함 기준)

## 2.9.0 - 2026-11-25

업체 요청 SID 목록 (`rules.json` `identity.sidOverride`)

- 규칙으로 유도되지 않는 고객 라벨 PN을 PID별로 따로 관리. 목록에 있는 PID는 Check·Fix·Auto-Gen 모두 목록의 SID 사용(ERP 영업코드 기준)
- 첫 항목 2개(RMHK 요청 라모스 로고 라벨): `ZMRDAG58A1A-Y8SRRQK7GH` → `RMRDAG58A1A-NYRRQKB`, `ZMRDAG58A1A-Z8SRRQK7GH` → `RMRDAG58A1A-NZRRQKB`
- `sidOverride` 키가 없는 기존 rules.json은 코드 기본값 사용(현장 PC 수정 불필요). 항목을 바꿀 때는 rules.json에 키를 넣으면 기본값 대신 그 목록을 씀
- 회귀: 212 D5 222개 결과 변화 없음(PASS 146·FAIL 62·INCOMPLETE 14)

## 2.8.0 - 2026-11-25

파트 규칙을 RamosPartGenerator `specs/shared.json` 코드표에 맞춤 (D5)

- **Speed 판독 수정**: 후미 문자열 검색 대신 자리로 판독(PID 후미 6·7번째, SID는 5·6번째). `CPRRRWP7G`가 Comp Type·Test 자리 "CP"에 걸려 6400으로 오판되던 문제 해결
- **WP (5600 Premium)** 추가: JEDEC 타이밍·전압은 WM과 같음, XMP 없음. Auto-Gen은 WM 템플릿 사용
- **XM·ZM (임가공 모듈)** 허용: 파일명 접두·체계 검증. SID는 접두 그대로(ERP `ZMRDAG58A1A-Y8RRQKB`). Comp Type 0~8, Vendor X·A·U·E·G, Purchaser H·A·U·E(없음 가능)
- **IC Brand** V·P(GIGA S1 → Samsung `80 CE`), XM·ZM 전용 Y·Z(Nanya `83 0B`). `rules.json` dramMfr에 4개 추가(현장 PC의 기존 rules.json은 직접 추가 필요)
- **PCB `D`** (BP Black, x4 7.5x11.5) 허용, SID 색 B / **Comp Test·SMT·Module Test** 자리를 생성기 tester 표(SMT·Test는 `0` 포함)로 맞춤
- **템플릿 4개 추가** (`SPD_DATATemplates`, 212 현장 PASS 파일 복사): `TPL_DBG58A2_WM`·`TPL_SBG58A2_WM`·`TPL_SBG58A2_QK`·`TPL_GBG68A2_CM`. 해당 조합 현장 파일 22개 재생성 결과 모두 PASS, 차이는 주차(515~516) 또는 Byte 12~14(다이별 옵션, 원본 파일 값 따름)
- 회귀: 212 D5 222개 PASS→FAIL 0건(FAIL→PASS 9건: WP 5·ZM 2·IC Brand P 구형 2), D4 211 185개·RDIMM 240 12개 결과 변화 없음

## 2.7.0 - 2026-10-22

헤드리스 CLI 추가 + Editor DDR4 지원 + PCB `C` 반영 (DRAM_Part_Agent 도구 호출 구조, "로직 하나, 입구 둘")

- **PCB `C` (DRAM PART Rev.32.2)**: BrainPower PCB(Black, 10Layer)를 체계 허용값에 추가, SID 색상 `B`. `RMRDAG58A1A-NZWRRQKCG-TN`·`NZWRRWMCG-TN` Auto-Gen 20/20 PASS.
- **CLI `SPD_Studio.Cli.exe`** (새 프로젝트, GUI 로직 참조 — 판정·생성 로직 변경 없음)
  - `check <file|folder>` / `fix <src> --pid <PID> --out <dir>` / `autogen <PID...> --dir <dir> [--creator]`, 공통 `--dry-run`·`--json`
  - 종료 코드 0 전부 PASS(SKIP 허용) / 1 FAIL 있음 / 2 입력·실행 오류. JSON에 전체 검증 항목, fix는 바뀐 바이트(offset·원본→기대값)
  - `fix`는 출력 파일이 이미 있으면 거부 — 원본 덮어쓰기 경로 없음. DDR4는 레거시 원본 + 신규 PID 파일명으로 Fix하는 생성 경로
  - `rules.json`은 exe 옆(GUI와 같은 `publish\`에 두면 공유). 실행 인자는 시스템 로그에 `[CLI]` 태그로 기록
  - 회귀: DDR4 42개 24/24 PASS, fix·autogen 결과가 Agent 생성본과 바이트 동일
- **Editor DDR4 지원**: Byte 2 = `0x0C`이면 DDR4로 분기
  - 512B 그대로(32행), DDR4 Key Byte 25개 그룹 디코딩·검증 색상, `.txt`(Writer 형식) 열기·저장
  - 검증·Auto-Fix는 Check 모드와 같이 파일명 PID 기준(`Ddr4Checker`/`Ddr4Fixer`), CRC 재계산은 2구간(126/127, 254/255)
  - Part Info 편집은 DDR4에서 비활성(표시만). Check 모드 FAIL → Editor 점프가 DDR4 오프셋으로 이동
- **버전 단일 출처**: csproj 4개 값(`Version`·`AssemblyVersion`·`FileVersion`·`InformationalVersion`)이 창 제목·exe 속성·시작 로그에 반영 (화면의 하드코딩 `v2.6` 6곳 제거)
