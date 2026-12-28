$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Set-Location $repoRoot

$compiler = Join-Path $repoRoot 'src\XPScript.Compiler\bin\Release\net10.0\xpscriptc.dll'
if (-not (Test-Path -LiteralPath $compiler)) {
    throw "Release compiler not found: $compiler. Build XPScript.Compiler first."
}

$output = Join-Path $repoRoot 'out\maui-window-close-native'
$compile = & dotnet $compiler ast-compile '.\tests\MauiWindowCloseSmoke\maui-window-close-probe.xps' --platform maui-windows -o $output --debug --runtime false
if ($LASTEXITCODE -ne 0 -or ($compile -join "`n") -notmatch 'AST compilation succeeded:.*Generated\.exe') {
    throw "MAUI native main-window close fixture failed to compile.`n$($compile -join "`n")"
}
Write-Output ($compile -join "`n")

$harness = & dotnet run --project '.\tests\MauiWindowCloseSmoke\MauiWindowCloseSmoke.csproj' -c Release --no-restore -- (Join-Path $output 'Generated.exe')
if ($LASTEXITCODE -ne 0 -or ($harness -join "`n") -notmatch 'AST_MAUI_NATIVE_MAIN_CLOSE_SHUTS_CHILD_WINDOWS_OK') {
    throw "MAUI native main-window close regression failed.`n$($harness -join "`n")"
}
Write-Output ($harness -join "`n")
