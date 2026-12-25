Read and follow [AGENTS.md](../AGENTS.md) for architecture, commands, extension recipes, verification checklist and hard boundaries.

Key rules:
- Run `scripts/verify.ps1` (or `sh scripts/verify.sh`) after changes.
- Unsupported C#/AwaUI syntax must throw `CompileException`; do not silently downgrade.
- Never hand-edit `artifacts/` or `dist/`; modify compiler sources, templates or `samples/*/` inputs.
- Keep the fast syntactic path in `CSharpEmitter.EmitObjectCreation` for large object/collection initializers.
