using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SPD_Checker.Models;

namespace SPD_Checker.Logic
{
    // ── DDR4 SPD 검증 (JESD21-C Annex L Release 30) ─────────────────────────
    // 파일명 HEAD[2]='4' 이면 DDR4. 신형 파트(TAIL[5..6]=Speed 코드)만 검증, 구형은 레거시 → Skip.
    // 기대값 기준: .claude/docs/ddr4_spd_bytes.md (2026-10-07 확정). Ddr4Fixer가 같은 기대값 사용.
    internal static class Ddr4Checker
    {
        // ── Byte Offsets (DDR4) ──────────────────────────────────────────────
        public const int SPD_SIZE              = 512;
        public const int CRC0_LENGTH           = 126;   // Byte 0~125 → 126/127
        public const int CRC1_BASE             = 128;   // Byte 128~253 → 254/255
        public const int CRC1_LENGTH           = 126;
        public const int MODULE_MFR_OFFSET     = 320;
        public const int PART_NUMBER_OFFSET    = 329;
        public const int PART_NUMBER_LENGTH    = 20;    // Bytes 329~348
        public const int DRAM_MFR_OFFSET       = 350;
        public const int DRAM_STEP_OFFSET      = 352;
        public const int VENDOR_AREA_OFFSET    = 353;   // 353~381 제조사 영역 + 382~383 Reserved
        public const int VENDOR_AREA_LENGTH    = 31;

        // ── Speed 코드 (PDF Rev.31~ : TD=2666 19/19/19, WE=3200 22/22/22) ────
        internal struct Ddr4Speed
        {
            public string Name;
            public int    TckPs;
            public byte   TckMtb;
            public byte   TckFtb;
            public int    CL;      // = tRCD = tRP (nCK)
        }

        internal static readonly Dictionary<string, Ddr4Speed> SPEED =
            new Dictionary<string, Ddr4Speed>(StringComparer.Ordinal)
            {
                { "TD", new Ddr4Speed { Name = "DDR4-2666", TckPs = 750, TckMtb = 0x06, TckFtb = 0x00, CL = 19 } },
                { "WE", new Ddr4Speed { Name = "DDR4-3200", TckPs = 625, TckMtb = 0x05, TckFtb = 0x00, CL = 22 } },
            };

        // tAA/tRCD/tRP 기입값: 13.75ns (MTB 0x6E, FTB 0) — WE=3200AA(22) / TD=2666V-D(19)
        internal const byte TIMING_MTB = 0x6E;

        // ── 고정값 바이트 (JEDEC + 실물 레거시 131개 전부 동일) ─────────────────
        internal static readonly (int Offset, byte Value, string Name)[] FIXED =
        {
            (0,  0x23, "SPD 512B/384B 사용"),
            (1,  0x11, "SPD Rev 1.1"),
            (2,  0x0C, "DRAM Type DDR4"),
            (7,  0x08, "tMAW/MAC"),
            (8,  0x00, "Reserved"),
            (9,  0x60, "hPPR+sPPR"),
            (10, 0x00, "Secondary Package"),
            (11, 0x03, "VDD 1.2V"),
            (13, 0x03, "Bus 64bit non-ECC"),
            (14, 0x00, "Thermal Sensor 없음"),
            (15, 0x00, "Extended Module Type"),
            (16, 0x00, "Reserved"),
            (17, 0x00, "Timebase MTB/FTB"),
        };

        internal static readonly Dictionary<string, int> DENSITY_GB =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                { "1G", 1 }, { "2G", 2 }, { "4G", 4 }, { "8G", 8 },
                { "AG", 16 }, { "BG", 32 }, { "CG", 64 },
            };

        // ── 판별 ─────────────────────────────────────────────────────────────
        public static bool IsDdr4(string partNo)
            => partNo != null && partNo.Length >= 3 && partNo[2] == '4';

        // 첫 '-' ~ 둘째 '-' 이전
        internal static string Tail(string partNo)
        {
            int d1 = partNo.IndexOf('-');
            if (d1 < 0) return "";
            string rest = partNo.Substring(d1 + 1);
            int d2 = rest.IndexOf('-');
            return d2 >= 0 ? rest.Substring(0, d2) : rest;
        }

        // 신형 = TAIL[0]=IC Brand 구조라 TAIL[5..6]이 Speed. 구형(IC Brand 없음)은 [4..5]가 Speed
        public static bool IsNewFormat(string partNo, out string speedCode)
        {
            string t = Tail(partNo);
            speedCode = t.Length >= 8 ? t.Substring(5, 2).ToUpperInvariant() : null;
            if (speedCode != null && SPEED.ContainsKey(speedCode)) return true;
            speedCode = null;
            return false;
        }

        // ── 기대값 (Fixer 공유) — null = 기준 미정의 ─────────────────────────
        // Comp A = x4→x8 럽쳐 (SPD상 x8)
        internal static int? WidthBits(char comp)
            => comp switch { '4' => 4, '8' => 8, 'A' => 8, '6' => 16, _ => (int?)null };

        // 다이 1개 기준 용량 (X = 16Gb DDP → 8Gb 다이 / Y = 32Gb DDP → 16Gb 다이)
        internal static int? DieGb(char die)
            => die switch { '4' => 4, '8' => 8, 'A' => 16, 'H' => 24, 'B' => 32, 'X' => 8, 'Y' => 16, _ => (int?)null };

        // Byte 6: DDP(X/Y) = 0x91 (Non-mono / 다이 2 / Multi-load) / 그 외 Monolithic 0x00
        internal static bool IsDdp(char die) => die == 'X' || die == 'Y';
        internal static byte ExpPackage(char die) => IsDdp(die) ? (byte)0x91 : (byte)0x00;

        internal static byte? ExpModuleType(char dimm)
            => dimm switch { 'D' => 0x02, 'G' => 0x02, 'S' => 0x03, _ => (byte?)null };

        // Byte 4: [7:6] BG (x16=2BG '01', 그 외 4BG '10') / [5:4] BA=00(4 banks) / [3:0] 다이 용량
        internal static byte? ExpDensityBank(char die, char comp)
        {
            int? w = WidthBits(comp);
            int? cap = DieGb(die) switch { 4 => 0b0100, 8 => 0b0101, 16 => 0b0110, 32 => 0b0111, 24 => 0b1001, _ => (int?)null };
            if (w == null || cap == null) return null;
            return (byte)(((w == 16 ? 0b01 : 0b10) << 6) | cap.Value);
        }

        // Byte 5: [5:3] Row (bits-12) / [2:0] Col (10bit=001) — JESD79-4 주소 구성
        internal static byte? ExpAddressing(char die, char comp)
        {
            int? w = WidthBits(comp), gb = DieGb(die);
            if (w == null || gb == null) return null;
            int? rows = (gb, w) switch
            {
                (4, 4) => 16, (4, 8) => 15, (4, 16) => 15,
                (8, 4) => 17, (8, 8) => 16, (8, 16) => 16,
                (16, 4) => 18, (16, 8) => 17, (16, 16) => 17,
                _ => (int?)null,
            };
            return rows == null ? (byte?)null : (byte)(((rows.Value - 12) << 3) | 0b001);
        }

        // Byte 12: [5:3] Package Rank-1 / [2:0] Width
        internal static byte? ExpOrganization(char rank, char comp)
        {
            int? w = WidthBits(comp);
            if (w == null || (rank != '1' && rank != '2')) return null;
            int wCode = w switch { 4 => 0, 8 => 1, _ => 2 };
            return (byte)(((rank - '1') << 3) | wCode);
        }

        // tRFC1/2/4 (MTB, 125ps) — 다이 용량별 JEDEC 값
        internal static (int Rfc1, int Rfc2, int Rfc4)? ExpTrfc(char die)
            => DieGb(die) switch
            {
                4  => (2080, 1280,  880),   // 260 / 160 / 110 ns
                8  => (2800, 2080, 1280),   // 350 / 260 / 160 ns
                16 => (4400, 2800, 2080),   // 550 / 350 / 260 ns
                _  => ((int, int, int)?)null,
            };

        // Byte 128 높이: UDIMM 31~32mm(0x11) / SODIMM 29~30mm(0x0F), Raw Card 확장 000
        internal static byte? ExpHeight(char dimm)
            => dimm switch { 'D' => 0x11, 'G' => 0x11, 'S' => 0x0F, _ => (byte?)null };

        // Byte 130 Raw Card 종류 (bit7 + bits[4:0]). Rev(bits[6:5])는 PCB 차수라 검증 제외
        internal static byte? ExpRawCard(char dimm, char comp, char rank, char die)
        {
            if (IsDdp(die)) return null;   // DDP 대응 Raw Card 기준 미확보
            if (comp == 'A') comp = '8';
            bool u = dimm == 'D' || dimm == 'G';
            return (u, comp, rank) switch
            {
                (true,  '8', '1') => 0x00,   // A
                (true,  '8', '2') => 0x01,   // B
                (false, '8', '1') when dimm == 'S' => 0x00,   // A
                (false, '8', '2') when dimm == 'S' => 0x04,   // E
                (false, '6', '1') when dimm == 'S' => 0x02,   // C
                _ => (byte?)null,
            };
        }

        internal static byte ExpMirroring(char rank) => rank == '2' ? (byte)0x01 : (byte)0x00;

        internal static int Ps(byte mtb, byte ftb) => mtb * 125 + (sbyte)ftb;

        // R30 정수식: nCK = TRUNC((ps×1000/tCK + 974) / 1000)
        internal static int Nck(int ps, int tckPs) => (int)(((long)ps * 1000 / tckPs + 974) / 1000);

        // CL 지원 마스크 (Byte 23 bit7: 0=CL7~36 / 1=CL23~52)
        internal static bool ClSupported(byte[] d, int cl)
        {
            int baseCl = (d[23] & 0x80) != 0 ? 23 : 7;
            int idx = cl - baseCl;
            if (idx < 0 || idx > 29) return false;
            uint mask = d[20] | ((uint)d[21] << 8) | ((uint)d[22] << 16) | ((uint)(d[23] & 0x3F) << 24);
            return ((mask >> idx) & 1) != 0;
        }

        // ── 검증 ─────────────────────────────────────────────────────────────
        public static List<CheckResult> Check(byte[] data, string fileName, string partNo)
        {
            var r = new List<CheckResult>();
            void Add(string item, string exp, string act, bool pass, string note, bool skip = false)
                => r.Add(new CheckResult
                {
                    FileName = fileName, CheckItem = item, Expected = exp, Actual = act,
                    Pass = pass, Status = skip ? CheckStatus.Skip : (pass ? CheckStatus.Pass : CheckStatus.Fail),
                    Note = note,
                });
            void AddUndefined(string item, string note) => Add(item, "기준 미정의", "-", false, note, skip: true);

            if (!IsNewFormat(partNo, out string speed))
            {
                Add("DDR4 Part 체계", "신형 (TAIL[5..6]=WE/TD)", Tail(partNo), false,
                    "구형 파트 — 레거시, 검사 제외", skip: true);
                return r;
            }
            if (data.Length < SPD_SIZE)
            {
                Add("File Size", $">= {SPD_SIZE} bytes", $"{data.Length} bytes", false, "DDR4 SPD 크기 부족");
                return r;
            }

            var f = SpdParser.ParsePartFields(partNo);
            if (!f.Valid)
            {
                Add("Part Parse", "-", f.Error, false, "파트 넘버 파싱 실패");
                return r;
            }
            var sp = SPEED[speed];

            // ── 제조 정보 (Block 2 상단, CRC 범위 밖) ──────────────────────────
            string expSid = SpdParser.BuildSid(partNo) ?? partNo;
            string actPn  = Encoding.ASCII.GetString(data, PART_NUMBER_OFFSET, PART_NUMBER_LENGTH).TrimEnd('\x20', '\x00');
            Add("Part Number", expSid, actPn, expSid == actPn, $"PID:{partNo} → SID | Byte 329~348");

            byte m1 = RulesConfig.ModuleMfr[0], m2 = RulesConfig.ModuleMfr[1];
            Add("Module Mfr ID", $"0x{m1:X2} / 0x{m2:X2}  (RAmos)",
                $"0x{data[MODULE_MFR_OFFSET]:X2} / 0x{data[MODULE_MFR_OFFSET + 1]:X2}",
                data[MODULE_MFR_OFFSET] == m1 && data[MODULE_MFR_OFFSET + 1] == m2, "Byte 320~321");

            char ic = char.ToUpperInvariant(Tail(partNo)[0]);
            byte d1 = data[DRAM_MFR_OFFSET], d2 = data[DRAM_MFR_OFFSET + 1];
            if (RulesConfig.DramMfr.TryGetValue(ic, out var cands))
            {
                var hit = cands.FirstOrDefault(c => c.B1 == d1 && c.B2 == d2);
                Add("DRAM Mfr ID", string.Join(" / ", cands.Select(c => $"0x{c.B1:X2} 0x{c.B2:X2} ({c.Name})")),
                    $"0x{d1:X2} / 0x{d2:X2}", hit.Name != null, $"Byte 350~351 | IC Brand '{ic}'");
            }
            else
                Add("DRAM Mfr ID", $"UNKNOWN (IC Brand '{ic}')", $"0x{d1:X2} / 0x{d2:X2}", false, "Byte 350~351 | 미정의 IC Brand");

            Add("DRAM Stepping", "0x00", $"0x{data[DRAM_STEP_OFFSET]:X2}", data[DRAM_STEP_OFFSET] == 0x00,
                "Byte 352 | DDR4 고정 0x00 (벤더 표 확보 시 분기)");

            int dirty = Enumerable.Range(VENDOR_AREA_OFFSET, VENDOR_AREA_LENGTH).FirstOrDefault(i => data[i] != 0x00);
            Add("Vendor Area", "353~383 = 00", dirty == 0 ? "clean" : $"Byte {dirty}=0x{data[dirty]:X2}", dirty == 0,
                "생산 S/N·Lot No 자리 — 원본은 0x00");

            // ── Block 0 고정값 ────────────────────────────────────────────────
            var bad = FIXED.Where(x => data[x.Offset] != x.Value)
                           .Select(x => $"B{x.Offset}=0x{data[x.Offset]:X2}(기대 {x.Value:X2} {x.Name})").ToList();
            Add("Fixed Bytes", "Byte 0~2, 7~11, 13~17 고정값", bad.Count == 0 ? "OK" : string.Join(", ", bad),
                bad.Count == 0, "JEDEC + 레거시 131개 동일값");

            // ── 파트 유도값 ───────────────────────────────────────────────────
            void CheckByte(string item, int off, byte? exp, string note)
            {
                if (exp == null) { AddUndefined(item, $"Byte {off} | {note}"); return; }
                Add(item, $"0x{exp:X2}", $"0x{data[off]:X2}", data[off] == exp, $"Byte {off} | {note}");
            }
            CheckByte("Module Type",      3,   ExpModuleType(f.DimmType), $"DIMM '{f.DimmType}' (D/G=02, S=03)");
            CheckByte("Density/Bank",     4,   ExpDensityBank(f.DieDensityCode, f.CompositionCode),
                      $"Die '{f.DieDensityCode}' / Comp '{f.CompositionCode}' (x16=2BG)");
            CheckByte("Package Type",     6,   ExpPackage(f.DieDensityCode), $"Die '{f.DieDensityCode}' (X/Y=DDP 0x91, 그 외 0x00)");
            CheckByte("Addressing",       5,   ExpAddressing(f.DieDensityCode, f.CompositionCode), "Row/Column 주소 비트");
            CheckByte("Organization",     12,  ExpOrganization(f.RankCode, f.CompositionCode), $"Rank '{f.RankCode}' / Width");
            CheckByte("Module Height",    128, ExpHeight(f.DimmType), "UDIMM 0x11 / SODIMM 0x0F");
            CheckByte("Address Mirroring",131, ExpMirroring(f.RankCode), "2R=01 / 1R=00");

            byte? rc = ExpRawCard(f.DimmType, f.CompositionCode, f.RankCode, f.DieDensityCode);
            if (rc == null) AddUndefined("Raw Card", "Byte 130 | 해당 구성 Raw Card 기준 없음");
            else Add("Raw Card", $"0x{rc:X2} (bit7+[4:0])", $"0x{data[130] & 0x9F:X2} (전체 0x{data[130]:X2})",
                     (data[130] & 0x9F) == rc, "Byte 130 | Rev(bits[6:5]) 제외");

            // Module Density (Byte 4/12/13 계산값)
            if (DENSITY_GB.TryGetValue(f.DensityCode, out int expGb))
            {
                int? die = (data[4] & 0x0F) switch { 0b0100 => 4, 0b0101 => 8, 0b0110 => 16, 0b0111 => 32, 0b1001 => 24, _ => (int?)null };
                int? w   = (data[12] & 0x07) switch { 0 => 4, 1 => 8, 2 => 16, _ => (int?)null };
                int rank = ((data[12] >> 3) & 0x07) + 1;
                int? gb  = die != null && w != null ? die * (64 / w) * rank / 8 : null;
                Add("Module Density", $"{expGb} GB (code '{f.DensityCode}')", gb == null ? "계산 불가" : $"{gb} GB",
                    gb == expGb, "Byte 4/12 계산");
            }
            else AddUndefined("Module Density", $"Density 코드 '{f.DensityCode}'");

            // ── 타이밍 ────────────────────────────────────────────────────────
            int tck = Ps(data[18], data[125]);
            Add("tCKAVGmin", $"{sp.TckPs} ps ({sp.Name})", $"{tck} ps", tck == sp.TckPs, "Byte 18 + FTB 125");
            foreach (var (name, mtb, ftb) in new[] { ("tAAmin", 24, 123), ("tRCDmin", 25, 122), ("tRPmin", 26, 121) })
            {
                int ps = Ps(data[mtb], data[ftb]);
                int n  = Nck(ps, sp.TckPs);
                Add(name, $"{sp.CL} nCK @{sp.TckPs}ps", $"{n} nCK ({ps} ps)", n == sp.CL, $"Byte {mtb} + FTB {ftb}");
            }
            Add("CL Mask", $"CL{sp.CL} 지원", ClSupported(data, sp.CL) ? "지원" : "미지원", ClSupported(data, sp.CL),
                $"Byte 20~23 = {data[20]:X2} {data[21]:X2} {data[22]:X2} {data[23]:X2}");

            var trfc = ExpTrfc(f.DieDensityCode);
            int a1 = SpdFixer.ReadLE16(data, 30), a2 = SpdFixer.ReadLE16(data, 32), a4 = SpdFixer.ReadLE16(data, 34);
            if (trfc == null) AddUndefined("tRFC1/2/4", $"Die '{f.DieDensityCode}'");
            else Add("tRFC1/2/4", $"{trfc.Value.Rfc1 / 8}/{trfc.Value.Rfc2 / 8}/{trfc.Value.Rfc4 / 8} ns",
                     $"{a1 / 8.0}/{a2 / 8.0}/{a4 / 8.0} ns",
                     a1 == trfc.Value.Rfc1 && a2 == trfc.Value.Rfc2 && a4 == trfc.Value.Rfc4,
                     $"Byte 30~35 | Die {DieGb(f.DieDensityCode)}Gb");

            int wr = ((data[41] & 0x0F) << 8) | data[42];
            int ws = ((data[43] & 0x0F) << 8) | data[44];
            int wl = ((data[43] >> 4) << 8) | data[45];
            Add("tWR/tWTR_S/tWTR_L", "15 / 2.5 / 7.5 ns", $"{wr / 8.0} / {ws / 8.0} / {wl / 8.0} ns",
                wr == 120 && ws == 20 && wl == 60, "Byte 41~45 | 전 Bin 공통");

            // ── CRC ───────────────────────────────────────────────────────────
            ushort c0 = SpdParser.ComputeCrc16(data, 0, CRC0_LENGTH), s0 = (ushort)SpdFixer.ReadLE16(data, 126);
            Add("CRC (Base)", $"0x{c0:X4}", $"0x{s0:X4}", c0 == s0, "Byte 126~127 | CRC-16 over Byte 0~125");
            ushort c1 = SpdParser.ComputeCrc16(data, CRC1_BASE, CRC1_LENGTH), s1 = (ushort)SpdFixer.ReadLE16(data, 254);
            Add("CRC (Module)", $"0x{c1:X4}", $"0x{s1:X4}", c1 == s1, "Byte 254~255 | CRC-16 over Byte 128~253");

            return r;
        }
    }
}
