param(
    [switch]$InstallPlugin
)

$ErrorActionPreference = "Stop"
$proj = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$fw = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fw\WPF"

if (-not (Test-Path $csc)) {
    throw "Required .NET Framework 4.8 C# compiler not found at $csc"
}

New-Item -ItemType Directory -Force -Path "$proj\bin" | Out-Null
$csFiles = Get-ChildItem "$proj\native\*.cs" | Sort-Object Name | ForEach-Object { $_.FullName }

& $csc /nologo /target:exe /platform:x64 /optimize+ `
    "/out:$proj\bin\agy-computer-use.exe" `
    "/win32icon:$proj\assets\antigravity.ico" `
    "/resource:$proj\assets\antigravity-pill-icon.png,AGY_ICON_PNG" `
    "/reference:$fw\System.dll" `
    "/reference:$fw\System.Core.dll" `
    "/reference:$fw\System.Drawing.dll" `
    "/reference:$fw\System.Web.Extensions.dll" `
    "/reference:$fw\System.Xaml.dll" `
    "/reference:$wpf\PresentationCore.dll" `
    "/reference:$wpf\PresentationFramework.dll" `
    "/reference:$wpf\WindowsBase.dll" `
    "/reference:$wpf\UIAutomationClient.dll" `
    "/reference:$wpf\UIAutomationTypes.dll" `
    $csFiles

if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE"
}

Write-Host "Built: $proj\bin\agy-computer-use.exe"

if ($InstallPlugin) {
    $pluginDest = Join-Path $env:USERPROFILE ".gemini\config\plugins\antigravity-computer-use"
    New-Item -ItemType Directory -Force -Path `
        "$pluginDest\assets", `
        "$pluginDest\bin", `
        "$pluginDest\server", `
        "$pluginDest\rules", `
        "$pluginDest\docs", `
        "$pluginDest\skills\antigravity-computer-use" | Out-Null

    Copy-Item "$proj\plugin\plugin.json" "$pluginDest\plugin.json" -Force
    Copy-Item "$proj\plugin\mcp_config.json" "$pluginDest\mcp_config.json" -Force
    Copy-Item "$proj\plugin\hooks.json" "$pluginDest\hooks.json" -Force
    Copy-Item "$proj\plugin\README.md" "$pluginDest\README.md" -Force
    Copy-Item "$proj\plugin\assets\logo.png" "$pluginDest\assets\logo.png" -Force
    Copy-Item "$proj\plugin\rules\AGENTS.md" "$pluginDest\rules\AGENTS.md" -Force
    Copy-Item "$proj\plugin\docs\*" "$pluginDest\docs\" -Force
    Copy-Item "$proj\plugin\skills\antigravity-computer-use\SKILL.md" "$pluginDest\skills\antigravity-computer-use\SKILL.md" -Force
    Copy-Item "$proj\bin\agy-computer-use.exe" "$pluginDest\bin\agy-computer-use.exe" -Force
    Copy-Item "$proj\server\*.mjs" "$pluginDest\server\" -Force

    Write-Host "Installed plugin to: $pluginDest"
}
