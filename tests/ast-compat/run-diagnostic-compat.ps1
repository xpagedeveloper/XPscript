param(
    [string]$CompilerPath,
    [string]$PublishedCompilerPath,
    [string]$OutputRoot
)

$ErrorActionPreference = 'Stop'

$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$outputRoot = if ([string]::IsNullOrWhiteSpace($OutputRoot)) { Join-Path $root 'out' } else { [System.IO.Path]::GetFullPath($OutputRoot) }
$null = New-Item -ItemType Directory -Force -Path $outputRoot
$compiler = if ([string]::IsNullOrWhiteSpace($CompilerPath)) {
    Join-Path $root 'src/XPScript.Compiler/bin/Release/net10.0/xpscriptc.dll'
} else {
    [System.IO.Path]::GetFullPath($CompilerPath)
}
if (-not (Test-Path -LiteralPath $compiler)) { throw "Compiler DLL not found: $compiler" }
$source = Join-Path $root 'tests/ast-compile-probe/constructor-array-rank-error.xps'
$referenceCompiler = if ([string]::IsNullOrWhiteSpace($PublishedCompilerPath)) { $null } else { [System.IO.Path]::GetFullPath($PublishedCompilerPath) }
if ($referenceCompiler -and -not (Test-Path -LiteralPath $referenceCompiler)) { throw "Reference compiler not found: $referenceCompiler" }

function Get-StructuredDiagnostic([string]$text, [string]$mode) {
    $jsonStart = $text.IndexOf('{')
    if ($jsonStart -lt 0) { throw "Could not find structured $mode diagnostic:`n$text" }
    $result = $text.Substring($jsonStart) | ConvertFrom-Json
    if ($result.result -ne 'error' -or $result.errors.Count -lt 1) { throw "Expected a structured $mode error:`n$text" }
    return $result.errors[0]
}

$astJsonText = (& dotnet $compiler ast-compile $source -o (Join-Path $outputRoot 'diagnostic-compat-ast-json') --result-format json 2>&1 | Out-String)
$astExit = $LASTEXITCODE
if ($astExit -ne 2) { throw "Expected AST to reject the fixture. ast=$astExit`n$astJsonText" }
$astError = Get-StructuredDiagnostic $astJsonText 'AST'
if ([System.IO.Path]::GetFileName($astError.file) -ne [System.IO.Path]::GetFileName($source) -or $astError.line -ne 2 -or
    $astError.position -ne 25 -or $astError.diagnosticCode -ne 'XPS1012') {
    throw "AST array rank diagnostic changed: $($astError.file):$($astError.line):$($astError.position):$($astError.diagnosticCode)"
}
Write-Host "AST_DIAGNOSTIC=OK code=$($astError.diagnosticCode) line=$($astError.line) column=$($astError.position)"
Write-Host "AST_DIAGNOSTIC_STRUCTURED=OK category=$($astError.category)"

if ($referenceCompiler) {
    $legacySingleFileArguments = if ($IsLinux) { @('--single-file', 'false') } else { @() }
    $referenceCompileArguments = @('compile', $source, '-o', (Join-Path $outputRoot 'diagnostic-compat-reference-json')) + $legacySingleFileArguments + @('--result-format', 'json')
    $referenceJsonText = if ($referenceCompiler.EndsWith('.dll', [StringComparison]::OrdinalIgnoreCase)) {
        (& dotnet $referenceCompiler @referenceCompileArguments 2>&1 | Out-String)
    } else {
        (& $referenceCompiler @referenceCompileArguments 2>&1 | Out-String)
    }
    $referenceExit = $LASTEXITCODE
    if ($referenceExit -ne 2) { throw "Expected reference compiler to reject the fixture. reference=$referenceExit`n$referenceJsonText" }
    $referenceError = Get-StructuredDiagnostic $referenceJsonText 'pre-migration main reference'
    foreach ($field in @('line', 'diagnosticCode', 'category')) {
        if ($referenceError.$field -ne $astError.$field) {
            throw "Reference/AST diagnostic mismatch for $field. Reference='$($referenceError.$field)' AST='$($astError.$field)'"
        }
    }
    if ([System.IO.Path]::GetFileName($source) -eq 'constructor-array-rank-error.xps') {
        if ($referenceError.position -ne 1 -or $astError.position -ne 25 -or
            $referenceError.message -notlike 'Unsupported parameter declaration:*__xps_byval_values*' -or
            $astError.message -ne 'Array parameters support one to eight dimensions.') {
            throw "Constructor array-rank diagnostic changed. Reference='$($referenceError.position):$($referenceError.message)' AST='$($astError.position):$($astError.message)'"
        }
        Write-Host 'LEGACY_DIAGNOSTIC_DETAIL=KNOWN_PRECISION_DIFFERENCE reference=1 ast=25'
    } elseif ($referenceError.position -ne $astError.position -or $referenceError.message -ne $astError.message) {
        throw "Reference/AST diagnostic detail mismatch. Reference='$($referenceError.position):$($referenceError.message)' AST='$($astError.position):$($astError.message)'"
    }
    if ([System.IO.Path]::GetFileName($referenceError.file) -ne [System.IO.Path]::GetFileName($astError.file)) {
        throw "Reference/AST diagnostic source mismatch: '$($referenceError.file)' vs '$($astError.file)'"
    }
    Write-Host "LEGACY_DIAGNOSTIC=OK code=$($referenceError.diagnosticCode) line=$($referenceError.line) column=$($referenceError.position) category=$($referenceError.category)"
}

$includeSource = Join-Path $root 'tests/ast-compile-probe/mcp-include-error-case/app/main.xps'
$includeAstText = (& dotnet $compiler validate $includeSource --result-format json 2>&1 | Out-String)
$includeAstExit = $LASTEXITCODE
if ($includeAstExit -ne 2) { throw "Expected AST validation to reject the included-file fixture. ast=$includeAstExit`n$includeAstText" }
$includeAstError = Get-StructuredDiagnostic $includeAstText 'AST included-file'
if ([System.IO.Path]::GetFileName($includeAstError.file) -ne 'helper.xps' -or
    $includeAstError.line -ne 2 -or $includeAstError.position -ne 11 -or
    $includeAstError.diagnosticCode -ne 'XPS2008' -or $includeAstError.category -ne 'symbol-resolution' -or
    $includeAstError.sourceText -ne '    Print unknownIncludedValue' -or
    $includeAstError.includeTrace.Count -ne 1 -or $includeAstError.includeTrace[0].file -ne 'main.xps' -or
    $includeAstError.includeTrace[0].line -ne 1 -or $includeAstError.includeTrace[0].includedFile -ne 'helper.xps') {
    throw "AST included-file source map changed: $($includeAstError | ConvertTo-Json -Depth 8)"
}
Write-Host 'AST_INCLUDE_DIAGNOSTIC=OK file=helper.xps line=2 column=11 code=XPS2008 trace=main.xps:1'

if ($referenceCompiler) {
    $referenceIncludeArguments = @('compile', $includeSource, '-o', (Join-Path $outputRoot 'diagnostic-include-reference')) + $legacySingleFileArguments + @('--result-format', 'json')
    $referenceIncludeText = if ($referenceCompiler.EndsWith('.dll', [StringComparison]::OrdinalIgnoreCase)) {
        (& dotnet $referenceCompiler @referenceIncludeArguments 2>&1 | Out-String)
    } else {
        (& $referenceCompiler @referenceIncludeArguments 2>&1 | Out-String)
    }
    $referenceIncludeExit = $LASTEXITCODE
    if ($referenceIncludeExit -ne 2) { throw "Expected pre-migration compiler to reject the included-file fixture. reference=$referenceIncludeExit`n$referenceIncludeText" }
    $referenceIncludeError = Get-StructuredDiagnostic $referenceIncludeText 'pre-migration included-file'
    $legacyMappedIncludeError = [System.IO.Path]::GetFileName($referenceIncludeError.file) -eq 'helper.xps' -and
        $referenceIncludeError.line -eq 3 -and $referenceIncludeError.position -eq 53 -and
        $referenceIncludeError.diagnosticCode -eq 'XPS2008' -and $referenceIncludeError.category -eq 'symbol-resolution' -and
        [string]::IsNullOrEmpty($referenceIncludeError.sourceText) -and -not $referenceIncludeError.includeTrace
    $legacyGeneratedSourceLookupError = [System.IO.Path]::GetFileName($referenceIncludeError.file) -eq 'helper.xps' -and
        $referenceIncludeError.upstreamCode -eq 'CS1504' -and
        $referenceIncludeError.message -like "Source file '*main.xps' could not be opened*" -and
        $referenceIncludeError.category -eq 'compiler' -and
        [string]::IsNullOrEmpty($referenceIncludeError.sourceText) -and -not $referenceIncludeError.includeTrace
    if (-not ($legacyMappedIncludeError -or $legacyGeneratedSourceLookupError)) {
        throw "Pre-migration included-file diagnostic changed from its known source-map limitations: $($referenceIncludeError | ConvertTo-Json -Depth 8)"
    }
    if ($legacyMappedIncludeError) {
        Write-Host 'LEGACY_INCLUDE_DIAGNOSTIC=KNOWN_SOURCE_MAP_LIMITATION reference=helper.xps:3:53 ast=helper.xps:2:11'
    } else {
        Write-Host 'LEGACY_INCLUDE_DIAGNOSTIC=GENERATED_SOURCE_LOOKUP_LIMITATION reference=main.xps CS1504 ast=helper.xps:2:11'
    }
}

$validationText = (& dotnet $compiler validate $source --result-format json 2>&1 | Out-String)
$validation = $validationText.Substring($validationText.IndexOf('{')) | ConvertFrom-Json
if ($validation.result -ne 'error' -or $validation.errors[0].diagnosticCode -ne 'XPS1012' -or
    $validation.errors[0].line -ne 2 -or $validation.errors[0].position -ne 25) {
    throw "AST validate diagnostic contract failed: $validationText"
}
Write-Host 'AST_VALIDATE_DIAGNOSTIC=OK'

# This capability check protects the AST-only diagnostic recovery path.
$astOnlySource = Join-Path $root 'samples/null-integer-assignment-error.xps'
$astOnlyOutput = Join-Path $outputRoot 'diagnostic-ast-only'
$astOnly = @(& dotnet $compiler ast-compile $astOnlySource -o $astOnlyOutput 2>&1)
$astOnlyExit = $LASTEXITCODE
if ($astOnlyExit -ne 0 -or -not (Test-Path (Join-Path $astOnlyOutput 'Generated.dll'))) {
    throw "An AST-only capability must be allowed. ast=$astOnlyExit`n$($astOnly -join "`n")"
}
Write-Host 'AST_ONLY_CAPABILITY_ALLOWED=OK'
