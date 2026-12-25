param(
    [string]$Project = "samples/awalens-mini",
    [int]$Port = 5173,
    [string]$Out = "artifacts/sample",
    [string]$AppId = "",
    [switch]$Open
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $argsList = @("run", "--project", "src/Awa2Wx.Cli", "--", "dev", $Project, "--out", $Out, "--port", "$Port")
    if ($AppId) { $argsList += @("--appid", $AppId) }
    if ($Open) { $argsList += "--open" }
    & dotnet @argsList
}
finally {
    Pop-Location
}
