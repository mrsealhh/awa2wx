#!/usr/bin/env python3
"""Convert an AwaLens mini snapshot (data.js module.exports = {...}) into typed C# model data.

Usage:
  python tools/snapshot-to-cs/snapshot_to_csharp.py data/snapshots.js logic/SnapshotData.cs

The output targets the awa2wx C# subset (object/collection initializers, List<T>) so the
same data can be compiled to JS for the mini program and shared with .NET side tests.
"""
import json
import sys
from pathlib import Path


def cs_str(value: str) -> str:
    # JSON string escapes are compatible with C# string literals for our snapshot content.
    return json.dumps(value, ensure_ascii=False)


def cs_num(value) -> str:
    if isinstance(value, bool):
        return "true" if value else "false"
    if isinstance(value, int):
        return str(value)
    if isinstance(value, float):
        if value == int(value):
            return str(int(value))
        return repr(value)
    raise TypeError(value)


def emit_insight(ins: dict) -> str:
    fields = [
        ("Id", cs_str(ins["id"])),
        ("Title", cs_str(ins["title"])),
        ("Detail", cs_str(ins["detail"])),
        ("Icon", cs_str(ins["icon"])),
        ("Tone", cs_str(ins["tone"])),
        ("ToneClass", cs_str(ins["toneClass"])),
        ("IconClass", cs_str(ins["iconClass"])),
        ("TagClass", cs_str(ins["tagClass"])),
        ("Tag", cs_str(ins["tag"])),
    ]
    return "new InsightView { " + ", ".join(f"{k} = {v}" for k, v in fields) + " }"


def emit_profile(p: dict) -> str:
    fields = [
        ("Index", str(p["index"])),
        ("Name", cs_str(p["name"])),
        ("KindLabel", cs_str(p["kindLabel"])),
        ("KindClass", cs_str(p["kindClass"])),
        ("RangeText", cs_str(p.get("rangeText", ""))),
        ("StatsKey", cs_str(p.get("statsKey", ""))),
        ("StatsText", cs_str(p.get("statsText", ""))),
        ("UniqueText", cs_str(p.get("uniqueText", ""))),
        ("MissingText", cs_str(p.get("missingText", ""))),
        ("MissingOk", cs_num(bool(p.get("missingOk", False)))),
    ]
    hist = p.get("histogram") or []
    hist_expr = "new List<double> { " + ", ".join(cs_num(float(x)) for x in hist) + " }" if hist else "new List<double>()"
    flags = p.get("flags") or []
    flags_expr = "new List<string> { " + ", ".join(cs_str(x) for x in flags) + " }" if flags else "new List<string>()"
    parts = [f"{k} = {v}" for k, v in fields]
    parts.append(f"Histogram = {hist_expr}")
    parts.append(f"Flags = {flags_expr}")
    return "new ProfileView { " + ", ".join(parts) + " }"


def emit_dataset(d: dict) -> str:
    columns = d.get("columns") or []
    kinds = d.get("kinds") or []
    numeric = d.get("numeric") or []
    insights = d.get("insights") or []
    profiles = d.get("profiles") or []
    rows = d.get("rows") or []

    parts = [
        f"Id = {cs_str(d['id'])}",
        f"Name = {cs_str(d['name'])}",
        f"Description = {cs_str(d.get('description', ''))}",
        f"Badge = {cs_str(d.get('badge', ''))}",
        f"Accent = {cs_str(d.get('accent', ''))}",
        f"RowsText = {cs_str(d.get('rowsText', ''))}",
        f"ColsText = {cs_str(d.get('colsText', ''))}",
        f"SizeText = {cs_str(d.get('sizeText', ''))}",
        f"QualityScore = {cs_num(d.get('qualityScore', 0))}",
        f"QualityLabel = {cs_str(d.get('qualityLabel', ''))}",
        f"QualityTone = {cs_str(d.get('qualityTone', ''))}",
        f"RingClass = {cs_str(d.get('ringClass', 'ring-wrap'))}",
        f"QualitySummary = {cs_str(d.get('qualitySummary', ''))}",
        f"QualityFoot = {cs_str(d.get('qualityFoot', ''))}",
        f"ParseWarnings = {cs_num(d.get('parseWarnings', 0))}",
        f"ParseWarningsText = {cs_str(d.get('parseWarningsText', ''))}",
        f"TotalRows = {cs_num(d.get('totalRows', len(rows)))}",
        "Columns = new List<string> { " + ", ".join(cs_str(x) for x in columns) + " }",
        "Kinds = new List<string> { " + ", ".join(cs_str(x) for x in kinds) + " }",
        "Numeric = new List<bool> { " + ", ".join(cs_num(bool(x)) for x in numeric) + " }",
    ]
    if insights:
        parts.append("Insights = new List<InsightView> {\n                " + ",\n                ".join(emit_insight(i) for i in insights) + "\n            }")
    if profiles:
        parts.append("Profiles = new List<ProfileView> {\n                " + ",\n                ".join(emit_profile(p) for p in profiles) + "\n            }")
    if rows:
        row_lines = []
        for r in rows:
            row_lines.append("new List<string> { " + ", ".join(cs_str(str(c)) for c in r) + " }")
        parts.append("Rows = new List<List<string>> {\n                " + ",\n                ".join(row_lines) + "\n            }")
    return "new DatasetView {\n            " + ",\n            ".join(parts) + "\n        }"


def main() -> int:
    if len(sys.argv) != 3:
        print("usage: snapshot_to_csharp.py <snapshots.js> <output.cs>", file=sys.stderr)
        return 2
    src = Path(sys.argv[1])
    dst = Path(sys.argv[2])
    text = src.read_text(encoding="utf-8-sig")
    idx = text.find("module.exports")
    if idx >= 0:
        text = text[idx:]
        text = text.split("=", 1)[1].strip()
        if text.endswith(";"):
            text = text[:-1]
    root = json.loads(text)

    samples = root.get("samples") or []
    datasets = root.get("datasets") or {}
    ds_order = list(datasets.keys())
    lines = [
        "// AUTO-GENERATED by tools/snapshot-to-cs/snapshot_to_csharp.py from AwaLens.Core sample datasets.",
        "// Typed C# data for the awa2wx mini program (compiled to JS by awa2wx; source data is fictional).",
        "using System;",
        "using System.Collections.Generic;",
        "using System.Linq;",
        "",
        "namespace AwaLensMini;",
        "",
        "public static class SnapshotData",
        "{",
        "    public static SnapshotRoot Root = new SnapshotRoot",
        "    {",
        "        Samples = new List<SampleView>",
        "        {",
    ]
    for s in samples:
        lines.append(
            "            new SampleView { Id = %s, Name = %s, Badge = %s, Accent = %s, RowsText = %s, ColsText = %s },"
            % (cs_str(s["id"]), cs_str(s["name"]), cs_str(s.get("badge", "")), cs_str(s.get("accent", "")), cs_str(s.get("rowsText", "")), cs_str(s.get("colsText", "")))
        )
    lines += [
        "        },",
        "        Datasets = new List<DatasetView>",
        "        {",
    ]
    for key in ds_order:
        lines.append("        " + emit_dataset(datasets[key]) + ",")
    lines += [
        "        }",
        "    };",
        "}",
        "",
    ]
    dst.parent.mkdir(parents=True, exist_ok=True)
    dst.write_text("\n".join(lines), encoding="utf-8", newline="\n")
    print(f"wrote {dst} ({dst.stat().st_size} bytes, {len(samples)} samples, {len(ds_order)} datasets)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
