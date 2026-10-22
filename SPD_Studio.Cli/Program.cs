using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using SPD_Checker.Logic;
using SPD_Checker.Models;

namespace SPD_Studio.Cli
{
    // ── SPD Studio 헤드리스 CLI (DRAM_Part_Agent 호출용) ─────────────────────
    // 로직은 SPD_Checker(GUI)와 공유 — 판정·생성은 SpdChecker / SpdFixer / SpdAutoGen 그대로 호출.
    // rules.json = 이 exe 옆 (RulesConfig 규칙 동일). 원본 덮어쓰기 기능 없음.
    // 종료 코드: 0 전부 PASS(SKIP 허용) / 1 FAIL 있음 / 2 입력·실행 오류
    static class Program
    {
        private const string USAGE =
@"사용법:
  SPD_Studio.Cli check <file|folder> [--json]
  SPD_Studio.Cli fix <src> --pid <PID> --out <dir> [--dry-run] [--json]
  SPD_Studio.Cli autogen <PID...> --dir <Templates 상위 폴더> [--creator <이름>] [--dry-run] [--json]";

        private static readonly HashSet<string> FLAGS   = new HashSet<string> { "--json", "--dry-run" };
        private static readonly HashSet<string> OPTIONS = new HashSet<string> { "--pid", "--out", "--dir", "--creator" };

        private class InputException : Exception { public InputException(string m) : base(m) { } }
        private record Item(string item, string expected, string actual, string result, string note);
        private record Change(int offset, string from, string to);

        static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            AppLogger.Init();
            AppLogger.Info("CLI", "args: " + string.Join(" ", args));

            string command = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            bool   json    = args.Contains("--json");
            var    files   = new List<Dictionary<string, object>>();
            int    code;

            try
            {
                var pos  = new List<string>();
                var opt  = new Dictionary<string, string>();
                var flag = new HashSet<string>();
                for (int i = 1; i < args.Length; i++)
                {
                    string a = args[i];
                    if (FLAGS.Contains(a)) flag.Add(a);
                    else if (OPTIONS.Contains(a))
                    {
                        if (i + 1 >= args.Length) throw new InputException($"{a} 값 없음");
                        opt[a] = args[++i];
                    }
                    else if (a.StartsWith("--")) throw new InputException($"알 수 없는 옵션: {a}");
                    else pos.Add(a);
                }
                bool dry = flag.Contains("--dry-run");

                code = command switch
                {
                    "check"   => RunCheck(pos, files),
                    "fix"     => RunFix(pos, opt, dry, files),
                    "autogen" => RunAutoGen(pos, opt, dry, files),
                    _         => throw new InputException($"알 수 없는 명령: '{command}'\n{USAGE}"),
                };
            }
            catch (InputException ex) { return Error(command, json, ex.Message); }
            catch (Exception ex)
            {
                AppLogger.Error("CLI", "실행 예외", ex);
                return Error(command, json, $"{ex.GetType().Name}: {ex.Message}");
            }

            if (json) Console.WriteLine(ToJson(new Dictionary<string, object> { ["command"] = command, ["files"] = files }));
            else      foreach (var f in files) PrintText(f);
            return code;
        }

        // ── check ────────────────────────────────────────────────────────────
        private static int RunCheck(List<string> pos, List<Dictionary<string, object>> files)
        {
            if (pos.Count != 1) throw new InputException("check 대상 1개 필요\n" + USAGE);
            string target = pos[0];
            string[] paths;
            if (Directory.Exists(target))
                paths = Directory.GetFiles(target)
                                 .Where(p => IsSpdExt(Path.GetExtension(p)))
                                 .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
            else if (File.Exists(target)) paths = new[] { target };
            else throw new InputException($"경로 없음: {target}");
            if (paths.Length == 0) throw new InputException($"SPD 파일(.sp5/.txt) 없음: {target}");

            int code = 0;
            foreach (string p in paths)
            {
                var e = Entry(p, SpdChecker.CheckFile(p));
                files.Add(e);
                code = Math.Max(code, ExitCode(e));
            }
            return code;
        }

        // ── fix: src 바이트 + 신규 PID 파일명으로 ApplyFixes → --out에 새 파일 ──
        private static int RunFix(List<string> pos, Dictionary<string, string> opt, bool dry,
                                  List<Dictionary<string, object>> files)
        {
            if (pos.Count != 1) throw new InputException("fix 원본 1개 필요\n" + USAGE);
            string src = pos[0];
            if (!opt.TryGetValue("--pid", out string pid) || string.IsNullOrWhiteSpace(pid)) throw new InputException("--pid 필요");
            if (!opt.TryGetValue("--out", out string outDir)) throw new InputException("--out 필요");
            if (!File.Exists(src)) throw new InputException($"원본 없음: {src}");
            string ext = Path.GetExtension(src);
            if (!IsSpdExt(ext)) throw new InputException($"지원하지 않는 확장자: {ext} (.sp5/.txt)");

            string outPath = Path.GetFullPath(Path.Combine(outDir, pid.Trim() + ext));
            // ponytail: 기존 파일은 무조건 거부 — 원본 덮어쓰기 경로 원천 차단
            if (File.Exists(outPath)) throw new InputException($"출력 파일 이미 존재 — 덮어쓰지 않음: {outPath}");

            byte[] orig = SpdParser.ParseFile(src);
            byte[] data = SpdFixer.ApplyFixes(orig, outPath);

            List<CheckResult> results;
            if (dry) results = CheckInMemory(data, outPath);
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                string text = ext.Equals(".txt", StringComparison.OrdinalIgnoreCase)
                    ? Ddr4Fixer.SerializeToTxt(data) : SpdFixer.SerializeToSp5(data);
                File.WriteAllText(outPath, text, Encoding.ASCII);
                results = SpdChecker.CheckFile(outPath);
            }

            var e = Entry(outPath, results);
            e["source"]  = Path.GetFullPath(src);
            e["output"]  = outPath;
            e["dryRun"]  = dry;
            var diff = Enumerable.Range(0, Math.Min(orig.Length, data.Length)).Where(i => orig[i] != data[i]).ToList();
            e["changedBytes"] = diff;
            e["changes"] = diff.Select(i => new Change(i, orig[i].ToString("X2"), data[i].ToString("X2"))).ToList();
            files.Add(e);
            return ExitCode(e);
        }

        // ── autogen ──────────────────────────────────────────────────────────
        private static int RunAutoGen(List<string> pos, Dictionary<string, string> opt, bool dry,
                                      List<Dictionary<string, object>> files)
        {
            if (pos.Count == 0) throw new InputException("autogen PID 1개 이상 필요\n" + USAGE);
            if (!opt.TryGetValue("--dir", out string dir)) throw new InputException("--dir 필요");
            if (!Directory.Exists(dir)) throw new InputException($"폴더 없음: {dir}");
            opt.TryGetValue("--creator", out string creator);

            int code = 0;
            foreach (string raw in pos)
            {
                string pid = raw.Trim();
                Dictionary<string, object> e;
                if (dry)
                {
                    var    fields  = SpdParser.ParsePartFields(SpdParser.StripSuffix(pid));
                    string tpl     = fields.Valid ? SpdParser.BuildTemplateFileName(fields) : null;
                    string outPath = Path.GetFullPath(Path.Combine(dir, SpdParser.EnsureGradeSuffix(pid) + ".sp5"));
                    bool   tplOk   = tpl != null && File.Exists(Path.Combine(dir, SpdAutoGen.TEMPLATES_DIR, tpl));
                    string err     = SpdParser.ValidatePartSystem(pid)
                                  ?? (!fields.Valid ? $"Part Number 파싱 실패: {fields.Error}"
                                    : !tplOk        ? $"매칭 템플릿 없음: {tpl}" : null);
                    e = new Dictionary<string, object>
                    {
                        ["path"] = outPath, ["pid"] = pid, ["output"] = outPath, ["template"] = tpl,
                        ["templateExists"] = tplOk, ["exists"] = File.Exists(outPath), ["dryRun"] = true, ["error"] = err,
                    };
                }
                else
                {
                    var r = SpdAutoGen.GenerateFromTemplate(pid, dir, creator ?? "");
                    e = r.Success
                        ? Entry(r.OutputPath, SpdChecker.CheckFile(r.OutputPath))
                        : new Dictionary<string, object> { ["path"] = null, ["error"] = r.ErrorMessage };
                    e["pid"]      = pid;
                    e["output"]   = r.OutputPath == null ? null : Path.GetFullPath(r.OutputPath);
                    e["template"] = r.TemplateUsed;
                    e["exists"]   = r.AlreadyExists;
                    e["dryRun"]   = false;
                }
                files.Add(e);
                code = Math.Max(code, ExitCode(e));
            }
            return code;
        }

        // ── 공통 ─────────────────────────────────────────────────────────────
        private static bool IsSpdExt(string ext) =>
            ext.Equals(".sp5", StringComparison.OrdinalIgnoreCase) || ext.Equals(".txt", StringComparison.OrdinalIgnoreCase);

        // CheckFile의 DDR4/DDR5 분기를 파일 없이 (dry-run 전용)
        private static List<CheckResult> CheckInMemory(byte[] data, string path)
        {
            string pn = SpdParser.StripSuffix(Path.GetFileNameWithoutExtension(path));
            string fn = Path.GetFileName(path);
            return Ddr4Checker.IsDdr4(pn) ? Ddr4Checker.Check(data, fn, pn) : SpdChecker.CheckBytes(data, fn, pn);
        }

        private static Dictionary<string, object> Entry(string path, List<CheckResult> rs)
        {
            int pass = rs.Count(r => r.Status == CheckStatus.Pass);
            int fail = rs.Count(r => r.Status == CheckStatus.Fail);
            int skip = rs.Count(r => r.Status == CheckStatus.Skip);
            return new Dictionary<string, object>
            {
                ["path"]    = Path.GetFullPath(path),
                ["overall"] = fail > 0 ? "FAIL" : skip > 0 ? "INCOMPLETE" : "PASS",
                ["pass"] = pass, ["fail"] = fail, ["skip"] = skip,
                ["items"] = rs.Select(r => new Item(r.CheckItem, r.Expected, r.Actual, r.Result, r.Note)).ToList(),
            };
        }

        private static int ExitCode(Dictionary<string, object> e) =>
            e.TryGetValue("error", out var err) && err != null ? 2
          : e.TryGetValue("fail", out var f) && (int)f > 0    ? 1 : 0;

        private static int Error(string command, bool json, string msg)
        {
            AppLogger.Warn("CLI", msg);
            if (json) Console.WriteLine(ToJson(new Dictionary<string, object> { ["command"] = command, ["error"] = msg }));
            else      Console.Error.WriteLine("ERROR: " + msg);
            return 2;
        }

        private static string ToJson(object o) => JsonSerializer.Serialize(o, new JsonSerializerOptions
        {
            WriteIndented          = true,
            Encoder                = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        });

        private static void PrintText(Dictionary<string, object> e)
        {
            string V(string k) => e.TryGetValue(k, out var v) ? v?.ToString() : null;
            if (V("error") != null) { Console.WriteLine($"ERROR  {V("pid") ?? V("path")}: {V("error")}"); }
            else if (V("overall") != null)
                Console.WriteLine($"{V("overall"),-10} P{V("pass")}/F{V("fail")}/S{V("skip")}  {V("path")}");
            if (V("template") != null) Console.WriteLine($"  template: {V("template")}");
            if (V("output") != null)   Console.WriteLine($"  output  : {V("output")}{(V("dryRun") == "True" ? "  (dry-run, 쓰지 않음)" : "")}{(V("exists") == "True" ? "  (이미 존재)" : "")}");
            if (e.TryGetValue("changes", out var ch))
                foreach (var c in (List<Change>)ch)
                    Console.WriteLine($"  {c.offset,4} (0x{c.offset:X3}): {c.from} → {c.to}");
            if (e.TryGetValue("items", out var items))
                foreach (var it in ((List<Item>)items).Where(x => x.result != "PASS"))
                    Console.WriteLine($"  {it.result} {it.item}: 기대 {it.expected} / 실제 {it.actual}  {it.note}");
        }
    }
}
