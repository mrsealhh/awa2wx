param(
    [string]$Configuration = "Release",
    [switch]$SkipPack
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    Write-Host "==> dotnet restore"
    dotnet restore Awa2Wx.slnx

    Write-Host "==> dotnet build ($Configuration)"
    dotnet build Awa2Wx.slnx -c $Configuration --no-restore

    Write-Host "==> dotnet test ($Configuration)"
    dotnet test Awa2Wx.slnx -c $Configuration --no-build

    if (-not $SkipPack) {
        Write-Host "==> dotnet pack ($Configuration)"
        dotnet pack Awa2Wx.slnx -c $Configuration --no-build -o artifacts/packages
    }

    Write-Host "==> build samples/awalens-mini"
    dotnet run --project src/Awa2Wx.Cli -c $Configuration --no-build -- build samples/awalens-mini --out artifacts/sample

    Write-Host "==> build samples/hello-mini"
    dotnet run --project src/Awa2Wx.Cli -c $Configuration --no-build -- build samples/hello-mini --out artifacts/hello

    Write-Host "==> build samples/todo-mini (C# -> JS)"
    dotnet run --project src/Awa2Wx.Cli -c $Configuration --no-build -- build samples/todo-mini --out artifacts/todo

    Write-Host "==> build samples/notes-mini (@code C# component)"
    dotnet run --project src/Awa2Wx.Cli -c $Configuration --no-build -- build samples/notes-mini --out artifacts/notes

    Write-Host "==> build samples/chart-mini (<Chart> + Canvas 2D component)"
    dotnet run --project src/Awa2Wx.Cli -c $Configuration --no-build -- build samples/chart-mini --out artifacts/chart

    Write-Host "==> build samples/component-mini (custom components + usingComponents)"
    dotnet run --project src/Awa2Wx.Cli -c $Configuration --no-build -- build samples/component-mini --out artifacts/component

    Write-Host "==> build samples/pigdesk-mini (PigDesk phone-port, templates + assets)"
    dotnet run --project src/Awa2Wx.Cli -c $Configuration --no-build -- build samples/pigdesk-mini --out artifacts/pigdesk

    Write-Host "==> build samples/awalens-logic-mini (real AwaLens.Core logic + .NET parity)"
    dotnet run --project src/Awa2Wx.Cli -c $Configuration --no-build -- build samples/awalens-logic-mini --out artifacts/awalens-logic

    Write-Host "==> build samples/awalens-store-mini (real AwaLens LensStore + .NET parity)"
    dotnet run --project src/Awa2Wx.Cli -c $Configuration --no-build -- build samples/awalens-store-mini --out artifacts/awalens-store

    Write-Host "==> node regression"
    node samples/awalens-mini/verify.js artifacts/sample/miniprogram
    node samples/hello-mini/verify.js artifacts/hello/miniprogram
    node samples/todo-mini/verify.js artifacts/todo/miniprogram
    node samples/notes-mini/verify.js artifacts/notes/miniprogram
    node samples/chart-mini/verify.js artifacts/chart/miniprogram
    node samples/component-mini/verify.js artifacts/component/miniprogram
    node samples/pigdesk-mini/verify.js artifacts/pigdesk/miniprogram
    node samples/awalens-logic-mini/verify.js artifacts/awalens-logic/miniprogram
    node samples/awalens-store-mini/verify.js artifacts/awalens-store/miniprogram

    Write-Host "All checks passed. Sample preview: artifacts/sample/preview/index.html"
    Write-Host "Local preview server: dotnet run --project src/Awa2Wx.Cli -c $Configuration --no-build -- serve artifacts/sample --port 5173"
}
finally {
    Pop-Location
}
