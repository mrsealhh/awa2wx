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

public sealed class BclM2Tests : IDisposable
{
    private readonly string _tempDir;

    public BclM2Tests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "awa2wx-bclm2-tests-" + Guid.NewGuid().ToString("N"));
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
    public void JsonSerializer_serialize_supports_options_indentation_and_camel_case()
    {
        const string source = """
            using System.Collections.Generic;
            using System.Text.Json;
            namespace Demo;
            public class Address
            {
                public string City { get; set; } = "";
                public int Zip { get; set; }
            }
            public class User
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
                public bool Active { get; set; }
                public Address Home { get; set; } = new Address();
                public List<string> Tags { get; set; } = new List<string>();
                public Dictionary<string, int> Scores { get; set; } = new Dictionary<string, int>();
            }
            public static class JsonOps
            {
                public static string Plain(User u) => JsonSerializer.Serialize(u);
                public static string Pretty(User u)
                {
                    var opts = new JsonSerializerOptions { WriteIndented = true };
                    return JsonSerializer.Serialize(u, opts);
                }
                public static string Camel(User u)
                {
                    var opts = new JsonSerializerOptions { WriteIndented = false, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
                    return JsonSerializer.Serialize(u, opts);
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const types = require('./csharp.js');
            const rt = require('./runtime/awa2wx-runtime.js');
            const User = types['Demo.User'];
            const Address = types['Demo.Address'];
            const JsonOps = types['Demo.JsonOps'];
            const u = new User();
            u.Id = 7;
            u.Name = 'Ada';
            u.Active = true;
            u.Home = new Address();
            u.Home.City = 'Paris';
            u.Home.Zip = 75001;
            u.Tags.Add('x');
            u.Tags.Add('y');
            u.Scores.Add('math', 9);
            const plain = JsonOps.Plain(u);
            assert.strictEqual(plain, '{"Id":7,"Name":"Ada","Active":true,"Home":{"City":"Paris","Zip":75001},"Tags":["x","y"],"Scores":{"math":9}}');
            const pretty = JsonOps.Pretty(u);
            assert.strictEqual(pretty, JSON.stringify(JSON.parse(plain), null, 2));
            assert.ok(pretty.indexOf('\n  "Id": 7') >= 0);
            const camel = JSON.parse(JsonOps.Camel(u));
            assert.deepStrictEqual(camel, {
              id: 7, name: 'Ada', active: true,
              home: { city: 'Paris', zip: 75001 },
              tags: ['x', 'y'], scores: { math: 9 }
            });
            assert.strictEqual(typeof rt.toPlain(u), 'object');
            assert.strictEqual(rt.toPlain(u).Home.City, 'Paris');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "json-serialize"));
    }

    [Fact]
    public void JsonSerializer_deserialize_supports_primitives_collections_and_source_types()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Text.Json;
            namespace Demo;
            public class Address
            {
                public string City { get; set; }
                public int Zip { get; set; }
            }
            public class Person
            {
                public string Name { get; set; }
                public int Age { get; set; }
                public bool Active { get; set; }
                public Address Home { get; set; }
                public List<string> Tags { get; set; }
                public Dictionary<string, int> Scores { get; set; }
                public Guid Id { get; set; }
                public DateTime Born { get; set; }
                public string Missing { get; set; }
            }
            public record Point(int X, int Y);
            public static class JsonRead
            {
                public static string ReadPerson(string json)
                {
                    var p = JsonSerializer.Deserialize<Person>(json);
                    return $"{p.Name}|{p.Age}|{p.Active}|{p.Home.City}:{p.Home.Zip}|{string.Join(",", p.Tags)}|{p.Scores["math"]}|{p.Id}|{p.Born:yyyy-MM-dd}|{p.Missing == null}";
                }
                public static string Primitives()
                {
                    int n = JsonSerializer.Deserialize<int>("42");
                    long l = JsonSerializer.Deserialize<long>("9000000000");
                    double d = JsonSerializer.Deserialize<double>("3.5");
                    bool b = JsonSerializer.Deserialize<bool>("true");
                    string s = JsonSerializer.Deserialize<string>("\"hi\"");
                    string none = JsonSerializer.Deserialize<string>("null");
                    int z = JsonSerializer.Deserialize<int>("null");
                    string nonePerson = JsonSerializer.Deserialize<Person>("null") == null ? "null" : "bad";
                    return $"{n}|{l}|{d}|{b}|{s}|{none == null}|{z}|{nonePerson}";
                }
                public static string Collections()
                {
                    var list = JsonSerializer.Deserialize<List<int>>("[3,4]");
                    var arr = JsonSerializer.Deserialize<string[]>("[\"a\",\"b\"]");
                    var dict = JsonSerializer.Deserialize<Dictionary<string, int>>("{\"x\":1,\"y\":2}");
                    var set = JsonSerializer.Deserialize<HashSet<int>>("[1,2,2,3]");
                    var pts = JsonSerializer.Deserialize<List<Point>>("[{\"X\":1,\"Y\":2},{\"X\":3,\"Y\":4}]");
                    return $"{list.Count}:{list[0] + list[1]}|{string.Join("", arr)}|{dict["x"] + dict["y"]}|{set.Count}|{pts[1].X + pts[0].Y}";
                }
                public static string CamelRead(string json)
                {
                    var opts = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
                    var p = JsonSerializer.Deserialize<Person>(json, opts);
                    return $"{p.Name}|{p.Home.City}|{p.Tags.Count}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const J = require('./csharp.js')['Demo.JsonRead'];
            const json = '{"Name":"Ada","Age":36,"Active":true,"Home":{"City":"Paris","Zip":75001},"Tags":["a","b"],"Scores":{"math":9},"Id":"A1B2C3D4-E5F6-7890-ABCD-EF1234567890","Born":"2024-05-06T07:08:09","Extra":123}';
            assert.strictEqual(J.ReadPerson(json), 'Ada|36|True|Paris:75001|a,b|9|a1b2c3d4-e5f6-7890-abcd-ef1234567890|2024-05-06|True');
            assert.strictEqual(J.Primitives(), '42|9000000000|3.5|True|hi|True|0|null');
            assert.strictEqual(J.Collections(), '2:7|ab|3|3|5');
            const camel = '{"name":"Bob","home":{"city":"Oslo"},"tags":["t1","t2"],"age":20}';
            assert.strictEqual(J.CamelRead(camel), 'Bob|Oslo|2');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "json-deserialize"));
    }

    [Fact]
    public void JsonDocument_and_JsonElement_minimal_api_work()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Text.Json;
            namespace Demo;
            public static class DocOps
            {
                public static string Read(string json)
                {
                    var doc = JsonDocument.Parse(json);
                    var root = doc.RootElement;
                    string name = root.GetProperty("name").GetString();
                    int age = root.GetProperty("age").GetInt32();
                    double score = root.GetProperty("score").GetDouble();
                    long big = root.GetProperty("big").GetInt64();
                    bool ok = root.GetProperty("ok").GetBoolean();
                    string raw = root.GetProperty("obj").GetRawText();
                    int arrSum = 0;
                    foreach (var item in root.GetProperty("items").EnumerateArray()) arrSum += item.GetInt32();
                    var pairs = new List<string>();
                    foreach (JsonProperty prop in root.GetProperty("obj").EnumerateObject()) pairs.Add(prop.Name + "=" + prop.Value.GetInt32());
                    string kindName = root.GetProperty("name").ValueKind == JsonValueKind.String ? "str" : "other";
                    string missing = "none";
                    if (root.TryGetProperty("nope", out var missingEl)) missing = missingEl.GetString();
                    else missing = "absent";
                    string found = "none";
                    if (root.TryGetProperty("name", out var foundEl)) found = foundEl.GetString();
                    int count = root.GetProperty("items").EnumerateArray().Count();
                    doc.Dispose();
                    return $"{name}|{age}|{score}|{big}|{ok}|{raw}|{arrSum}|{string.Join(",", pairs)}|{kindName}|{missing}|{found}|{count}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const rt = require('./runtime/awa2wx-runtime.js');
            const D = require('./csharp.js')['Demo.DocOps'];
            const json = '{"name":"Ada","age":36,"score":9.5,"big":9000000000,"ok":true,"obj":{"x":1,"y":2},"items":[3,4,5]}';
            assert.strictEqual(D.Read(json), 'Ada|36|9.5|9000000000|True|{"x":1,"y":2}|12|x=1,y=2|str|absent|Ada|3');
            const doc = rt.json.parseDocument('{"a":[1,2]}');
            assert.deepStrictEqual(rt.toPlain(doc.RootElement), { a: [1, 2] });
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "json-document"));
    }

    [Fact]
    public void Guid_parse_new_format_equality_and_try_parse_work()
    {
        const string source = """
            using System;
            namespace Demo;
            public class Box { public Guid Id { get; set; } }
            public static class GuidOps
            {
                public static string Formats()
                {
                    var g = Guid.Parse("A1B2C3D4-E5F6-7890-ABCD-EF1234567890");
                    var g2 = Guid.Parse("{a1b2c3d4e5f67890abcdef1234567890}");
                    var g3 = Guid.Parse("(a1b2c3d4-e5f6-7890-abcd-ef1234567890)");
                    var g4 = Guid.Parse("a1b2c3d4e5f67890abcdef1234567890");
                    var empty = Guid.Empty;
                    return $"{g}|{g.ToString("N")}|{g.ToString("B")}|{g.ToString("P")}|{g.ToString("D")}|{g == g2}|{g == g3}|{g == g4}|{g.Equals(g2)}|{g != Guid.Empty}|{empty}";
                }
                public static string TryFormats(string a, string b, string c)
                {
                    string result = "";
                    if (Guid.TryParse(a, out var ga)) result += "|ok:" + ga.ToString("N");
                    else result += "|bad:" + (ga == Guid.Empty);
                    if (Guid.TryParse(b, out Guid gb)) result += "|ok2:" + gb;
                    else result += "|bad2:" + (gb == Guid.Empty);
                    if (Guid.TryParse(c, out var gc)) result += "|ok3";
                    else result += "|bad3:" + (gc == Guid.Empty);
                    return result;
                }
                public static string NewInfo()
                {
                    var g = Guid.NewGuid();
                    return $"{g.ToString("N").Length}|{g.ToString("D").Length}|{g.ToString("B").Length}|{g.ToString("P").Length}|{g != Guid.Empty}|{g.ToString("N") == g.ToString("N").ToLower()}";
                }
                public static string PlainBox()
                {
                    var b = new Box();
                    b.Id = Guid.Parse("{a1b2c3d4-e5f6-7890-abcd-ef1234567890}");
                    return "ok";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const rt = require('./runtime/awa2wx-runtime.js');
            const types = require('./csharp.js');
            const G = types['Demo.GuidOps'];
            assert.strictEqual(
              G.Formats(),
              'a1b2c3d4-e5f6-7890-abcd-ef1234567890|a1b2c3d4e5f67890abcdef1234567890|{a1b2c3d4-e5f6-7890-abcd-ef1234567890}|(a1b2c3d4-e5f6-7890-abcd-ef1234567890)|a1b2c3d4-e5f6-7890-abcd-ef1234567890|True|True|True|True|True|00000000-0000-0000-0000-000000000000'
            );
            assert.strictEqual(
              G.TryFormats('A1B2C3D4E5F67890ABCDEF1234567890', 'not-a-guid', '{a1b2c3d4-e5f6-7890-abcd-ef1234567890}'),
              '|ok:a1b2c3d4e5f67890abcdef1234567890|bad2:True|ok3'
            );
            assert.strictEqual(G.NewInfo(), '32|36|38|38|True|True');
            G.PlainBox();
            const Box = types['Demo.Box'];
            const box = new Box();
            box.Id = 'A1B2C3D4-E5F6-7890-ABCD-EF1234567890';
            assert.strictEqual(rt.toPlain(box).Id, 'A1B2C3D4-E5F6-7890-ABCD-EF1234567890');
            assert.strictEqual(rt.Guid.Parse('A1B2C3D4-E5F6-7890-ABCD-EF1234567890'), 'a1b2c3d4-e5f6-7890-abcd-ef1234567890');
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "guid"));
    }

    [Fact]
    public void HashSet_supports_set_operations_foreach_linq_and_toPlain()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            namespace Demo;
            public class TagBag
            {
                public HashSet<int> Values { get; set; } = new HashSet<int>();
            }
            public static class SetOps
            {
                public static string Run()
                {
                    var s = new HashSet<int> { 3, 1, 2 };
                    bool a1 = s.Add(2);
                    bool a2 = s.Add(4);
                    bool has = s.Contains(3);
                    bool removed = s.Remove(1);
                    bool removed2 = s.Remove(99);
                    int count = s.Count;
                    var other = new HashSet<int>(new List<int> { 2, 4, 5 });
                    s.UnionWith(other);
                    var sorted = s.OrderBy(x => x).ToArray();
                    var backward = s.OrderByDescending(x => x).Take(2).ToArray();
                    var linqSum = s.Where(x => x % 2 == 0).Sum();
                    var inter = new HashSet<int> { 2, 4, 99 };
                    inter.IntersectWith(new[] { 4, 2, 7 });
                    var except = new HashSet<int> { 1, 2, 3 };
                    except.ExceptWith(new[] { 2 });
                    var sub = new HashSet<int> { 1, 2 };
                    var sup = new HashSet<int> { 1, 2, 3 };
                    var empty = new HashSet<int>();
                    empty.Clear();
                    int total = 0;
                    foreach (var v in s) total += v;
                    var list = s.ToList();
                    return $"{a1},{a2}|{has}|{removed},{removed2}|{count}|{string.Join(",", sorted)}|{string.Join(",", backward)}|{linqSum}|{string.Join(",", inter.OrderBy(x => x))}|{string.Join(",", except.OrderBy(x => x))}|{sub.IsSubsetOf(sup)},{sub.IsSupersetOf(sup)},{sup.IsSupersetOf(sub)},{sub.Overlaps(sup)},{sub.Overlaps(new HashSet<int> { 9 })}|{total}|{list.Count}|{empty.Count}";
                }
                public static string BagPlain()
                {
                    var bag = new TagBag();
                    bag.Values.Add(5);
                    bag.Values.Add(2);
                    return "ok";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const rt = require('./runtime/awa2wx-runtime.js');
            const types = require('./csharp.js');
            const S = types['Demo.SetOps'];
            assert.strictEqual(
              S.Run(),
              'False,True|True|True,False|3|2,3,4,5|5,4|6|2,4|1,3|True,False,True,True,False|14|4|0'
            );
            S.BagPlain();
            const TagBag = types['Demo.TagBag'];
            const bag = new TagBag();
            bag.Values.Add(5);
            bag.Values.Add(2);
            assert.deepStrictEqual(rt.toPlain(bag), { Values: [5, 2] });
            const set = new rt.HashSet([1, 2, 3]);
            assert.strictEqual(set.Add(2), false);
            assert.strictEqual(set.Remove(1), true);
            assert.deepStrictEqual(set.ToArray(), [2, 3]);
            assert.deepStrictEqual(rt.toPlain(set), [2, 3]);
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "hashset"));
    }

    [Fact]
    public void Enum_helpers_parse_names_values_and_to_string()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            namespace Demo;
            public enum Color { Red = 1, Green = 2, Blue = 4 }
            public enum Mode { Fast, Slow }
            public static class EnumOps
            {
                public static string Run()
                {
                    Color c = Enum.Parse<Color>("Green");
                    Color c2 = Enum.Parse<Color>("red", true);
                    Color flag = Enum.Parse<Color>("Red, Blue");
                    Color num = Enum.Parse<Color>("4");
                    string names = string.Join(",", Enum.GetNames<Mode>());
                    string values = string.Join(",", Enum.GetValues<Color>().Select(x => (int)x));
                    bool defined = Enum.IsDefined<Color>(Color.Blue);
                    bool notDefined = Enum.IsDefined<Color>((Color)99);
                    bool tp = Enum.TryParse<Color>("blue", true, out var tv);
                    bool tp2 = Enum.TryParse<Color>("nope", out var bad);
                    bool tp3 = Enum.TryParse<Mode>("Slow", out var mode);
                    string caught = "none";
                    try { Enum.Parse<Color>("missing"); }
                    catch (Exception ex) { caught = ex.Message.Length > 0 ? "err" : "x"; }
                    return $"{c}|{c2}|{flag}|{num}|{names}|{values}|{defined},{notDefined}|{tp}:{tv}|{tp2}:{bad == 0}|{tp3}:{mode}|{caught}|{c.ToString()}|{Color.Blue}|{(int)Mode.Slow}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const E = require('./csharp.js')['Demo.EnumOps'];
            assert.strictEqual(
              E.Run(),
              'Green|Red|5|Blue|Fast,Slow|1,2,4|True,False|True:Blue|False:True|True:Slow|err|Green|Blue|1'
            );
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "enum"));
    }

    [Fact]
    public void DateTime_ParseExact_TryParseExact_SpecifyKind_and_conversions_work()
    {
        const string source = """
            using System;
            using System.Globalization;
            namespace Demo;
            public static class DateM2
            {
                public static string Run()
                {
                    var d1 = DateTime.ParseExact("2024-05-06", "yyyy-MM-dd", CultureInfo.InvariantCulture);
                    var d2 = DateTime.ParseExact("2024-05-06 07:08:09", "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                    var d3 = DateTime.ParseExact("20240506", "yyyyMMdd", CultureInfo.InvariantCulture);
                    var t = DateTime.ParseExact("07:08", "HH:mm", CultureInfo.InvariantCulture);
                    var d4 = DateTime.ParseExact("2024-05-06T07:08:09", "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
                    var formats = new[] { "yyyy/MM/dd", "yyyy-MM-dd" };
                    var d5 = DateTime.ParseExact("2024/05/06", formats, CultureInfo.InvariantCulture, DateTimeStyles.None);
                    bool ok = DateTime.TryParseExact("2024-05-06 07:08:09", "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed);
                    bool bad = DateTime.TryParseExact("2024-13-40", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var failed);
                    string err = "none";
                    try { DateTime.ParseExact("2024-05-06", "yyyyMMdd", CultureInfo.InvariantCulture); }
                    catch (Exception ex) { err = ex.Message.IndexOf("Format") >= 0 ? "format" : "other"; }
                    var kind = DateTime.SpecifyKind(d1, DateTimeKind.Utc);
                    var utc = d1.ToUniversalTime();
                    var local = d1.ToLocalTime();
                    return $"{d1:yyyy-MM-dd}|{d2:yyyy-MM-dd HH:mm:ss}|{d3:yyyyMMdd}|{t:HH:mm}|{d4:yyyy-MM-dd HH:mm:ss}|{d5:yyyy/MM/dd}"
                        + $"|{ok}:{parsed:yyyy-MM-dd HH:mm:ss}|{bad}:{failed.Year}|{err}|{kind == d1}|{utc == d1}|{local == d1}|{d1.Kind}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const D = require('./csharp.js')['Demo.DateM2'];
            assert.strictEqual(
              D.Run(),
              '2024-05-06|2024-05-06 07:08:09|20240506|07:08|2024-05-06 07:08:09|2024/05/06|True:2024-05-06 07:08:09|False:1|format|True|True|True|0'
            );
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "datetime-m2"));
    }

    [Fact]
    public void Linq_breadth_covers_SelectMany_GroupBy_ToDictionary_Single_ElementAt_and_sequence_ops()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            namespace Demo;
            public class Order
            {
                public string Customer { get; set; }
                public List<int> Amounts { get; set; } = new List<int>();
            }
            public static class LinqM2
            {
                public static string Run()
                {
                    var orders = new List<Order>
                    {
                        new Order { Customer = "A", Amounts = new List<int> { 1, 2 } },
                        new Order { Customer = "B", Amounts = new List<int> { 3 } },
                        new Order { Customer = "A", Amounts = new List<int> { 4, 5 } }
                    };
                    int[] flat = orders.SelectMany(o => o.Amounts).ToArray();
                    string[] labeled = orders.SelectMany(o => o.Amounts, (o, a) => o.Customer + a).ToArray();
                    var groups = orders.GroupBy(o => o.Customer).ToList();
                    var summary = groups.Select(g => g.Key + ":" + g.Count() + ":" + g.Sum(x => x.Amounts.Sum())).ToArray();
                    var res = orders.GroupBy(o => o.Customer, (key, items) => key + "#" + items.Count()).ToArray();
                    var map = orders.SelectMany(o => o.Amounts.Select(a => new { o.Customer, Amount = a })).ToDictionary(x => x.Customer + x.Amount, x => x.Amount);
                    var dict = new Dictionary<string, int> { ["a"] = 1 };
                    int gv1 = dict.GetValueOrDefault("a");
                    int gv2 = dict.GetValueOrDefault("missing", 9);
                    int gv3 = dict.GetValueOrDefault("missing");
                    int single = new[] { 2, 4, 6 }.Single(x => x == 4);
                    int singleDef = new[] { 2, 4, 6 }.SingleOrDefault(x => x == 9, -1);
                    string singleDef2 = new[] { "a", "b" }.SingleOrDefault(x => x == "z") ?? "null";
                    int multiErr = 0;
                    try { new[] { 1, 1 }.Single(); } catch { multiErr = 1; }
                    int firstDef = new[] { 3, 4 }.FirstOrDefault(x => x > 10, 99);
                    int lastDef = new[] { 3, 4 }.LastOrDefault(x => x > 10, 88);
                    int el = new[] { 10, 20, 30 }.ElementAt(1);
                    int el2 = new[] { 10, 20, 30 }.ElementAtOrDefault(5);
                    string el3 = new[] { "x" }.ElementAtOrDefault(3) ?? "nil";
                    bool contains = new[] { 1, 2, 3 }.Contains(2);
                    int[] rev = new[] { 1, 2, 3 }.Reverse().ToArray();
                    int[] cat = new[] { 1, 2 }.Concat(new[] { 3, 4 }).ToArray();
                    int[] sw = new[] { 1, 2, 3, 1 }.SkipWhile(x => x < 3).ToArray();
                    int[] tw = new[] { 1, 2, 3, 1 }.TakeWhile(x => x < 3).ToArray();
                    int[] defEmpty = new int[0].DefaultIfEmpty(7).ToArray();
                    int[] nonEmpty = new[] { 5 }.DefaultIfEmpty(7).ToArray();
                    string groupsShape = string.Join("|", groups.Select(g => g.Key + "=" + string.Join(",", g.Select(o => o.Amounts.Count))));
                    return $"{string.Join(",", flat)}|{string.Join(",", labeled)}|{string.Join(",", summary)}|{string.Join(",", res)}|{map.Count}:{map["A1"] + map["B3"]}|{gv1},{gv2},{gv3}|{single}|{singleDef}|{singleDef2}|{multiErr}|{firstDef}|{lastDef}|{el}|{el2}|{el3}|{contains}|{string.Join(",", rev)}|{string.Join(",", cat)}|{string.Join(",", sw)}|{string.Join(",", tw)}|{string.Join(",", defEmpty)}|{string.Join(",", nonEmpty)}|{groupsShape}";
                }
            }
            """;
        const string test = """
            const assert = require('assert');
            const L = require('./csharp.js')['Demo.LinqM2'];
            assert.strictEqual(
              L.Run(),
              '1,2,3,4,5|A1,A2,B3,A4,A5|A:2:12,B:1:3|A#2,B#1|5:4|1,9,0|4|-1|null|1|99|88|20|0|nil|True|3,2,1|1,2,3,4|3,1|1,2|7|5|A=2,2|B=1'
            );
            console.log('ok');
            """;
        Assert.Equal("ok", RunNode(source, test, "linq-m2"));
    }

    [Fact]
    public void Same_bcl_m2_logic_runs_in_dotnet_and_compiled_js_with_identical_results()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Globalization;
            using System.Linq;
            using System.Text.Json;
            namespace Shared;
            public enum Level { Low = 1, Mid = 2, High = 4 }
            public class Item
            {
                public string Name { get; set; }
                public int Score { get; set; }
                public List<int> Values { get; set; } = new List<int>();
            }
            public static class M2Logic
            {
                public static string Run()
                {
                    var g1 = Guid.Parse("A1B2C3D4-E5F6-7890-ABCD-EF1234567890");
                    var d = DateTime.ParseExact("2024-05-06 07:08:09", "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                    var json = "{\"Name\":\"alpha\",\"Score\":7,\"Values\":[1,2,3]}";
                    var item = JsonSerializer.Deserialize<Item>(json);
                    var map = new Dictionary<string, object>
                    {
                        ["id"] = g1.ToString("D"),
                        ["kind"] = (int)Enum.Parse<Level>("mid", true),
                        ["name"] = item.Name,
                        ["sum"] = item.Values.Sum()
                    };
                    var serialized = JsonSerializer.Serialize(map);
                    var re = JsonSerializer.Deserialize<Dictionary<string, string>>("{\"k\":\"v\"}");
                    var set = new HashSet<int> { 3, 1, 2 };
                    set.UnionWith(new[] { 2, 4 });
                    var flat = new[] { "ab", "cd" }.SelectMany(s => s.ToCharArray()).ToArray();
                    var grouped = new[] { 1, 2, 3, 4, 5 }.GroupBy(x => x % 2).OrderBy(g => g.Key).Select(g => g.Key + ":" + g.Sum()).ToArray();
                    var single = new[] { 4, 8, 12 }.Single(x => x == 8);
                    var rev = new[] { 1, 2, 3 }.Reverse().ToArray();
                    int def = new int[0].DefaultIfEmpty(9).First();
                    return $"{g1.ToString("N")}|{d:yyyyMMddHHmmss}|{serialized}|{re["k"]}|{string.Join(",", set.OrderBy(x => x))}|{string.Join("", flat)}|{string.Join(",", grouped)}|{single}|{string.Join(",", rev)}|{def}";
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
            "M2ParityTest",
            new[] { tree },
            refs,
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
        using var peStream = new MemoryStream();
        var emit = compilation.Emit(peStream);
        Assert.True(emit.Success, string.Join("; ", emit.Diagnostics.Select(d => d.ToString()).Take(5)));
        peStream.Position = 0;
        System.Reflection.Assembly assembly = System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromStream(peStream);
        Type logicType = assembly.GetType("Shared.M2Logic")!;
        string dotnetResult = (string)logicType.GetMethod("Run")!.Invoke(null, null)!;

        const string test = """
            const logic = require('./csharp.js')['Shared.M2Logic'];
            console.log(logic.Run());
            """;
        string jsResult = RunNode(source, test, "bcl-m2-parity");
        Assert.Equal(dotnetResult, jsResult);
    }

    [Fact]
    public void Reports_clear_errors_for_unsupported_bcl_m2_members()
    {
        var optionsEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System.Text.Json;
            public class A
            {
                public static string M() => JsonSerializer.Serialize(1, new JsonSerializerOptions { WriteIndented = true, MaxDepth = 3 });
            }
            """));
        Assert.Contains("JsonSerializerOptions", optionsEx.Message);
        Assert.Contains("MaxDepth", optionsEx.Message);
        Assert.Contains("line 4", optionsEx.Message);

        var deserializeEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System.Text.Json;
            public class A
            {
                public static string M(string json) => JsonSerializer.Deserialize<System.Text.StringBuilder>(json).ToString();
            }
            """));
        Assert.Contains("JsonSerializer.Deserialize", deserializeEx.Message);
        Assert.Contains("StringBuilder", deserializeEx.Message);
        Assert.Contains("line 4", deserializeEx.Message);

        var serializeEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System.Text.Json;
            public class A
            {
                public static byte[] M() => JsonSerializer.SerializeToUtf8Bytes(1);
            }
            """));
        Assert.Contains("System.Text.Json.JsonSerializer.SerializeToUtf8Bytes", serializeEx.Message);
        Assert.Contains("line 4", serializeEx.Message);

        var elementEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System.Text.Json;
            public class A
            {
                public static System.DateTime M(string json) => JsonDocument.Parse(json).RootElement.GetDateTime();
            }
            """));
        Assert.Contains("System.Text.Json.JsonElement.GetDateTime", elementEx.Message);
        Assert.Contains("line 4", elementEx.Message);

        var guidEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System;
            public class A
            {
                public static byte[] M() => Guid.NewGuid().ToByteArray();
            }
            """));
        Assert.Contains("System.Guid.ToByteArray", guidEx.Message);
        Assert.Contains("line 4", guidEx.Message);

        var enumEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System;
            public class A
            {
                public static string M() => Enum.Parse<DayOfWeek>("Monday").ToString();
            }
            """));
        Assert.Contains("Unsupported enum type", enumEx.Message);
        Assert.Contains("DayOfWeek", enumEx.Message);
        Assert.Contains("line 4", enumEx.Message);

        var linqEx = Assert.Throws<CompileException>(() => CSharpTranspiler.Compile("""
            using System;
            using System.Linq;
            public class A
            {
                public static int M() => new[] { 1, 2 }.Aggregate((a, b) => a + b);
            }
            """));
        Assert.Contains("Enumerable.Aggregate", linqEx.Message);
        Assert.Contains("line 5", linqEx.Message);
    }
}
