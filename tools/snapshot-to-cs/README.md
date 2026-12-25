# snapshot-to-cs

将 AwaLens 小程序快照（`data.js` 中的 `module.exports = {...}`，或纯 JSON）转换为 awa2wx C# 子集可编译的强类型数据类 `SnapshotData.cs`。

```powershell
python tools/snapshot-to-cs/snapshot_to_csharp.py <snapshots.js|snapshots.json> samples/awalens-mini/logic/SnapshotData.cs
```

输入结构（由 AwaLens.Core 快照导出）：

```json
{
  "samples": [{ "id": "...", "name": "...", "badge": "...", "accent": "#D97706", "rowsText": "...", "colsText": "..." }],
  "datasets": {
    "orders": {
      "id": "orders", "name": "...", "description": "...", "badge": "...", "accent": "...",
      "rowsText": "...", "colsText": "...", "sizeText": "...",
      "qualityScore": 85, "qualityLabel": "...", "qualityTone": "ok", "ringClass": "ring-wrap ok",
      "qualitySummary": "...", "qualityFoot": "...", "parseWarnings": 0, "parseWarningsText": "",
      "columns": ["..."], "kinds": ["..."], "numeric": [true],
      "insights": [{ "id": "...", "title": "...", "detail": "...", "icon": "...", "tone": "...", "toneClass": "...", "iconClass": "...", "tagClass": "...", "tag": "..." }],
      "profiles": [{ "index": 0, "name": "...", "kindLabel": "...", "kindClass": "...", "rangeText": "...", "statsKey": "...", "statsText": "...", "uniqueText": "...", "missingText": "...", "missingOk": true, "histogram": [0.5], "flags": [] }],
      "rows": [["..."]],
      "totalRows": 400
    }
  }
}
```

输出目标类定义在 `samples/awalens-mini/logic/LensModels.cs`（`SampleView` / `InsightView` / `ProfileView` / `DatasetView` / `SnapshotRoot`）。生成结果由 awa2wx 编译为 JS；不要手改 `SnapshotData.cs`（重新生成）。
