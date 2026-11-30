using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SPD_Checker.Logic
{
    // Phase 2: 식별 규칙 외부화. rules.json(앱 경로)에서 로드, 없으면 기본값으로 생성.
    // 기본값 = 현재 하드코딩 값과 동일 → config 없으면 동작 무변경.
    // Check/Fix가 상수 대신 이 값을 참조.
    internal static class RulesConfig
    {
        public static byte[] ModuleMfr { get; private set; }   // 512~513
        public static byte[] SpdHub    { get; private set; }   // 194~197
        public static byte[] Pmic      { get; private set; }   // 198~201
        public static Dictionary<char, (byte B1, byte B2, string Name)[]> DramMfr { get; private set; }

        // Special Code 1(Table 2) × DIMM 별 BOM 장치 ID. 키 "SC1|DIMM" (DIMM '*' = 전 DIMM)
        // SC1 Blank + 비 RDIMM = 위 SpdHub/Pmic(ANPEC). 미등록 조합 = 기준 미정의(Skip)
        public static Dictionary<string, BomRule> Bom { get; private set; }

        // 업체 요청 SID: PID(BIN 앞) → SID. 규칙(BuildSid)으로 유도 안 되는 고객 라벨 PN (ERP 영업코드 기준)
        public static Dictionary<string, string> SidOverride { get; private set; }

        internal class BomRule
        {
            public string Name;
            public byte[] SpdHub;   // 194~197
            public byte[] Pmic;     // 198~201
            public byte[] Ts;       // 210~213 (null = 검사 안 함)
            public byte[] Rcd;      // 240~243 (RDIMM, null = 검사 안 함)
        }

        public static BomRule ResolveBom(char sc1, char dimm, bool table1)
        {
            if (table1) return null;                                     // Table 1(A100+ADATA) 값 미확보
            dimm = char.ToUpperInvariant(dimm);
            if (sc1 == '0' && dimm != 'R')
                return new BomRule { Name = "Table2 0: anpec + anpec", SpdHub = SpdHub, Pmic = Pmic };
            return Bom.TryGetValue($"{sc1}|{dimm}", out var r) ? r
                 : Bom.TryGetValue($"{sc1}|*", out r) ? r : null;
        }

        private static volatile bool _loaded;
        private static string ConfigPath => Path.Combine(AppContext.BaseDirectory, "rules.json");

        static RulesConfig() { Init(); }

        public static void Init()
        {
            if (_loaded) return;

            bool fileExists = File.Exists(ConfigPath);
            Dto  dto        = null;
            if (fileExists)
            {
                try { dto = JsonSerializer.Deserialize<Dto>(File.ReadAllText(ConfigPath)); }
                catch (Exception ex) { Warn("rules.json 파싱 실패 — 기본값으로 동작: " + ex.Message); }
            }

            // 값 적용 — 잘못된 hex/구조여도 크래시 없이 기본값 폴백
            try
            {
                if (dto?.identity != null) Apply(dto);
                else { Apply(DefaultDto()); if (fileExists) Warn("rules.json 내용 무효 — 기본값으로 동작"); }
            }
            catch (Exception ex)
            {
                Warn("rules.json 값 오류(hex 등) — 기본값으로 동작: " + ex.Message);
                Apply(DefaultDto());
            }

            // 파일이 아예 없을 때만 기본값으로 생성 (손상된 편집본은 보존 → 사용자가 수정)
            if (!fileExists)
            {
                try { File.WriteAllText(ConfigPath, JsonSerializer.Serialize(DefaultDto(), new JsonSerializerOptions { WriteIndented = true })); }
                catch (Exception ex) { Warn("rules.json 생성 실패: " + ex.Message); }
            }

            _loaded = true;
        }

        private static void Warn(string msg) { try { AppLogger.Warn("RulesConfig", msg); } catch { } }

        private static void Apply(Dto dto)
        {
            ModuleMfr = ParseBytes(dto.identity.moduleMfr);
            SpdHub    = ParseBytes(dto.identity.spdHub);
            Pmic      = ParseBytes(dto.identity.pmic);
            DramMfr   = new Dictionary<char, (byte, byte, string)[]>();
            foreach (var kv in dto.identity.dramMfr)
            {
                char key = char.ToUpperInvariant(kv.Key[0]);
                DramMfr[key] = kv.Value.Select(m =>
                {
                    var b = ParseBytes(m.id);
                    return (b[0], b[1], m.name);
                }).ToArray();
            }
            // bom 항목 없는 기존 rules.json → 코드 기본값 사용 (하위 호환)
            Bom = new Dictionary<string, BomRule>(StringComparer.OrdinalIgnoreCase);
            foreach (var x in dto.identity.bom ?? DefaultDto().identity.bom)
                Bom[$"{x.sc1.ToUpperInvariant()}|{x.dimm.ToUpperInvariant()}"] = new BomRule
                {
                    Name   = x.name,
                    SpdHub = ParseBytesOrNull(x.spdHub),
                    Pmic   = ParseBytesOrNull(x.pmic),
                    Ts     = ParseBytesOrNull(x.ts),
                    Rcd    = ParseBytesOrNull(x.rcd),
                };
            // sidOverride 항목 없는 기존 rules.json → 코드 기본값 사용
            SidOverride = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var x in dto.identity.sidOverride ?? DefaultDto().identity.sidOverride)
                SidOverride[x.pid.Trim()] = x.sid.Trim();
        }

        private static byte[] ParseBytes(string hex) =>
            hex.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
               .Select(t => Convert.ToByte(t, 16)).ToArray();

        private static byte[] ParseBytesOrNull(string hex) => string.IsNullOrWhiteSpace(hex) ? null : ParseBytes(hex);

        // 기본값 = 현재 하드코딩 값 (시드 소스, 단일 출처)
        private static Dto DefaultDto() => new Dto
        {
            version  = 1,
            identity = new IdentityDto
            {
                moduleMfr = "07 25",
                spdHub    = "0B 10 80 00",
                pmic      = "0B 10 82 44",
                dramMfr   = new Dictionary<string, MfrDto[]>
                {
                    { "G", new[] { new MfrDto { id = "80 CE", name = "Samsung"  } } },
                    { "V", new[] { new MfrDto { id = "80 CE", name = "Samsung"  } } },   // GIGA S1 (SV)
                    { "P", new[] { new MfrDto { id = "80 CE", name = "Samsung"  } } },   // GIGA S1 (SP)
                    { "S", new[] { new MfrDto { id = "80 CE", name = "Samsung"  } } },
                    { "H", new[] { new MfrDto { id = "80 AD", name = "SK Hynix" } } },
                    { "N", new[] { new MfrDto { id = "83 0B", name = "Nanya"    } } },
                    { "Y", new[] { new MfrDto { id = "83 0B", name = "Nanya"    } } },   // XM·ZM Nanya PX83
                    { "Z", new[] { new MfrDto { id = "83 0B", name = "Nanya"    } } },   // XM·ZM Nanya XX8E
                    { "C", new[] { new MfrDto { id = "8A 91", name = "CXMT"     } } },
                    { "M", new[] { new MfrDto { id = "80 2C", name = "Micron" }, new MfrDto { id = "02 B5", name = "Spectek" } } },
                },
                bom = new List<BomDto>
                {
                    // SC1 'A' (Table 2) RDIMM — 샘플 실측 (SPD_DATA3, 2026-10): Montage SPD5118 / Richtek PMIC5010 / Montage TS5110 / Montage DDR5RCD02
                    new BomDto { sc1 = "A", dimm = "R", name = "Table2 A: Richtek + Montage (RDIMM)",
                                 spdHub = "86 32 80 15", pmic = "8A 8C 81 20", ts = "86 32 C1 20", rcd = "86 32 81 10" },
                },
                sidOverride = new List<SidDto>
                {
                    // 2026-11-25 RMHK 요청: 라모스 로고 라벨 PN 으로 부착 (ERP 영업코드 변경)
                    new SidDto { pid = "ZMRDAG58A1A-Y8SRRQK7GH", sid = "RMRDAG58A1A-NYRRQKB", note = "RMHK 요청 라벨 PN (2026-11-25)" },
                    new SidDto { pid = "ZMRDAG58A1A-Z8SRRQK7GH", sid = "RMRDAG58A1A-NZRRQKB", note = "RMHK 요청 라벨 PN (2026-11-25)" },
                    // 2026-11-30 Repair 1차: ERP 영업코드가 BuildSid 규칙과 다르고, 0Y 도 원래 파트와 다름 (0Y 키는 SidOverride0Y 가 조회)
                    new SidDto { pid = "RMRDBG58A2P-SPWYSWM1SR",   sid = "RMRDBG58A2P-SPRRWMB", note = "ERP 영업코드 기준, Repair 1차 (2026-11-30)" },
                    new SidDto { pid = "RMRDBG58A2P-SPWYSWM1SR0Y", sid = "RMRDBG58A2P-SPYYWMB", note = "ERP 영업코드 기준, Repair 1차 0Y (2026-11-30)" },
                }
            }
        };

        // ── DTO (System.Text.Json) ────────────────────────────────────────────
        private class Dto { public int version { get; set; } public IdentityDto identity { get; set; } }
        private class IdentityDto
        {
            public string moduleMfr { get; set; }
            public string spdHub { get; set; }
            public string pmic { get; set; }
            public Dictionary<string, MfrDto[]> dramMfr { get; set; }
            public List<BomDto> bom { get; set; }
            public List<SidDto> sidOverride { get; set; }
        }
        private class SidDto { public string pid { get; set; } public string sid { get; set; } public string note { get; set; } }
        private class MfrDto { public string id { get; set; } public string name { get; set; } }
        private class BomDto
        {
            public string sc1 { get; set; }
            public string dimm { get; set; }
            public string name { get; set; }
            public string spdHub { get; set; }
            public string pmic { get; set; }
            public string ts { get; set; }
            public string rcd { get; set; }
        }
    }
}
