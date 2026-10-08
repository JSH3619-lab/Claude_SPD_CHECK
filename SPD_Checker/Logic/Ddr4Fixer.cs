using System;
using System.Text;

namespace SPD_Checker.Logic
{
    // ── DDR4 SPD 자동 수정 ───────────────────────────────────────────────────
    // Ddr4Checker 기대값으로 덮어씀. 신형 파트만 (구형 레거시는 원본 그대로 반환).
    // 수정 제외: Byte 60~77(PCB 배선) / tFAW·tRRD / Raw Card Rev / 129(두께) / 384~511(End User)
    // CRC는 마지막에 Base(0~125) → Module(128~253) 순서로 재계산.
    internal static class Ddr4Fixer
    {
        public static byte[] ApplyFixes(byte[] original, string partNo)
        {
            byte[] data = (byte[])original.Clone();
            if (data.Length < Ddr4Checker.SPD_SIZE) return data;
            if (!Ddr4Checker.IsNewFormat(partNo, out string speed)) return data;
            var f = SpdParser.ParsePartFields(partNo);
            if (!f.Valid) return data;
            var sp = Ddr4Checker.SPEED[speed];

            // 고정값
            foreach (var x in Ddr4Checker.FIXED) data[x.Offset] = x.Value;

            // 파트 유도값 (기준 미정의면 건드리지 않음)
            void Set(int off, byte? v) { if (v != null) data[off] = v.Value; }
            data[6] = Ddr4Checker.ExpPackage(f.DieDensityCode);
            Set(3,   Ddr4Checker.ExpModuleType(f.DimmType));
            Set(4,   Ddr4Checker.ExpDensityBank(f.DieDensityCode, f.CompositionCode));
            Set(5,   Ddr4Checker.ExpAddressing(f.DieDensityCode, f.CompositionCode));
            Set(12,  Ddr4Checker.ExpOrganization(f.RankCode, f.CompositionCode));
            Set(128, Ddr4Checker.ExpHeight(f.DimmType));
            Set(131, Ddr4Checker.ExpMirroring(f.RankCode));
            byte? rc = Ddr4Checker.ExpRawCard(f.DimmType, f.CompositionCode, f.RankCode, f.DieDensityCode);
            if (rc != null) data[130] = (byte)((data[130] & 0x60) | rc.Value);   // Rev 유지

            // 타이밍 — 기대 nCK와 다를 때만 13.75ns로 기입
            data[18] = sp.TckMtb; data[125] = sp.TckFtb;
            foreach (var (mtb, ftb) in new[] { (24, 123), (25, 122), (26, 121) })
            {
                if (Ddr4Checker.Nck(Ddr4Checker.Ps(data[mtb], data[ftb]), sp.TckPs) != sp.CL)
                {
                    data[mtb] = Ddr4Checker.TIMING_MTB;
                    data[ftb] = 0x00;
                }
            }
            if (!Ddr4Checker.ClSupported(data, sp.CL) && (data[23] & 0x80) == 0)
            {
                int idx = sp.CL - 7;
                data[20 + idx / 8] |= (byte)(1 << (idx % 8));
            }

            var trfc = Ddr4Checker.ExpTrfc(f.DieDensityCode);
            if (trfc != null)
            {
                SpdFixer.WriteLE16(data, 30, trfc.Value.Rfc1);
                SpdFixer.WriteLE16(data, 32, trfc.Value.Rfc2);
                SpdFixer.WriteLE16(data, 34, trfc.Value.Rfc4);
            }
            data[41] = (byte)(data[41] & 0xF0); data[42] = 0x78;   // tWR 15ns
            data[43] = 0x00; data[44] = 0x14; data[45] = 0x3C;      // tWTR_S 2.5 / tWTR_L 7.5ns

            // 제조 정보 (CRC 범위 밖)
            data[Ddr4Checker.MODULE_MFR_OFFSET]     = RulesConfig.ModuleMfr[0];
            data[Ddr4Checker.MODULE_MFR_OFFSET + 1] = RulesConfig.ModuleMfr[1];

            string sid = SpdParser.BuildSid(partNo) ?? partNo;
            for (int i = 0; i < Ddr4Checker.PART_NUMBER_LENGTH; i++) data[Ddr4Checker.PART_NUMBER_OFFSET + i] = 0x20;
            byte[] ascii = Encoding.ASCII.GetBytes(sid);
            Array.Copy(ascii, 0, data, Ddr4Checker.PART_NUMBER_OFFSET, Math.Min(ascii.Length, Ddr4Checker.PART_NUMBER_LENGTH));

            char ic = char.ToUpperInvariant(Ddr4Checker.Tail(partNo)[0]);
            if (RulesConfig.DramMfr.TryGetValue(ic, out var arr) && arr.Length > 0)
            {
                data[Ddr4Checker.DRAM_MFR_OFFSET]     = arr[0].B1;
                data[Ddr4Checker.DRAM_MFR_OFFSET + 1] = arr[0].B2;
            }
            data[Ddr4Checker.DRAM_STEP_OFFSET] = 0x00;
            Array.Clear(data, Ddr4Checker.VENDOR_AREA_OFFSET, Ddr4Checker.VENDOR_AREA_LENGTH);

            // CRC — 항상 마지막
            ushort c0 = SpdParser.ComputeCrc16(data, 0, Ddr4Checker.CRC0_LENGTH);
            SpdFixer.WriteLE16(data, 126, c0);
            ushort c1 = SpdParser.ComputeCrc16(data, Ddr4Checker.CRC1_BASE, Ddr4Checker.CRC1_LENGTH);
            SpdFixer.WriteLE16(data, 254, c1);

            return data;
        }

        // ── .txt 직렬화 (Writer 장비 형식: 공백 구분 Hex, 16바이트/줄, LF, 끝 개행 없음) ──
        public static string SerializeToTxt(byte[] data)
        {
            var sb = new StringBuilder(data.Length * 3);
            for (int i = 0; i < data.Length; i++)
            {
                if (i > 0) sb.Append(i % 16 == 0 ? "\n" : " ");
                sb.Append(data[i].ToString("X2"));
            }
            return sb.ToString();
        }
    }
}
