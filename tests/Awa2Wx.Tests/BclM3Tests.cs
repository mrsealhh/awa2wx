using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Awa2Wx.Core;
using Awa2Wx.Core.CSharp;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class BclM3Tests : IDisposable
{
    private readonly string _tempDir;

    public BclM3Tests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-bclm3-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* best effort */ }
    }

    private string RunNode(string csharpSource, string jsTest, string testName)
    {
        CSharpCompileResult result = CSharpTranspiler.Compile(csharpSource, new CSharpTranspileOptions { RuntimeRequire = "./runtime/awa2wx-runtime.js" });
        string dir = Path.Combine(_tempDir, testName);
        string runtimeDir = Path.Combine(dir, "runtime");
        Directory.CreateDirectory(runtimeDir);
        File.WriteAllText(Path.Combine(dir, "csharp.js"), result.Code, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(runtimeDir, "awa2wx-runtime.js"), (string)typeof(CSharpTranspiler).Assembly
            .GetType("Awa2Wx.Core.TemplateAssets")!
            .GetMethod("Read", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!
            .Invoke(null, new object[] { "csharp-runtime.js" })!, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "test.js"), jsTest, new UTF8Encoding(false));
        var psi = new ProcessStartInfo("node", "test.js")
        {
            WorkingDirectory = dir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using Process? process = Process.Start(psi);
        string stdout = process!.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit(20000);
        Assert.True(process.ExitCode == 0, $"Node test failed (exit {process.ExitCode}):\nSTDOUT:\n{stdout}\nSTDERR:\n{stderr}\n--- JS ---\n{result.Code}");
        return stdout.Trim();
    }

    [Fact]
    public void DateTimeOffset_parse_offset_conversion_arithmetic_format_and_json_work()
    {
        const string source = """
            using System;
            using System.Globalization;
            using System.Text.Json;
            namespace Demo;
            public class Event
            {
                public string Name { get; set; }
                public DateTimeOffset At { get; set; }
            }
            public static class DtoOps
            {
                public static string Run()
                {
                    var dto = DateTimeOffset.Parse("2026-12-26T10:30:45+08:00", CultureInfo.InvariantCulture);
                    var utc = dto.ToUniversalTime();
                    var est = dto.ToOffset(TimeSpan.FromHours(-5));
                    var built = new DateTimeOffset(2026, 12, 26, 10, 30, 45, TimeSpan.FromHours(8));
                    var fromDt = new DateTimeOffset(new DateTime(2026, 12, 26, 10, 30, 45), TimeSpan.FromHours(8));
                    var added = dto.AddHours(2).AddDays(1).AddMonths(1);
                    var sub = dto - TimeSpan.FromMinutes(30);
                    var diff = (dto.AddHours(1) - dto).TotalMinutes;
                    bool sameInstant = dto == built;
                    bool sameInstant2 = dto == est;
                    bool eq = dto.Equals(est);
                    bool gt = dto > est.AddSeconds(-1) && dto >= built && !(dto < built) && dto != built.AddTicks(1);
                    string badTry = "bad";
                    if (!DateTimeOffset.TryParse("not-a-date", out var badDto)) badTry = badDto == DateTimeOffset.MinValue ? "default" : "nondefault";
                    DateTimeOffset exact = DateTimeOffset.ParseExact("2026-12-26 10:30 +08:00", "yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture);
                    bool okExact = DateTimeOffset.TryParseExact("2026-12-26 10:30 -05:00", "yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedEst);
                    bool badExact = DateTimeOffset.TryParseExact("2026-12-26 10:30", "yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture, DateTimeStyles.None, out var failedEst);
                    var ev = new Event { Name = "launch", At = dto };
                    string json = JsonSerializer.Serialize(ev);
                    int dow = (int)dto.DayOfWeek;
                    return $"{dto.Year}-{dto.Month}-{dto.Day} {dto.Hour}:{dto.Minute}:{dto.Second}.{dto.Millisecond}|{dto.Offset.TotalHours}|{dow}|{dto.DayOfYear}"
                        + $"|{utc:yyyy-MM-dd HH:mm:ss zzz}|{utc.Offset.TotalHours}|{est:yyyy-MM-dd HH:mm zzz}|{est.Offset.TotalHours}"
                        + $"|{dto.UtcDateTime:yyyy-MM-dd HH:mm:ss}|{dto.DateTime:yyyy-MM-dd HH:mm:ss}|{dto.Date:yyyy-MM-dd}|{dto.TimeOfDay.TotalMinutes}"
                        + $"|{fromDt:yyyy-MM-dd HH:mm:ss zzz}|{sameInstant},{sameInstant2},{eq},{gt},{dto.CompareTo(est)}"
                        + $"|{added:yyyy-MM-dd HH:mm:ss zzz}|{sub:yyyy-MM-dd HH:mm:ss zzz}|{diff}|{dto.ToUnixTimeSeconds()}|{dto.ToUnixTimeMilliseconds()}"
                        + $"|{dto:yyyy-MM-dd HH:mm:ss zzz}|{dto:o}|{dto:o}|{exact:yyyy-MM-dd HH:mm zzz}|{okExact}:{parsedEst:yyyy-MM-dd HH:mm zzz}|{badExact}:{failedEst.Year}|{badTry}"
                        + $"|{json}|{JsonSerializer.Serialize(dto)}";
                }
                public static string NowInfo()
                {
                    var n = DateTimeOffset.Now;
                    var u = DateTimeOffset.UtcNow;
                    return $"{n.Year > 2020}|{u.Year > 2020}|{u.Offset.TotalHours}|{n.Offset.TotalMinutes == Math.Truncate(n.Offset.TotalMinutes)}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const types = require('./csharp.js');
            const rt = require('./runtime/awa2wx-runtime.js');
            const O = types['Demo.DtoOps'];
            const ms = Date.UTC(2026, 11, 26, 2, 30, 45);
            const expected = [
              '2026-12-26 10:30:45.0', '8', '6', '360',
              '2026-12-26 02:30:45 +00:00', '0', '2026-12-25 21:30 -05:00', '-5',
              '2026-12-26 02:30:45', '2026-12-26 10:30:45', '2026-12-26', '630.75',
              '2026-12-26 10:30:45 +08:00', 'True,True,True,True,0',
              '2027-01-27 12:30:45 +08:00', '2026-12-26 10:00:45 +08:00', '60', String(ms / 1000), String(ms),
              '2026-12-26 10:30:45 +08:00', '2026-12-26T10:30:45.0000000+08:00', '2026-12-26T10:30:45.0000000+08:00',
              '2026-12-26 10:30 +08:00', 'True:2026-12-26 10:30 -05:00', 'False:1', 'default',
              '{"Name":"launch","At":"2026-12-26T10:30:45+08:00"}', '"2026-12-26T10:30:45+08:00"'
            ].join('|');
            assert.strictEqual(O.Run(), expected);
            assert.strictEqual(O.NowInfo(), 'True|True|0|True');
            const dto = rt.DateTimeOffset.Parse('2026-12-26T10:30:45+08:00');
            assert.strictEqual(rt.toPlain(dto), '2026-12-26T10:30:45+08:00');
            assert.strictEqual(rt.toPlain(new rt.DateTimeOffset(2026, 12, 26, 10, 0, 0, rt.TimeSpan.FromHours(8))), '2026-12-26T10:00:00+08:00');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "dto"));
    }

    [Fact]
    public void DateOnly_and_TimeOnly_parse_arithmetic_conversion_and_json_work()
    {
        const string source = """
            using System;
            using System.Globalization;
            using System.Text.Json;
            namespace Demo;
            public class DayRecord
            {
                public DateOnly Day { get; set; }
                public TimeOnly OpenAt { get; set; }
                public string Label { get; set; }
            }
            public static class DayOps
            {
                public static string Run()
                {
                    var d = new DateOnly(2026, 12, 26);
                    var parsed = DateOnly.Parse("2026-12-26", CultureInfo.InvariantCulture);
                    var dt = DateTime.Parse("2026-12-26 10:30:45", CultureInfo.InvariantCulture);
                    var fromDt = DateOnly.FromDateTime(dt);
                    var addM = new DateOnly(2026, 1, 31).AddMonths(1);
                    var leap = new DateOnly(2024, 2, 29).AddYears(1);
                    bool cmp = d == parsed && d > new DateOnly(2026, 12, 25) && d <= fromDt && !(d != fromDt);
                    int dayNumDiff = parsed.DayNumber - new DateOnly(2026, 12, 25).DayNumber;
                    var fromDay = DateOnly.FromDayNumber(d.DayNumber);
                    var t = new TimeOnly(10, 30, 45, 500);
                    var tp = TimeOnly.Parse("10:30:45.5", CultureInfo.InvariantCulture);
                    var tFrom = TimeOnly.FromDateTime(dt);
                    var wrapped = t.AddHours(14);
                    var added = new TimeOnly(23, 50).AddMinutes(20);
                    var bySpan = new TimeOnly(1, 0).Add(TimeSpan.FromMinutes(90));
                    var tSpan = t.ToTimeSpan();
                    bool tcmp = t == tp && t < new TimeOnly(11, 0) && t >= tFrom && !(t != tp);
                    var combined = parsed.ToDateTime(new TimeOnly(8, 15));
                    var rec = new DayRecord { Day = parsed, OpenAt = tp, Label = "open" };
                    string json = JsonSerializer.Serialize(rec);
                    bool okTry = DateOnly.TryParse("2026-12-26", out var tryD);
                    bool badTry = DateOnly.TryParse("2026-13-40", out var badD);
                    bool okTime = TimeOnly.TryParse("07:08:09.25", out var tryT);
                    bool badTime = TimeOnly.TryParse("25:00", out var badT);
                    var exact = DateOnly.ParseExact("2026/12/26", "yyyy/MM/dd", CultureInfo.InvariantCulture);
                    var minT = TimeOnly.MinValue;
                    var maxT = TimeOnly.MaxValue;
                    return $"{d:yyyy-MM-dd}|{d.Year}-{d.Month}-{d.Day}|{(int)d.DayOfWeek}|{d.DayOfYear}|{d:yyyyMMdd}|{addM:yyyy-MM-dd}|{leap:yyyy-MM-dd}|{cmp}|{dayNumDiff}|{fromDay:yyyy-MM-dd}"
                        + $"|{t:HH:mm:ss.fff}|{tp:HH:mm:ss.fff}|{tFrom:HH:mm:ss}|{wrapped:HH:mm:ss}|{added:HH:mm:ss}|{bySpan:HH:mm}|{tSpan.TotalMilliseconds}|{tcmp}|{t.ToString("HH:mm")}|{t.ToString("o")}"
                        + $"|{combined:yyyy-MM-dd HH:mm:ss}|{json}|{okTry}:{tryD:yyyy-MM-dd}|{badTry}:{badD.Year}-{badD.Month}-{badD.Day}|{okTime}:{tryT:HH:mm:ss.fff}|{badTime}:{badT:HH:mm:ss.fff}|{exact:yyyy-MM-dd}"
                        + $"|{minT:HH:mm:ss}|{maxT:HH:mm:ss.fffffff}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const types = require('./csharp.js');
            const rt = require('./runtime/awa2wx-runtime.js');
            const O = types['Demo.DayOps'];
            const expected = [
              '2026-12-26', '2026-12-26', '6', '360', '20261226', '2026-02-28', '2025-02-28', 'True', '1', '2026-12-26',
              '10:30:45.500', '10:30:45.500', '10:30:45', '00:30:45', '00:10:00', '02:30', '37845500', 'True', '10:30', '10:30:45.5000000',
              '2026-12-26 08:15:00',
              '{"Day":"2026-12-26","OpenAt":"10:30:45.5","Label":"open"}',
              'True:2026-12-26', 'False:1-1-1', 'True:07:08:09.250', 'False:00:00:00.000', '2026-12-26',
              '00:00:00', '23:59:59.9999999'
            ].join('|');
            assert.strictEqual(O.Run(), expected);
            const rec = rt.toPlain({ Day: rt.DateOnly.Parse('2026-12-26'), OpenAt: rt.TimeOnly.Parse('08:05'), Label: 'x' });
            assert.deepStrictEqual(rec, { Day: '2026-12-26', OpenAt: '08:05:00', Label: 'x' });
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "dateonly-timeonly"));
    }

    [Fact]
    public void SortedSet_and_SortedDictionary_ordering_operations_linq_and_plain_work()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Text.Json;
            namespace Demo;
            public class Ranked
            {
                public SortedSet<int> Scores { get; set; } = new SortedSet<int>();
                public SortedDictionary<string, int> Totals { get; set; } = new SortedDictionary<string, int>();
            }
            public static class SortedOps
            {
                public static string Run()
                {
                    var s = new SortedSet<int> { 10, 2, 1, 2 };
                    bool addDup = s.Add(2);
                    bool addNew = s.Add(5);
                    var view = s.GetViewBetween(2, 5).ToArray();
                    var nums = new SortedSet<int>(new[] { 4, 3, 2 });
                    var uni = new SortedSet<int> { 1, 2 };
                    uni.UnionWith(new[] { 3, 2 });
                    var inter = new SortedSet<int> { 1, 2, 3, 4 };
                    inter.IntersectWith(new[] { 4, 2, 9 });
                    var exc = new SortedSet<int> { 1, 2, 3 };
                    exc.ExceptWith(new[] { 2 });
                    var sym = new SortedSet<int> { 1, 2 };
                    sym.SymmetricExceptWith(new[] { 2, 3 });
                    var sub = new SortedSet<int> { 2, 3 };
                    bool rel = sub.IsSubsetOf(nums) && nums.IsSupersetOf(sub) && sub.IsProperSubsetOf(nums) && nums.IsProperSupersetOf(sub) && nums.Overlaps(s) && !sub.SetEquals(nums);
                    var dates = new SortedSet<DateOnly> { new DateOnly(2026, 12, 26), new DateOnly(2025, 1, 1), new DateOnly(2026, 1, 1) };
                    var dtoSet = new SortedSet<DateTimeOffset>
                    {
                        DateTimeOffset.Parse("2026-01-01T10:00:00+08:00"),
                        DateTimeOffset.Parse("2026-01-01T00:00:00-05:00"),
                        DateTimeOffset.Parse("2026-01-01T03:00:00+00:00")
                    };
                    var datesArr = dates.ToArray();
                    var dtoArr = dtoSet.ToArray();
                    var map = new SortedDictionary<string, int> { { "b", 2 }, { "a", 1 }, { "c", 3 } };
                    map["d"] = 4;
                    map["b"] = 20;
                    map.Remove("c");
                    bool hasA = map.ContainsKey("a");
                    bool hasC = map.ContainsKey("c");
                    bool tv = map.TryGetValue("d", out var dv);
                    int gv = map.GetValueOrDefault("zz", 9);
                    var entries = new List<string>();
                    foreach (var kv in map) entries.Add(kv.Key + "=" + kv.Value);
                    var sortedMap = new SortedDictionary<string, int> { ["y"] = 2, ["x"] = 1 };
                    var fromDict = new SortedDictionary<string, int>(sortedMap);
                    var filt = map.Where(kv => kv.Value >= 20).Select(kv => kv.Key).ToArray();
                    var rec = new Ranked { Scores = s, Totals = sortedMap };
                    var linqSum = s.Where(x => x % 2 == 1).Sum();
                    int total = 0;
                    foreach (var v in s) total += v;
                    int min = s.Min, max = s.Max;
                    var small = new SortedSet<int> { 9 };
                    small.RemoveWhere(x => x == 9);
                    string js = JsonSerializer.Serialize(map);
                    string recJson = JsonSerializer.Serialize(rec);
                    return $"{string.Join(",", s.ToArray())}|{addDup},{addNew}|{string.Join(",", view)}|{string.Join(",", uni.ToArray())}|{string.Join(",", inter.ToArray())}|{string.Join(",", exc.ToArray())}|{string.Join(",", sym.ToArray())}|{rel}"
                        + $"|{string.Join(",", datesArr.Select(x => x.ToString("yyyy-MM-dd")))}|{dtoArr[0]:yyyy-MM-dd HH:mm zzz}|{dtoArr[1]:yyyy-MM-dd HH:mm zzz}|{dtoArr[2]:yyyy-MM-dd HH:mm zzz}"
                        + $"|{entries.Count}:{string.Join(",", entries)}|{hasA},{hasC}|{tv}:{dv}|{gv}|{string.Join(",", map.Keys)}|{string.Join(",", map.Values)}|{string.Join(",", sortedMap.Keys)}|{string.Join(",", filt)}|{map.Count}"
                        + $"|{string.Join(",", fromDict.Keys)}|{linqSum}|{total}|{min}|{max}|{small.Count}|{js}|{recJson}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const types = require('./csharp.js');
            const rt = require('./runtime/awa2wx-runtime.js');
            const O = types['Demo.SortedOps'];
            const expected = [
              '1,2,5,10', 'False,True', '2,5', '1,2,3', '2,4', '1,3', '1,3', 'True',
              '2025-01-01,2026-01-01,2026-12-26',
              '2026-01-01 10:00 +08:00', '2026-01-01 03:00 +00:00', '2026-01-01 00:00 -05:00',
              '3:a=1,b=20,d=4', 'True,False', 'True:4', '9', 'a,b,d', '1,20,4', 'x,y', 'b', '3',
              'x,y', '6', '18', '1', '10', '0',
              '{"a":1,"b":20,"d":4}',
              '{"Scores":[1,2,5,10],"Totals":{"x":1,"y":2}}'
            ].join('|');
            assert.strictEqual(O.Run(), expected);
            const ss = new rt.SortedSet([10, 2, 2, 1]);
            assert.deepStrictEqual(ss.ToArray(), [1, 2, 10]);
            assert.strictEqual(ss.Add(2), false);
            const sd = new rt.SortedDictionary([['b', 2], ['a', 1]]);
            assert.deepStrictEqual(rt.toPlain(sd), { a: 1, b: 2 });
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "sorted"));
    }

    [Fact]
    public void TimeSpan_parse_tryparse_exact_and_errors_work()
    {
        const string source = """
            using System;
            using System.Globalization;
            namespace Demo;
            public static class TsOps
            {
                public static string Run()
                {
                    var a = TimeSpan.Parse("1.02:03:04.5", CultureInfo.InvariantCulture);
                    var b = TimeSpan.Parse("-00:30:00", CultureInfo.InvariantCulture);
                    var c = TimeSpan.Parse("12:34:56", CultureInfo.InvariantCulture);
                    var d = TimeSpan.Parse("02:03", CultureInfo.InvariantCulture);
                    var ex1 = TimeSpan.ParseExact("02:03:04", "hh\\:mm\\:ss", CultureInfo.InvariantCulture);
                    var ex2 = TimeSpan.ParseExact("1.02:03:04.5000000", "c", CultureInfo.InvariantCulture);
                    var ex3 = TimeSpan.ParseExact("02:03:04.5", "hh\\:mm\\:ss\\.f", CultureInfo.InvariantCulture);
                    var exs = TimeSpan.ParseExact("02:03:04", new[] { "hh\\:mm\\:ss", "c" }, CultureInfo.InvariantCulture);
                    bool ok = TimeSpan.TryParse("00:01:30.25", out var tp);
                    bool bad = TimeSpan.TryParse("99:99", out var badTs);
                    bool okExact = TimeSpan.TryParseExact("00:05:00", "hh\\:mm\\:ss", CultureInfo.InvariantCulture, out var tex);
                    bool badExact = TimeSpan.TryParseExact("00:05", "hh\\:mm\\:ss", CultureInfo.InvariantCulture, out var badEx);
                    bool badExact2 = TimeSpan.TryParseExact("xx", "c", CultureInfo.InvariantCulture, out var badEx2v);
                    string err = "none";
                    try { TimeSpan.Parse("bogus", CultureInfo.InvariantCulture); } catch (Exception ex) { err = ex.Message.IndexOf("FormatException") >= 0 ? "format" : "other"; }
                    return $"{a}|{a.Days}:{a.Hours}:{a.Minutes}:{a.Seconds}:{a.Milliseconds}|{a.TotalHours}|{b}|{b.TotalMinutes}|{c}|{d.TotalMinutes}"
                        + $"|{ex1}|{ex2}|{ex3}|{exs}|{ok}:{tp}|{bad}:{badTs.TotalSeconds}|{okExact}:{tex}|{badExact}:{badEx.TotalSeconds}|{badExact2}:{badEx2v.TotalSeconds}|{err}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const O = require('./csharp.js')['Demo.TsOps'];
            assert.strictEqual(
              O.Run(),
              '1.02:03:04.5000000|1:2:3:4:500|26.05125|-00:30:00|-30|12:34:56|123|02:03:04|1.02:03:04.5000000|02:03:04.5000000|02:03:04|True:00:01:30.2500000|False:0|True:00:05:00|False:0|False:0|format'
            );
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "timespan-parse"));
    }

    [Fact]
    public void Encoding_UTF8_and_Convert_Base64_roundtrip_unicode_work()
    {
        const string source = """
            using System;
            using System.Text;
            namespace Demo;
            public static class CodecOps
            {
                public static string Run()
                {
                    string text = "Hello, 世界! 😀 café";
                    byte[] bytes = Encoding.UTF8.GetBytes(text);
                    string back = Encoding.UTF8.GetString(bytes);
                    string b64 = Convert.ToBase64String(bytes);
                    byte[] decoded = Convert.FromBase64String(b64);
                    string back2 = Encoding.UTF8.GetString(decoded);
                    int byteCount = Encoding.UTF8.GetByteCount(text);
                    byte[] hello = Encoding.UTF8.GetBytes("hello");
                    string b64Hello = Convert.ToBase64String(hello);
                    byte[] raw = new byte[] { 0, 255, 128, 1 };
                    string rawB64 = Convert.ToBase64String(raw);
                    byte[] rawBack = Convert.FromBase64String(rawB64);
                    byte[] spaced = Convert.FromBase64String("aGVs bG8=\n");
                    string err = "none";
                    try { Convert.FromBase64String("not base64!"); } catch (Exception ex) { err = ex.Message.IndexOf("Format") >= 0 ? "format" : "other"; }
                    return $"{text.Length}|{bytes.Length}|{byteCount}|{bytes[0]},{bytes[1]}|{back == text}|{back2 == text}|{b64}|{b64Hello}|{rawB64}|{string.Join(",", rawBack)}|{Encoding.UTF8.GetString(spaced)}|{Encoding.UTF8.GetString(Encoding.UTF8.GetBytes("")) == ""}|{err}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const rt = require('./runtime/awa2wx-runtime.js');
            const O = require('./csharp.js')['Demo.CodecOps'];
            const text = 'Hello, 世界! 😀 café';
            const bytes = Array.from(Buffer.from(text, 'utf8'));
            const b64 = Buffer.from(bytes).toString('base64');
            const parts = O.Run().split('|');
            assert.deepStrictEqual(parts, [
              '18', '25', '25', '72,101', 'True', 'True', b64, 'aGVsbG8=',
              'AP+AAQ==', '0,255,128,1', 'hello', 'True', 'format'
            ]);
            assert.deepStrictEqual(rt.Encoding.UTF8.GetBytes('A中😀'), [65, 228, 184, 173, 240, 159, 152, 128]);
            assert.strictEqual(rt.Encoding.UTF8.GetString([65, 228, 184, 173, 240, 159, 152, 128]), 'A中😀');
            assert.deepStrictEqual(rt.Convert.FromBase64String(rt.Convert.ToBase64String([0, 255, 128, 1])), [0, 255, 128, 1]);
            assert.strictEqual(rt.Convert.ToBase64String([]), '');
            assert.deepStrictEqual(rt.Convert.FromBase64String(''), []);
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "encoding-base64"));
    }

    [Fact]
    public void JsonSerializer_deserialize_supports_m3_value_types_and_sorted_collections()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Text.Json;
            namespace Demo;
            public class M3Bag
            {
                public DateTimeOffset At { get; set; }
                public DateOnly Day { get; set; }
                public TimeOnly Open { get; set; }
                public SortedSet<int> Scores { get; set; }
                public SortedDictionary<string, int> Totals { get; set; }
                public SortedDictionary<string, int> Missing { get; set; }
            }
            public static class JsonM3
            {
                public static string Run(string json)
                {
                    var b = JsonSerializer.Deserialize<M3Bag>(json);
                    var day = JsonSerializer.Deserialize<DateOnly>("\"2026-12-26\"");
                    var time = JsonSerializer.Deserialize<TimeOnly>("\"10:30:45\"");
                    var dto = JsonSerializer.Deserialize<DateTimeOffset>("\"2026-12-26T10:30:45+08:00\"");
                    var set = JsonSerializer.Deserialize<SortedSet<int>>("[3,1,2,1]");
                    var map = JsonSerializer.Deserialize<SortedDictionary<string, int>>("{\"b\":2,\"a\":1}");
                    string nullDay = JsonSerializer.Deserialize<DateOnly>("null") == DateOnly.MinValue ? "min" : "bad";
                    return $"{b.At:yyyy-MM-dd HH:mm zzz}|{b.Day:yyyy-MM-dd}|{b.Open:HH:mm:ss}|{string.Join(",", b.Scores)}|{string.Join(",", b.Totals.Keys)}|{b.Missing == null}|{day:yyyyMMdd}|{time:HH:mm}|{dto:yyyy-MM-dd HH:mm zzz}|{string.Join(",", set)}|{string.Join(",", map.Keys)}|{nullDay}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const J = require('./csharp.js')['Demo.JsonM3'];
            const json = '{"At":"2026-12-26T10:30:45+08:00","Day":"2026-12-26","Open":"10:30:45","Scores":[3,1,2,1],"Totals":{"b":2,"a":1}}';
            assert.strictEqual(
              J.Run(json),
              '2026-12-26 10:30 +08:00|2026-12-26|10:30:45|1,2,3|a,b|True|20261226|10:30|2026-12-26 10:30 +08:00|1,2,3|a,b|min'
            );
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "json-m3"));
    }

    [Fact]
    public void Same_bcl_m3_logic_runs_in_dotnet_and_compiled_js_with_identical_results()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Globalization;
            using System.Linq;
            using System.Text;
            namespace Shared;
            public static class M3Logic
            {
                public static string Run()
                {
                    var dto = DateTimeOffset.Parse("2026-12-26T10:30:45+08:00", CultureInfo.InvariantCulture);
                    var utc = dto.ToUniversalTime();
                    var est = dto.ToOffset(TimeSpan.FromHours(-5));
                    var add = dto.AddMonths(1).AddDays(1).AddMinutes(30);
                    var diff = (dto.AddHours(3) - dto).TotalMinutes;
                    var d = DateOnly.Parse("2026-12-26", CultureInfo.InvariantCulture);
                    var d2 = d.AddMonths(1);
                    var t = TimeOnly.Parse("23:50", CultureInfo.InvariantCulture);
                    var t2 = t.AddMinutes(20);
                    var combined = d.ToDateTime(new TimeOnly(8, 15));
                    var set = new SortedSet<int> { 10, 2, 1, 2 };
                    set.Add(5);
                    set.Remove(2);
                    var view = set.GetViewBetween(5, 10).ToArray();
                    var map = new SortedDictionary<string, int> { { "b", 2 }, { "a", 1 } };
                    map["c"] = 3;
                    map.Remove("b");
                    var pairs = new List<string>();
                    foreach (var kv in map) pairs.Add(kv.Key + "=" + kv.Value);
                    var ts = TimeSpan.ParseExact("1.02:03:04.5", "c", CultureInfo.InvariantCulture);
                    var ts2 = TimeSpan.Parse("-00:30:00", CultureInfo.InvariantCulture);
                    var bytes = Encoding.UTF8.GetBytes("café, 世界, 😀");
                    var b64 = Convert.ToBase64String(bytes);
                    var round = Encoding.UTF8.GetString(Convert.FromBase64String(b64));
                    return $"{dto:yyyy-MM-dd HH:mm:ss zzz}|{utc:yyyy-MM-dd HH:mm:ss zzz}|{est:yyyy-MM-dd HH:mm zzz}|{add:yyyy-MM-dd HH:mm zzz}|{diff}|{dto:o}"
                        + $"|{d:yyyy-MM-dd}|{(int)d.DayOfWeek}|{d2:yyyy-MM-dd}|{t:HH:mm:ss}|{t2:HH:mm:ss}|{combined:yyyy-MM-dd HH:mm:ss}"
                        + $"|{string.Join(",", set)}|{string.Join(",", view)}|{string.Join(",", pairs)}|{map.Count}"
                        + $"|{ts.Days}:{ts.Hours}:{ts.Minutes}:{ts.Seconds}:{ts.Milliseconds}|{ts2}|{b64}|{round.Length}|{round == "café, 世界, 😀"}";
                }
            }
            """;

        var parseOptions = new Microsoft.CodeAnalysis.CSharp.CSharpParseOptions(Microsoft.CodeAnalysis.CSharp.LanguageVersion.Preview);
        Microsoft.CodeAnalysis.SyntaxTree tree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(source, parseOptions);
        var refs = new List<Microsoft.CodeAnalysis.MetadataReference>();
        foreach (string path in ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            if (File.Exists(path)) refs.Add(Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(path));
        }
        var compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(
            "M3ParityTest",
            new[] { tree },
            refs,
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
        using var peStream = new MemoryStream();
        var emit = compilation.Emit(peStream);
        Assert.True(emit.Success, string.Join("; ", emit.Diagnostics.Select(d => d.ToString()).Take(5)));
        peStream.Position = 0;
        System.Reflection.Assembly assembly = System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromStream(peStream);
        Type logicType = assembly.GetType("Shared.M3Logic")!;
        string dotnetResult = (string)logicType.GetMethod("Run")!.Invoke(null, null)!;

        const string test = """
            const logic = require('./csharp.js')['Shared.M3Logic'];
            console.log(logic.Run());
            """;
        string jsResult = RunNode(source, test, "bcl-m3-parity");
        Assert.Equal(dotnetResult, jsResult);
    }

    [Fact]
    public void Reports_clear_errors_for_unsupported_bcl_m3_members()
    {
        var staticEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System;
            public class A
            {
                public static DateTimeOffset M(long s) => DateTimeOffset.FromUnixTimeSeconds(s);
            }
            """));
        Assert.Contains("System.DateTimeOffset.FromUnixTimeSeconds", staticEx.Message);
        Assert.Contains("line 4", staticEx.Message);

        var dtoMemberEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System;
            public class A
            {
                public static long M(DateTimeOffset d) => d.ToFileTime();
            }
            """));
        Assert.Contains("System.DateTimeOffset.ToFileTime", dtoMemberEx.Message);
        Assert.Contains("line 4", dtoMemberEx.Message);

        var dateMemberEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System;
            public class A
            {
                public static int M(DateOnly d) => d.GetHashCode();
            }
            """));
        Assert.Contains("System.DateOnly.GetHashCode", dateMemberEx.Message);
        Assert.Contains("line 4", dateMemberEx.Message);

        var timeMemberEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System;
            public class A
            {
                public static int M(TimeOnly t) => t.GetHashCode();
            }
            """));
        Assert.Contains("System.TimeOnly.GetHashCode", timeMemberEx.Message);
        Assert.Contains("line 4", timeMemberEx.Message);

        var sortedStaticEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System.Collections.Generic;
            public class A
            {
                public static object M() => SortedSet<int>.CreateSetComparer();
            }
            """));
        Assert.Contains("SortedSet", sortedStaticEx.Message);
        Assert.Contains("CreateSetComparer", sortedStaticEx.Message);
        Assert.Contains("line 4", sortedStaticEx.Message);

        var sortedMemberEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System.Collections.Generic;
            public class A
            {
                public static void M()
                {
                    var s = new SortedSet<int>();
                    var e = s.GetEnumerator();
                }
            }
            """));
        Assert.Contains("SortedSet", sortedMemberEx.Message);
        Assert.Contains("GetEnumerator", sortedMemberEx.Message);
        Assert.Contains("line 7", sortedMemberEx.Message);

        var sortedDictMemberEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System.Collections.Generic;
            public class A
            {
                public static void M(SortedDictionary<string, int> d)
                {
                    var e = d.GetEnumerator();
                }
            }
            """));
        Assert.Contains("SortedDictionary", sortedDictMemberEx.Message);
        Assert.Contains("GetEnumerator", sortedDictMemberEx.Message);
        Assert.Contains("line 6", sortedDictMemberEx.Message);

        var encodingEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System.Text;
            public class A
            {
                public static byte[] M(string s) => Encoding.ASCII.GetBytes(s);
            }
            """));
        Assert.Contains("System.Text.Encoding.ASCII", encodingEx.Message);
        Assert.Contains("line 4", encodingEx.Message);

        var deserializeEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System.Collections.Generic;
            using System.Text.Json;
            public class A
            {
                public static SortedDictionary<int, int> M(string json) => JsonSerializer.Deserialize<SortedDictionary<int, int>>(json);
            }
            """));
        Assert.Contains("JsonSerializer.Deserialize", deserializeEx.Message);
        Assert.Contains("SortedDictionary", deserializeEx.Message);
        Assert.Contains("line 5", deserializeEx.Message);

        var comparerEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System.Collections.Generic;
            public class A
            {
                public static void M() { var s = new SortedSet<int>(Comparer<int>.Default); }
            }
            """));
        Assert.Contains("SortedSet", comparerEx.Message);
        Assert.Contains("IComparer", comparerEx.Message);
        Assert.Contains("custom comparers are not supported", comparerEx.Message);
        Assert.Contains("line 4", comparerEx.Message);

        var base64OverloadEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System;
            public class A
            {
                public static string M(byte[] b) => Convert.ToBase64String(b, 0, 1);
            }
            """));
        Assert.Contains("System.Convert.ToBase64String", base64OverloadEx.Message);
        Assert.Contains("line 4", base64OverloadEx.Message);

        var encodingOverloadEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System.Text;
            public class A
            {
                public static byte[] M(char[] chars) => Encoding.UTF8.GetBytes(chars);
            }
            """));
        Assert.Contains("System.Text.Encoding.GetBytes", encodingOverloadEx.Message);
        Assert.Contains("line 4", encodingOverloadEx.Message);
    }
}
