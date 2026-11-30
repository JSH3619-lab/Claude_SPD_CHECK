using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SPD_Checker.Logic
{
    public static class SpdFixer
    {
        // ── JEDEC SPD Byte Offsets ────────────────────────────────────────────
        private const int DRAM_TYPE_OFFSET   =   2;
        private const int MODULE_TYPE_OFFSET =   3;
        private const int DIE_DENSITY_OFFSET =   4;
        private const int IO_WIDTH_OFFSET    =   6;
        private const int BANK_OFFSET        =   7;
        private const int VDD_OFFSET         =  16;
        private const int TCK_AVG_MIN_OFFSET =  20;
        private const int TAA_MIN_OFFSET     =  30;
        private const int TRCD_MIN_OFFSET    =  32;
        private const int TRP_MIN_OFFSET     =  34;
        private const int RANK_OFFSET        = 234;
        private const int PART_NUMBER_OFFSET = 521;
        private const int PART_NUMBER_LENGTH =  30;
        private const int MODULE_MFR_OFFSET  = 512;
        private const int DRAM_MFR_OFFSET    = 552;
        private const int DRAM_STEP_OFFSET   = 554;
        // 벤더 영역(Manufacturer's Specific Data): 생산 SPD Writing 때 S/N·Lot No 기입.
        // 원본 파일은 비어 있어야 함 → 스테일 Lot 잔존 방지 위해 클린업. CRC 범위 밖(640 XMP 전).
        private const int VENDOR_AREA_OFFSET = 555;
        private const int VENDOR_AREA_LENGTH =  85;   // 555~639
        private const int SPD_HUB_OFFSET     = 194;   // 값은 RulesConfig.ResolveBom (Special Code 1 × DIMM)
        private const int PMIC0_OFFSET       = 198;
        private const int TS_OFFSET          = 210;
        private const int RCD_OFFSET         = 240;   // RDIMM
        private const int BUS_WIDTH_OFFSET   = 235;

        // ── XMP Byte Offsets ──────────────────────────────────────────────────
        private const int XMP_GLOBAL_BASE    = 640;
        private const int XMP_P1_BASE        = 704;
        private const int XMP_P2_BASE        = 768;
        private const int XMP_P1_NAME_OFFSET = 654;
        private const int XMP_P2_NAME_OFFSET = 670;

        // ── Lookup Tables (SpdChecker와 동일 값 유지) ─────────────────────────
        private static readonly Dictionary<char, byte> DIMM_TYPE_MAP = new Dictionary<char, byte>
        {
            { 'S', 0x03 }, { 'D', 0x02 }, { 'G', 0x02 }, { 'R', 0x01 },
        };

        private static readonly Dictionary<char, byte> DIE_DENSITY_MAP = new Dictionary<char, byte>
        {
            { '4', 0x01 }, { '8', 0x02 }, { 'A', 0x04 }, { 'H', 0x05 }, { 'B', 0x06 },
        };

        private static readonly Dictionary<char, byte> IO_WIDTH_MAP = new Dictionary<char, byte>
        {
            { '4', 0x00 }, { '8', 0x20 }, { '6', 0x40 }, { 'A', 0x20 },
        };

        private static readonly Dictionary<char, byte> BANK_MAP = new Dictionary<char, byte>
        {
            { '4', 0x42 }, { '5', 0x62 }, { '6', 0x62 }, { '7', 0x62 }, { '8', 0x62 },
        };

        private static readonly Dictionary<char, byte> RANK_MAP = new Dictionary<char, byte>
        {
            { '1', 0x00 }, { '2', 0x08 },
        };

        // Module Mfr / DRAM Mfr 값은 RulesConfig로 외부화됨 (FixModuleMfrId / TryFixDramMfrId).

        // Speed 코드 → XMP VDD/VDDQ Byte
        private static readonly Dictionary<string, byte> SPEED_TO_VDD = new Dictionary<string, byte>(StringComparer.Ordinal)
        {
            { "QK", 0x22 }, { "WM", 0x22 },  // 1.1V
            { "CM", 0x27 }, { "CQ", 0x27 },  // 1.35V
            { "CR", 0x28 }, { "CS", 0x28 },  // 1.4V
        };

        // XMP Profile 2 기준 Speed 코드 (파트 Speed → P2 Speed)
        private static readonly Dictionary<string, string> XMP_P2_SPEED =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "CQ", "CM" }, { "CR", "CQ" }, { "CS", "CR" },
            };

        // ── 직렬화: byte[] → .sp5 CSV Hex 텍스트 (16바이트/줄) ───────────────
        public static string SerializeToSp5(byte[] data)
        {
            var sb = new StringBuilder(data.Length * 3 + 100);
            for (int i = 0; i < data.Length; i++)
            {
                if (i > 0) sb.Append(i % 16 == 0 ? "\r\n" : ",");
                sb.Append(data[i].ToString("X2"));
            }
            sb.Append("\r\n");
            return sb.ToString();
        }

        // JEDEC CRC 재계산: Bytes 0~509 → 510~511
        private static void RecalcJedecCrc(byte[] data)
        {
            if (data.Length < 512) return;
            ushort crc = SpdParser.ComputeCrc16(data, 0, 510);
            data[510] = (byte)(crc & 0xFF);
            data[511] = (byte)(crc >> 8);
        }

        // XMP 섹션 CRC 재계산: base~base+61 (62bytes) → base+62~63
        private static void RecalcXmpSectionCrc(byte[] data, int baseOffset)
        {
            if (data.Length < baseOffset + 64) return;
            ushort crc = SpdParser.ComputeCrc16(data, baseOffset, 62);
            data[baseOffset + 62] = (byte)(crc & 0xFF);
            data[baseOffset + 63] = (byte)(crc >> 8);
        }

        // ── 저장 ─────────────────────────────────────────────────────────────
        public static string SaveAsFixed(string originalPath, byte[] data)
        {
            string dir     = Path.GetDirectoryName(originalPath) ?? "";
            string name    = Path.GetFileNameWithoutExtension(originalPath);
            string ext     = Path.GetExtension(originalPath);
            string newPath = Path.Combine(dir, name + "_FIXED" + ext);
            File.WriteAllText(newPath, Serialize(originalPath, data), Encoding.ASCII);
            return newPath;
        }

        public static void SaveOverwrite(string originalPath, byte[] data)
        {
            File.WriteAllText(originalPath, Serialize(originalPath, data), Encoding.ASCII);
        }

        // .txt = DDR4 Writer 장비 형식(공백 구분) / 그 외 = .sp5 CSV
        private static string Serialize(string path, byte[] data)
            => string.Equals(Path.GetExtension(path), ".txt", StringComparison.OrdinalIgnoreCase)
                ? Ddr4Fixer.SerializeToTxt(data)
                : SerializeToSp5(data);

        // ── 유틸 ─────────────────────────────────────────────────────────────
        internal static void WriteLE16(byte[] data, int offset, int value)
        {
            data[offset]     = (byte)(value & 0xFF);
            data[offset + 1] = (byte)((value >> 8) & 0xFF);
        }

        internal static int ReadLE16(byte[] data, int offset)
            => data[offset] | (data[offset + 1] << 8);

        // ── Fix 메인 ─────────────────────────────────────────────────────────
        // bomPid: BOM(SC1) 판정용 PID (Editor가 SID 기반 가상 경로로 호출할 때 파일명 PID 전달)
        public static byte[] ApplyFixes(byte[] original, string filePath, string bomPid = null)
        {
            string nameNoExt = SpdParser.StripSuffix(
                                   Path.GetFileNameWithoutExtension(filePath));
            if (Ddr4Checker.IsDdr4(nameNoExt))
                return Ddr4Fixer.ApplyFixes(original, nameNoExt);

            byte[] data      = (byte[])original.Clone();
            var f = SpdParser.ParsePartFields(nameNoExt);

            // P1: 고정값
            FixDramType(data);
            FixVddNominal(data);
            FixDeviceInfo(data, bomPid ?? nameNoExt);   // SPD Hub / PMIC / TS / RCD (SC1 기준, CRC 범위 안 → CRC 전에)

            if (f.Valid)
            {
                // P2: 파일명 파생
                FixPartNumber(data, nameNoExt, filePath);
                TryFixModuleType(data, f.DimmType);
                TryFixDieDensity(data, f.DieDensityCode);
                TryFixIoWidth(data, f.CompositionCode);
                TryFixBankGroups(data, f.BankCode);
                TryFixRank(data, f.RankCode);
                if (f.DimmType == 'R' && data.Length > BUS_WIDTH_OFFSET)
                    data[BUS_WIDTH_OFFSET] = 0x32;   // RDIMM 2 sub-ch × (32+8 ECC)

                // P3: Speed 파생
                if (f.SpeedCode != null)
                    TryFixJedecTimings(data, f.SpeedCode);

                // P4: Mfr ID
                FixModuleMfrId(data);
                TryFixDramMfrId(data, f.DramMfrCode);

                // P4: DRAM Stepping (Byte 554) — DieGen 기반 유도 (CRC 범위 밖)
                if (data.Length > DRAM_STEP_OFFSET)
                    data[DRAM_STEP_OFFSET] = SpdParser.BuildDramStepping(f);
            }

            // 벤더 영역 클린업 (555~639) — 스테일 Lot No 잔존 제거. CRC 범위 밖.
            CleanVendorArea(data);

            // JEDEC CRC — 항상 마지막
            RecalcJedecCrc(data);

            // P5: XMP (6000 이상 + 파일 크기 832 이상)
            if (f.Valid && f.SpeedCode != null &&
                SpdParser.XMP_SPEED_CODES.Contains(f.SpeedCode) &&
                data.Length >= 832)
            {
                FixXmp(data, f);
            }

            return data;
        }

        // ── P1: 고정값 ────────────────────────────────────────────────────────
        private static void FixDramType(byte[] data)   => data[DRAM_TYPE_OFFSET] = 0x12;

        // SPD Hub(194~197) / PMIC0(198~201) / TS(210~213) / RCD(240~243) — Special Code 1 × DIMM 기준.
        // 기준 미정의 조합은 건드리지 않음 (원본 유지)
        private static void FixDeviceInfo(byte[] data, string pid)
        {
            if (data.Length <= RCD_OFFSET + 3 || pid == null || pid.Length <= 3) return;
            var rule = RulesConfig.ResolveBom(SpdParser.GetSpecialCode1(pid), pid[3], SpdParser.UsesBomTable1(pid));
            if (rule == null) return;
            void Put(byte[] v, int off) { if (v != null) Array.Copy(v, 0, data, off, v.Length); }
            Put(rule.SpdHub, SPD_HUB_OFFSET);
            Put(rule.Pmic,   PMIC0_OFFSET);
            Put(rule.Ts,     TS_OFFSET);
            Put(rule.Rcd,    RCD_OFFSET);
        }
        private static void FixVddNominal(byte[] data) => data[VDD_OFFSET]       = 0x00;

        // 벤더 영역(555~639) 0x00 클린업 — 생산 SPD Writing 전 원본은 비어 있어야 함
        private static void CleanVendorArea(byte[] data)
        {
            if (data.Length < VENDOR_AREA_OFFSET + VENDOR_AREA_LENGTH) return;
            Array.Clear(data, VENDOR_AREA_OFFSET, VENDOR_AREA_LENGTH);
        }

        // ── P2: 파일명 파생 ───────────────────────────────────────────────────
        private static void FixPartNumber(byte[] data, string partNo, string filePath)
        {
            // 파일명은 PID, SPD 내부 Part No 자리에는 SID 기입 (0Y 전용 sidOverride 우선)
            string sid = SpdParser.SidOverride0Y(filePath) ?? SpdParser.BuildSid(partNo) ?? partNo;
            for (int i = 0; i < PART_NUMBER_LENGTH; i++) data[PART_NUMBER_OFFSET + i] = 0x20;
            byte[] ascii = Encoding.ASCII.GetBytes(sid);
            Array.Copy(ascii, 0, data, PART_NUMBER_OFFSET, Math.Min(ascii.Length, PART_NUMBER_LENGTH));
        }

        internal static bool TryFixModuleType(byte[] data, char dimmCode)
        {
            if (!DIMM_TYPE_MAP.TryGetValue(dimmCode, out byte val)) return false;
            data[MODULE_TYPE_OFFSET] = (byte)((data[MODULE_TYPE_OFFSET] & 0xF0) | (val & 0x0F));
            return true;
        }

        internal static bool TryFixDieDensity(byte[] data, char dieCode)
        {
            if (!DIE_DENSITY_MAP.TryGetValue(dieCode, out byte val)) return false;
            // bits[7:5] (Dies/Package) 보존
            data[DIE_DENSITY_OFFSET] = (byte)((data[DIE_DENSITY_OFFSET] & 0xE0) | (val & 0x1F));
            return true;
        }

        internal static bool TryFixIoWidth(byte[] data, char compCode)
        {
            if (!IO_WIDTH_MAP.TryGetValue(compCode, out byte val)) return false;
            data[IO_WIDTH_OFFSET] = (byte)((data[IO_WIDTH_OFFSET] & 0x1F) | (val & 0xE0));
            return true;
        }

        internal static bool TryFixBankGroups(byte[] data, char bankCode)
        {
            if (!BANK_MAP.TryGetValue(bankCode, out byte val)) return false;
            data[BANK_OFFSET] = val;
            return true;
        }

        internal static bool TryFixRank(byte[] data, char rankCode)
        {
            if (!RANK_MAP.TryGetValue(rankCode, out byte val)) return false;
            data[RANK_OFFSET] = (byte)((data[RANK_OFFSET] & 0xC7) | (val & 0x38));
            return true;
        }

        // ── P3: JEDEC 타이밍 ──────────────────────────────────────────────────
        // SpdChecker.CheckSpeed와 동일한 판정 기준: nCK 공식으로 이미 통과하면 건드리지 않음
        private static int CalcNck(int ps, int tckPs)
            => (int)Math.Truncate((ps * 997.0 / tckPs + 1000.0) / 1000.0);

        internal static bool TryFixJedecTimings(byte[] data, string speedCode)
        {
            // 6000 이상 XMP 파트의 JEDEC SPD 타이밍은 WM(5600) 기준
            string jedecCode = SpdParser.XMP_SPEED_CODES.Contains(speedCode) ? "WM" : speedCode;
            if (!SpdParser.SPEED_MAP.TryGetValue(jedecCode, out SpeedSpec spec)) return false;

            // tCKAVGmin: Checker와 동일하게 exact match (0x0165 등 정수값 직접 비교)
            if (ReadLE16(data, TCK_AVG_MIN_OFFSET) != spec.TckAvgMin)
                WriteLE16(data, TCK_AVG_MIN_OFFSET, spec.TckAvgMin);

            int tckPs = spec.TckPs;
            int cl    = spec.CL % 2 == 1 ? spec.CL + 1 : spec.CL;

            // tAAmin: Checker와 동일한 nCK 공식 → 이미 올바른 nCK면 Skip
            int curTaa  = ReadLE16(data, TAA_MIN_OFFSET);
            int nckTaa  = CalcNck(curTaa, tckPs);
            if (nckTaa % 2 != 0) nckTaa++;   // 홀수 CL → +1 (Checker 동일)
            if (nckTaa != cl)
                WriteLE16(data, TAA_MIN_OFFSET, cl * tckPs);

            // tRCDmin: 동일
            int curTrcd = ReadLE16(data, TRCD_MIN_OFFSET);
            if (CalcNck(curTrcd, tckPs) != spec.TrcdNck)
                WriteLE16(data, TRCD_MIN_OFFSET, spec.TrcdNck * tckPs);

            // tRPmin: 동일
            int curTrp = ReadLE16(data, TRP_MIN_OFFSET);
            if (CalcNck(curTrp, tckPs) != spec.TrpNck)
                WriteLE16(data, TRP_MIN_OFFSET, spec.TrpNck * tckPs);

            return true;
        }

        // ── P4: Mfr ID ────────────────────────────────────────────────────────
        private static void FixModuleMfrId(byte[] data)
        {
            if (data.Length < MODULE_MFR_OFFSET + 2) return;
            data[MODULE_MFR_OFFSET]     = RulesConfig.ModuleMfr[0];
            data[MODULE_MFR_OFFSET + 1] = RulesConfig.ModuleMfr[1];
        }

        internal static bool TryFixDramMfrId(byte[] data, char mfrCode)
        {
            if (data.Length < DRAM_MFR_OFFSET + 2) return false;
            if (mfrCode == '\0') return false;
            char key = char.ToUpperInvariant(mfrCode);
            if (!RulesConfig.DramMfr.TryGetValue(key, out var arr) || arr.Length == 0) return false;
            data[DRAM_MFR_OFFSET]     = arr[0].B1;
            data[DRAM_MFR_OFFSET + 1] = arr[0].B2;
            return true;
        }

        // ── P5: XMP ───────────────────────────────────────────────────────────
        private static void FixXmp(byte[] data, PartFields f)
        {
            data[XMP_GLOBAL_BASE + 0] = 0x0C;
            data[XMP_GLOBAL_BASE + 1] = 0x4A;
            data[XMP_GLOBAL_BASE + 2] = 0x30;

            data[XMP_GLOBAL_BASE + 3] = f.SpeedCode == "CM" ? (byte)0x01 : (byte)0x03;

            // Profile 1
            FixXmpProfile(data, f.SpeedCode, XMP_P1_BASE, XMP_P1_NAME_OFFSET);
            RecalcXmpSectionCrc(data, XMP_P1_BASE);

            // Profile 2 (CM 제외)
            if (XMP_P2_SPEED.TryGetValue(f.SpeedCode, out string p2Code))
            {
                FixXmpProfile(data, p2Code, XMP_P2_BASE, XMP_P2_NAME_OFFSET);
                RecalcXmpSectionCrc(data, XMP_P2_BASE);
            }

            // Global CRC: Bytes 640~701 → 702~703
            RecalcXmpSectionCrc(data, XMP_GLOBAL_BASE);
        }

        private static void FixXmpProfile(byte[] data, string speedCode,
                                           int baseOffset, int nameOffset)
        {
            if (!SpdParser.SPEED_MAP.TryGetValue(speedCode, out SpeedSpec spec)) return;
            if (!SPEED_TO_VDD.TryGetValue(speedCode, out byte vByte)) return;

            // VPP (BASE+0): 1.8V 고정
            data[baseOffset + 0] = 0x30;
            // VDD (BASE+1), VDDQ (BASE+2)
            data[baseOffset + 1] = vByte;
            data[baseOffset + 2] = vByte;

            // tCKAVGmin (BASE+5~6, LE)
            WriteLE16(data, baseOffset + 5, spec.TckAvgMin);

            int cl = spec.CL % 2 == 1 ? spec.CL + 1 : spec.CL;

            // tAAmin (BASE+13~14), tRCDmin (BASE+15~16), tRPmin (BASE+17~18)
            WriteLE16(data, baseOffset + 13, cl           * spec.TckPs);
            WriteLE16(data, baseOffset + 15, spec.TrcdNck * spec.TckPs);
            WriteLE16(data, baseOffset + 17, spec.TrpNck  * spec.TckPs);

            // Name String: "RM-[DataRate]-[CL]-[tRCD]-[tRAS]"
            // tRAS는 Fix 대상이 아니므로 기존 tRASmin 바이트에서 nCK 역산
            int tRasPs  = ReadLE16(data, baseOffset + 19);
            int tRasNck = spec.TckPs > 0 ? tRasPs / spec.TckPs : 0;
            int dataRate = 2_000_000 / spec.TckPs;
            string nameStr = $"RM-{dataRate}-{cl}-{spec.TrcdNck}-{tRasNck}";

            byte[] nameBytes = new byte[16];
            for (int i = 0; i < 16; i++) nameBytes[i] = 0x20;
            byte[] ascii   = Encoding.ASCII.GetBytes(nameStr);
            int    copyLen = Math.Min(ascii.Length, 16);
            Array.Copy(ascii, nameBytes, copyLen);
            Array.Copy(nameBytes, 0, data, nameOffset, 16);
        }
    }
}
