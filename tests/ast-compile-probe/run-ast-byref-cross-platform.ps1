param([string]$CompilerPath, [string]$FixtureName)

. (Join-Path $PSScriptRoot 'cli-common.ps1')
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
Set-Location -LiteralPath $root
$compiler = if ([string]::IsNullOrWhiteSpace($CompilerPath)) {
    Join-Path $root 'src/XPScript.Compiler/bin/Release/net10.0/xpscriptc.dll'
} else {
    [System.IO.Path]::GetFullPath($CompilerPath)
}
if (-not (Test-Path -LiteralPath $compiler)) { throw "Compiler DLL not found: $compiler" }
$outputBase = if ($env:XPSCRIPT_TEST_OUTPUT_ROOT) { [System.IO.Path]::GetFullPath($env:XPSCRIPT_TEST_OUTPUT_ROOT) } else { Join-Path $root 'out' }
$output = Join-Path $outputBase ('ast-byref-cross-platform/' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $output | Out-Null

function Invoke-Fixture([string]$name, [string]$expected, [switch]$Debug) {
    $fixture = if ($name -eq 'increment-compound-operators') {
        Join-Path $root "samples/$name.xps"
    } else {
        Join-Path $PSScriptRoot "$name.xps"
    }
    $target = Join-Path $output $name
    Write-Host "AST_BYREF_FIXTURE_START=$fixture"
    $args = @($compiler, 'ast-compile', $fixture, '-o', $target)
    if ($Debug) { $args += '--debug' }
    $compile = dotnet @args 2>&1
    if ($LASTEXITCODE -ne 0) { throw "AST ByRef compile failed: $fixture`n$($compile -join "`n")" }
    $run = Invoke-BoundedDotnetRun @((Join-Path $target 'Generated.dll')) 120000
    Write-Host "AST_BYREF_RUNTIME_STATUS=$($run.TimedOut):$($run.ExitCode)"
    Write-Host "AST_BYREF_RUNTIME_OUTPUT=$($run.Output.Trim())"
    if ($run.TimedOut -or $run.ExitCode -ne 0 -or $run.Output.Trim().Replace("`r`n", "`n") -cne $expected) {
        throw "AST ByRef runtime failed: $fixture`n$($run.Output)"
    }
    Write-Host "AST_BYREF_FIXTURE_OK=$fixture"
}

if ($FixtureName) {
    if ($FixtureName -eq 'byref-readonly-property-error') {
        $fixture = Join-Path $PSScriptRoot "$FixtureName.xps"
        Write-Host "AST_BYREF_FIXTURE_START=$fixture"
        $result = dotnet $compiler validate $fixture --result-format json 2>&1
        if ($LASTEXITCODE -ne 2) { throw "Expected readonly-property ByRef diagnostic from CLI: $fixture`n$($result -join "`n")" }
        $diagnostics = ($result -join "`n") | ConvertFrom-Json
        $error = $diagnostics.errors | Where-Object { $_.diagnosticCode -eq 'XPS2004' -and $_.line -eq 13 -and $_.position -eq 10 }
        if (-not $error) { throw "Readonly-property ByRef diagnostic mismatch: $fixture`n$($result -join "`n")" }
        Write-Host "AST_BYREF_FIXTURE_OK=$fixture"
        return
    }
    if ($FixtureName -notin @('list-byref-copyback', 'list-byref-shared-alias-runtime', 'list-byref-multiple', 'list-byref-copyback-error', 'array-parameter-runtime-next', 'byref-property-next', 'byref-indexed-property-next', 'increment-compound-operators', 'class-method-archive-next')) {
        throw "Unknown focused ByRef fixture: $FixtureName"
    }
    Write-Host 'AST_CLI_CHECKPOINT=focused-byref-start'
    if ($FixtureName -eq 'list-byref-copyback') {
        Invoke-Fixture $FixtureName "TAG_EVALUATED_ONCE`n11`nhello!"
    } elseif ($FixtureName -eq 'list-byref-shared-alias-runtime') {
        Invoke-Fixture $FixtureName "31`n62`n31"
    } elseif ($FixtureName -eq 'list-byref-multiple') {
        Invoke-Fixture $FixtureName "11`n22"
    } elseif ($FixtureName -eq 'list-byref-copyback-error') {
        Invoke-Fixture $FixtureName 'LIST_BYREF_COPYBACK_ERROR=OK' -Debug
    } elseif ($FixtureName -eq 'array-parameter-runtime-next') {
        Invoke-Fixture $FixtureName '41:-2:0'
    } elseif ($FixtureName -eq 'byref-property-next') {
        Invoke-Fixture $FixtureName 'AST_BYREF_PROPERTY_COPYBACK_OK' -Debug
    } elseif ($FixtureName -eq 'byref-indexed-property-next') {
        Invoke-Fixture $FixtureName 'AST_BYREF_INDEXED_PROPERTY_OK' -Debug
    } elseif ($FixtureName -eq 'class-method-archive-next') {
        Invoke-Fixture $FixtureName 'AST_ARCHIVE_CLASS_METHOD_OK' -Debug
    } else {
        Invoke-Fixture $FixtureName 'INCREMENT-COMPOUND-OPERATORS=OK' -Debug
    }
    Write-Host 'AST_CLI_CHECKPOINT=focused-byref-complete'
    return
}

Write-Host 'AST_CLI_CHECKPOINT=byref-cross-platform-start'
Invoke-Fixture 'list-byref-copyback' "TAG_EVALUATED_ONCE`n11`nhello!"
Invoke-Fixture 'list-byref-multiple' "11`n22"
Invoke-Fixture 'list-byref-shared-alias-runtime' "31`n62`n31"
Invoke-Fixture 'list-byref-copyback-error' 'LIST_BYREF_COPYBACK_ERROR=OK' -Debug
Invoke-Fixture 'class-method-sqlite-next' "True`nAST_SQLITE_CLASS_METHOD_BYREF_OK"
Invoke-Fixture 'byref-property-next' 'AST_BYREF_PROPERTY_COPYBACK_OK' -Debug
foreach ($name in @('byref-readonly-property-error')) {
    $fixture = Join-Path $PSScriptRoot "$name.xps"
    Write-Host "AST_BYREF_FIXTURE_START=$fixture"
    $result = dotnet $compiler ast-compile $fixture -o (Join-Path $output $name) --debug 2>&1
    $expectedLine = if ($name -eq 'byref-readonly-property-error') { 13 } else { 19 }
    if ($LASTEXITCODE -ne 2 -or ($result -join "`n") -notmatch [regex]::Escape("${name}.xps:${expectedLine}:") + '.*XPS2004: No matching overload') {
        throw "AST ByRef rejection diagnostic failed: $fixture`n$($result -join "`n")"
    }
    Write-Host "AST_BYREF_FIXTURE_OK=$fixture"
}
Invoke-Fixture 'class-method-database-next' "True`nTrue`nTrue`nTrue`nTrue`nAST_DATABASE_CLASS_METHOD_BYREF_OK" -Debug
Invoke-Fixture 'byref-indexed-property-next' 'AST_BYREF_INDEXED_PROPERTY_OK' -Debug
Invoke-Fixture 'class-method-native-reference-runtime-next' 'AST_NATIVE_CLASS_METHOD_REFERENCE_RUNTIME_OK'
Invoke-Fixture 'class-method-json-alias-byref-runtime-next' 'AST_JSON_ALIAS_BYREF_OK'
Invoke-Fixture 'class-method-archive-next' 'AST_ARCHIVE_CLASS_METHOD_OK'
Write-Host 'AST_CLI_CHECKPOINT=byref-cross-platform-complete'
