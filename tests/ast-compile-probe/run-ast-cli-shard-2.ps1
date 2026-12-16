param(
    [string]$CompilerPath,
    [string]$OnlyFixture
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'cli-common.ps1')
$context = Get-AstCliContext -ProbeRoot $PSScriptRoot -ProbeScriptRoot $PSScriptRoot -CompilerPath $CompilerPath
$output = Join-Path $context.OutputRoot ('ast-cli-shard-2/' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $output | Out-Null
Write-AstCliCheckpoint 'shard-2-start'

function Invoke-Fixture([string]$name, [string[]]$expected, [string]$workingDirectory = '') {
    if (-not [string]::IsNullOrWhiteSpace($OnlyFixture) -and $OnlyFixture -ne $name) { return }
    $directory = Join-Path $output $name
    dotnet $context.Compiler ast-compile (Join-Path $PSScriptRoot "$name.xps") -o $directory
    if ($LASTEXITCODE -ne 0) { throw "Shard 2 compilation failed: $name" }
    $assemblyPath = Join-Path $directory 'Generated.dll'
    $run = Invoke-BoundedDotnetRun @($assemblyPath) 120000 $workingDirectory
    $result = $run.Output -split "`r?`n" | Where-Object { $_.Length -gt 0 }
    $runExitCode = $run.ExitCode
    if ($run.TimedOut) { throw "Shard 2 execution timed out: $name`n$($run.Output)" }
    if ($runExitCode -ne 0 -or ($result -join "`n") -ne ($expected -join "`n")) {
        throw "Shard 2 output mismatch: $name`n$($result -join "`n")"
    }
    Write-Host "AST_CLI_SHARD_2_FIXTURE_OK=$name"
}

Write-AstCliCheckpoint 'shard-2-array-batch'
Invoke-Fixture 'array-storage-bounds' @('ARRAY_STORAGE_BOUNDS_OK')
Invoke-Fixture 'array-storage-parity' @('-3', '-1', '7', 'ARRAY_STORAGE_PARITY_OK')
Invoke-Fixture 'date-runtime-api-next' @('DATE_RUNTIME_API_OK')
Invoke-Fixture 'json-array-legacy-spelling-next' @('AST_JSON_ARRAY_CANONICAL_OK')
Invoke-Fixture 'nonzero-array' @('10', '30')
Invoke-Fixture 'redim-array' @('2', '9', '9')
Invoke-Fixture 'array-parameter-runtime-next' @('41:-2:0')
Invoke-Fixture 'method-array-runtime-next' @('43:-3:-1')
Invoke-Fixture 'module-array-default-private-next' @('MODULE_DEFAULT_PRIVATE_ARRAY_OK')
Invoke-Fixture 'procedure-array-deferred' @('7')
Invoke-Fixture 'constructor-array-runtime-next' @('42:-1:1')

Write-AstCliCheckpoint 'shard-2-core-operators'
Invoke-Fixture 'operators-core' @('POW=8', 'INTDIV=2', 'MOD=2', 'XORBOOL=True', 'EQVBOOL=True', 'IMPBOOL=False', 'ANDBITS=0', 'ORBITS=15', 'XORBITS=255', 'LIKE_BINARY=OK', 'LIKE_DIGITS=OK', 'NOTBITS=-4')
Write-AstCliCheckpoint 'shard-2-arrays'
Invoke-Fixture 'array-storage' @('1', '0', '1', 'True', 'True')
Invoke-Fixture 'multidimensional-erase-runtime' @('MULTIDIMENSIONAL_ERASE_RUNTIME=OK')
Write-AstCliCheckpoint 'shard-2-file-runtime'
Invoke-Fixture 'file-runtime-next' @('FILE_RUNTIME_OK')
Write-AstCliCheckpoint 'shard-2-file-aliases'
Invoke-Fixture 'file-exists-aliases-next' @('FILE_EXISTS_ALIASES_AST_OK')
Write-AstCliCheckpoint 'shard-2-file-binary'
Invoke-Fixture 'file-get-next' @('FILE_GET_OK')
Write-AstCliCheckpoint 'shard-2-runtime-globals'
$env:XPSCRIPT_RUNTIME_IDENTITY = 'identity-ok'
$globalsDirectory = Join-Path $output 'runtime-globals-next'
dotnet $context.Compiler ast-compile (Join-Path $PSScriptRoot 'runtime-globals-next.xps') -o $globalsDirectory
if ($LASTEXITCODE -ne 0) { throw 'Shard 2 runtime-globals compilation failed.' }
$globalsResult = @(dotnet (Join-Path $globalsDirectory 'Generated.dll'))
if ($LASTEXITCODE -ne 0 -or ($globalsResult -join "`n") -notmatch 'ENVIRON_READ=True' -or ($globalsResult -join "`n") -notmatch 'COMMAND_READ=True' -or ($globalsResult -join "`n") -notmatch 'TICKCOUNT_READ=True' -or ($globalsResult -join "`n") -notmatch 'RUNTIME_GLOBALS_OK') {
    throw "Shard 2 runtime-globals output mismatch.`n$($globalsResult -join "`n")"
}
Write-Host 'AST_CLI_SHARD_2_FIXTURE_OK=runtime-globals-next'
Write-AstCliCheckpoint 'shard-2-file-input-record'
Invoke-Fixture 'file-input-record-next' @('FILE_INPUT_RECORD_OK')
Write-AstCliCheckpoint 'shard-2-directory-enumeration'
Invoke-Fixture 'dir-next' @('DIR_AST_OK')
Write-AstCliCheckpoint 'shard-2-file-lock'
Invoke-Fixture 'file-lock-next' @('FILE_LOCK_OK')
Write-AstCliCheckpoint 'shard-2-file-text'
Invoke-Fixture 'file-text-next' @('FILE_TEXT_OK')
Write-AstCliCheckpoint 'shard-2-option-charset'
Invoke-Fixture 'option-charset-utf8' @('OPTION_CHARSET_UTF8_OK')
Invoke-Fixture 'option-charset-latin1' @('OPTION_CHARSET_LATIN1_OK')
Invoke-Fixture 'option-charset-windows1252' @('OPTION_CHARSET_WINDOWS1252_OK')
$invalidCharset = dotnet $context.Compiler ast-compile (Join-Path $PSScriptRoot 'option-charset-invalid-error.xps') -o (Join-Path $output 'option-charset-invalid') --debug 2>&1 | Out-String
if ($LASTEXITCODE -eq 0 -or $invalidCharset -notmatch "Unsupported source charset 'not-a-real-encoding'") { throw "Invalid Option Charset diagnostic mismatch.`n$invalidCharset" }
Write-Host 'AST_CLI_SHARD_2_FIXTURE_OK=option-charset-invalid-error'
$charsetProbeInfo = [System.Diagnostics.ProcessStartInfo]::new((Get-Command pwsh).Source)
$charsetProbeInfo.UseShellExecute = $false
$charsetProbeInfo.RedirectStandardOutput = $true
$charsetProbeInfo.RedirectStandardError = $true
$charsetProbeInfo.WorkingDirectory = $context.Root
foreach ($argument in @('-NoProfile', '-File', (Join-Path $PSScriptRoot 'option-charset-source-encoding.ps1'), '-CompilerPath', $context.Compiler)) { [void]$charsetProbeInfo.ArgumentList.Add($argument) }
$charsetProbeProcess = [System.Diagnostics.Process]::new()
$charsetProbeProcess.StartInfo = $charsetProbeInfo
[void]$charsetProbeProcess.Start()
$charsetStdout = $charsetProbeProcess.StandardOutput.ReadToEndAsync()
$charsetStderr = $charsetProbeProcess.StandardError.ReadToEndAsync()
if (-not $charsetProbeProcess.WaitForExit(180000)) { $charsetProbeProcess.Kill($true); [void]$charsetProbeProcess.WaitForExit(5000); throw 'Option Charset source decoding/BOM/include probe timed out.' }
$charsetProbeOutput = $charsetStdout.Result + $charsetStderr.Result
if ($charsetProbeProcess.ExitCode -ne 0 -or $charsetProbeOutput -notmatch 'OPTION_CHARSET_SOURCE_ENCODING_OK') { throw "Option Charset source decoding/BOM/include probe failed.`n$charsetProbeOutput" }
$charsetProbeProcess.Dispose()
Write-Host 'AST_CLI_SHARD_2_FIXTURE_OK=option-charset-source-encoding'
Write-AstCliCheckpoint 'shard-2-file-missing-paths'
Invoke-Fixture 'file-missing-path-errors' @('FILE_MISSING_PATH_ERRORS_OK')
Write-AstCliCheckpoint 'shard-2-file-info'
Invoke-Fixture 'file-info-next' @('file-exists-aliases-next.xps', '.xps', 'True', 'False', 'True', 'True', 'ast-compile-probe', 'True', 'False', 'True', 'FILE_INFO_AST_OK')
Write-AstCliCheckpoint 'shard-2-file-copy-name'
Invoke-Fixture 'file-copy-name-next' @('FILE_COPY_NAME_AST_OK')
Write-AstCliCheckpoint 'shard-2-file-error-goto'
Invoke-Fixture 'file-error-goto-next' @('FILE_ERROR_GOTO_OK')
Write-AstCliCheckpoint 'shard-2-file-attributes'
Invoke-Fixture 'file-attributes-next' @('FILE_ATTRIBUTES_AST_OK') $PSScriptRoot
Write-AstCliCheckpoint 'shard-2-file-datetime'
Invoke-Fixture 'file-date-time-next' @('FILE_DATETIME_OK')
Write-AstCliCheckpoint 'shard-2-file-navigation'
Invoke-Fixture 'chdir-next' @('CHDIR_AST_OK')
Invoke-Fixture 'file-input-chars-next' @('FILE_INPUT_CHARS_OK')
Invoke-Fixture 'isdir-drive-next' @('ISDIR_DRIVE_OK')
Write-AstCliCheckpoint 'shard-2-static-storage'
Invoke-Fixture 'static-array' @('1', '2')
Invoke-Fixture 'static-list' @('1', '2')
Write-AstCliCheckpoint 'shard-2-array-batch'
Write-AstCliCheckpoint 'shard-2-complete'
