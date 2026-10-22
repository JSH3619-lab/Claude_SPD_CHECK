# Changelog

SPD Studio(GUI `SPD_Studio.exe`) / SPD Studio CLI(`SPD_Studio.Cli.exe`) 변경 이력. 최신이 맨 위.
버전 규칙은 `CLAUDE.md` "버전·커밋·빌드" 절. v2.6 이전 이력은 `git log`와 `CLAUDE.md` Phase 표 참조.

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
