using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Awa2Wx.Core;

/// <summary>Creates a minimal, buildable awa2wx starter project.</summary>
public static class Awa2WxScaffold
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    public static string Create(string projectDirectory, string? name = null, bool useCSharp = false)
    {
        string dir = Path.GetFullPath(projectDirectory);
        if (Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any())
        {
            throw new CompileException($"Target directory is not empty: '{dir}'. Choose an empty or new directory.");
        }
        string projectName = string.IsNullOrWhiteSpace(name) ? DeriveName(dir) : name!.Trim();
        if (!Regex.IsMatch(projectName, @"^[A-Za-z0-9][A-Za-z0-9._-]*$"))
        {
            throw new CompileException($"Invalid project name '{projectName}'. Use letters, digits, '.', '_' or '-', starting with a letter or digit.");
        }

        Directory.CreateDirectory(dir);
        Write(Path.Combine(dir, "awa2wx.json"), BuildConfig(projectName, useCSharp));
        Write(Path.Combine(dir, "styles", "theme.css"), ThemeCss);
        Write(Path.Combine(dir, "styles", "hello.wxss"), PageWxss);
        Write(Path.Combine(dir, "README.md"), BuildReadme(projectName, useCSharp));
        if (useCSharp)
        {
            Write(Path.Combine(dir, "pages", "Hello.awaui"), CSharpHelloMarkup);
            Write(Path.Combine(dir, "logic", "HelloPage.cs"), CSharpHelloPage);
        }
        else
        {
            Write(Path.Combine(dir, "pages", "Hello.awaui"), HelloMarkup);
            Write(Path.Combine(dir, "behavior", "hello.page.js"), BehaviorJs);
        }
        return dir;
    }

    private static string DeriveName(string dir)
    {
        string leaf = Path.GetFileName(dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        string cleaned = Regex.Replace(leaf.ToLowerInvariant(), @"[^a-z0-9._-]+", "-").Trim('-', '.');
        if (cleaned.Length == 0) cleaned = "my-mini";
        if (!char.IsLetterOrDigit(cleaned[0])) cleaned = "app-" + cleaned;
        return cleaned;
    }

    private static string BuildConfig(string name, bool useCSharp)
    {
        string n = System.Text.Json.JsonSerializer.Serialize(name);
        string csharpBlock = useCSharp
            ? "  \"csharp\": {\n    \"sources\": [\"logic/HelloPage.cs\"]\n  },\n"
            : string.Empty;
        string pageBinding = useCSharp
            ? "      \"component\": \"HelloMini.HelloPage\"\n"
            : "      \"behavior\": \"behavior/hello.page.js\"\n";
        return "{\n" +
            "  \"name\": " + n + ",\n" +
            "  \"appId\": \"touristappid\",\n" +
            "  \"preview\": true,\n" +
            "  \"window\": {\n" +
            "    \"navigationBarTitleText\": " + n + ",\n" +
            "    \"navigationBarBackgroundColor\": \"#f7f4ee\",\n" +
            "    \"navigationBarTextStyle\": \"black\",\n" +
            "    \"backgroundColor\": \"#f7f4ee\",\n" +
            "    \"backgroundTextStyle\": \"light\"\n" +
            "  },\n" +
            csharpBlock +
            "  \"pages\": [\n" +
            "    {\n" +
            "      \"name\": \"hello\",\n" +
            "      \"title\": \"Hello awa2wx\",\n" +
            "      \"markup\": \"pages/Hello.awaui\",\n" +
            "      \"styleSheet\": \"styles/theme.css\",\n" +
            "      \"pageWxss\": \"styles/hello.wxss\",\n" +
            pageBinding +
            "    }\n" +
            "  ]\n" +
            "}\n";
    }

    private static string BuildReadme(string name, bool useCSharp)
    {
        string mode = useCSharp
            ? "- 页面逻辑：`logic/HelloPage.cs`（C# → JS，页面行为由 awa2wx 自动生成）\n"
            : "- 页面行为：`behavior/hello.page.js`（JS 模式）\n";
        string files = useCSharp
            ? "- 页面源文件：`pages/Hello.awaui`\n- C# 页面组件：`logic/HelloPage.cs`\n"
            : "- 页面源文件：`pages/Hello.awaui`\n- 页面行为：`behavior/hello.page.js`\n";
        return "# " + name + "\n\n" +
            "由 `awa2wx init" + (useCSharp ? " --csharp" : string.Empty) + "` 生成的最小可运行项目。\n\n" +
            "```powershell\n" +
            "awa2wx build . --out dist\n" +
            "awa2wx serve dist --port 5173   # 浏览器打开 http://127.0.0.1:5173/\n" +
            "```\n\n" +
            files +
            "- 样式与设计 Token：`styles/theme.css`、`styles/hello.wxss`\n" +
            mode +
            "- 小程序工程输出：`dist/miniprogram/`（导入微信开发者工具，换成自己的测试 AppID）\n";
    }

    private static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content, Utf8NoBom);
    }

    private const string HelloMarkup = """
        @* awa2wx starter: edit this .awaui file, or add pages in awa2wx.json. *@
        <div class="@(dark ? 'root dark' : 'root')">
            <div class="hello">
                <text class="eyebrow">awa2wx starter</text>
                <div class="title">@(dark ? '你好，暗色模式' : '你好，小程序')</div>
                <text class="desc">点击了 @count 次 · 这个页面由 pages/Hello.awaui 编译为 WXML / WXSS / JS。</text>
                <div class="actions">
                    <div class="btn btn-primary" @onclick="Add">点我 +1</div>
                    <div class="btn" @onclick="ToggleTheme">切换主题</div>
                </div>
                @if (count >= 3)
                {
                    <div class="note">已经点了 @count 次：状态通过 Page.setData 更新，WXML 用 wx:if 条件渲染。</div>
                }
            </div>
        </div>
        """;

    private const string ThemeCss = """
        /* Custom-property-only rules become global design tokens in app.wxss. */
        :root {
          --paper: #f7f4ee;
          --card: #fffdf9;
          --ink: #1b1a17;
          --muted: #7a7468;
          --line: #e4ddd0;
          --amber: #d97706;
          --amber-soft: #f6e7d2;
          --amber-ink: #7c3a06;
        }

        .root.dark {
          --paper: #141413;
          --card: #1d1d1b;
          --ink: #f0eadf;
          --muted: #9b9486;
          --line: #2e2d29;
          --amber: #f0a24a;
          --amber-soft: #3a2a14;
          --amber-ink: #f5c98d;
        }

        .root {
          min-height: 100vh;
          background: var(--paper);
          color: var(--ink);
          font-family: "PingFang SC", "Microsoft YaHei", system-ui, sans-serif;
        }

        .title {
          margin-top: 8px;
          font-size: 28px;
          font-weight: 700;
          line-height: 1.25;
          letter-spacing: -0.02em;
          color: var(--ink);
        }

        .desc {
          display: block;
          margin-top: 10px;
          font-size: 14px;
          line-height: 1.7;
          color: var(--muted);
        }

        .actions {
          display: flex;
          gap: 10px;
          margin-top: 22px;
        }

        .btn {
          display: inline-flex;
          align-items: center;
          justify-content: center;
          height: 40px;
          padding: 0 16px;
          border-radius: 12px;
          border: 1px solid var(--line);
          background: var(--card);
          color: var(--ink);
          font-size: 14px;
          font-weight: 600;
        }

        .btn-primary {
          border-color: transparent;
          background: var(--amber);
          color: #1f1304;
        }

        .note {
          margin-top: 18px;
          padding: 12px 14px;
          border-radius: 12px;
          background: var(--amber-soft);
          color: var(--amber-ink);
          font-size: 13px;
          line-height: 1.6;
        }
        """;

    private const string PageWxss = """
        .hello {
          max-width: 560px;
          margin: 0 auto;
          padding: 56px 22px 40px;
        }

        .eyebrow {
          font-size: 11px;
          font-weight: 700;
          letter-spacing: 0.12em;
          text-transform: uppercase;
          color: var(--amber-ink);
        }
        """;

    private const string BehaviorJs = """
        Page({
          data: {
            dark: false,
            count: 0
          },

          Add: function () {
            this.setData({ count: this.data.count + 1 });
          },

          ToggleTheme: function () {
            this.setData({ dark: !this.data.dark });
          }
        });
        """;

    private const string CSharpHelloPage = """
        using System;

        namespace HelloMini;

        public class HelloPage
        {
            public int Count { get; private set; }
            public bool Dark { get; private set; }

            public string DarkClass => Dark ? "root dark" : "root";
            public string Headline => Dark ? "你好，暗色模式" : "你好，小程序（C# → JS）";
            public string Hint => $"点击了 {Count} 次 · 页面逻辑由 HelloPage.cs 编译为 JS";
            public bool ShowNote => Count >= 3;
            public string Note => ShowNote ? $"已经点了 {Count} 次：状态通过 Page.setData 更新。" : string.Empty;

            public void Add()
            {
                Count++;
            }

            public void ToggleTheme()
            {
                Dark = !Dark;
            }
        }
        """;

    private const string CSharpHelloMarkup = """
        @* awa2wx starter (C# mode): this page binds to HelloMini.HelloPage. *@
        <div class="@DarkClass">
            <div class="hello">
                <text class="eyebrow">awa2wx starter · C#</text>
                <div class="title">@Headline</div>
                <text class="desc">@Hint</text>
                <div class="actions">
                    <div class="btn btn-primary" @onclick="Add">点我 +1</div>
                    <div class="btn" @onclick="ToggleTheme">切换主题</div>
                </div>
                @if (ShowNote)
                {
                    <div class="note">@Note</div>
                }
            </div>
        </div>
        """;
}
