# DDR4 SPD Byte 위치 참조 (JESD21-C Annex L)

**출처:** `4_01_02_AnnexL-6R30_DDR4.pdf` — JEDEC Standard No. 21-C **Release 30**, 4.1.2.L-6
(DDR4 SPD Document Release 6 / UDIMM Rev 1.3 · RDIMM Rev 1.4 · LRDIMM Rev 1.5 · NVDIMM-N Rev 1.3)

> 구판 `DDR4_01_02_12R23A.pdf`(Release 23A) 대비 **R30이 기준**. 주요 갱신: 2666/2933/3200 Speed Bin 확정, High CL Range(CL 23~52),
> 12Gb/24Gb Density, tWR/tWTR(Byte 41~45), nCK 보정 2.5%, Byte 10 Secondary Package, Hybrid(NVDIMM) 영역.
> XMP 2.0(DDR4, Byte 384~)은 이 문서 범위 밖(Intel 별도 스펙).

## ★ 자사 DDR4 확정 기준 (2026-10-07, v2.3 `Ddr4Checker` 구현)

| 항목 | 기준 |
|------|------|
| 대상 | 신형 파트만 (TAIL[5..6]=WE/TD). 구형(IC Brand 없음)=레거시 → Skip |
| 파일 | Writer 장비 `.txt` — 공백 구분 Hex, 16바이트/줄, LF, 끝 개행 없음, 512B |
| Speed | WE=3200 (tCK 625, 22-22-22) / TD=2666 (tCK 750, 19-19-19). tAA/tRCD/tRP는 **nCK 판정**(R30 정수식), 기입값 13.75ns(`6E`/`00`) = 3200AA / 2666V-D |
| 고정값 | Byte 0=23, 1=11, 2=0C, 7~10=08/00/60/00, 11=03, 13=03, 14~17=00 (레거시 131개 전부 동일) |
| DDP (v2.6) | Die `X`/`Y` → Byte 6=`91`(Non-mono/다이 2/Multi-load), 그 외 `00`. Byte 4·5·tRFC는 다이 기준(X=8Gb, Y=16Gb). Rank 코드=SPD Rank(DDP 다이 각각 1 Rank). Raw Card=기준 미정의 Skip. Comp `A`(럽쳐)=x8 |
| 파트 유도 | Byte 3 (D/G=02, S=03) / 4 (x16=2BG) / 5 (Row·Col) / 12 / 128 높이(U 11, SO 0F) / 130 Raw Card 종류(Rev 제외) / 131 미러링(2R=01) |
| tRFC | 다이별 — 8Gb 350/260/160, 16Gb 550/350/260 ns |
| tWR/tWTR | 15 / 2.5 / 7.5 ns (전 Bin 공통) |
| 제조 정보 | 320/321=07 25, PN 329~348=SID(빈칸 0x20), 350/351=IC Brand 매핑(D5 동일), **352 Stepping=00 고정**, 353~383=00 |
| 제외 | Hub/PMIC(DDR4 없음 — PDF 31.0 "SPD Fudan"은 표기용), XMP, Byte 60~77, tFAW/tRRD, 129, 384~511, HM(빈다운 없음) |

---

## 0. DDR5 대비 핵심 차이 (구현 영향 큰 순)

| 항목 | DDR5 (현재 구현) | DDR4 | 영향 |
|------|-----------------|------|------|
| 파일 크기 | 1024 B | **512 B** (사용 384 B) | 크기 체크 분기 |
| DRAM Type (Byte 2) | `0x12` | **`0x0C`** (DDR4E=`0x0E`) | 판별 키 |
| 타이밍 인코딩 | ps 16-bit LE | **MTB(125ps) 1 byte + FTB(1ps, signed) 보정** | 타이밍 비교 로직 신규 |
| nCK 변환 | `TRUNC((ps×997/tCK+1000)/1000)` | **`TRUNC((ps×1000/tCK + 974)/1000)`** (2.5% 보정) | 공식 분기 |
| JEDEC CRC | 1구간: 0~509 → 510/511 | **2구간:** 0~125 → 126/127, 128~253 → 254/255 | CRC 검증·Fix 분기 |
| Module Mfr ID | 512/513 | **320/321** | 오프셋 |
| Part Number | 521~550 (**30자**) | **329~348 (20자)** | SID 20자 초과 시 기입 불가 |
| DRAM Mfr ID | 552/553 | **350/351** | 오프셋 |
| DRAM Stepping | 554 | **352** | 오프셋 |
| Vendor 영역 | 555~639 | **353~381** (+382~383 Reserved=0x00) | CleanVendorArea 범위 |
| Die Density | Byte 4 bits[4:0] | **Byte 4 bits[3:0]** (+ BG/BA 같은 바이트) | 코드값 다름 |
| Bank Group | Byte 7 | **Byte 4 bits[7:4]** | 오프셋·인코딩 |
| I/O Width | Byte 6 bits[7:5] | **Byte 12 bits[2:0]** | 오프셋 |
| Rank | Byte 234 bits[5:3] | **Byte 12 bits[5:3]** | 오프셋 |
| VDD | Byte 16 | **Byte 11** (1.2V=`0x03`) | 오프셋·값 |
| SPD Hub / PMIC | 194~201 | **없음** (Byte 14 Thermal Sensor만) | 검증 Skip |
| CRC 알고리즘 | CRC-16 poly 0x1021, init 0 | **동일** | `ComputeCrc16` 재사용 |
| JEP-106 인코딩 | 1st=cont+odd parity / 2nd=code | **동일** | Mfr ID 테이블 재사용 |

---

## 1. Address Map (128 B × 4 쓰기보호 블록)

| Block | Byte | Hex | 내용 |
|-------|------|-----|------|
| 0 | 0~127 | 0x000~0x07F | Base Configuration & DRAM Parameters (CRC 126/127) |
| 1 하 | 128~191 | 0x080~0x0BF | Standard Module Parameters (Byte 3 bits[3:0]로 UDIMM/RDIMM/LRDIMM 분기) |
| 1 상 | 192~255 | 0x0C0~0x0FF | Hybrid(NVDIMM) Parameters — 일반 모듈은 Unused. **CRC 254/255가 128~253 전체 커버** |
| 2 하 | 256~319 | 0x100~0x13F | Hybrid Extended Function — 일반 모듈은 Reserved(0x00) |
| 2 상 | 320~383 | 0x140~0x17F | Manufacturing Information (**CRC 없음**) |
| 3 | 384~511 | 0x180~0x1FF | End User Programmable (XMP 2.0 위치) |

> 쓰기보호: Block 0·1은 **필수 WP**, Block 3은 WP 금지. Block 2는 NVDIMM만 WP.

---

## 2. Block 0 — Base Configuration (Byte 0~127)

| Byte | Hex | 항목 | 인코딩 / 비고 |
|------|-----|------|--------------|
| 0 | 0x000 | SPD Bytes Used/Total | bits[6:4]=Total(001=256/010=512), bits[3:0]=Used(0011=384/0100=512). **통상 `0x23`** |
| 1 | 0x001 | SPD Revision | 상위=Encoding / 하위=Additions. 1.0=`0x10`, 1.1=`0x11` … (UDIMM 최신 1.3=`0x13`) |
| 2 | 0x002 | **DRAM Device Type** | **DDR4 = `0x0C`** / DDR4E=`0x0E` (DDR3=0x0B, DDR5=0x12) |
| 3 | 0x003 | **Module Type** | bit7=Hybrid / bits[6:4]=Hybrid 종류 / bits[3:0]=Base: 1=RDIMM / **2=UDIMM** / **3=SO-DIMM** / 4=LRDIMM / 5=Mini-RDIMM / 6=Mini-UDIMM / 8=72b-SO-RDIMM / 9=72b-SO-UDIMM / C=16b-SO / D=32b-SO (DDR5와 1·2·3 동일) |
| 4 | 0x004 | **Density & Banks** | 아래 §2.1 (다이 1개 기준 용량) |
| 5 | 0x005 | Addressing | bits[5:3]=Row(000=12 … 100=16, 101=17, 110=18) / bits[2:0]=Col(000=9, 001=10, 010=11, 011=12) |
| 6 | 0x006 | Primary Package Type | bit7: 0=Monolithic/1=Non-mono / bits[6:4]=Die수-1 / bits[1:0]: 00=미지정(Mono) / 01=Multi-load(DDP·QDP) / 10=3DS |
| 7 | 0x007 | Optional Features | bits[5:4]=tMAW / bits[3:0]=MAC (1000=Unlimited) |
| 8 | 0x008 | Thermal & Refresh | Reserved **0x00** |
| 9 | 0x009 | Other Optional | bits[7:6]: 00=PPR 미지원/01=hPPR 지원 / bit5=Soft PPR / bit4=MBIST PPR |
| 10 | 0x00A | Secondary Package Type | **비대칭 모듈만.** 대칭(일반) 모듈은 **`0x00` 필수** |
| 11 | 0x00B | **Module Nominal VDD** | bit0=1.2V operable / bit1=1.2V endurant / bits[7:2]=0 → **`0x03`** |
| 12 | 0x00C | **Module Organization** | bit6=Rank Mix(0=대칭) / bits[5:3]=Package Rank(000=1R … 111=8R) / bits[2:0]=Width(000=x4/001=x8/010=x16/011=x32) |
| 13 | 0x00D | Bus Width | bits[4:3]=ECC(00=없음/01=8bit) / bits[2:0]=Primary(011=64bit). **non-ECC 64bit=`0x03`**, ECC 72bit=`0x0B` |
| 14 | 0x00E | Thermal Sensor | bit7=1 → TSE2004av 탑재 |
| 15 | 0x00F | Extended Module Type | Byte 3 bits[3:0]=0000일 때만. 현재 전부 Reserved |
| 16 | 0x010 | Reserved | 0x00 |
| 17 | 0x011 | **Timebases** | bits[3:2]=MTB(00=125ps) / bits[1:0]=FTB(00=1ps) → **`0x00` 고정** |
| 18 | 0x012 | **tCKAVGmin** (MTB) | FTB = Byte 125 (§3 표) |
| 19 | 0x013 | tCKAVGmax (MTB) | FTB = Byte 124. **SDP/DDP 1.6ns = `0x0D`+`0xE7`**, 3DS 1.5ns = `0x0C`+`0x00` |
| 20~23 | 0x014~0x017 | **CAS Latencies Supported** | §2.3 |
| 24 | 0x018 | **tAAmin** (MTB) | FTB = Byte 123 |
| 25 | 0x019 | **tRCDmin** (MTB) | FTB = Byte 122 |
| 26 | 0x01A | **tRPmin** (MTB) | FTB = Byte 121 |
| 27 | 0x01B | tRAS/tRC 상위 nibble | bits[7:4]=tRC MSN / bits[3:0]=tRAS MSN |
| 28 | 0x01C | tRASmin LSB | 12-bit (Byte27[3:0]:Byte28), MTB, FTB 없음 |
| 29 | 0x01D | tRCmin LSB | 12-bit (Byte27[7:4]:Byte29), MTB, FTB = Byte 120 |
| 30~31 | 0x01E~0x01F | tRFC1min | 16-bit LE, MTB — §2.4 |
| 32~33 | 0x020~0x021 | tRFC2min | 16-bit LE, MTB — §2.4 |
| 34~35 | 0x022~0x023 | tRFC4min | 16-bit LE, MTB — §2.4 |
| 36~37 | 0x024~0x025 | tFAWmin | 12-bit (Byte36[3:0]:Byte37), MTB (page size 의존) |
| 38 | 0x026 | tRRD_Smin | MTB, FTB = Byte 119 |
| 39 | 0x027 | tRRD_Lmin | MTB, FTB = Byte 118 |
| 40 | 0x028 | tCCD_Lmin | MTB, FTB = Byte 117 |
| 41~42 | 0x029~0x02A | **tWRmin** | 12-bit (Byte41[3:0]:Byte42). **전 DDR4 bin 15ns → `00 78`** |
| 43 | 0x02B | tWTR 상위 nibble | bits[7:4]=tWTR_L / bits[3:0]=tWTR_S |
| 44 | 0x02C | **tWTR_Smin** | 12-bit. **전 bin 2.5ns → Byte43[3:0]=0, Byte44=`0x14`** |
| 45 | 0x02D | **tWTR_Lmin** | 12-bit. **전 bin 7.5ns → Byte43[7:4]=0, Byte45=`0x3C`** |
| 46~59 | 0x02E~0x03B | Reserved | 0x00 |
| 60~77 | 0x03C~0x04D | Connector↔SDRAM Bit Mapping | 1 byte = 1 nibble (60=DQ0-3 … 67=DQ28-31, 68/69=CB0-7, 70=DQ32-35 … 77=DQ60-63). bits[7:6]=Rank Map / bit5=상·하 nibble(x4는 0) / bits[4:0]=Nibble Map |
| 78~116 | 0x04E~0x074 | Reserved | 0x00 |
| 117~125 | 0x075~0x07D | **FTB Fine Offset** | 117=tCCD_L / 118=tRRD_L / 119=tRRD_S / 120=tRC / 121=tRP / 122=tRCD / 123=tAA / 124=tCKmax / **125=tCKmin** (2의 보수, −128~+127ps) |
| 126~127 | 0x07E~0x07F | **CRC (Base)** | Byte **0~125** → 126(LSB)/127(MSB) |

### 2.1 Byte 4 — Density & Banks

| bits | 필드 | 인코딩 |
|------|------|--------|
| [7:6] | Bank Group Bits | 00=BG없음 / **01=2 BG** / **10=4 BG** |
| [5:4] | Bank Address Bits | **00=4 banks/BG** / 01=8 banks/BG |
| [3:0] | Die Density | 0011=2Gb / **0100=4Gb** / **0101=8Gb** / **0110=16Gb** / 0111=32Gb / **1000=12Gb** / **1001=24Gb** |

**파일명 Die 코드 → Byte 4 기대값 (계산)**

| Die 코드 | Density | x4/x8 (4BG×4 = 16 bank) | x16 (2BG×4 = 8 bank) |
|---------|---------|-------------------------|----------------------|
| `4` | 4Gb | `0x84` | `0x44` |
| `8` | 8Gb | `0x85` | `0x45` |
| `A` | 16Gb | `0x86` | `0x46` |
| `H` | 24Gb | `0x89` | `0x49` |
| `B` | 32Gb | `0x87` | `0x47` |

> ⚠ 파트 체계 Bank 코드 `4` = "16Bank/1.2V"인데 **x16 DDR4는 8 bank(2BG)**. x16 DDR4 파트가 있으면 Bank 코드 검증 규칙 재정의 필요.

### 2.2 Byte 12 — Module Organization 기대값 (대칭, bit6=0)

| Rank \ Width | x4 | x8 | x16 |
|--------------|----|----|-----|
| 1R | `0x00` | `0x01` | `0x02` |
| 2R | `0x08` | `0x09` | `0x0A` |

**용량 공식:** `Total = Die용량 / 8 × 64 / Width × Logical Ranks` (3DS만 Rank × Byte6 die수) — DDR5 공식과 동일 취지.

### 2.3 Byte 20~23 — CL Mask (Byte 23 bit7로 범위 선택)

| Byte | Low Range (Byte23 bit7=0) | High Range (Byte23 bit7=1) |
|------|--------------------------|---------------------------|
| 20 | bit0~7 = CL 7~14 | CL 23~30 |
| 21 | CL 15~22 | CL 31~38 |
| 22 | CL 23~30 | CL 39~46 |
| 23 | bit0~5 = CL 31~36 / bit6 Rsvd / **bit7=0** | CL 47~52 / bit6 Rsvd / **bit7=1** |

> DDR4 UDIMM(CL ≤ 36)은 **Low Range** 사용. 목표 CL의 비트 SET 여부로 검증 가능(XMP CL Mask 검증과 같은 방식).

### 2.4 tRFC 기대값 (Die Density별, MTB 16-bit LE)

| Die | tRFC1 (Byte 30~31) | tRFC2 (32~33) | tRFC4 (34~35) |
|-----|-------------------|---------------|---------------|
| 4Gb | 260ns `20 08` | 160ns `00 05` | 110ns `70 03` |
| 8Gb | 350ns `F0 0A` | 260ns `20 08` | 160ns `00 05` |
| 16Gb | 550ns `30 11` | 350ns `F0 0A` | 260ns `20 08` |

(표기는 파일 저장 순서 LSB→MSB)

---

## 3. 타이밍 인코딩 (MTB + FTB) — DDR5와 가장 큰 차이

```
tXX(ps) = MTB_byte × 125 + (sbyte)FTB_byte
```

**기입 규칙:** 125로 나누어떨어지면 FTB=0. 아니면 `MTB = ceil(ps/125)`, `FTB = ps − MTB×125` (음수 보정).

**tCK 정의 (R30):** ps 단위 **소수점 버림** — 0.9375ns → **937ps** (R23A는 938로 반올림했으나 R30에서 변경), 1.0714ns → 1071ps.

**nCK 변환 (R30, 정수식 우선):**
```
nCK = TRUNCATE( (param_ps × 1000 / tCK_ps + 974) / 1000 )
```
> 실수식 `ceil(param/tCK − 0.025)`과 동일. 충돌 시 **정수식 우선**. (R23A의 0.01 보정은 폐기)

### 3.1 tCKAVGmin (Byte 18 / Byte 125)

| 속도 | tCK | Byte 18 | Byte 125 |
|------|-----|---------|----------|
| DDR4-1600 | 1.250 ns | `0x0A` | `0x00` |
| DDR4-1866 | 1.071 ns | `0x09` | `0xCA` (−54) |
| DDR4-2133 | 0.937 ns | `0x08` | `0xC1` (−63) |
| DDR4-2400 | 0.833 ns | `0x07` | `0xD6` (−42) |
| DDR4-2666 | 0.750 ns | `0x06` | `0x00` |
| DDR4-2933 | 0.682 ns | `0x06` | `0xBC` (−68) |
| DDR4-3200 | 0.625 ns | `0x05` | `0x00` |

### 3.2 Speed Bin별 tAA / tRCD / tRP (SDP·DDP, 문서 Table 48 기준)

tAA=tRCD=tRP 동일값. `Byte 24/25/26` = MTB, `Byte 123/122/121` = FTB.

| Bin | CL-tRCD-tRP | 시간 | MTB | FTB |
|-----|-------------|------|-----|-----|
| 2133P | 15-15-15 | 14.06 ns | `0x71` | `0xBF` (−65) |
| 2133R | 16-16-16 | 15.00 ns | `0x78` | `0x00` |
| 2400R | 16-16-16 | 13.32 ns | `0x6B` | `0xC9` (−55) |
| 2400T | 17-17-17 | 14.16 ns | `0x72` | `0xA6` (−90) |
| 2400U | 18-18-18 | 15.00 ns | `0x78` | `0x00` |
| 2666T | 17-17-17 | 12.75 ns | `0x66` | `0x00` |
| 2666U | 18-18-18 | 13.50 ns | `0x6C` | `0x00` |
| **2666V** | 19-19-19 | 14.25 ns | `0x72` | `0x00` |
| 2666W | 20-20-20 | 15.00 ns | `0x78` | `0x00` |
| 2933V | 19-19-19 | 12.96 ns | `0x68` | `0xD8` (−40) |
| 2933W | 20-20-20 | 13.64 ns | `0x6E` | `0x92` (−110) |
| **2933Y** | 21-21-21 | 14.32 ns | `0x73` | `0xC9` (−55) |
| 2933AA | 22-22-22 | 15.00 ns | `0x78` | `0x00` |
| 3200W | 20-20-20 | 12.50 ns | `0x64` | `0x00` |
| **3200AA** | 22-22-22 | 13.75 ns | `0x6E` | `0x00` |
| 3200AB | 24-24-24 | 15.00 ns | `0x78` | `0x00` |

> CL 열은 `시간 / tCK`로 역산한 값(정수식 nCK 공식 적용). **굵게 표시**는 JEDEC 표준 UDIMM에 흔히 쓰는 bin(2666V / 2933Y / 3200AA)이며 참고용 — 자사 파트별 적용 bin은 확정 필요.
> `-D`(downbin) 변형과 3DS bin은 표에서 생략. 원문 Table 48(tAA)·49(tRCD)·50(tRP) 참조.

---

## 4. Block 1 — Module Specific (Byte 128~191)

### UDIMM / SO-DIMM (Byte 3 = 0x02 / 0x03) — §9.1

| Byte | 항목 | 인코딩 |
|------|------|--------|
| 128 | Raw Card Ext + Nominal Height | bits[7:5]=Raw Card Rev 확장 / bits[4:0]=높이(00000=≤15mm, 00001=15~16mm … 11111=>45mm) |
| 129 | Max Thickness | bits[7:4]=Back / bits[3:0]=Front (0000=≤1mm, 0001=1~2mm …) |
| 130 | Reference Raw Card | bit7=확장(0:A~AL / 1:AM~CB) / bits[6:5]=Rev / bits[4:0]=Card (11111=ZZ, JEDEC 레퍼런스 미사용) |
| 131 | Address Mirroring | bit0: Rank1 0=standard / 1=mirrored |
| 132~191 | Reserved | 0x00 (192~253도 비Hybrid면 0x00) |
| 254~255 | **CRC (Block 1)** | Byte **128~253** → 254(LSB)/255(MSB) |

### RDIMM (Byte 3 = 0x01) — §9.2

| Byte | 항목 |
|------|------|
| 128~130 | UDIMM과 동일 (Height / Thickness / Raw Card) |
| 131 | DIMM Attributes: bits[3:2]=DRAM row 수 / bits[1:0]=Register 수 |
| 132 | Heat Spreader (bit7) |
| 133~134 | **Register(RCD) Mfr ID** (JEP-106, 미기입 시 0x00) |
| 135 | Register Revision (미기입 0xFF) |
| 136 | Register→DRAM Address Mirroring (bit0) |
| 137 | RCD 출력 드라이브 (CS/CA/ODT/CKE) |
| 138 | RCD 출력 드라이브 (CK) |
| 139~191 | Reserved 0x00 |
| 254~255 | CRC (128~253) |

### LRDIMM (Byte 3 = 0x04) — §9.3 / NVDIMM — §10~11

LRDIMM: 128~138 RDIMM 유사 + 139 DB Rev / 140~143 Rank별 VrefDQ / 144~156 DB·DRAM 드라이브·ODT·DFE / 157~191 Reserved.
NVDIMM: 192~253 Hybrid 파라미터, 256~319 Extended Function. **자사 해당 없음 — 상세 생략.**

---

## 5. Block 2 상 — Manufacturing Information (Byte 320~383, CRC 없음)

| Byte | Hex | 항목 | 형식 |
|------|-----|------|------|
| 320 | 0x140 | Module Mfr ID 1st | continuation 수 + odd parity(bit7) |
| 321 | 0x141 | Module Mfr ID 2nd | JEP-106 code |
| 322 | 0x142 | 제조 위치 | 제조사 정의 |
| 323~324 | 0x143~0x144 | 제조 날짜 | **BCD** Year / Week (2014년 47주 = `14 47`) |
| 325~328 | 0x145~0x148 | Serial Number | 제조사 정의 (320~328 = 9 byte 고유 ID) |
| 329~348 | 0x149~0x15C | **Part Number** | ASCII **20자**, 빈칸 = `0x20` |
| 349 | 0x15D | Module Revision | 제조사 정의 |
| 350 | 0x15E | DRAM Mfr ID 1st | Module Mfr와 동일 인코딩 |
| 351 | 0x15F | DRAM Mfr ID 2nd | |
| 352 | 0x160 | DRAM Stepping | straight hex, `0xFF`=미제공 (DDR5 554와 동일 규칙) |
| 353~381 | 0x161~0x17D | Mfr Specific Data | 자유 영역 (DDR5 555~639 대응) |
| 382~383 | 0x17E~0x17F | Reserved | 0x00 |

---

## 6. 현재 검증 항목 → DDR4 대응표 (구현 시 참고)

| 현재 CheckItem (DDR5) | DDR4 대응 | 비고 |
|----------------------|-----------|------|
| DRAM Type = 0x12 | Byte 2 = `0x0C` | |
| Module Type | Byte 3 bits[3:0] (동일 인코딩) | bits[7:4]=0 (비Hybrid) |
| Die Density | Byte 4 bits[3:0] | 코드표 §2.1 |
| I/O Width | Byte 12 bits[2:0] | |
| Bank Groups | Byte 4 bits[7:4] | x16 예외 |
| VDD | Byte 11 = `0x03` | |
| tCKAVGmin | Byte 18 + 125 | MTB/FTB 합산 |
| tAA / tRCD / tRP | 24+123 / 25+122 / 26+121 | MTB/FTB 합산, §3.2 |
| Rank | Byte 12 bits[5:3] | bit6=0 확인 |
| Module Density | §2.2 공식 | |
| JEDEC CRC | 0~125→126/127 **+** 128~253→254/255 | 2개 항목 |
| Module Mfr / DRAM Mfr | 320/321 · 350/351 | |
| Part Number (SID) | 329~348 (20자) | |
| DRAM Stepping | 352 | |
| SPD Hub / PMIC | **해당 없음 → Skip** | |
| XMP 3.0 | **해당 없음** (DDR4는 XMP 2.0, 별도 스펙) | |
| Vendor 영역 정리 | 353~381 | |
| (신규 후보) tWR / tWTR_S / tWTR_L | 41~42 / 43~44 / 43·45 | 전 bin 고정값 15 / 2.5 / 7.5 ns |
| (신규 후보) tRFC1/2/4 | 30~35 | Die Density별 고정값 §2.4 |
