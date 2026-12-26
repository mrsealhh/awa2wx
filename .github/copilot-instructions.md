Read and follow [AGENTS.md](../AGENTS.md) for architecture, commands, extension recipes, verification checklist and hard boundaries. Current version: v0.12.0.

Key rules:
- Run `scripts/verify.ps1` (or `sh scripts/verify.sh`) after changes: 180 xUnit tests + 8 sample builds + 8 Node regressions.
- Unsupported C#/AwaUI syntax must throw `CompileException`; do not silently downgrade. Template lowering errors must point to `.awaui:line`.
- Never hand-edit `artifacts/` or `dist/`; modify compiler sources, templates or `samples/*/` inputs.
- Keep the fast syntactic path in `CSharpEmitter.EmitObjectCreation` for large object/collection initializers (~196s regression if removed).
- Key areas: `CSharp/` (transpiler/emitter/BCL/out/TryParse), `Templates/TemplateLowering.cs` (C# template expressions/loops/events), `Templates/csharp-runtime.js` (createPage/createComponent/emit), `WxmlEmitter.cs` (`<Chart>`, component tags), `Components.cs` (usingComponents), `Import/` (`awa2wx import`), `Templates/awa2wx-canvas.js` (chart renderer).
- Repo hygiene: commit source/docs/config only; no screenshots/media/archives/nupkg/build outputs; no real AppID/tokens/secrets (samples use `touristappid`; tests use `test-appid-not-real`; pass `--appid` locally).
- UTF-8 without BOM, LF files, C# file-scoped namespaces + nullable enabled. Windows PowerShell 5 has no `&&`.
