#!/usr/bin/env sh
set -eu
CONFIG="${CONFIGURATION:-Release}"
SKIP_PACK="${SKIP_PACK:-0}"
ROOT="$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)"
cd "$ROOT"

echo "==> dotnet restore"
dotnet restore Awa2Wx.slnx
echo "==> dotnet build ($CONFIG)"
dotnet build Awa2Wx.slnx -c "$CONFIG" --no-restore
echo "==> dotnet test ($CONFIG)"
dotnet test Awa2Wx.slnx -c "$CONFIG" --no-build
if [ "$SKIP_PACK" != "1" ]; then
  echo "==> dotnet pack ($CONFIG)"
  dotnet pack Awa2Wx.slnx -c "$CONFIG" --no-build -o artifacts/packages
fi
echo "==> build samples/awalens-mini"
dotnet run --project src/Awa2Wx.Cli -c "$CONFIG" --no-build -- build samples/awalens-mini --out artifacts/sample
echo "==> build samples/hello-mini"
dotnet run --project src/Awa2Wx.Cli -c "$CONFIG" --no-build -- build samples/hello-mini --out artifacts/hello
echo "==> build samples/todo-mini (C# -> JS)"
dotnet run --project src/Awa2Wx.Cli -c "$CONFIG" --no-build -- build samples/todo-mini --out artifacts/todo
echo "==> build samples/notes-mini (@code C# component)"
dotnet run --project src/Awa2Wx.Cli -c "$CONFIG" --no-build -- build samples/notes-mini --out artifacts/notes
echo "==> build samples/chart-mini (<Chart> + Canvas 2D component)"
dotnet run --project src/Awa2Wx.Cli -c "$CONFIG" --no-build -- build samples/chart-mini --out artifacts/chart
echo "==> build samples/component-mini (custom components + usingComponents)"
dotnet run --project src/Awa2Wx.Cli -c "$CONFIG" --no-build -- build samples/component-mini --out artifacts/component
echo "==> build samples/pigdesk-mini (PigDesk phone-port, templates + assets)"
dotnet run --project src/Awa2Wx.Cli -c "$CONFIG" --no-build -- build samples/pigdesk-mini --out artifacts/pigdesk
echo "==> build samples/awalens-logic-mini (real AwaLens.Core logic + .NET parity)"
dotnet run --project src/Awa2Wx.Cli -c "$CONFIG" --no-build -- build samples/awalens-logic-mini --out artifacts/awalens-logic
echo "==> node regression"
node samples/awalens-mini/verify.js artifacts/sample/miniprogram
node samples/hello-mini/verify.js artifacts/hello/miniprogram
node samples/todo-mini/verify.js artifacts/todo/miniprogram
node samples/notes-mini/verify.js artifacts/notes/miniprogram
node samples/chart-mini/verify.js artifacts/chart/miniprogram
node samples/component-mini/verify.js artifacts/component/miniprogram
node samples/pigdesk-mini/verify.js artifacts/pigdesk/miniprogram
node samples/awalens-logic-mini/verify.js artifacts/awalens-logic/miniprogram
echo "All checks passed. Sample preview: artifacts/sample/preview/index.html"
