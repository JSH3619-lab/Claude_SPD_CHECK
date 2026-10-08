# 파트 넘버 파싱 규칙

예시: `RMRDAG58A1P-GPWRRWM7-TN`

---

## 첫 번째 '-' 이전 (본체 파트)

| 위치 | 자릿수 | 항목 | 코드 → 의미 |
|------|--------|------|------------|
| 0~1 | 2 | Sourcing Type | RM=RAmos DRAM / TM=RAmos 3rd / CM=CTST DRAM / BM=CTST 3rd |
| 2 | 1 | DRAM Type | 4=DDR4 / R=DDR5 |
| 3 | 1 | DIMM Type | S=SODIMM / D=UDIMM(288) / G=Gaming UDIMM / R=RDIMM(x80 288) / C=Comp |
| 4~5 | 1~2 | Module Density | 1G / 2G / 4G / 8G / AG=16GB / 3G=24GB / BG=32GB / 6G=48GB / CG=64GB / DG=128GB |
| 다음 | 1 | Bank / VDD | 4=16Bank/1.2V / 5=32Bank/1.1V / 6=32Bank/1.35V / 7=32Bank/1.4V / 8=32Bank/1.25V |
| 다음 | 1 | Composition | 4=X4 / 8=X8 / 6=X16 / A=X8(x4→x8 럽쳐, SPD상 x8) |
| 다음 | 1 | Base Die Density | 4=4Gb / 8=8Gb / A=16Gb / H=24Gb / B=32Gb / X=16Gb DDP(8Gb 다이×2) / Y=32Gb DDP(16Gb 다이×2) |
| 다음 | 1 | Rank | 0=Comp / 1=1Rank / 2=2Rank |

> **파싱 방법:** prefix(2) 제거 후 앞에서부터 순서대로 읽음.  
> Module Density는 두 번째 문자가 'G'이면 2자리(AG, BG, CG), 아니면 1자리(1G, 2G, 4G, 8G)로 판단.

---

## 첫 번째 '-' 이후 (후미 파트)

| 위치 | 항목 | 비고 |
|------|------|------|
| [0] | DRAM Mfr 코드 | G/S=Samsung (80/CE) / H=SK Hynix / N=Nanya / C=CXMT / M=Micron·Spectek (Micron 계열) |
| 문자열 탐색 | Speed 코드 (2자) | 아래 Speed 코드 표 참조 — 고정 위치 아님, 부분문자열 탐색 (Contains) |

---

## 접미사 처리 (StripSuffix)

| 접미사 | 처리 |
|--------|------|
| `0Y` | Part Number 비교 시 제거 (먼저 처리) |
| `-TN` | Part Number 비교 시 제거 |

---

## PID → SID 변환 (SPD Byte 521~550 기입값)

**파일명 = PID**, 그러나 **SPD 내부 Part No 자리(Byte 521~550)에는 SID**가 들어감.
Check 시 `BuildSid(파일명 PID)` 값과 Byte 521~550을 대조. Fix/Auto-Gen 시 SID를 기입.

> 구현: `SpdParser.BuildSid(string pid)` — null 반환 시 호출부에서 PID로 fallback.

### 변환 규칙

**HEAD (첫 '-' 이전):** Sourcing `TM→RM` / `BM→CM` 치환, 나머지 그대로.

**TAIL (첫 '-' ~ 둘째 '-' 이전):** 위치 고정 파싱

| 위치 | 필드 | 처리 |
|------|------|------|
| t[0] | I.C Brand | 유지 |
| t[1] | Comp Type | 유지 |
| t[2] | Comp Test 업체 | **제거** |
| t[3] | Module SMT 업체 | 유지 |
| t[4] | Module Test 업체 | 유지 |
| t[5]·t[6] | Speed (2자) | 유지 |
| t[7] | PCB & Revision | **색상 치환 (v2.4~ PCB 실제 색)**: 초록 `1·2·6`→`G` / 검정 `3·4·5·7·8·9·A·B`→`B` / 색 없음(`0`·`G`·`K`)→DDR4 `G`·DDR5 `B` |
| t[8] | Vendor | **제거** |
| t[9]~ | Purchaser·특수코드·`0Y` | **전부 제거** (v2.2~) |

> TAIL 8자 미만이면 변환 불가 → null. PCB 색상은 PCB 코드로 판별 (v2.4, RDIMM PCB 6=BP Green 실물 `…WMG` 근거).
> 구형/신형 Part가 섞여도 t[0]~t[7](IC~PCB)는 고정 정렬이라 안전.
> **v2.2 (2026-09-09 영업 공지 반영):** 영업코드에서 Purchaser 구분자(H, V 등) 제거 → SID에도 Purchaser 미기입. D5·D4 공통.
> v2.1 이전 SID(`…BH`, `…BV` 등 Purchaser 포함)는 레거시 — Check 시 PN FAIL, Fix로 재기입.
> SID 최대 길이 = HEAD 11 + `-` + 7 = **19자** → D4 Part Number(20자)에도 항상 수용.

### 검증 예시

| PID (파일명) | SID (Byte 521~550 / D4는 329~348) |
|-------------|-------------------|
| `RMRDAG58A1B-SPWRRWM7SB` | `RMRDAG58A1B-SPRRWMB` |
| `TMRDAG58A1A-NZWRRWM7GH0Y` | `RMRDAG58A1A-NZRRWMB` |
| `CMRDAG58A1P-CPWRWWM7G` | `CMRDAG58A1P-CPRWWMB` |
| `TMRSAG58A1A-NYWRRQK7GH0Y` | `RMRSAG58A1A-NYRRQKB` |
| `BMRDAG58A1B-MPARRQK9AA` | `CMRDAG58A1B-MPRRQKB` |
| `TM4D8G4881B-GNRRRWE1GV` | `RM4D8G4881B-GNRRWEG` (D4 신형 실물과 일치) |
| `TMRRBG58A2P-GEWRRWM6GHA` | `RMRRBG58A2P-GERRWMG` (RDIMM, PCB 6 Green — 실물 일치) |

> 파일명 = PID(+`-TN`), ERP 품목코드 BIN은 `-TN{Density}A00`. SID 정석도 `-TN…A00`까지이나 SPD PN 자리(D5 30자/D4 20자)에는 첫 `-` 이후 TAIL 부분까지만 기입.

---

## Special Code 1 → BOM 장치 ID (v2.4, `SpdParser.GetSpecialCode1` + `RulesConfig.ResolveBom`)

| 항목 | 규칙 |
|------|------|
| SC1 위치 | Vendor(t[8]) 다음. 외주(TM/BM)이고 t[9]가 V/H/A/0이면 Purchaser로 소비 후 다음 글자 (v2.6, Generator `ParseModuleFullPart` 동일). Blank(`0`)는 생략 |
| 1글자 모호 | 특수코드가 1글자뿐이고 SC2에도 있는 글자(`B`, `1`)면 SC2로 해석. **단 SC1 필수 DIMM(Table 2: R=A/B, C=X)은 SC1 우선** (v2.6) |
| SC1 코드 | Table 1 = 1/2/X (Blank=MPS+Renesas) / Table 2 = A/B/X |
| Table 선택 | **외주(TM/BM)** + Vendor=`A` + Purchaser=`A` → Table 1, 그 외 Table 2 (v2.6: 자사 `…AA`는 Table 2) |
| 기대값 | SC1 Blank + 비RDIMM = ANPEC (`rules.json identity.spdHub/pmic`). 그 외는 `rules.json identity.bom` (`sc1`·`dimm`·`spdHub`·`pmic`·`ts`·`rcd`) |
| 미등록 조합 | Check = **Skip(기준 미정의)**, Fix = 원본 유지 |

| SC1 | DIMM | SPD Hub (194~197) | PMIC (198~201) | TS (210~213) | RCD (240~243) | 근거 |
|-----|------|------------------|----------------|--------------|---------------|------|
| 0 | 비RDIMM | `0B 10 80 00` ANPEC | `0B 10 82 44` ANPEC | - | - | 기존 |
| A | R | `86 32 80 15` Montage SPD5118 | `8A 8C 81 20` Richtek PMIC5010 | `86 32 C1 20` Montage TS5110×2 | `86 32 81 10` Montage RCD02 | RDIMM 샘플 실측 (SPD_DATA3) |
| Table 1 (0/1/2), B, 0+RDIMM | - | 미등록 → Skip | | | | 값 확보 시 bom 추가 |

---

## AutoGen 생성 체계 검증 (`SpdParser.ValidatePartSystem`)

AutoGen 생성 전, Part Number가 체계에 맞는지 검사. **위반 시 생성 차단**(이력 그리드 FAIL + 사유).
파일명은 `EnsureGradeSuffix`로 **`-TN` 디폴트 부착**(이미 2번째 `-` 있으면 유지).

### 자리별 허용값 (없으면 차단)

| 자리 | 허용값 |
|------|--------|
| Sourcing | RM / TM / CM / BM |
| DRAM Type | 4 / R |
| DIMM Type | S / D / G / C / R |
| Density | 1G / 2G / 4G / 8G / AG / 3G / BG / 6G / CG / DG |
| Bank/VDD | 4 / 5 / 6 / 7 / 8 |
| Composition | 4 / 8 / 6 / A |
| Die Density | 4 / 8 / A / H / B / X / Y (X는 DDR4 전용 — DDR5 차단) |
| Rank | 0 / 1 / 2 |
| CompGen(#9) | A~Z (영문자 전체) |
| IC Brand(t0) | S / G / H / M / C / N |
| Comp Type(t1) | P/U/N/H/M/C/D/G/T/F/E/Q/W/J/A/X/Y/Z |
| Comp Test(t2) | R / S / A / W / G / 1 / 2 / 4 / 5 |
| Module SMT(t3) | 0 / R / E / T / G / Y / D / L / 1 / 2 / 4 / 5 |
| Module Test(t4) | 0 / R / T / G / Y / D / L / 1 / 2 / 4 / 5 / S |
| PCB(t7) | 0~9 / A / B / G / K |
| Vendor(t8, 있으면) | S / G / B / A |
| Purchaser(t9) | 외주만: V / H / A (자사는 t9~ = 특수코드 자리) |

> Speed(t5~6)는 SPEED_MAP 등록 코드로 별도 검증. CompGen은 표가 `…`로 열려 있어 A~Z 전체 허용.

### Purchaser 규칙 (양방향)

- **외주(TM/BM)** → t[9] Purchaser(V/H/A) **필수** (없으면 차단)
- **자사(RM/CM)** → t[9]에 `V`/`H`면 차단. `A`는 Special Code 1(Table 2)과 겹쳐 특수코드로 허용 (v2.4, 기존엔 `…7SB`처럼 특수코드 붙은 자사 파트도 차단되던 버그)

---

## Speed 코드 → 기대값 매핑

| Speed 코드 | 속도 등급 | Clock | tCK (ps) | tCKAVGmin | CL | tRCD(nCK) | tRP(nCK) |
|------------|---------|-------|----------|-----------|----|-----------| ---------|
| QK | DDR5-4800 | 2400 MHz | 416 ps | 0x01A0 | 40 | 39 | 39 |
| WM | DDR5-5600 | 2800 MHz | 357 ps | 0x0165 | 46 | 45 | 45 |
| CM | DDR5-6000 | 3000 MHz | 333 ps | 0x014D | 34 | 44 | 44 |
| CA | DDR5-6000 | 3000 MHz | 333 ps | 0x014D | 48 | 48 | 48 |
| CP | DDR5-6400 | 3200 MHz | 312 ps | 0x0138 | 52 | 52 | 52 |
| CQ | DDR5-6400 | 3200 MHz | 312 ps | 0x0138 | 36 | 44 | 44 |
| CR | DDR5-6800 | 3400 MHz | 294 ps | 0x0126 | 36 | 44 | 44 |
| CS | DDR5-7200 | 3600 MHz | 277 ps | 0x0115 | 38 | 46 | 46 |

> **CA (v2.4):** JEDEC DDR5-6000B 48/48/48, Bank 8(1.25V). XMP 없음 → JEDEC 영역을 CA 타이밍으로 검증.  
> **tCK 계산:** tCK_ps = truncate(2,000,000 / DataRate_MT_s)  
> **tAA 기대값 (ps):** CL × tCK_ps  
> **tRCD/tRP 기대값 (ps):** nCK × tCK_ps  
> **타이밍 비교:** ±1ps 오차 허용 (반올림 차이)  
> **CL 보정:** 계산된 CL이 홀수이면 +1 (짝수 보정)  
> **Speed 코드 파싱:** 첫 번째 '-' 이후 문자열에서 Contains 검색

---

## Speed → Bank/VDD 코드 매핑 (파일명 검증용)

속도 등급별로 기대되는 Bank/VDD 코드가 정해져 있음 (POD 기준).

| 속도 등급 | Speed 코드 | 기대 Bank/VDD 코드 | 의미 |
|-----------|-----------|-------------------|------|
| DDR5-4800 | QK | **5** | 32 Bank / POD 1.1V |
| DDR5-5600 | WM | **5** | 32 Bank / POD 1.1V |
| DDR5-6000 | CM | **6** | 32 Bank / POD 1.35V |
| DDR5-6000 | CA | **8** | 32 Bank / POD 1.25V |
| DDR5-6400 | CQ | **6** | 32 Bank / POD 1.35V |
| DDR5-6800 | CR | **7** | 32 Bank / POD 1.4V |
| DDR5-7200 | CS | **7** | 32 Bank / POD 1.4V |

> **검증 방법:** 파일명에서 파싱한 Bank/VDD 코드가 Speed 코드에 대응하는 기대값과 일치하는지 확인.  
> **그룹 요약:** 4800·5600 → `5`, 6000·6400 → `6`, 6800·7200 → `7`
