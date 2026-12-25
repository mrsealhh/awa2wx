using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Awa2Wx.Core.Import;

/// <summary>
/// Best-effort importer: turns an existing AwAUI project directory into an awa2wx project skeleton
/// and writes an honest gap report (<c>IMPORT_REPORT.md</c> + <c>import-manifest.json</c>).
/// </summary>
public static class ProjectImporter
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);
    private const int MaxDepth = 10;
    private const int MaxRelevantFiles = 10000;
    private const long MaxCSharpBytes = 512 * 1024;
    private const long MaxStyleBytes = 2 * 1024 * 1024;
    private const int MaxCSharpLines = 20000;

    private static readonly HashSet<string> ExcludedDirNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", "bin", "obj", "node_modules", "artifacts", "dist", "tests", "test",
        ".vs", ".idea", "packages", "coverage", ".next", ".cache",
    };

    private static readonly HashSet<string> ExcludedCSharpNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "App.cs", "Program.cs", "MainPage.cs", "Startup.cs", "UpdateHost.cs",
        "AssemblyInfo.cs", "GlobalUsings.cs",
    };

    private static readonly HashSet<string> ExcludedCSharpDirSegments = new(StringComparer.OrdinalIgnoreCase)
    {
        "Updates", "Update", "Platform", "Platforms", "Hosting", "Migrations",
    };

    private static readonly HashSet<string> BuiltinMarkupTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "div", "span", "text", "input", "scroll-view", "image", "button", "appicon",
        "svg", "path", "circle", "rect", "line", "polyline", "polygon", "g", "defs", "clippath",
        "canvas", "textarea", "form", "label", "picker", "swiper", "swiper-item", "view", "block",
        "template", "slot", "icon", "progress", "checkbox", "radio", "switch", "slider",
        "navigator", "rich-text", "video", "audio", "camera", "map", "web-view", "iframe",
    };

    private static readonly Regex PageNameUnsafe = new(@"[^a-z0-9]+", RegexOptions.Compiled);
    private static readonly Regex FileNameUnsafe = new(@"[^A-Za-z0-9._-]+", RegexOptions.Compiled);
    private static readonly Regex TagRegex = new(@"<([A-Za-z][A-Za-z0-9-]*)\b", RegexOptions.Compiled);
    private static readonly Regex EventLambdaRegex = new(@"@on[A-Za-z]+\s*=\s*""[^""]*=>", RegexOptions.Compiled);
    private static readonly Regex TemplateExprRegex = new(@"@\(([^()]*(?:\([^()]*\)[^()]*)*)\)", RegexOptions.Compiled);
    private static readonly Regex TemplateCSharpRegex = new(@"=>|\.ToString\s*\(|\bInvariant\b|\bstring\.|\bStore\.|\bPlatform\.|IsNullOrEmpty|\bMath\.|\?\.", RegexOptions.Compiled);
    private static readonly Regex TemplateHelperRegex = new(@"@[A-Za-z_][A-Za-z0-9_]*\s*\(", RegexOptions.Compiled);
    private static readonly Regex NamespaceRegex = new(@"^\s*namespace\s+([A-Za-z_][A-Za-z0-9_.]*)\s*[;{]", RegexOptions.Multiline | RegexOptions.Compiled);
    private static readonly Regex ClassRegex = new(@"\bclass\s+([A-Za-z_][A-Za-z0-9_]*)", RegexOptions.Compiled);
    private static readonly Regex ApplicationBaseRegex = new(@":\s*Application\b", RegexOptions.Compiled);
    private static readonly Regex NativeInteropRegex = new(@"\bDllImport\s*\(|\bProcess\.Start\s*\(|\bMarshal\.", RegexOptions.Compiled);

    public static ImportResult Import(string sourceDirectory, string targetDirectory, string? name = null, bool force = false)
    {
        if (string.IsNullOrWhiteSpace(sourceDirectory))
            throw new CompileException("Import requires a source directory.");
        if (string.IsNullOrWhiteSpace(targetDirectory))
            throw new CompileException("Import requires a target directory (--out <targetDir>).");

        string sourceDir = Path.GetFullPath(sourceDirectory);
        string targetDir = Path.GetFullPath(targetDirectory);
        if (!Directory.Exists(sourceDir))
            throw new CompileException($"Source directory not found: '{sourceDir}'.");
        if (string.Equals(sourceDir, targetDir, StringComparison.OrdinalIgnoreCase))
            throw new CompileException("Target directory must differ from the source directory.");

        string projectName = ResolveProjectName(name, targetDir);
        if (Directory.Exists(targetDir) && Directory.EnumerateFileSystemEntries(targetDir).Any())
        {
            if (!force)
            {
                throw new CompileException($"Target directory is not empty: '{targetDir}'. Choose an empty/new directory or pass --force to overwrite generated files.");
            }
            CleanGeneratedEntries(targetDir);
        }

        // 1. Bounded deterministic scan (before creating target, in case target lives inside source).
        ScanResult scan = Scan(sourceDir);
        string uiRoot = DetermineUiRoot(sourceDir, scan.AwauiFiles);
        string uiRootRel = RelativePathOrDot(sourceDir, uiRoot);

        Directory.CreateDirectory(targetDir);
        var emitted = new List<ImportedFile>();
        var skipped = new List<SkippedFile>(scan.SkippedFiles);

        // 2. Copy markup: pages, components, directive/import files.
        var pages = new List<ImportedPage>();
        var components = new List<ImportedComponent>();
        var markupTexts = new Dictionary<string, string>(StringComparer.Ordinal);
        var usedPageNames = new HashSet<string>(StringComparer.Ordinal);
        var usedPageFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int pageFileCount = 0;
        int componentFileCount = 0;

        foreach (string rel in scan.AwauiFiles)
        {
            string full = SourceFull(sourceDir, rel);
            if (!IsUnderRoot(full, uiRoot))
            {
                skipped.Add(new SkippedFile { Path = rel, Reason = $"outside AwAUI UI project root '{uiRootRel}'" });
                continue;
            }
            string text = ReadTextSafe(full) ?? string.Empty;
            string baseName = Path.GetFileNameWithoutExtension(full);
            string relToUi = RelativePathOrDot(uiRoot, full);
            bool underComponents = HasPathSegment(relToUi, "Components");
            bool isDirective = baseName.StartsWith("_", StringComparison.Ordinal) || IsDirectiveOnly(text);

            if (underComponents || isDirective)
            {
                string targetRel = UniqueTargetPath("components", baseName + ".awaui", usedPageFiles);
                string targetFull = Path.Combine(targetDir, targetRel.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(targetFull)!);
                File.Copy(full, targetFull, overwrite: true);
                string kind = isDirective ? "directive" : "component";
                components.Add(new ImportedComponent { SourcePath = rel, TargetPath = targetRel, Kind = kind });
                emitted.Add(new ImportedFile { RelativePath = targetRel, SourcePath = rel, Role = isDirective ? "directive/imports .awaui" : "custom component .awaui", Bytes = new FileInfo(full).Length });
                skipped.Add(new SkippedFile
                {
                    Path = rel,
                    Reason = isDirective
                        ? "directive/imports .awaui (@using/@namespace only), not a page"
                        : "custom component .awaui is not supported by awa2wx (kept under components/)",
                });
                componentFileCount++;
                markupTexts[rel] = text;
                continue;
            }

            pageFileCount++;
            string sourceFileName = FileNameUnsafe.Replace(Path.GetFileName(full), "-");
            if (string.IsNullOrWhiteSpace(sourceFileName)) sourceFileName = "page.awaui";
            string pageName = DerivePageName(baseName, usedPageNames);
            string targetFile = UniqueTargetPath("pages", sourceFileName, usedPageFiles);
            string pageFull = Path.Combine(targetDir, targetFile.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(pageFull)!);
            File.Copy(full, pageFull, overwrite: true);
            markupTexts[rel] = text;
            emitted.Add(new ImportedFile { RelativePath = targetFile, SourcePath = rel, Role = "page markup", Bytes = new FileInfo(full).Length });

            (bool ok, string? error) = PreflightMarkup(text);
            pages.Add(new ImportedPage
            {
                Name = pageName,
                Title = baseName,
                SourcePath = rel,
                MarkupPath = targetFile,
                PreflightOk = ok,
                PreflightError = error,
                Active = false,
            });
        }

        // 3. Styles: prefer app-level stylesheet, keep page wxss mappings.
        var styles = new List<ImportedFile>();
        string? styleSheet = null;
        string? styleSheetSource = null;
        var styleCandidates = new List<(string Rel, string Full, bool IsApp)>();
        foreach (string rel in scan.StyleFiles)
        {
            string full = SourceFull(sourceDir, rel);
            if (!IsUnderRoot(full, uiRoot))
            {
                skipped.Add(new SkippedFile { Path = rel, Reason = $"outside AwAUI UI project root '{uiRootRel}'" });
                continue;
            }
            long size = new FileInfo(full).Length;
            if (size > MaxStyleBytes)
            {
                skipped.Add(new SkippedFile { Path = rel, Reason = $"stylesheet too large ({size} B > {MaxStyleBytes} B)" });
                continue;
            }
            string fileName = Path.GetFileName(full);
            bool isApp = Regex.IsMatch(fileName, @"^app\.(css|wxss)$", RegexOptions.IgnoreCase);
            styleCandidates.Add((rel, full, isApp));
        }
        styleCandidates = styleCandidates
            .OrderBy(c => c.IsApp ? 0 : 1)
            .ThenBy(c => c.Rel, StringComparer.Ordinal)
            .ToList();
        var usedStyleNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var copiedStyles = new List<(string Rel, string TargetRel, string FileName)>();
        foreach (var c in styleCandidates)
        {
            string fileName = FileNameUnsafe.Replace(Path.GetFileName(c.Full), "-");
            string uniqueName = MakeUniqueName(fileName, usedStyleNames);
            string targetRel = "styles/" + uniqueName;
            string targetFull = Path.Combine(targetDir, "styles", uniqueName);
            Directory.CreateDirectory(Path.GetDirectoryName(targetFull)!);
            File.Copy(c.Full, targetFull, overwrite: true);
            long bytes = new FileInfo(c.Full).Length;
            styles.Add(new ImportedFile { RelativePath = targetRel, SourcePath = c.Rel, Role = c.IsApp ? "app-level stylesheet (styleSheet)" : "stylesheet", Bytes = bytes });
            copiedStyles.Add((c.Rel, targetRel, uniqueName));
            if (styleSheet == null)
            {
                styleSheet = targetRel;
                styleSheetSource = c.Rel;
            }
            emitted.Add(new ImportedFile { RelativePath = targetRel, SourcePath = c.Rel, Role = styleSheet == targetRel ? "styleSheet (CSS/WXSS)" : "stylesheet", Bytes = bytes });
        }

        // 4. C# sources: keep AwAUI UI project logic, skip platform/update/shell/generated.
        var detectedClasses = new List<DetectedClass>();
        var logicFiles = new List<ImportedFile>();
        var logicTexts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string rel in scan.CSharpFiles)
        {
            string full = SourceFull(sourceDir, rel);
            if (!IsUnderRoot(full, uiRoot))
            {
                skipped.Add(new SkippedFile { Path = rel, Reason = $"outside AwAUI UI project root '{uiRootRel}'" });
                continue;
            }
            string relToUi = RelativePathOrDot(uiRoot, full);
            string fileName = Path.GetFileName(full);
            if (ExcludedCSharpNames.Contains(fileName))
            {
                skipped.Add(new SkippedFile { Path = rel, Reason = "platform/update/UI-shell entry file (excluded by name)" });
                continue;
            }
            if (Regex.IsMatch(fileName, @"^I?Update.*\.cs$", RegexOptions.IgnoreCase))
            {
                skipped.Add(new SkippedFile { Path = rel, Reason = "update infrastructure file (excluded by name)" });
                continue;
            }
            if (relToUi.Split('/').Any(seg => ExcludedCSharpDirSegments.Contains(seg)))
            {
                string hit = relToUi.Split('/').First(seg => ExcludedCSharpDirSegments.Contains(seg));
                skipped.Add(new SkippedFile { Path = rel, Reason = $"platform/update directory '{hit}/' (excluded)" });
                continue;
            }
            long size = new FileInfo(full).Length;
            if (size > MaxCSharpBytes)
            {
                skipped.Add(new SkippedFile { Path = rel, Reason = $"C# file too large ({size} B > {MaxCSharpBytes} B), likely generated/unrelated" });
                continue;
            }
            string text = ReadTextSafe(full) ?? string.Empty;
            if (text.Contains("<auto-generated", StringComparison.OrdinalIgnoreCase) || text.Contains("AUTO-GENERATED by awa2wx", StringComparison.OrdinalIgnoreCase))
            {
                skipped.Add(new SkippedFile { Path = rel, Reason = "generated C# file (<auto-generated> marker)" });
                continue;
            }
            int lineCount = CountLines(text);
            if (lineCount > MaxCSharpLines)
            {
                skipped.Add(new SkippedFile { Path = rel, Reason = $"C# file too long ({lineCount} lines > {MaxCSharpLines})" });
                continue;
            }
            if (ApplicationBaseRegex.IsMatch(text) || NativeInteropRegex.IsMatch(text))
            {
                skipped.Add(new SkippedFile { Path = rel, Reason = "platform entry / native interop C# (Application base, DllImport, Process.Start)" });
                continue;
            }
            string targetRel = "logic/" + relToUi;
            string targetFull = Path.Combine(targetDir, targetRel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(targetFull)!);
            File.Copy(full, targetFull, overwrite: true);
            logicFiles.Add(new ImportedFile { RelativePath = targetRel, SourcePath = rel, Role = "C# source", Bytes = size });
            logicTexts[rel] = text;
            emitted.Add(new ImportedFile { RelativePath = targetRel, SourcePath = rel, Role = "logic (C#)", Bytes = size });
            detectedClasses.AddRange(DetectClasses(text, rel));
        }

        // 5. Bind components or create placeholder behaviors; activate only pages passing preflight.
        string? singleNonAppWxss = copiedStyles.Count(s => !Regex.IsMatch(s.FileName, @"^app\.(css|wxss)$", RegexOptions.IgnoreCase)) == 1
            ? copiedStyles.First(s => !Regex.IsMatch(s.FileName, @"^app\.(css|wxss)$", RegexOptions.IgnoreCase)).TargetRel
            : null;
        var finalPages = new List<ImportedPage>();
        foreach (ImportedPage page in pages)
        {
            string baseName = Path.GetFileNameWithoutExtension(SourceFull(sourceDir, page.SourcePath));
            string? component = FindComponentClass(detectedClasses, baseName);
            // Pages with @code blocks compile as C# components when they declare @namespace (awa2wx v0.6+).
            if (component == null && page.PreflightOk)
            {
                string targetMarkup = Path.Combine(targetDir, page.MarkupPath.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(targetMarkup))
                {
                    AwauiDocument doc = AwauiParser.ParseDocument(File.ReadAllText(targetMarkup, Encoding.UTF8));
                    if (doc.CodeBlocks.Count > 0 && !string.IsNullOrWhiteSpace(doc.Namespace))
                    {
                        component = doc.Namespace!.Trim() + "." + baseName;
                    }
                }
            }
            string? behavior = null;
            bool placeholderBehavior = false;
            if (component == null)
            {
                behavior = "behavior/" + page.Name + ".page.js";
                string behaviorFull = Path.Combine(targetDir, behavior.Replace('/', Path.DirectorySeparatorChar));
                Write(behaviorFull, PlaceholderBehavior(page.Name, baseName));
                placeholderBehavior = true;
                emitted.Add(new ImportedFile { RelativePath = behavior, SourcePath = string.Empty, Role = "placeholder JS behavior", Bytes = new FileInfo(behaviorFull).Length });
            }
            string? pageWxss = FindPageWxss(copiedStyles, baseName, singleNonAppWxss);
            finalPages.Add(new ImportedPage
            {
                Name = page.Name,
                Title = page.Title,
                SourcePath = page.SourcePath,
                MarkupPath = page.MarkupPath,
                Active = page.PreflightOk,
                PreflightOk = page.PreflightOk,
                PreflightError = page.PreflightError,
                ComponentClass = component,
                BehaviorPath = behavior,
                PlaceholderBehavior = placeholderBehavior,
                PageWxss = pageWxss,
            });
        }

        // Ensure at least one page exists so the skeleton build can run.
        bool placeholderPageEmitted = false;
        if (!finalPages.Any(p => p.Active))
        {
            placeholderPageEmitted = true;
            const string placeholderName = "import-pending";
            string markupRel = "pages/ImportPending.awaui";
            Write(Path.Combine(targetDir, "pages", "ImportPending.awaui"), PlaceholderMarkup);
            string behaviorRel = "behavior/import-pending.page.js";
            Write(Path.Combine(targetDir, "behavior", "import-pending.page.js"), PlaceholderBehavior("import-pending", "ImportPending"));
            emitted.Add(new ImportedFile { RelativePath = markupRel, SourcePath = string.Empty, Role = "placeholder page markup", Bytes = new FileInfo(Path.Combine(targetDir, "pages", "ImportPending.awaui")).Length });
            emitted.Add(new ImportedFile { RelativePath = behaviorRel, SourcePath = string.Empty, Role = "placeholder JS behavior", Bytes = new FileInfo(Path.Combine(targetDir, "behavior", "import-pending.page.js")).Length });
            if (!finalPages.Any(p => p.Name == placeholderName))
            {
                finalPages.Add(new ImportedPage
                {
                    Name = placeholderName,
                    Title = "Import pending",
                    SourcePath = string.Empty,
                    MarkupPath = markupRel,
                    Active = true,
                    PreflightOk = true,
                    BehaviorPath = behaviorRel,
                    PlaceholderBehavior = true,
                });
            }
        }

        // 6. Generate awa2wx.json using the same conventions as Scaffolding.cs.
        List<ImportedPage> activePages = finalPages.Where(p => p.Active).ToList();
        List<string> directiveFiles = components.Where(c => c.Kind == "directive").Select(c => c.TargetPath).ToList();
        Write(Path.Combine(targetDir, "awa2wx.json"),
            BuildConfig(projectName, activePages, logicFiles, styleSheet, directiveFiles));
        emitted.Add(new ImportedFile { RelativePath = "awa2wx.json", SourcePath = string.Empty, Role = "project config", Bytes = new FileInfo(Path.Combine(targetDir, "awa2wx.json")).Length });

        // 7. Feature detection from imported markup/logic/styles.
        ImportFeatureCounts features = DetectFeatures(sourceDir, markupTexts, logicTexts, pageFileCount, componentFileCount, styleSheetSource);

        // 8. Build attempt in an isolated temp dir so target stays clean.
        bool buildAttempted = true;
        bool buildSucceeded = false;
        string? buildError = null;
        var builtPages = new List<string>();
        long builtBytes = 0;
        string tempOut = Path.Combine(Path.GetTempPath(), "awa2wx-import-build-" + Guid.NewGuid().ToString("N"));
        try
        {
            BuildResult build = Awa2WxCompiler.Build(targetDir, tempOut, previewOverride: false);
            buildSucceeded = true;
            builtPages.AddRange(build.Pages.Select(p => p.Name));
            builtBytes = build.MiniProgramBytes;
        }
        catch (CompileException ex)
        {
            buildError = ex.Message;
        }
        catch (Exception ex)
        {
            buildError = ex.Message;
        }
        finally
        {
            TryDeleteDirectory(tempOut);
        }
        List<ImportBlocker> blockers = BuildBlockers(features, finalPages, placeholderPageEmitted, buildError, buildSucceeded);

        var result = new ImportResult
        {
            SourceDirectory = sourceDir,
            TargetDirectory = targetDir,
            ProjectName = projectName,
            UiProjectRoot = uiRoot,
            ReportPath = Path.Combine(targetDir, "IMPORT_REPORT.md"),
            ManifestPath = Path.Combine(targetDir, "import-manifest.json"),
            ExistingConfigPath = scan.ExistingConfig,
            FilesScanned = scan.RelevantFileCount,
            OtherFilesIgnored = scan.OtherFileCount,
            CopiedFileCount = emitted.Count,
            SkippedDirectories = scan.SkippedDirectories,
            SkippedFiles = skipped.OrderBy(s => s.Path, StringComparer.Ordinal).ToList(),
            EmittedFiles = emitted.OrderBy(e => e.RelativePath, StringComparer.Ordinal).ToList(),
            Pages = finalPages,
            Components = components,
            LogicFiles = logicFiles,
            Styles = new ImportedStyles { StyleSheet = styleSheet, StyleSheetSource = styleSheetSource, Files = styles },
            Features = features,
            Blockers = blockers,
            PlaceholderPageEmitted = placeholderPageEmitted,
            BuildAttempted = buildAttempted,
            BuildSucceeded = buildSucceeded,
            BuildError = buildError,
            BuiltPageNames = builtPages,
            BuiltMiniProgramBytes = builtBytes,
        };

        Write(result.ReportPath, ImportReportWriter.BuildMarkdown(result));
        ImportReportWriter.WriteManifest(result.ManifestPath, result);
        return result;
    }

    private sealed class ScanResult
    {
        public List<string> AwauiFiles { get; } = new();
        public List<string> StyleFiles { get; } = new();
        public List<string> CSharpFiles { get; } = new();
        public List<SkippedFile> SkippedFiles { get; } = new();
        public List<string> SkippedDirectories { get; } = new();
        public string? ExistingConfig { get; set; }
        public int RelevantFileCount { get; set; }
        public int OtherFileCount { get; set; }
    }

    private static ScanResult Scan(string sourceDir)
    {
        var result = new ScanResult();
        var relevant = new List<string>();
        WalkDirs(sourceDir, sourceDir, 0, result, relevant);
        relevant.Sort(StringComparer.Ordinal);
        result.RelevantFileCount = relevant.Count;
        foreach (string rel in relevant)
        {
            string lower = rel.ToLowerInvariant();
            if (lower.EndsWith(".awaui", StringComparison.Ordinal)) result.AwauiFiles.Add(rel);
            else if (lower.EndsWith(".css", StringComparison.Ordinal) || lower.EndsWith(".wxss", StringComparison.Ordinal)) result.StyleFiles.Add(rel);
            else if (lower.EndsWith(".cs", StringComparison.Ordinal)) result.CSharpFiles.Add(rel);
            else if (string.Equals(Path.GetFileName(rel), "awa2wx.json", StringComparison.OrdinalIgnoreCase) && result.ExistingConfig == null) result.ExistingConfig = rel;
        }
        result.AwauiFiles.Sort(StringComparer.Ordinal);
        result.StyleFiles.Sort(StringComparer.Ordinal);
        result.CSharpFiles.Sort(StringComparer.Ordinal);
        return result;
    }

    private static void WalkDirs(string sourceDir, string dir, int depth, ScanResult result, List<string> relevant)
    {
        if (depth > MaxDepth)
        {
            result.SkippedDirectories.Add(RelativePathOrDot(sourceDir, dir) + " (max depth)");
            return;
        }
        string[] subDirs;
        string[] files;
        try
        {
            subDirs = Directory.GetDirectories(dir);
            files = Directory.GetFiles(dir);
        }
        catch (Exception)
        {
            result.SkippedDirectories.Add(RelativePathOrDot(sourceDir, dir) + " (unreadable)");
            return;
        }
        Array.Sort(subDirs, StringComparer.Ordinal);
        Array.Sort(files, StringComparer.Ordinal);
        foreach (string f in files)
        {
            if (relevant.Count >= MaxRelevantFiles)
            {
                result.OtherFileCount++;
                continue;
            }
            string name = Path.GetFileName(f);
            string lower = name.ToLowerInvariant();
            bool isRelevant = lower.EndsWith(".awaui") || lower.EndsWith(".css") || lower.EndsWith(".wxss") || lower.EndsWith(".cs")
                || string.Equals(name, "awa2wx.json", StringComparison.OrdinalIgnoreCase);
            if (isRelevant) relevant.Add(RelativePathOrDot(sourceDir, f));
            else result.OtherFileCount++;
        }
        foreach (string sub in subDirs)
        {
            string name = Path.GetFileName(sub);
            if (ExcludedDirNames.Contains(name))
            {
                result.SkippedDirectories.Add(RelativePathOrDot(sourceDir, sub));
                continue;
            }
            WalkDirs(sourceDir, sub, depth + 1, result, relevant);
        }
    }

    private static string DetermineUiRoot(string sourceDir, List<string> awauiFiles)
    {
        if (awauiFiles.Count == 0) return sourceDir;
        var weights = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (string rel in awauiFiles)
        {
            string full = SourceFull(sourceDir, rel);
            string dir = Path.GetDirectoryName(full) ?? sourceDir;
            string root = FindProjectRoot(sourceDir, dir);
            long size = 0;
            try { size = new FileInfo(full).Length; } catch { /* ignore */ }
            weights[root] = weights.TryGetValue(root, out long existing) ? existing + size : size;
        }
        return weights.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal).First().Key;
    }

    private static string FindProjectRoot(string sourceDir, string startDir)
    {
        string current = startDir;
        while (true)
        {
            try
            {
                if (Directory.EnumerateFiles(current, "*.csproj").Any()) return current;
            }
            catch { /* ignore */ }
            if (string.Equals(current, sourceDir, StringComparison.OrdinalIgnoreCase)) return sourceDir;
            string? parent = Path.GetDirectoryName(current);
            if (parent == null || parent.Length < sourceDir.Length) return sourceDir;
            current = parent;
        }
    }

    private static string SourceFull(string sourceDir, string rel) => Path.GetFullPath(Path.Combine(sourceDir, rel.Replace('/', Path.DirectorySeparatorChar)));

    private static bool IsUnderRoot(string fullPath, string root)
    {
        string normalizedRoot = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return fullPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);
    }

    private static string RelativePathOrDot(string root, string full)
    {
        string rel = Path.GetRelativePath(root, full).Replace('\\', '/');
        return rel == "." ? string.Empty : rel;
    }

    private static bool HasPathSegment(string relPath, string segment)
    {
        return relPath.Split('/').Any(s => s.Equals(segment, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsDirectiveOnly(string text)
    {
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("@using ", StringComparison.Ordinal) || line.StartsWith("@namespace ", StringComparison.Ordinal)) continue;
            if (line.StartsWith("@*", StringComparison.Ordinal)) continue;
            return false;
        }
        return true;
    }

    private static string ResolveProjectName(string? name, string targetDir)
    {
        string raw = string.IsNullOrWhiteSpace(name) ? Path.GetFileName(targetDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) : name!.Trim();
        string cleaned = Regex.Replace(raw.ToLowerInvariant(), @"[^a-z0-9._-]+", "-").Trim('-', '.');
        if (cleaned.Length == 0) cleaned = "my-mini";
        if (!char.IsLetterOrDigit(cleaned[0])) cleaned = "app-" + cleaned;
        if (!Regex.IsMatch(cleaned, @"^[A-Za-z0-9][A-Za-z0-9._-]*$"))
            throw new CompileException($"Invalid project name '{raw}'. Use letters, digits, '.', '_' or '-', starting with a letter or digit.");
        return cleaned;
    }

    private static void CleanGeneratedEntries(string targetDir)
    {
        foreach (string dirName in new[] { "pages", "logic", "styles", "behavior", "components" })
        {
            string dir = Path.Combine(targetDir, dirName);
            if (Directory.Exists(dir)) TryDeleteDirectory(dir);
        }
        foreach (string fileName in new[] { "awa2wx.json", "IMPORT_REPORT.md", "import-manifest.json", "README.md" })
        {
            string file = Path.Combine(targetDir, fileName);
            if (File.Exists(file)) File.Delete(file);
        }
    }

    private static string DerivePageName(string baseName, HashSet<string> used)
    {
        string cleaned = PageNameUnsafe.Replace(baseName.ToLowerInvariant(), "-").Trim('-');
        if (cleaned.Length == 0) cleaned = "page";
        if (!char.IsLetter(cleaned[0])) cleaned = "page-" + cleaned;
        if (cleaned.Length > 48) cleaned = cleaned.Substring(0, 48).TrimEnd('-');
        string candidate = cleaned;
        int suffix = 2;
        while (!used.Add(candidate))
        {
            candidate = cleaned + "-" + suffix.ToString(CultureInfo.InvariantCulture);
            suffix++;
        }
        return candidate;
    }

    private static string UniqueTargetPath(string dir, string fileName, HashSet<string> used)
    {
        string baseName = Path.GetFileNameWithoutExtension(fileName);
        string ext = Path.GetExtension(fileName);
        string candidate = dir + "/" + fileName;
        int suffix = 2;
        while (!used.Add(candidate))
        {
            candidate = dir + "/" + baseName + "-" + suffix.ToString(CultureInfo.InvariantCulture) + ext;
            suffix++;
        }
        return candidate;
    }

    private static string MakeUniqueName(string fileName, HashSet<string> used)
    {
        string baseName = Path.GetFileNameWithoutExtension(fileName);
        string ext = Path.GetExtension(fileName);
        string candidate = fileName;
        int suffix = 2;
        while (!used.Add(candidate))
        {
            candidate = baseName + "-" + suffix.ToString(CultureInfo.InvariantCulture) + ext;
            suffix++;
        }
        return candidate;
    }

    private static (bool Ok, string? Error) PreflightMarkup(string markup)
    {
        try
        {
            AwauiDocument document = AwauiParser.ParseDocument(markup);
            if (document.CodeBlocks.Count > 0)
            {
                // @code pages are compiled as C# components (awa2wx v0.6+). They need @namespace to derive the class.
                if (string.IsNullOrWhiteSpace(document.Namespace))
                {
                    return (false, "@code block has no @namespace; add @namespace or move logic to a C# component class.");
                }
                // C# template expressions are handled by template lowering; full validation happens in the build attempt.
                return (true, null);
            }
            var stats = new CompileStats();
            var warnings = new List<string>();
            _ = new WxmlEmitter(stats, warnings).Emit(document.Nodes);
            return (true, null);
        }
        catch (CompileException ex)
        {
            return (false, ex.Message);
        }
    }

    private sealed class DetectedClass
    {
        public string Namespace { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string FullName => Namespace.Length == 0 ? Name : Namespace + "." + Name;
        public string File { get; init; } = string.Empty;
        public bool IsStaticOrAbstract { get; init; }
    }

    private static IEnumerable<DetectedClass> DetectClasses(string text, string relPath)
    {
        Match nsMatch = NamespaceRegex.Match(text);
        string ns = nsMatch.Success ? nsMatch.Groups[1].Value : string.Empty;
        foreach (Match m in ClassRegex.Matches(text))
        {
            string name = m.Groups[1].Value;
            int lineStart = text.LastIndexOf('\n', Math.Max(0, m.Index - 1)) + 1;
            string prefix = text.Substring(lineStart, m.Index - lineStart);
            bool isStaticOrAbstract = Regex.IsMatch(prefix, @"\b(static|abstract)\b");
            yield return new DetectedClass { Namespace = ns, Name = name, File = relPath, IsStaticOrAbstract = isStaticOrAbstract };
        }
    }

    private static string? FindComponentClass(List<DetectedClass> classes, string fileBase)
    {
        var candidates = new[] { fileBase + "Page", fileBase };
        foreach (string candidate in candidates)
        {
            DetectedClass? exact = classes
                .Where(c => !c.IsStaticOrAbstract && c.Name == candidate)
                .OrderBy(c => c.FullName, StringComparer.Ordinal)
                .FirstOrDefault();
            if (exact != null) return exact.FullName;
            DetectedClass? loose = classes
                .Where(c => !c.IsStaticOrAbstract && string.Equals(c.Name, candidate, StringComparison.OrdinalIgnoreCase))
                .OrderBy(c => c.FullName, StringComparer.Ordinal)
                .FirstOrDefault();
            if (loose != null) return loose.FullName;
        }
        return null;
    }

    private static string? FindPageWxss(List<(string Rel, string TargetRel, string FileName)> styles, string fileBase, string? singleNonAppWxss)
    {
        foreach (var s in styles)
        {
            if (!s.FileName.EndsWith(".wxss", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(Path.GetFileNameWithoutExtension(s.FileName), fileBase, StringComparison.OrdinalIgnoreCase))
                return s.TargetRel;
        }
        return singleNonAppWxss;
    }

    private static string BuildConfig(string name, List<ImportedPage> activePages, List<ImportedFile> logicFiles, string? styleSheet, List<string>? directiveFiles = null)
    {
        string n = JsonSerializer.Serialize(name);
        var sb = new StringBuilder();
        sb.Append("{\n");
        sb.Append("  \"name\": " + n + ",\n");
        sb.Append("  \"appId\": \"touristappid\",\n");
        sb.Append("  \"preview\": true,\n");
        sb.Append("  \"window\": {\n");
        sb.Append("    \"navigationBarTitleText\": " + n + ",\n");
        sb.Append("    \"navigationBarBackgroundColor\": \"#f7f4ee\",\n");
        sb.Append("    \"navigationBarTextStyle\": \"black\",\n");
        sb.Append("    \"backgroundColor\": \"#f7f4ee\",\n");
        sb.Append("    \"backgroundTextStyle\": \"light\"\n");
        sb.Append("  },\n");
        if (directiveFiles != null && directiveFiles.Count > 0)
        {
            sb.Append("  \"markup\": {\n    \"imports\": [\n");
            for (int i = 0; i < directiveFiles.Count; i++)
            {
                sb.Append("      " + JsonSerializer.Serialize(directiveFiles[i]) + (i < directiveFiles.Count - 1 ? "," : string.Empty) + "\n");
            }
            sb.Append("    ]\n  },\n");
        }
        if (logicFiles.Count > 0)
        {
            sb.Append("  \"csharp\": {\n    \"sources\": [\n");
            for (int i = 0; i < logicFiles.Count; i++)
            {
                sb.Append("      " + JsonSerializer.Serialize(logicFiles[i].RelativePath) + (i < logicFiles.Count - 1 ? "," : string.Empty) + "\n");
            }
            sb.Append("    ]\n  },\n");
        }
        sb.Append("  \"pages\": [\n");
        for (int i = 0; i < activePages.Count; i++)
        {
            ImportedPage page = activePages[i];
            sb.Append("    {\n");
            sb.Append("      \"name\": " + JsonSerializer.Serialize(page.Name) + ",\n");
            sb.Append("      \"title\": " + JsonSerializer.Serialize(string.IsNullOrWhiteSpace(page.Title) ? page.Name : page.Title) + ",\n");
            sb.Append("      \"markup\": " + JsonSerializer.Serialize(page.MarkupPath) + ",\n");
            if (styleSheet != null) sb.Append("      \"styleSheet\": " + JsonSerializer.Serialize(styleSheet) + ",\n");
            if (!string.IsNullOrEmpty(page.PageWxss)) sb.Append("      \"pageWxss\": " + JsonSerializer.Serialize(page.PageWxss) + ",\n");
            if (!string.IsNullOrEmpty(page.ComponentClass))
                sb.Append("      \"component\": " + JsonSerializer.Serialize(page.ComponentClass) + "\n");
            else
                sb.Append("      \"behavior\": " + JsonSerializer.Serialize(page.BehaviorPath ?? string.Empty) + "\n");
            sb.Append("    }" + (i < activePages.Count - 1 ? "," : string.Empty) + "\n");
        }
        sb.Append("  ]\n");
        sb.Append("}\n");
        return sb.ToString();
    }

    private static ImportFeatureCounts DetectFeatures(
        string sourceDir,
        Dictionary<string, string> markupTexts,
        Dictionary<string, string> logicTexts,
        int pageFileCount,
        int componentFileCount,
        string? styleSheetSource)
    {
        var f = new ImportFeatureCounts
        {
            PageFiles = pageFileCount,
            ComponentFiles = componentFileCount,
        };
        var customTags = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var chartCounts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var chartRegex = new Regex(@"\b(LineChart|BarChart|PieChart|ChartSeries|DisplayList)\b", RegexOptions.Compiled);

        foreach (var pair in markupTexts.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            string text = pair.Value;
            string markupOnly = StripCodeBlock(text);
            f.CodeBlocks += Regex.Matches(text, @"@code\s*\{").Count;
            f.InjectDirectives += Regex.Matches(markupOnly, @"@inject\b").Count;
            f.Interpolations += Regex.Matches(markupOnly, @"@(?:\(|[A-Za-z_])").Count;
            f.EventLambdas += EventLambdaRegex.Matches(text).Count;
            f.LambdaCount += Regex.Matches(text, @"=>").Count;
            f.StateAttributes += Regex.Matches(text, @"\[\s*State\s*\]").Count;
            f.StateGenericReferences += Regex.Matches(text, @"\bState\s*<").Count;
            f.ComputedReferences += Regex.Matches(text, @"\bComputed\b").Count;
            f.InjectMemberReferences += Regex.Matches(text, @"\[\s*Inject\s*\]").Count;
            f.ComponentBaseClasses += Regex.Matches(text, @":\s*Component\b").Count;
            f.StoreReferences += Regex.Matches(text, @"\bStore\.").Count;
            f.PlatformReferences += Regex.Matches(text, @"\bPlatform\.").Count;
            f.AwauiUsings += Regex.Matches(text, @"@using\s+AwAUI").Count;
            foreach (Match m in TemplateExprRegex.Matches(markupOnly))
            {
                if (TemplateCSharpRegex.IsMatch(m.Groups[1].Value)) f.TemplateCSharpExpressions++;
            }
            f.TemplateHelperCalls += TemplateHelperRegex.Matches(markupOnly).Count;
            foreach (Match m in TagRegex.Matches(markupOnly))
            {
                string tag = m.Groups[1].Value;
                if (BuiltinMarkupTags.Contains(tag)) continue;
                if (tag.Length == 0 || !char.IsUpper(tag[0])) continue;
                customTags[tag] = customTags.TryGetValue(tag, out int n) ? n + 1 : 1;
            }
            foreach (Match m in chartRegex.Matches(text))
            {
                string key = m.Groups[1].Value;
                chartCounts[key] = chartCounts.TryGetValue(key, out int n) ? n + 1 : 1;
                f.ChartReferences++;
            }
        }

        foreach (var pair in logicTexts.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            string text = pair.Value;
            f.StateAttributes += Regex.Matches(text, @"\[\s*State\s*\]").Count;
            f.StateGenericReferences += Regex.Matches(text, @"\bState\s*<").Count;
            f.ComputedReferences += Regex.Matches(text, @"\bComputed\b").Count;
            f.InjectMemberReferences += Regex.Matches(text, @"\[\s*Inject\s*\]").Count;
            f.ComponentBaseClasses += Regex.Matches(text, @":\s*Component\b").Count;
            f.StoreReferences += Regex.Matches(text, @"\bStore\.").Count;
            f.PlatformReferences += Regex.Matches(text, @"\bPlatform\.").Count;
            f.AwauiUsings += Regex.Matches(text, @"\busing\s+AwAUI(?:\.|;|\s)").Count;
            f.LambdaCount += Regex.Matches(text, @"=>").Count;
            f.InjectDirectives += Regex.Matches(text, @"@inject\b").Count;
            f.FileIoReferences += Regex.Matches(text, @"\b(?:File|Directory|Path)\.|\bFileStream\b|\bStreamReader\b|\bStreamWriter\b").Count;
            f.NetworkReferences += Regex.Matches(text, @"\bHttpClient\b|\bWebClient\b|\bWebSocket\b|\bSocket\b|\bHttpRequest\b|\bNetworkStream\b").Count;
            f.BclRiskyReferences += Regex.Matches(text, @"\bDateTime\b|\bDateTimeOffset\b|\bRegex\b|\bStringBuilder\b|\bJsonSerializer\b|\bTimeZoneInfo\b").Count;
            f.NativeInteropReferences += NativeInteropRegex.Matches(text).Count;
            foreach (Match m in chartRegex.Matches(text))
            {
                string key = m.Groups[1].Value;
                chartCounts[key] = chartCounts.TryGetValue(key, out int n) ? n + 1 : 1;
                f.ChartReferences++;
            }
        }

        f.CustomTags = customTags;
        f.Charts = chartCounts;
        if (styleSheetSource != null)
        {
            string full = SourceFull(sourceDir, styleSheetSource);
            string? css = ReadTextSafe(full);
            if (css != null)
            {
                foreach (var kv in ProjectAudit.CssFeatureCounts(css).Where(kv => kv.Value > 0).OrderBy(kv => kv.Key, StringComparer.Ordinal))
                {
                    f.Css[kv.Key] = kv.Value;
                }
            }
        }
        return f;
    }

    private static List<ImportBlocker> BuildBlockers(
        ImportFeatureCounts f,
        List<ImportedPage> pages,
        bool placeholderPageEmitted,
        string? buildError,
        bool buildSucceeded = true)
    {
        var blockers = new List<ImportBlocker>();
        if (f.CodeBlocks > 0)
        {
            blockers.Add(new ImportBlocker
            {
                Id = "awaui-code-blocks",
                Title = "`@code` 块",
                Count = f.CodeBlocks,
                Issue = "Issue #10",
                Roadmap = "v0.6 已支持 `@code` 组件（模板表达式 lowering）",
                Status = "partial",
                Detail = "v0.6 起带 `@namespace` 的 `@code` 页面可直接编译为 C# 组件；仍需人工处理外部 AwAUI 类型/控件/Platform 依赖与不支持的语法。",
            });
        }
        int template = f.TemplateCSharpExpressions + f.TemplateHelperCalls;
        if (template > 0)
        {
            blockers.Add(new ImportBlocker
            {
                Id = "template-csharp-expressions",
                Title = "模板 C# 表达式 / helper 调用",
                Count = template,
                Issue = "Issue #10",
                Roadmap = "v0.6 已支持常见模板 C# 表达式/循环/事件 lambda",
                Status = "partial",
                Detail = $"模板 C# 风格表达式 {f.TemplateCSharpExpressions} 处、helper 调用 {f.TemplateHelperCalls} 处；v0.6 已支持常见表达式、`@if`、`@foreach` 包装与简单事件 lambda，嵌套循环/`@if` 模式绑定/内联 `@{{...}}` 语句块仍需手工改写。",
            });
        }
        int reactive = f.StateAttributes + f.StateGenericReferences + f.ComputedReferences + f.InjectMemberReferences + f.ComponentBaseClasses + f.StoreReferences;
        if (reactive > 0)
        {
            blockers.Add(new ImportBlocker
            {
                Id = "reactive-state-and-store",
                Title = "AwAUI 响应式状态 / Store",
                Count = reactive,
                Issue = "Issue #10 / 路线图响应式状态",
                Roadmap = "`[State]`/`State<T>`/`Computed`/`Inject`/`Component` 基类映射 + Store 迁移",
                Status = "manual",
                Detail = $"`[State]` {f.StateAttributes}、`State<T>` {f.StateGenericReferences}、`Computed` {f.ComputedReferences}、`Inject` {f.InjectMemberReferences}、`Component` 基类 {f.ComponentBaseClasses}、`Store.*` {f.StoreReferences}。",
            });
        }
        if (f.PlatformReferences > 0 || f.NativeInteropReferences > 0)
        {
            blockers.Add(new ImportBlocker
            {
                Id = "platform-services",
                Title = "`Platform.*` / 原生互操作",
                Count = f.PlatformReferences + f.NativeInteropReferences,
                Issue = "路线图 PlatformServices 适配层 / Issue #9",
                Roadmap = "小程序 `Wx.*` 桥 / 平台能力适配",
                Status = "manual",
                Detail = $"`Platform.*` {f.PlatformReferences} 处、原生互操作 {f.NativeInteropReferences} 处；小程序无对应 API，需重写或移除。",
            });
        }
        if (f.CustomTags.Values.Sum() > 0)
        {
            blockers.Add(new ImportBlocker
            {
                Id = "custom-components",
                Title = "自定义组件/标签",
                Count = f.CustomTags.Values.Sum(),
                Issue = "路线图自定义组件（usingComponents/slot）",
                Roadmap = "自定义组件映射",
                Status = "manual",
                Detail = string.Join("、", f.CustomTags.Select(p => $"`<{p.Key}>`×{p.Value}")),
            });
        }
        if (f.ChartReferences > 0)
        {
            blockers.Add(new ImportBlocker
            {
                Id = "charts-canvas",
                Title = "图表 / DisplayList",
                Count = f.ChartReferences,
                Issue = "Issue #5",
                Roadmap = "Canvas 2D 后端",
                Status = "manual",
                Detail = string.Join("、", f.Charts.Select(p => $"{p.Key}×{p.Value}")) + "；需等待 Canvas 2D 桥，或先降级为数据列表。",
            });
        }
        int bcl = f.BclRiskyReferences + f.FileIoReferences + f.NetworkReferences;
        if (bcl > 0)
        {
            blockers.Add(new ImportBlocker
            {
                Id = "bcl-and-io",
                Title = "BCL / 文件 IO / 网络",
                Count = bcl,
                Issue = "Issue #9",
                Roadmap = "BCL 扩展 + Wx.Request / 存储桥",
                Status = "manual",
                Detail = $"BCL 高风险 API {f.BclRiskyReferences} 处、文件 IO {f.FileIoReferences} 处、网络 {f.NetworkReferences} 处。",
            });
        }
        List<ImportedPage> failedPages = pages.Where(p => !p.PreflightOk).ToList();
        if (failedPages.Count > 0)
        {
            blockers.Add(new ImportBlocker
            {
                Id = "page-preflight",
                Title = "`.awaui` 页面未通过子集预检（未启用）",
                Count = failedPages.Count,
                Issue = "Issue #10 / docs/supported-subset.md",
                Roadmap = "按错误逐页迁移到支持子集",
                Status = "manual",
                Detail = string.Join("；", failedPages.Select(p => $"`{p.SourcePath}`: {p.PreflightError}")),
            });
        }
        if (placeholderPageEmitted)
        {
            blockers.Add(new ImportBlocker
            {
                Id = "placeholder-page",
                Title = "仅生成占位页 `import-pending`",
                Count = 1,
                Issue = "—",
                Roadmap = "处理页面 blocker 后重新启用导入页面",
                Status = "manual",
                Detail = "没有可编译的导入页面；`pages/ImportPending.awaui` 仅用于验证骨架可构建，不代表迁移完成。",
            });
        }
        if (!buildSucceeded && !string.IsNullOrEmpty(buildError))
        {
            blockers.Add(new ImportBlocker
            {
                Id = "build-failed",
                Title = "骨架构建失败",
                Count = 1,
                Issue = "见第 1 节错误原文",
                Roadmap = "Issue #10 / #9 / #11",
                Status = "manual",
                Detail = buildError.Split('\n')[0].Trim(),
            });
        }
        return blockers;
    }

    private static string StripCodeBlock(string source)
    {
        Match match = Regex.Match(source, @"@code\s*\{");
        if (!match.Success) return source;
        int start = match.Index;
        int i = match.Index + match.Length - 1;
        int depth = 0;
        char quote = '\0';
        for (; i < source.Length; i++)
        {
            char c = source[i];
            if (quote != '\0')
            {
                if (c == '\\') { i++; continue; }
                if (c == quote) quote = '\0';
                continue;
            }
            if (c == '\'' || c == '"') { quote = c; continue; }
            if (c == '{') depth++;
            else if (c == '}')
            {
                depth--;
                if (depth == 0) { i++; break; }
            }
        }
        string removed = source.Substring(start, i - start);
        string blank = Regex.Replace(removed, @"[^\n]", " ");
        return source.Substring(0, start) + blank + source.Substring(Math.Min(i, source.Length));
    }

    private static int CountLines(string text)
    {
        if (text.Length == 0) return 0;
        int count = 1;
        foreach (char c in text)
        {
            if (c == '\n') count++;
        }
        return count;
    }

    private static string? ReadTextSafe(string path)
    {
        try
        {
            return File.ReadAllText(path, Encoding.UTF8);
        }
        catch
        {
            return null;
        }
    }

    private static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content.Replace("\r\n", "\n"), Utf8NoBom);
    }

    private static void TryDeleteDirectory(string dir)
    {
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
        catch
        {
            // best effort cleanup of temp build output
        }
    }

    private static string PlaceholderBehavior(string pageName, string fileBase)
    {
        return "// Placeholder behavior generated by awa2wx import for page '" + pageName + "'.\n" +
            "// No matching C# component class (" + fileBase + "Page / " + fileBase + ") was found in the imported logic/.\n" +
            "// Replace with migrated logic; see IMPORT_REPORT.md.\n" +
            "Page({\n" +
            "  data: {},\n" +
            "\n" +
            "  onLoad: function () {}\n" +
            "});\n";
    }

    private const string PlaceholderMarkup = """
        @* Placeholder page generated by awa2wx import. Replace after migrating imported .awaui pages. *@
        <div class="import-pending">
            <div class="import-pending-title">awa2wx import pending</div>
            <div class="import-pending-desc">No imported .awaui page passed the supported-subset preflight yet. See IMPORT_REPORT.md for the exact blockers and next steps.</div>
        </div>
        """;
}
