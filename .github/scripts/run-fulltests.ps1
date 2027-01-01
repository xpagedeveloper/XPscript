param(
  [ValidateSet('all','language','language-runtime','language-diagnostics','language-pipeline','language-functions','language-runtime-semantics','notes','runtime','runtime-http','runtime-core','runtime-data','runtime-objects','runtime-spreadsheet','platform','platform-maui','platform-maui-headless','archive')]
  [string] $Suite = 'all'
)

$ErrorActionPreference = 'Stop'
$isWindowsHost = [System.Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([System.Runtime.InteropServices.OSPlatform]::Windows)
$fullTestOutputRoot = if (-not [string]::IsNullOrWhiteSpace($env:XPSCRIPT_TEST_OUTPUT_ROOT)) {
  [System.IO.Path]::GetFullPath($env:XPSCRIPT_TEST_OUTPUT_ROOT)
} elseif (-not [string]::IsNullOrWhiteSpace($env:XPSCRIPT_TEMP_ROOT)) {
  Join-Path $env:XPSCRIPT_TEMP_ROOT 'fulltest-output'
} else {
  [System.IO.Path]::GetFullPath((Join-Path (Get-Location) 'out/fulltest'))
}
$env:XPSCRIPT_TEST_OUTPUT_ROOT = $fullTestOutputRoot
$fullTestTempRoot = Join-Path (Get-Location) 'out/fulltest-temp'
if ([string]::IsNullOrWhiteSpace($env:XPSCRIPT_TEMP_ROOT)) {
  $env:XPSCRIPT_TEMP_ROOT = $fullTestTempRoot
}
New-Item -ItemType Directory -Force -Path $env:XPSCRIPT_TEMP_ROOT | Out-Null
$compatibilityTempRoot = Join-Path $env:XPSCRIPT_TEMP_ROOT 'ast-compat-temp'
New-Item -ItemType Directory -Force -Path $compatibilityTempRoot | Out-Null
$env:XDG_DATA_HOME = Join-Path $compatibilityTempRoot 'xdg-data'
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = Join-Path $compatibilityTempRoot 'bundle-extract'
New-Item -ItemType Directory -Force -Path $env:XDG_DATA_HOME,$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR | Out-Null
$compilerDll = (Resolve-Path './src/XPScript.Compiler/bin/Release/net10.0/xpscriptc.dll').Path
New-Item -ItemType Directory -Force -Path $fullTestOutputRoot | Out-Null
$runtimeTimeoutMilliseconds = 50000
$compileTimeoutMilliseconds = if ($isWindowsHost) { 180000 } else { 60000 }

function Invoke-Bounded([string] $fileName, [string[]] $arguments, [int] $timeoutMilliseconds, [string] $label) {
  $p = [System.Diagnostics.Process]::new()
  try {
    $startedAt = [DateTimeOffset]::UtcNow
    $timer = [System.Diagnostics.Stopwatch]::StartNew()
    Write-Host "FULLTEST_PROCESS_START label=$label timeout_ms=$timeoutMilliseconds utc=$($startedAt.ToString('O'))"
    $startInfo = [System.Diagnostics.ProcessStartInfo]::new($fileName)
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $startInfo.Arguments = ($arguments | ForEach-Object {
      $argument = [string]$_
      if (!$argument.Length -or $argument -match '[\s"]') {
        '"' + [regex]::Replace($argument, '(\\*)("|$)', {
          param($match)
          $slashes = $match.Groups[1].Value
          $slashes + $slashes + $(if ($match.Groups[2].Value) { '\"' })
        }) + '"'
      } else { $argument }
    }) -join ' '
    $p.StartInfo = $startInfo
    [void]$p.Start()
    $stdoutTask = $p.StandardOutput.ReadToEndAsync()
    $stderrTask = $p.StandardError.ReadToEndAsync()
    Write-Host "FULLTEST_PROCESS_PID label=$label pid=$($p.Id)"
    $lastProgress = ''
    $nextProgressMilliseconds = 30000
    while (-not $p.HasExited -and $timer.ElapsedMilliseconds -lt $timeoutMilliseconds) {
      if ($timer.ElapsedMilliseconds -ge $nextProgressMilliseconds) {
        $recent = @($stdoutTask.IsCompleted, $stderrTask.IsCompleted) -join ','
        if ($recent -and $recent -ne $lastProgress) {
          Write-Host "FULLTEST_PROCESS_PROGRESS pid=$($p.Id) elapsed_ms=$($timer.ElapsedMilliseconds)"
          Write-Host $recent
          $lastProgress = $recent
        }
        $nextProgressMilliseconds += 30000
      }
      [void] $p.WaitForExit(100)
    }
    if (-not $p.HasExited) {
      $timer.Stop()
      Write-Host "FULLTEST_PROCESS_TIMEOUT label=$label pid=$($p.Id) elapsed_ms=$($timer.ElapsedMilliseconds)"
      try { $p.Kill($true) } catch { Write-Warning "Failed to kill ${label}: $_" }
      [void] $p.WaitForExit(10000)
      try { Write-Host $stdoutTask.GetAwaiter().GetResult() } catch { }
      try { Write-Host $stderrTask.GetAwaiter().GetResult() } catch { }
      # ErrorActionPreference is Stop: report only after terminating the child.
      Write-Error "FULLTEST_TIMEOUT: $label (pid=$($p.Id))" -ErrorAction Continue
      exit 124
    }
    $p.WaitForExit()
    $timer.Stop()
    $exitCode = $p.ExitCode
    Write-Host "FULLTEST_PROCESS_EXIT label=$label pid=$($p.Id) exit_code=$exitCode elapsed_ms=$($timer.ElapsedMilliseconds)"
    $stdout = $stdoutTask.GetAwaiter().GetResult()
    $stderr = $stderrTask.GetAwaiter().GetResult()
    if ($stdout) { Write-Host $stdout.TrimEnd() }; if ($stderr) { Write-Host $stderr.TrimEnd() }
    return [pscustomobject]@{ ExitCode = $exitCode; Output = $stdout + $stderr }
  } finally {
    $p.Dispose()
  }
}
function Compile-Xps([string] $source, [string] $name) {
  $outputPath = Join-Path $fullTestOutputRoot $name
  Write-Host "FULLTEST_COMPILE=$name"
  $r = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile',$source,'-o',$outputPath,'--runtime=false','--debug') $compileTimeoutMilliseconds "compile $source"
  if ($r.ExitCode -ne 0) { exit $r.ExitCode }
}
function Invoke-CompiledXps([string] $name, [string[]] $arguments, [string] $label) {
  $assembly = (Resolve-Path (Join-Path (Join-Path $fullTestOutputRoot $name) 'Generated.dll')).Path
  return Invoke-Bounded 'dotnet' (@($assembly) + $arguments) $runtimeTimeoutMilliseconds $label
}
function Run-Xps([string] $source, [string] $name, [string[]] $arguments = @()) {
  Compile-Xps $source $name
  Write-Host "FULLTEST_RUN=$name"
  $r = Invoke-CompiledXps $name $arguments "run $source"
  if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  return $r
}
function Expect-XpsFailure([string] $name, [string[]] $arguments, [string] $label) {
  $r = Invoke-CompiledXps $name $arguments "security $label"
  if ($r.ExitCode -eq 0) { throw "Security probe unexpectedly succeeded: $label" }
  if ([string]::IsNullOrWhiteSpace($r.Output)) { throw "Security probe returned no diagnostic: $label" }
  if ($r.Output -match 'SharpCompress') { throw "Security diagnostic exposed implementation detail: $label" }
  if ($name.StartsWith('archive-', [StringComparison]::Ordinal) -and $r.Output -match 'Archive file was not found') {
    throw "Archive security fixture was not found: $label"
  }
}
function Should-Run([string] $name) {
  if ($name -eq 'notes' -and ($env:GITHUB_ACTIONS -eq 'true' -or -not $isWindowsHost)) { return $false }
  return $Suite -eq 'all' -or $Suite -eq $name -or ($name -eq 'platform' -and $Suite -eq 'platform-maui')
}
function Should-RunRuntimeSection([string] $section) {
  return $Suite -eq 'all' -or $Suite -eq 'runtime' -or $Suite -eq "runtime-$section"
}

function Invoke-MauiRegression([string] $arguments, [string] $expectedMarker, [string] $label, [string[]] $additionalMarkers = @()) {
  Write-Host "BEGIN $label"
  $result = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--',$arguments,'--debug') $compileTimeoutMilliseconds $label
  $missingMarkers = @($expectedMarker) + $additionalMarkers | Where-Object { $result.Output -notmatch [regex]::Escape($_) }
  if ($result.ExitCode -ne 0 -or $result.TimedOut -or $missingMarkers.Count -gt 0) {
    throw "$label failed (src/XPScript.Compiler/MauiWindowsProgramSource.cs, tests/ast-compile-probe/Program.cs).`n$($result.Output)"
  }
  Write-Host "END $label"
}

function Invoke-MauiNativeSmoke([string[]] $arguments, [string[]] $expectedMarkers, [string] $label) {
  if ($script:mauiNativeDesktopLocked) {
    $script:mauiNativeSkippedCount++
    Write-Host "MAUI_NATIVE_SMOKE_SKIPPED label=$label reason=desktop-locked"
    return
  }
  Write-Host "BEGIN $label"
  $result = Invoke-Bounded 'dotnet' $arguments $compileTimeoutMilliseconds $label
  $missingMarkers = @($expectedMarkers | Where-Object { $result.Output -notmatch [regex]::Escape($_) })
  if ($result.ExitCode -ne 0 -or $result.TimedOut -or $missingMarkers.Count -gt 0) {
    if ($result.Output -match 'requires an unlocked interactive Windows desktop') {
      $script:mauiNativeDesktopLocked = $true
      $script:mauiNativeSkippedCount++
      $script:mauiNativeDesktopBlocker = $result.Output
      Write-Host "MAUI_NATIVE_SMOKE_SKIPPED label=$label reason=desktop-locked"
      Write-Host 'MAUI_NATIVE_DESKTOP_LOCKED=true; skipping remaining native UIA launches'
      return
    }
    $failure = "$label failed (exit=$($result.ExitCode), timeout=$($result.TimedOut), missing=$($missingMarkers -join ', ')).`n$($result.Output)"
    $script:mauiNativeFailures.Add($failure)
    Write-Host "MAUI_NATIVE_SMOKE_FAILED label=$label"
    return
  }
  Write-Host "END $label"
}

function Test-ArchiveReadOnlyBzip2 {
  # BZip2("archive-read-only-format"), generated with Python's standard bz2
  # implementation. Keep the fixture independent of the reader under test
  # and of externally installed compression tools.
  $fixtureRoot = Join-Path $fullTestOutputRoot 'archive-read-only-fixtures'
  New-Item -ItemType Directory -Force -Path $fixtureRoot | Out-Null
  $fixture = Join-Path $fixtureRoot 'payload.txt.bz2'
  $extracted = Join-Path $fixtureRoot 'bzip2-extracted.txt'
  [System.IO.File]::WriteAllBytes($fixture, [Convert]::FromBase64String('QlpoOTFBWSZTWdnh4/MAAAIRgAACL2eVICAAIo9TI0ZPKFMABNEz2MnaEcksn9AyCvi7kinChIbPDx+Y'))
  if (Test-Path -LiteralPath $extracted) { Remove-Item -LiteralPath $extracted -Force }
  $result = Run-Xps ./demo/archive/archive-read-only-format-regression.xps archive-read-only-format-regression @($fixture, $extracted)
  if ($result.Output -notmatch 'ARCHIVE_READ_ONLY_FORMAT=OK') { throw 'Archive BZip2 read-only regression did not complete.' }
  if ((Get-Content -LiteralPath $extracted -Raw) -cne 'archive-read-only-format') { throw 'Archive BZip2 extraction payload mismatch.' }
}

if (Should-RunRuntimeSection 'spreadsheet') {
  $baselineRef = $env:XPSCRIPT_SPREADSHEET_REFERENCE_BASELINE_REF
  if ([string]::IsNullOrWhiteSpace($baselineRef)) {
    if (-not [string]::IsNullOrWhiteSpace($env:TEST_BASELINE_REF)) { throw "Unexpected TEST_BASELINE_REF value: $($env:TEST_BASELINE_REF)" }
    Write-Host 'FULLTEST_RUNNER_SPREADSHEET_BASELINE_SKIPPED=OK'
    Write-Host 'AST_SPREADSHEET_PINNED_REFERENCE_PARITY_SKIPPED=BASELINE_NOT_CONFIGURED'
  } else {
    Write-Host 'BEGIN FullTest runner configured Spreadsheet baseline guard'
    if ($baselineRef -notmatch '^[0-9a-fA-F]{40}$') { throw "Invalid AST compatibility baseline commit: $baselineRef" }
    $runtimeRunnerProbe = Invoke-Bounded 'pwsh' @('-NoProfile','-Command', "`$baselineRef = '$baselineRef'; if (`$baselineRef -notmatch '^[0-9a-fA-F]{40}$') { throw 'Invalid AST compatibility baseline commit' }; 'FULLTEST_RUNNER_SPREADSHEET_BASELINE_GUARD_OK'") 30000 'FullTest runner configured Spreadsheet baseline guard'
    if ($runtimeRunnerProbe.ExitCode -ne 0 -or $runtimeRunnerProbe.Output -notmatch 'FULLTEST_RUNNER_SPREADSHEET_BASELINE_GUARD_OK') {
      throw "FullTest runner configured Spreadsheet baseline guard failed.`n$($runtimeRunnerProbe.Output)"
    }
    Write-Host 'END FullTest runner configured Spreadsheet baseline guard'
  }
}

$runLanguageRuntime = $Suite -eq 'all' -or $Suite -eq 'language-runtime' -or
  ($Suite -eq 'language' -and $env:XPSCRIPT_LANGUAGE_RUNTIME_EXTERNAL -ne 'true')

if ($runLanguageRuntime) {
  Write-Host 'BEGIN AST debugger source map, breakpoints, stepping and value history'
  $astDebuggerRestore = Invoke-Bounded 'dotnet' @('restore','./tests/DebuggerCoreProbe/DebuggerCoreProbe.csproj') 300000 'AST debugger probe NuGet restore'
  if ($astDebuggerRestore.ExitCode -ne 0 -or $astDebuggerRestore.TimedOut) {
    throw "AST debugger probe NuGet restore failed.`n$($astDebuggerRestore.Output)"
  }
  $astDebugger = Invoke-Bounded 'dotnet' @('run','--project','./tests/DebuggerCoreProbe/DebuggerCoreProbe.csproj','-c','Release','--no-restore') 300000 'AST debugger runtime regression'
  if ($astDebugger.ExitCode -ne 0 -or $astDebugger.Output -notmatch 'DebuggerCoreProbe passed\.') {
    throw "AST debugger runtime regression failed.`n$($astDebugger.Output)"
  }
  Write-Host 'END AST debugger source map, breakpoints, stepping and value history'
  Write-Host 'BEGIN documented reference runtime callable batch'
  $referenceRuntimeBatch = Run-Xps './samples/reference-runtime-batch1.xps' 'reference-runtime-batch1'
  $expectedReferenceRuntimeBatch = @(
    'INSTRB=3', 'LEFTB=abc', 'RIGHTB=def', 'MIDB=bcd', 'STRLEFT=one', 'STRLEFTBACK=one/two',
    'STRRIGHT=two/three', 'STRRIGHTBACK=three', 'STRTOKEN=two', 'LSET=abc  !', 'RSET=  abc!',
    'UCHR=☃', 'UNI=65', 'CVDATE=2026', 'ISLIST=True', 'ISUNKNOWN=True', 'ISNUMERIC=True',
    'REGEXVALIDATE=True', 'REGEXINVALID=False', 'REGEXMATCHV=12,345,7', 'REGEXMATCHS=9,88',
    'B64ENC=RnJlZHJpaw==', 'B64DEC=Fredrik'
  ) -join [Environment]::NewLine
  if ($referenceRuntimeBatch.Output.Trim() -cne $expectedReferenceRuntimeBatch) {
    throw "Documented callable runtime batch output mismatch for ./samples/reference-runtime-batch1.xps.`n$($referenceRuntimeBatch.Output)"
  }
  $referenceRuntimeBatchMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=reference-runtime-batch1') $compileTimeoutMilliseconds 'Documented callable batch 1 CLI/MCP runtime parity'
  if ($referenceRuntimeBatchMcp.ExitCode -ne 0 -or $referenceRuntimeBatchMcp.TimedOut -or $referenceRuntimeBatchMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=reference-runtime-batch1') { throw "Documented callable batch 1 CLI/MCP runtime parity failed (samples/reference-runtime-batch1.xps).`n$($referenceRuntimeBatchMcp.Output)" }
  Write-Host 'REFERENCE_RUNTIME_BATCH_OK'
  Write-Host 'END documented reference runtime callable batch'
  Write-Host 'BEGIN additional documented built-in runtime batch'
  $referenceRuntimeBatch2 = Run-Xps './samples/reference-runtime-batch2.xps' 'reference-runtime-batch2'
  $expectedReferenceRuntimeBatch2 = @(
    'CCUR=12', 'FIX_POSITIVE=3', 'FIX_NEGATIVE=-3', 'FIX_INTEGER=4', 'LTRIM=[x ]', 'RTRIM=[ x]', 'LTRIM_TAB_NEWLINE=True', 'RTRIM_TAB_NEWLINE=True', 'LTRIM_ALL_WHITESPACE=True', 'RTRIM_ALL_WHITESPACE=True', 'STRREVERSE=cba', 'ASC=65', 'STRPOS= 42', 'STRNEG=-42', 'STRZERO=[ 0]', 'NOW_ISDATE=True'
  ) -join [Environment]::NewLine
  if ($referenceRuntimeBatch2.Output.Trim() -cne $expectedReferenceRuntimeBatch2) {
    throw "Documented built-in runtime batch output mismatch for ./samples/reference-runtime-batch2.xps.`n$($referenceRuntimeBatch2.Output)"
  }
  foreach ($ascFailure in @(@('asc-empty-error', 'empty string'), @('asc-null-error', 'NULL'))) {
    $fixture = [string]$ascFailure[0]
    $label = [string]$ascFailure[1]
    Compile-Xps "./tests/ast-compile-probe/$fixture.xps" $fixture
    $ascRuntime = Invoke-CompiledXps $fixture @() "Asc $label input runtime error"
    if ($ascRuntime.ExitCode -eq 0) { throw "Asc accepted the invalid $label input (tests/ast-compile-probe/$fixture.xps:5).`n$($ascRuntime.Output)" }
  }
  Write-Host 'ASC_INVALID_INPUT_ERRORS_OK'
  foreach ($fixture in @('asc-empty-error', 'asc-null-error')) {
    $ascMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', "--fixture-only=$fixture") $compileTimeoutMilliseconds "MCP Asc runtime error $fixture"
    if ($ascMcp.ExitCode -ne 0 -or $ascMcp.Output -notmatch "MCP_FOCUSED_RUNTIME_OK fixture=$fixture") { throw "Asc invalid-input CLI/MCP runtime parity failed (tests/ast-compile-probe/$fixture.xps).`n$($ascMcp.Output)" }
  }
  Write-Host 'REFERENCE_RUNTIME_BATCH2_OK'
  Write-Host 'BEGIN Sqr negative input runtime contract'
  Compile-Xps './tests/ast-compile-probe/sqr-negative-error.xps' 'sqr-negative-error'
  $sqrNegative = Invoke-CompiledXps 'sqr-negative-error' @() 'Sqr negative input runtime error'
  if ($sqrNegative.ExitCode -eq 0 -or $sqrNegative.Output -notmatch 'Invalid procedure call or argument') {
    throw "Sqr(-1) did not raise the documented invalid-argument error (tests/ast-compile-probe/sqr-negative-error.xps:2).`n$($sqrNegative.Output)"
  }
  $sqrNegativeMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=sqr-negative-error') $compileTimeoutMilliseconds 'Sqr negative input CLI/MCP runtime parity'
  if ($sqrNegativeMcp.ExitCode -ne 0 -or $sqrNegativeMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=sqr-negative-error') {
    throw "Sqr negative input CLI/MCP runtime parity failed (tests/ast-compile-probe/sqr-negative-error.xps:2).`n$($sqrNegativeMcp.Output)"
  }
  Write-Host 'SQR_NEGATIVE_RUNTIME_ERROR_OK'
  Write-Host 'END Sqr negative input runtime contract'
  Write-Host 'BEGIN documented date/time built-in CLI/MCP parity'
  $dateTimeFixtures = @(
    @{ Name = 'date-runtime-api'; Source = './tests/ast-compile-probe/date-runtime-api-next.xps'; Expected = @('DATE_RUNTIME_API_OK') },
    @{ Name = 'date-builtins-next'; Source = './tests/ast-compile-probe/date-builtins-next.xps'; Expected = @('DATE_BUILTINS_OK') },
    @{ Name = 'date-parts-next'; Source = './tests/ast-compile-probe/date-parts-next.xps'; Expected = @('DATE_PARTS_OK') },
    @{ Name = 'date-values'; Source = './tests/ast-compile-probe/date-values-next.xps'; Expected = @('DATE_VALUES_OK') },
    @{ Name = 'time-parts-next'; Source = './tests/ast-compile-probe/time-parts-next.xps'; Expected = @('TIME_PARTS_OK') }
  )
  foreach ($dateTimeFixture in $dateTimeFixtures) {
    $fixture = [string]$dateTimeFixture.Name
    $source = [string]$dateTimeFixture.Source
    $expectedOutput = @($dateTimeFixture.Expected) -join [Environment]::NewLine
    Compile-Xps $source $fixture
    $dateTimeCli = Invoke-CompiledXps $fixture @() "date/time built-in CLI runtime $fixture"
    if ($dateTimeCli.ExitCode -ne 0 -or $dateTimeCli.Output.Trim() -cne $expectedOutput) {
      throw "Date/time built-in CLI runtime mismatch ($source).`n$($dateTimeCli.Output)"
    }
    $dateTimeMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', "--fixture-only=$fixture") $compileTimeoutMilliseconds "date/time built-in CLI/MCP parity $fixture"
    if ($dateTimeMcp.ExitCode -ne 0 -or $dateTimeMcp.Output -notmatch "MCP_FOCUSED_RUNTIME_OK fixture=$fixture") {
      throw "Date/time built-in CLI/MCP parity failed ($source).`n$($dateTimeMcp.Output)"
    }
  }
  Write-Host 'DATE_TIME_BUILTINS_CLI_MCP_OK'
  Write-Host 'END documented date/time built-in CLI/MCP parity'
  Write-Host 'BEGIN CCur four-place rounding and CLI/MCP runtime regression'
  $ccurRuntime = Run-Xps './samples/ccur-currency-rounding.xps' 'ccur-currency-rounding'
  $expectedCCurRuntime = @('CCUR_POSITIVE_PRECISION=True', 'CCUR_NEGATIVE_PRECISION=True', 'CCUR_TIES_TO_EVEN=True', 'CCUR_STRING=True', 'CCUR_EMPTY=True', 'CCUR_CONSTANT=True', 'CCUR_CURRENCY_BOUNDARIES=True', 'CCUR_TYPE=CURRENCY') -join [Environment]::NewLine
  if ($ccurRuntime.ExitCode -ne 0 -or $ccurRuntime.Output.Trim() -cne $expectedCCurRuntime) { throw "CCur currency rounding CLI regression failed (samples/ccur-currency-rounding.xps:4).`n$($ccurRuntime.Output)" }
  $ccurRuntimeMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=ccur-currency-rounding') $compileTimeoutMilliseconds 'CCur CLI/MCP runtime parity'
  if ($ccurRuntimeMcp.ExitCode -ne 0 -or $ccurRuntimeMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=ccur-currency-rounding') { throw "CCur CLI/MCP runtime parity failed.`n$($ccurRuntimeMcp.Output)" }
  $currencyIntegralRuntime = Run-Xps './tests/ast-compile-probe/currency-integral-interop.xps' 'currency-integral-interop'
  if ($currencyIntegralRuntime.ExitCode -ne 0 -or $currencyIntegralRuntime.Output.Trim() -cne 'CURRENCY_INTEGRAL_INTEROP_OK') { throw "Currency/integer interoperability CLI regression failed (tests/ast-compile-probe/currency-integral-interop.xps:4).`n$($currencyIntegralRuntime.Output)" }
  Write-Host 'BEGIN initialized module Date ByRef runtime regression'
  $moduleDateByRefRuntime = Run-Xps './tests/ast-compile-probe/initialized-module-date-next.xps' 'initialized-module-date-next'
  if ($moduleDateByRefRuntime.ExitCode -ne 0 -or $moduleDateByRefRuntime.Output.Trim() -cne 'INITIALIZED_MODULE_DATE_BYREF_OK') { throw "Initialized module Date ByRef regression failed (tests/ast-compile-probe/initialized-module-date-next.xps:10).`n$($moduleDateByRefRuntime.Output)" }
  $moduleDateByRefMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=initialized-module-date-next') $compileTimeoutMilliseconds 'Initialized module Date ByRef CLI/MCP runtime parity'
  if ($moduleDateByRefMcp.ExitCode -ne 0 -or $moduleDateByRefMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=initialized-module-date-next') { throw "Initialized module Date ByRef CLI/MCP parity failed.`n$($moduleDateByRefMcp.Output)" }
  Write-Host 'INITIALIZED_MODULE_DATE_BYREF_OK'
  Write-Host 'END initialized module Date ByRef runtime regression'
  foreach ($overflowCase in @(@('ccur-overflow','positive'), @('ccur-negative-overflow','negative'))) {
    $fixture = [string]$overflowCase[0]
    $sign = [string]$overflowCase[1]
    Compile-Xps "./tests/ast-compile-probe/$fixture.xps" $fixture
    $ccurOverflow = Invoke-CompiledXps $fixture @() "CCur $sign Currency range runtime error"
    if ($ccurOverflow.ExitCode -eq 0 -or $ccurOverflow.Output -notmatch 'Currency range') { throw "CCur $sign value outside the Currency range did not produce the documented runtime error (tests/ast-compile-probe/$fixture.xps:7).`n$($ccurOverflow.Output)" }
  }
  Write-Host 'CCUR_CURRENCY_ROUNDING_OK'
  Write-Host 'CCUR_CURRENCY_RANGE_ERROR_OK'
  Write-Host 'END CCur four-place rounding and CLI/MCP runtime regression'
  $referenceRuntimeBatch3 = Run-Xps './samples/reference-runtime-batch3.xps' 'reference-runtime-batch3'
  $expectedReferenceRuntimeBatch3 = @(
    'ABS_FRACTION=True', 'INT_NEGATIVE=-4', 'ROUND_DEFAULT=3', 'ROUND_DIGITS=True', 'ROUND_TIES_TO_EVEN=True', 'ROUND_NEGATIVE_PLACES=True', 'ROUND_FRACTIONAL_PLACES=True', 'FORMAT_DEFAULT=12345', 'FORMAT_MASK=012345'
  ) -join [Environment]::NewLine
  if ($referenceRuntimeBatch3.Output.Trim() -cne $expectedReferenceRuntimeBatch3) {
    throw "Documented numeric and formatting runtime batch output mismatch for ./samples/reference-runtime-batch3.xps.`n$($referenceRuntimeBatch3.Output)"
  }
  Write-Host 'REFERENCE_RUNTIME_BATCH3_OK'
  $referenceRuntimeBatch3Mcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=reference-runtime-batch3') $compileTimeoutMilliseconds 'Round CLI/MCP runtime parity'
  if ($referenceRuntimeBatch3Mcp.ExitCode -ne 0 -or $referenceRuntimeBatch3Mcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=reference-runtime-batch3') { throw "Round CLI/MCP runtime parity failed (samples/reference-runtime-batch3.xps).`n$($referenceRuntimeBatch3Mcp.Output)" }
  $referenceRuntimeBatch4 = Run-Xps './samples/reference-runtime-batch4.xps' 'reference-runtime-batch4'
  $expectedReferenceRuntimeBatch4 = @(
    'BASE64_ENCODE_CHARSET=QQA=', 'BASE64_DECODE_CHARSET=A', 'TOBASE64_CHARSET=QQA=', 'FROMBASE64_CHARSET=A'
  ) -join [Environment]::NewLine
  if ($referenceRuntimeBatch4.Output.Trim() -cne $expectedReferenceRuntimeBatch4) {
    throw "Documented Base64 charset runtime batch output mismatch for ./samples/reference-runtime-batch4.xps.`n$($referenceRuntimeBatch4.Output)"
  }
  Write-Host 'REFERENCE_RUNTIME_BATCH4_OK'
  $referenceRuntimeBatch5 = Run-Xps './samples/reference-runtime-batch5.xps' 'reference-runtime-batch5'
  $expectedReferenceRuntimeBatch5 = @('TIMER_RANGE=True', 'TIMER_TYPE=SINGLE', 'RANDOMIZE_NO_SEED=True', 'RND_ZERO_REPEAT=True', 'RND_NEGATIVE_REPEAT=True', 'RND_POSITIVE_RANGE=True', 'RND_SEEDED_SEQUENCE=True', 'RND_SEEDED_NEXT=True', 'RND_NUMERIC_PROMOTION=True', 'RND_TYPE=SINGLE', 'RANDOMIZE_EXPLICIT_TIMER_REPLAY=True') -join [Environment]::NewLine
  if ($referenceRuntimeBatch5.Output.Trim() -cne $expectedReferenceRuntimeBatch5) {
    throw "Documented Rnd seed runtime batch output mismatch for ./samples/reference-runtime-batch5.xps.`n$($referenceRuntimeBatch5.Output)"
  }
  $referenceRuntimeBatch5Mcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=reference-runtime-batch5') $compileTimeoutMilliseconds 'Rnd CLI/MCP runtime parity'
  if ($referenceRuntimeBatch5Mcp.ExitCode -ne 0 -or $referenceRuntimeBatch5Mcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=reference-runtime-batch5') {
    throw "Documented Rnd seed CLI/MCP runtime parity failed (samples/reference-runtime-batch5.xps).`n$($referenceRuntimeBatch5Mcp.Output)"
  }
  Write-Host 'REFERENCE_RUNTIME_BATCH5_OK'
  $strCompare = Run-Xps './tests/ast-compile-probe/strcompare-runtime-next.xps' 'strcompare-runtime-next'
  $expectedStrCompare = @('STRCOMPARE_EQUAL=0', 'STRCOMPARE_ORDER=-1') -join [Environment]::NewLine
  if ($strCompare.Output.Trim() -cne $expectedStrCompare) {
    throw "StrCompare runtime output mismatch for ./tests/ast-compile-probe/strcompare-runtime-next.xps.`n$($strCompare.Output)"
  }
  Write-Host 'STRCOMPARE_RUNTIME_OK'
  Write-Host 'END additional documented built-in runtime batch'
  Write-Host 'BEGIN InstrB documented byte-position regression'
  $instrBRuntime = Run-Xps './tests/ast-compile-probe/instrb-runtime-next.xps' 'instrb-runtime-next'
  $expectedInstrB = @('INSTRB_DEFAULT=2', 'INSTRB_START=5', 'INSTRB_BYTE_POSITION=3', 'INSTRB_MISSING=0', 'INSTRB_EMPTY=4') -join [Environment]::NewLine
  if ($instrBRuntime.Output.Trim() -cne $expectedInstrB) {
    throw "InstrB byte-position regression failed for ./tests/ast-compile-probe/instrb-runtime-next.xps.`n$($instrBRuntime.Output)"
  }
  Write-Host 'INSTRB_BYTE_POSITION_OK'
  Write-Host 'END InstrB documented byte-position regression'
  Write-Host 'BEGIN RegexValidate and RegexMatch CLI/MCP runtime regression'
  $regexRuntime = Run-Xps './tests/ast-compile-probe/regex-runtime.xps' 'regex-runtime'
  if ($regexRuntime.ExitCode -ne 0 -or $regexRuntime.Output -notmatch 'REGEX_RUNTIME=OK' -or $regexRuntime.Output -notmatch 'REGEX_MAX_LENGTH=OK' -or $regexRuntime.Output -notmatch 'REGEX_NO_MATCH_EMPTY=OK') { throw "Regex runtime regression failed.`n$($regexRuntime.Output)" }
  $regexRuntimeMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=regex-runtime') $compileTimeoutMilliseconds 'Regex CLI/MCP runtime parity'
  if ($regexRuntimeMcp.ExitCode -ne 0 -or $regexRuntimeMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=regex-runtime') { throw "Regex CLI/MCP runtime parity failed.`n$($regexRuntimeMcp.Output)" }
  Compile-Xps './tests/ast-compile-probe/regex-invalid-pattern.xps' 'regex-invalid-pattern'
  $regexInvalidPattern = Invoke-CompiledXps 'regex-invalid-pattern' @() 'invalid Regex pattern runtime error'
  if ($regexInvalidPattern.ExitCode -eq 0 -or $regexInvalidPattern.Output -notmatch 'Regex pattern is invalid') { throw "Invalid Regex pattern did not produce the documented runtime error (tests/ast-compile-probe/regex-invalid-pattern.xps:4).`n$($regexInvalidPattern.Output)" }
  Compile-Xps './tests/ast-compile-probe/regex-pattern-too-long.xps' 'regex-pattern-too-long'
  $regexPatternTooLong = Invoke-CompiledXps 'regex-pattern-too-long' @() 'Regex maximum pattern length runtime error'
  if ($regexPatternTooLong.ExitCode -eq 0 -or $regexPatternTooLong.Output -notmatch 'at most 4096 characters') { throw "Regex pattern longer than 4096 characters did not produce the documented runtime error (tests/ast-compile-probe/regex-pattern-too-long.xps:11).`n$($regexPatternTooLong.Output)" }
  Compile-Xps './tests/ast-compile-probe/regex-control-character.xps' 'regex-control-character'
  $regexControlCharacter = Invoke-CompiledXps 'regex-control-character' @() 'Regex control character runtime error'
  if ($regexControlCharacter.ExitCode -eq 0 -or $regexControlCharacter.Output -notmatch 'contains a control character') { throw "Regex control character did not produce the documented runtime error (tests/ast-compile-probe/regex-control-character.xps:7).`n$($regexControlCharacter.Output)" }
  Compile-Xps './tests/ast-compile-probe/regex-timeout.xps' 'regex-timeout'
  $regexTimeout = Invoke-CompiledXps 'regex-timeout' @() 'Regex 250 ms timeout runtime error'
  if ($regexTimeout.ExitCode -eq 0 -or $regexTimeout.Output -notmatch '(?i)timed out|timeout') { throw "Regex matching did not enforce the documented timeout (tests/ast-compile-probe/regex-timeout.xps:12).`n$($regexTimeout.Output)" }
  foreach ($regexFailure in @(
      @{ Name = 'regex-invalid-pattern'; Label = 'invalid pattern' },
      @{ Name = 'regex-pattern-too-long'; Label = 'pattern length limit' },
      @{ Name = 'regex-control-character'; Label = 'control character' },
      @{ Name = 'regex-timeout'; Label = 'matching timeout' }
    )) {
    $regexFailureMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', "--fixture-only=$($regexFailure.Name)") $compileTimeoutMilliseconds "MCP Regex $($regexFailure.Label) runtime error"
    if ($regexFailureMcp.ExitCode -ne 0 -or $regexFailureMcp.Output -notmatch "MCP_FOCUSED_RUNTIME_OK fixture=$($regexFailure.Name)") { throw "MCP Regex $($regexFailure.Label) runtime error mismatch (tests/ast-compile-probe/$($regexFailure.Name).xps).`n$($regexFailureMcp.Output)" }
  }
  Write-Host 'REGEX_CLI_MCP_RUNTIME_OK'
  Write-Host 'REGEX_INVALID_PATTERN_ERROR_OK'
  Write-Host 'REGEX_PATTERN_LENGTH_LIMIT_OK'
  Write-Host 'REGEX_CONTROL_CHARACTER_LIMIT_OK'
  Write-Host 'REGEX_TIMEOUT_OK'
  Write-Host 'END RegexValidate and RegexMatch CLI/MCP runtime regression'
  Write-Host 'BEGIN scalar module initializer CLI/MCP runtime regression'
  $moduleInitializer = Run-Xps './samples/module-initializer-function-call.xps' 'module-initializer-function-call'
  $moduleInitializerOutput = $moduleInitializer.Output.Trim()
  if ($moduleInitializer.ExitCode -ne 0 -or $moduleInitializerOutput -ne [string]::Join([Environment]::NewLine, @('41','42','initialized','41','-41'))) { throw "Module initializer CLI runtime regression failed.`n$($moduleInitializer.Output)" }
  $moduleInitializerParity = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=module-initializer-function-call') $compileTimeoutMilliseconds 'Module initializer CLI/MCP runtime parity'
  if ($moduleInitializerParity.ExitCode -ne 0 -or $moduleInitializerParity.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=module-initializer-function-call') { throw "Module initializer CLI/MCP runtime parity failed.`n$($moduleInitializerParity.Output)" }
  Write-Host 'MODULE_INITIALIZER_CLI_MCP_RUNTIME_OK'
  Write-Host 'END scalar module initializer CLI/MCP runtime regression'
  Write-Host 'BEGIN scalar module initializer type diagnostic'
  $moduleInitializerTypeError = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/module-initializer-function-type-error.xps','-o',(Join-Path $fullTestOutputRoot 'module-initializer-function-type-error'),'--runtime=false','--debug') $compileTimeoutMilliseconds 'Module initializer function result type diagnostic'
  if ($moduleInitializerTypeError.ExitCode -eq 0 -or $moduleInitializerTypeError.Output -notmatch 'XPS2001') { throw 'Incompatible scalar module initializer function result was not rejected.' }
  $moduleInitializerTypeParity = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--diagnostic-fixture-only=module-initializer-function-type-error') $compileTimeoutMilliseconds 'Module initializer function CLI/MCP type diagnostic parity'
  if ($moduleInitializerTypeParity.ExitCode -ne 0 -or $moduleInitializerTypeParity.Output -notmatch 'MCP_FOCUSED_DIAGNOSTIC_OK fixture=module-initializer-function-type-error') { throw "Module initializer function CLI/MCP diagnostic parity failed.`n$($moduleInitializerTypeParity.Output)" }
  Write-Host 'MODULE_INITIALIZER_FUNCTION_TYPE_DIAGNOSTIC_OK'
  Write-Host 'BEGIN CORE_UNSUPPORTED_PARAMETER_CLI_MCP_DIAGNOSTIC'
  $unsupportedParameterDiagnostic = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--diagnostic-fixture-only=core-unsupported-parameter-error') $compileTimeoutMilliseconds 'Unsupported parameter CLI/MCP diagnostic parity'
  if ($unsupportedParameterDiagnostic.ExitCode -ne 0 -or $unsupportedParameterDiagnostic.TimedOut -or $unsupportedParameterDiagnostic.Output -notmatch 'MCP_FOCUSED_DIAGNOSTIC_OK fixture=core-unsupported-parameter-error') { throw "Unsupported parameter CLI/MCP diagnostic parity failed (tests/ast-compile-probe/core-unsupported-parameter-error.xps).`n$($unsupportedParameterDiagnostic.Output)" }
  Write-Host 'END CORE_UNSUPPORTED_PARAMETER_CLI_MCP_DIAGNOSTIC'
  Write-Host 'BEGIN EMPTY_STATEMENT_CLI_MCP_DIAGNOSTIC'
  $emptyStatementDiagnostic = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--diagnostic-fixture-only=colon-empty-statement-error') $compileTimeoutMilliseconds 'Empty statement CLI/MCP diagnostic parity'
  if ($emptyStatementDiagnostic.ExitCode -ne 0 -or $emptyStatementDiagnostic.TimedOut -or $emptyStatementDiagnostic.Output -notmatch 'MCP_FOCUSED_DIAGNOSTIC_OK fixture=colon-empty-statement-error') { throw "Empty statement CLI/MCP diagnostic parity failed (tests/ast-compile-probe/colon-empty-statement-error.xps).`n$($emptyStatementDiagnostic.Output)" }
  Write-Host 'END EMPTY_STATEMENT_CLI_MCP_DIAGNOSTIC'
  Write-Host 'END scalar module initializer type diagnostic'
  Write-Host 'BEGIN AST UIListView component row event runtime regression'
  $uiListViewEvents = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--ui-list-view-events-only','--debug') $compileTimeoutMilliseconds 'UIListView component construction, grid attachment, selection and click/double-click/right-click dispatch'
  if ($uiListViewEvents.ExitCode -ne 0 -or $uiListViewEvents.TimedOut -or $uiListViewEvents.Output -notmatch 'AST_UI_OPTIONS_CLEAR_OK' -or $uiListViewEvents.Output -notmatch 'AST_UI_LISTVIEW_NO_ROW_CLICK_PRESERVED_OK' -or $uiListViewEvents.Output -notmatch 'AST_UI_LISTVIEW_SELECTION_DATA_SYNC_OK' -or $uiListViewEvents.Output -notmatch 'AST_UI_LISTVIEW_FOCUS_KEY_EVENTS_OK' -or $uiListViewEvents.Output -notmatch 'AST_UI_LIST_VIEW_EVENT_DISPATCH_OK' -or $uiListViewEvents.Output -notmatch 'AST_UI_SERVER_LISTVIEW_POINTER_ROUTE_OK') { throw "UIListView component event regression failed (tests/ast-compile-probe/ui-list-view-event-dispatch.xps).`n$($uiListViewEvents.Output)" }
  $uiListViewCatalog = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--ui-listview-catalog-only','--debug') $compileTimeoutMilliseconds 'UIListView supported IntelliSense event catalog'
  if ($uiListViewCatalog.ExitCode -ne 0 -or $uiListViewCatalog.TimedOut -or $uiListViewCatalog.Output -notmatch 'AST_UI_LISTVIEW_EVENT_CATALOG_OK') { throw "UIListView compiler symbol catalog or strict AST applicability mismatch (src/XPScript.Compiler/AstUiFormSupport.cs, CompilerSymbolCatalog.cs).`n$($uiListViewCatalog.Output)" }
  Write-Host 'END AST UIListView component row event runtime regression'

  Write-Host 'BEGIN AST Exit Do nearest-loop runtime regression'
  $exitDo = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--exit-do-runtime-only') $compileTimeoutMilliseconds 'AST Exit Do nested-loop and error-flow regression'
  if ($exitDo.ExitCode -ne 0 -or $exitDo.Output -notmatch 'AST_EXIT_DO_RUNTIME_OK exit-do' -or
      $exitDo.Output -notmatch 'AST_EXIT_DO_RUNTIME_OK exit-do-error-flow' -or
      $exitDo.Output -notmatch 'AST_EXIT_DO_OUTSIDE_LOOP_REJECTED') { throw "AST Exit Do regression failed.`n$($exitDo.Output)" }
  Write-Host 'END AST Exit Do nearest-loop runtime regression'
  Write-Host 'BEGIN AST numbered On Error handler routing'
  $numberedErrorHandlers = Run-Xps ./tests/ast-compile-probe/on-error-numbered.xps on-error-numbered
  if ($numberedErrorHandlers.Output -notmatch '(?m)^MAIL-22\r?$' -or
      $numberedErrorHandlers.Output -notmatch '(?m)^TRAP-23\r?$' -or
      $numberedErrorHandlers.Output -notmatch '(?m)^AFTER-22\r?$' -or
      $numberedErrorHandlers.Output -notmatch '(?m)^AFTER-23\r?$') {
    throw "AST numbered On Error handler routing failed.`n$($numberedErrorHandlers.Output)"
  }
  Write-Host 'END AST numbered On Error handler routing'
  Write-Host 'BEGIN AST numbered handler GoSub loop CLI/MCP regression'
  $numberedGoSubLoop = Run-Xps ./tests/ast-compile-probe/on-error-numbered-gosub-loop.xps on-error-numbered-gosub-loop
  if ($numberedGoSubLoop.Output.Trim() -ne [string]::Join([Environment]::NewLine, @('AFTER-1','AFTER-2','2','NUMBERED_GOSUB_LOOP_OK'))) { throw "AST numbered handler across GoSub loop failed (tests/ast-compile-probe/on-error-numbered-gosub-loop.xps).`n$($numberedGoSubLoop.Output)" }
  $numberedGoSubLoopMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=on-error-numbered-gosub-loop') $compileTimeoutMilliseconds 'numbered handler GoSub loop CLI/MCP runtime parity'
  if ($numberedGoSubLoopMcp.ExitCode -ne 0 -or $numberedGoSubLoopMcp.TimedOut -or $numberedGoSubLoopMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=on-error-numbered-gosub-loop') { throw "AST numbered handler GoSub loop MCP runtime failed (tests/ast-compile-probe/on-error-numbered-gosub-loop.xps).`n$($numberedGoSubLoopMcp.Output)" }
  Write-Host 'END AST numbered handler GoSub loop CLI/MCP regression'
  Write-Host 'BEGIN AST numbered handler Exit ForAll CLI/MCP regression'
  $numberedExitForAll = Run-Xps ./tests/ast-compile-probe/on-error-numbered-exit-forall.xps on-error-numbered-exit-forall
  if ($numberedExitForAll.Output.Trim() -ne [string]::Join([Environment]::NewLine, @('0','1','NUMBERED_EXIT_FORALL_OK'))) { throw "AST numbered handler Exit ForAll regression failed (tests/ast-compile-probe/on-error-numbered-exit-forall.xps).`n$($numberedExitForAll.Output)" }
  $numberedExitForAllMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=on-error-numbered-exit-forall') $compileTimeoutMilliseconds 'numbered handler Exit ForAll CLI/MCP runtime parity'
  if ($numberedExitForAllMcp.ExitCode -ne 0 -or $numberedExitForAllMcp.TimedOut -or $numberedExitForAllMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=on-error-numbered-exit-forall') { throw "AST numbered handler Exit ForAll MCP runtime failed (tests/ast-compile-probe/on-error-numbered-exit-forall.xps).`n$($numberedExitForAllMcp.Output)" }
  Write-Host 'END AST numbered handler Exit ForAll CLI/MCP regression'
  Write-Host 'BEGIN AST nested handler error and Exit Do CLI/MCP regression'
  $nestedHandlerExitDo = Run-Xps ./tests/ast-compile-probe/nested-handler-exit-do.xps nested-handler-exit-do
  if ($nestedHandlerExitDo.Output.Trim() -ne [string]::Join([Environment]::NewLine, @('1','0','1','NESTED_HANDLER_EXIT_DO_OK'))) { throw "AST nested handler error with Exit Do regression failed (tests/ast-compile-probe/nested-handler-exit-do.xps).`n$($nestedHandlerExitDo.Output)" }
  $nestedHandlerExitDoMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=nested-handler-exit-do') $compileTimeoutMilliseconds 'nested handler error Exit Do CLI/MCP runtime parity'
  if ($nestedHandlerExitDoMcp.ExitCode -ne 0 -or $nestedHandlerExitDoMcp.TimedOut -or $nestedHandlerExitDoMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=nested-handler-exit-do') { throw "AST nested handler error Exit Do MCP runtime failed (tests/ast-compile-probe/nested-handler-exit-do.xps).`n$($nestedHandlerExitDoMcp.Output)" }
  Write-Host 'END AST nested handler error and Exit Do CLI/MCP regression'
  Write-Host 'BEGIN AST caller handler across GoSub call CLI/MCP regression'
  $callerHandlerGoSubCall = Run-Xps ./tests/ast-compile-probe/caller-handler-gosub-call.xps caller-handler-gosub-call
  if ($callerHandlerGoSubCall.Output.Trim() -ne [string]::Join([Environment]::NewLine, @('7101','1','CALLER_HANDLER_GOSUB_CALL_OK'))) { throw "AST caller handler across GoSub call regression failed (tests/ast-compile-probe/caller-handler-gosub-call.xps).`n$($callerHandlerGoSubCall.Output)" }
  $callerHandlerGoSubCallMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=caller-handler-gosub-call') $compileTimeoutMilliseconds 'caller handler across GoSub call CLI/MCP runtime parity'
  if ($callerHandlerGoSubCallMcp.ExitCode -ne 0 -or $callerHandlerGoSubCallMcp.TimedOut -or $callerHandlerGoSubCallMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=caller-handler-gosub-call') { throw "AST caller handler across GoSub call MCP runtime failed (tests/ast-compile-probe/caller-handler-gosub-call.xps).`n$($callerHandlerGoSubCallMcp.Output)" }
  Write-Host 'END AST caller handler across GoSub call CLI/MCP regression'
  Write-Host 'BEGIN AST GoTo with Resume Next CLI/MCP regression'
  $gotoOnErrorResumeNext = Run-Xps ./tests/ast-compile-probe/goto-on-error-resume-next.xps goto-on-error-resume-next
  if ($gotoOnErrorResumeNext.Output.Trim() -ne [string]::Join([Environment]::NewLine, @('11','GOTO_ON_ERROR_RESUME_NEXT_OK'))) { throw "AST GoTo with Resume Next regression failed (tests/ast-compile-probe/goto-on-error-resume-next.xps).`n$($gotoOnErrorResumeNext.Output)" }
  $gotoOnErrorResumeNextMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=goto-on-error-resume-next') $compileTimeoutMilliseconds 'GoTo with Resume Next CLI/MCP runtime parity'
  if ($gotoOnErrorResumeNextMcp.ExitCode -ne 0 -or $gotoOnErrorResumeNextMcp.TimedOut -or $gotoOnErrorResumeNextMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=goto-on-error-resume-next') { throw "AST GoTo with Resume Next MCP runtime failed (tests/ast-compile-probe/goto-on-error-resume-next.xps).`n$($gotoOnErrorResumeNextMcp.Output)" }
  Write-Host 'END AST GoTo with Resume Next CLI/MCP regression'
  Write-Host 'BEGIN AST GoTo with On Error GoTo handler CLI/MCP regression'
  $gotoOnErrorHandler = Run-Xps ./tests/ast-compile-probe/goto-on-error-handler.xps goto-on-error-handler
  if ($gotoOnErrorHandler.Output.Trim() -ne [string]::Join([Environment]::NewLine, @('11','GOTO_ON_ERROR_HANDLER_OK'))) { throw "AST GoTo with On Error GoTo handler regression failed (tests/ast-compile-probe/goto-on-error-handler.xps).`n$($gotoOnErrorHandler.Output)" }
  $gotoOnErrorHandlerMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=goto-on-error-handler') $compileTimeoutMilliseconds 'GoTo with On Error GoTo CLI/MCP runtime parity'
  if ($gotoOnErrorHandlerMcp.ExitCode -ne 0 -or $gotoOnErrorHandlerMcp.TimedOut -or $gotoOnErrorHandlerMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=goto-on-error-handler') { throw "AST GoTo with On Error GoTo MCP runtime failed (tests/ast-compile-probe/goto-on-error-handler.xps).`n$($gotoOnErrorHandlerMcp.Output)" }
  Write-Host 'END AST GoTo with On Error GoTo handler CLI/MCP regression'
  Write-Host 'BEGIN AST backward GoTo from error handler CLI/MCP regression'
  $gotoBackwardErrorHandler = Run-Xps ./tests/ast-compile-probe/goto-backward-error-handler.xps goto-backward-error-handler
  if ($gotoBackwardErrorHandler.Output.Trim() -ne [string]::Join([Environment]::NewLine, @('2','1','GOTO_BACKWARD_ERROR_HANDLER_OK'))) { throw "AST backward GoTo from error handler regression failed (tests/ast-compile-probe/goto-backward-error-handler.xps).`n$($gotoBackwardErrorHandler.Output)" }
  $gotoBackwardErrorHandlerMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=goto-backward-error-handler') $compileTimeoutMilliseconds 'backward GoTo from error handler CLI/MCP runtime parity'
  if ($gotoBackwardErrorHandlerMcp.ExitCode -ne 0 -or $gotoBackwardErrorHandlerMcp.TimedOut -or $gotoBackwardErrorHandlerMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=goto-backward-error-handler') { throw "AST backward GoTo from error handler MCP runtime failed (tests/ast-compile-probe/goto-backward-error-handler.xps).`n$($gotoBackwardErrorHandlerMcp.Output)" }
  Write-Host 'END AST backward GoTo from error handler CLI/MCP regression'
  Write-Host 'BEGIN AST caller Resume Next across GoSub in numeric For CLI/MCP regression'
  $gosubCallerResumeNextLoop = Run-Xps ./tests/ast-compile-probe/gosub-caller-resume-next-loop.xps gosub-caller-resume-next-loop
  if ($gosubCallerResumeNextLoop.Output.Trim() -ne [string]::Join([Environment]::NewLine, @('2','2','GOSUB_CALLER_RESUME_NEXT_LOOP_OK'))) { throw "AST caller Resume Next across GoSub in loop regression failed (tests/ast-compile-probe/gosub-caller-resume-next-loop.xps).`n$($gosubCallerResumeNextLoop.Output)" }
  $gosubCallerResumeNextLoopMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=gosub-caller-resume-next-loop') $compileTimeoutMilliseconds 'caller Resume Next across GoSub in loop CLI/MCP runtime parity'
  if ($gosubCallerResumeNextLoopMcp.ExitCode -ne 0 -or $gosubCallerResumeNextLoopMcp.TimedOut -or $gosubCallerResumeNextLoopMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=gosub-caller-resume-next-loop') { throw "AST caller Resume Next across GoSub in loop MCP runtime failed (tests/ast-compile-probe/gosub-caller-resume-next-loop.xps).`n$($gosubCallerResumeNextLoopMcp.Output)" }
  Write-Host 'END AST caller Resume Next across GoSub in numeric For CLI/MCP regression'
  Write-Host 'BEGIN AST On Error Resume Next across GoSub in numeric For CLI/MCP regression'
  $gosubCallerResumeNextForLoop = Run-Xps ./tests/ast-compile-probe/gosub-caller-resume-next-for-loop.xps gosub-caller-resume-next-for-loop
  if ($gosubCallerResumeNextForLoop.Output.Trim() -ne [string]::Join([Environment]::NewLine, @('2','GOSUB_CALLER_RESUME_NEXT_FOR_LOOP_OK'))) { throw "AST On Error Resume Next across GoSub in loop regression failed (tests/ast-compile-probe/gosub-caller-resume-next-for-loop.xps).`n$($gosubCallerResumeNextForLoop.Output)" }
  $gosubCallerResumeNextForLoopMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=gosub-caller-resume-next-for-loop') $compileTimeoutMilliseconds 'On Error Resume Next across GoSub in numeric For CLI/MCP runtime parity'
  if ($gosubCallerResumeNextForLoopMcp.ExitCode -ne 0 -or $gosubCallerResumeNextForLoopMcp.TimedOut -or $gosubCallerResumeNextForLoopMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=gosub-caller-resume-next-for-loop') { throw "AST On Error Resume Next across GoSub in loop MCP runtime failed (tests/ast-compile-probe/gosub-caller-resume-next-for-loop.xps).`n$($gosubCallerResumeNextForLoopMcp.Output)" }
  Write-Host 'END AST On Error Resume Next across GoSub in numeric For CLI/MCP regression'
  Write-Host 'BEGIN AST On Error Resume Next across GoSub in ForAll CLI/MCP regression'
  $gosubCallerResumeNextForAllLoop = Run-Xps ./tests/ast-compile-probe/gosub-caller-resume-next-forall-loop.xps gosub-caller-resume-next-forall-loop
  if ($gosubCallerResumeNextForAllLoop.Output.Trim() -ne [string]::Join([Environment]::NewLine, @('2','GOSUB_CALLER_RESUME_NEXT_FORALL_LOOP_OK'))) { throw "AST On Error Resume Next across GoSub in ForAll regression failed (tests/ast-compile-probe/gosub-caller-resume-next-forall-loop.xps).`n$($gosubCallerResumeNextForAllLoop.Output)" }
  $gosubCallerResumeNextForAllLoopMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=gosub-caller-resume-next-forall-loop') $compileTimeoutMilliseconds 'On Error Resume Next across GoSub in ForAll CLI/MCP runtime parity'
  if ($gosubCallerResumeNextForAllLoopMcp.ExitCode -ne 0 -or $gosubCallerResumeNextForAllLoopMcp.TimedOut -or $gosubCallerResumeNextForAllLoopMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=gosub-caller-resume-next-forall-loop') { throw "AST On Error Resume Next across GoSub in ForAll MCP runtime failed (tests/ast-compile-probe/gosub-caller-resume-next-forall-loop.xps).`n$($gosubCallerResumeNextForAllLoopMcp.Output)" }
  Write-Host 'END AST On Error Resume Next across GoSub in ForAll CLI/MCP regression'
  Write-Host 'BEGIN AST Resume label runtime CLI/MCP regression'
  $resumeLabel = Run-Xps ./tests/ast-compile-probe/resume-label-runtime.xps resume-label-runtime
  if ($resumeLabel.Output -notmatch '(?m)^RESUME_LABEL_RUNTIME=OK\r?$') { throw "AST Resume label runtime regression failed (tests/ast-compile-probe/resume-label-runtime.xps).`n$($resumeLabel.Output)" }
  $resumeLabelMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=resume-label-runtime') $compileTimeoutMilliseconds 'Resume label CLI/MCP runtime parity'
  if ($resumeLabelMcp.ExitCode -ne 0 -or $resumeLabelMcp.TimedOut -or $resumeLabelMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=resume-label-runtime') { throw "AST Resume label MCP runtime regression failed (tests/ast-compile-probe/resume-label-runtime.xps).`n$($resumeLabelMcp.Output)" }
  Write-Host 'END AST Resume label runtime CLI/MCP regression'
  Write-Host 'BEGIN AST Resume label inside loop CLI/MCP regression'
  $resumeLabelLoop = Run-Xps ./tests/ast-compile-probe/resume-label-loop.xps resume-label-loop
  if ($resumeLabelLoop.Output.Trim() -ne [string]::Join([Environment]::NewLine, @('11','2','RESUME_LABEL_LOOP_OK'))) { throw "AST Resume label in loop runtime regression failed (tests/ast-compile-probe/resume-label-loop.xps).`n$($resumeLabelLoop.Output)" }
  $resumeLabelLoopMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=resume-label-loop') $compileTimeoutMilliseconds 'Resume label in loop CLI/MCP runtime parity'
  if ($resumeLabelLoopMcp.ExitCode -ne 0 -or $resumeLabelLoopMcp.TimedOut -or $resumeLabelLoopMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=resume-label-loop') { throw "Resume label in loop MCP runtime regression failed (tests/ast-compile-probe/resume-label-loop.xps).`n$($resumeLabelLoopMcp.Output)" }
  Write-Host 'END AST Resume label inside loop CLI/MCP regression'
  Write-Host 'BEGIN AST Resume label inside numeric For CLI/MCP regression'
  $resumeLabelForLoop = Run-Xps ./tests/ast-compile-probe/resume-label-for-loop.xps resume-label-for-loop
  if ($resumeLabelForLoop.Output.Trim() -ne [string]::Join([Environment]::NewLine, @('20','2','RESUME_LABEL_FOR_LOOP_OK'))) { throw "AST Resume label in numeric For regression failed (tests/ast-compile-probe/resume-label-for-loop.xps).`n$($resumeLabelForLoop.Output)" }
  $resumeLabelForLoopMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=resume-label-for-loop') $compileTimeoutMilliseconds 'Resume label in numeric For CLI/MCP runtime parity'
  if ($resumeLabelForLoopMcp.ExitCode -ne 0 -or $resumeLabelForLoopMcp.TimedOut -or $resumeLabelForLoopMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=resume-label-for-loop') { throw "AST Resume label in numeric For MCP runtime failed (tests/ast-compile-probe/resume-label-for-loop.xps).`n$($resumeLabelForLoopMcp.Output)" }
  Write-Host 'END AST Resume label inside numeric For CLI/MCP regression'
  Write-Host 'BEGIN AST Resume label inside ForAll CLI/MCP regression'
  $resumeLabelForAllLoop = Run-Xps ./tests/ast-compile-probe/resume-label-forall-loop.xps resume-label-forall-loop
  if ($resumeLabelForAllLoop.Output.Trim() -ne [string]::Join([Environment]::NewLine, @('11','12','2','RESUME_LABEL_FORALL_LOOP_OK'))) { throw "AST Resume label in ForAll regression failed (tests/ast-compile-probe/resume-label-forall-loop.xps).`n$($resumeLabelForAllLoop.Output)" }
  $resumeLabelForAllLoopMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=resume-label-forall-loop') $compileTimeoutMilliseconds 'Resume label in ForAll CLI/MCP runtime parity'
  if ($resumeLabelForAllLoopMcp.ExitCode -ne 0 -or $resumeLabelForAllLoopMcp.TimedOut -or $resumeLabelForAllLoopMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=resume-label-forall-loop') { throw "AST Resume label in ForAll MCP runtime failed (tests/ast-compile-probe/resume-label-forall-loop.xps).`n$($resumeLabelForAllLoopMcp.Output)" }
  Write-Host 'END AST Resume label inside ForAll CLI/MCP regression'
  Write-Host 'BEGIN AST Resume Next loop runtime CLI/MCP regression'
  $resumeLoops = Run-Xps ./tests/ast-compile-probe/resume-loops.xps resume-loops
  if ($resumeLoops.Output.Trim() -ne [string]::Join([Environment]::NewLine, @('3','11','12'))) { throw "AST Resume Next loop runtime regression failed (tests/ast-compile-probe/resume-loops.xps).`n$($resumeLoops.Output)" }
  $resumeLoopsMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=resume-loops') $compileTimeoutMilliseconds 'Resume Next loop CLI/MCP runtime parity'
  if ($resumeLoopsMcp.ExitCode -ne 0 -or $resumeLoopsMcp.TimedOut -or $resumeLoopsMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=resume-loops') { throw "AST Resume Next loop MCP runtime regression failed (tests/ast-compile-probe/resume-loops.xps).`n$($resumeLoopsMcp.Output)" }
  Write-Host 'END AST Resume Next loop runtime CLI/MCP regression'
  Write-Host 'BEGIN AST GoSub Resume Next loop runtime CLI/MCP regression'
  $goSubResumeNextLoop = Run-Xps ./tests/ast-compile-probe/gosub-resume-next-loop.xps gosub-resume-next-loop
  $expectedGoSubResumeNextLoop = [string]::Join([Environment]::NewLine, @('recovered','recovered','3','GOSUB_RESUME_NEXT_LOOP_OK'))
  if ($goSubResumeNextLoop.Output.Trim() -ne $expectedGoSubResumeNextLoop) { throw "AST GoSub Resume Next loop regression failed (tests/ast-compile-probe/gosub-resume-next-loop.xps).`n$($goSubResumeNextLoop.Output)" }
  $goSubResumeNextLoopMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=gosub-resume-next-loop') $compileTimeoutMilliseconds 'GoSub Resume Next loop CLI/MCP runtime parity'
  if ($goSubResumeNextLoopMcp.ExitCode -ne 0 -or $goSubResumeNextLoopMcp.TimedOut -or $goSubResumeNextLoopMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=gosub-resume-next-loop') { throw "AST GoSub Resume Next loop MCP runtime regression failed (tests/ast-compile-probe/gosub-resume-next-loop.xps).`n$($goSubResumeNextLoopMcp.Output)" }
  Write-Host 'END AST GoSub Resume Next loop runtime CLI/MCP regression'
  Write-Host 'BEGIN AST GoSub Resume current CLI/MCP runtime regression'
  $goSubResumeCurrent = Run-Xps ./tests/ast-compile-probe/gosub-resume-current.xps gosub-resume-current
  if ($goSubResumeCurrent.Output.Trim() -ne [string]::Join([Environment]::NewLine, @('42','GOSUB_RESUME_CURRENT_OK'))) { throw "AST GoSub Resume current regression failed (tests/ast-compile-probe/gosub-resume-current.xps).`n$($goSubResumeCurrent.Output)" }
  $goSubResumeCurrentMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=gosub-resume-current') $compileTimeoutMilliseconds 'GoSub Resume current CLI/MCP runtime parity'
  if ($goSubResumeCurrentMcp.ExitCode -ne 0 -or $goSubResumeCurrentMcp.TimedOut -or $goSubResumeCurrentMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=gosub-resume-current') { throw "AST GoSub Resume current MCP runtime regression failed (tests/ast-compile-probe/gosub-resume-current.xps).`n$($goSubResumeCurrentMcp.Output)" }
  Write-Host 'END AST GoSub Resume current CLI/MCP runtime regression'
  Write-Host 'BEGIN AST Resume current loop retry CLI/MCP runtime regression'
  $resumeCurrentLoop = Run-Xps ./samples/resume-current-loop.xps resume-current-loop
  if ($resumeCurrentLoop.Output.Trim() -ne [string]::Join([Environment]::NewLine, @('2','0','2','RESUME_CURRENT_LOOP_OK'))) { throw "AST Resume current loop retry failed (samples/resume-current-loop.xps).`n$($resumeCurrentLoop.Output)" }
  $resumeCurrentLoopMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=resume-current-loop') $compileTimeoutMilliseconds 'Resume current loop retry CLI/MCP runtime parity'
  if ($resumeCurrentLoopMcp.ExitCode -ne 0 -or $resumeCurrentLoopMcp.TimedOut -or $resumeCurrentLoopMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=resume-current-loop') { throw "Resume current loop retry MCP runtime failed (samples/resume-current-loop.xps).`n$($resumeCurrentLoopMcp.Output)" }
  Write-Host 'END AST Resume current loop retry CLI/MCP runtime regression'
  Write-Host 'BEGIN AST Resume current Do/ForAll retry CLI/MCP runtime regression'
  $resumeCurrentDoForAll = Run-Xps ./samples/resume-current-do-forall.xps resume-current-do-forall
  if ($resumeCurrentDoForAll.Output.Trim() -ne [string]::Join([Environment]::NewLine, @('10','1','10','RESUME_CURRENT_DO_FORALL_OK'))) { throw "AST Resume current Do/ForAll retry failed (samples/resume-current-do-forall.xps).`n$($resumeCurrentDoForAll.Output)" }
  $resumeCurrentDoForAllMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=resume-current-do-forall') $compileTimeoutMilliseconds 'Resume current Do/ForAll retry CLI/MCP runtime parity'
  if ($resumeCurrentDoForAllMcp.ExitCode -ne 0 -or $resumeCurrentDoForAllMcp.TimedOut -or $resumeCurrentDoForAllMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=resume-current-do-forall') { throw "Resume current Do/ForAll retry MCP runtime failed (samples/resume-current-do-forall.xps).`n$($resumeCurrentDoForAllMcp.Output)" }
  Write-Host 'END AST Resume current Do/ForAll retry CLI/MCP runtime regression'
  Write-Host 'BEGIN AST caller Resume Next across GoSub CLI/MCP runtime regression'
  $goSubCallerResumeNext = Run-Xps ./tests/ast-compile-probe/gosub-caller-resume-next.xps gosub-caller-resume-next
  if ($goSubCallerResumeNext.Output.Trim() -ne [string]::Join([Environment]::NewLine, @('CALLER_CONTINUED','GOSUB_CALLER_RESUME_NEXT_OK'))) { throw "AST caller Resume Next across GoSub failed (tests/ast-compile-probe/gosub-caller-resume-next.xps).`n$($goSubCallerResumeNext.Output)" }
  $goSubCallerResumeNextMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=gosub-caller-resume-next') $compileTimeoutMilliseconds 'caller Resume Next across GoSub CLI/MCP runtime parity'
  if ($goSubCallerResumeNextMcp.ExitCode -ne 0 -or $goSubCallerResumeNextMcp.TimedOut -or $goSubCallerResumeNextMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=gosub-caller-resume-next') { throw "Caller Resume Next across GoSub MCP runtime failed (tests/ast-compile-probe/gosub-caller-resume-next.xps).`n$($goSubCallerResumeNextMcp.Output)" }
  Write-Host 'END AST caller Resume Next across GoSub CLI/MCP runtime regression'
  Write-Host 'BEGIN AST caller Resume retry across GoSub CLI/MCP runtime regression'
  $goSubCallerResumeCurrent = Run-Xps ./samples/gosub-caller-resume-current.xps gosub-caller-resume-current
  if ($goSubCallerResumeCurrent.Output.Trim() -ne [string]::Join([Environment]::NewLine, @('42','2','GOSUB_CALLER_RESUME_CURRENT_OK'))) { throw "AST caller Resume retry across GoSub failed (samples/gosub-caller-resume-current.xps).`n$($goSubCallerResumeCurrent.Output)" }
  $goSubCallerResumeCurrentMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=gosub-caller-resume-current') $compileTimeoutMilliseconds 'caller Resume retry across GoSub CLI/MCP runtime parity'
  if ($goSubCallerResumeCurrentMcp.ExitCode -ne 0 -or $goSubCallerResumeCurrentMcp.TimedOut -or $goSubCallerResumeCurrentMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=gosub-caller-resume-current') { throw "Caller Resume retry across GoSub MCP runtime failed (samples/gosub-caller-resume-current.xps).`n$($goSubCallerResumeCurrentMcp.Output)" }
  Write-Host 'END AST caller Resume retry across GoSub CLI/MCP runtime regression'
  Write-Host 'BEGIN AST ReDim Preserve two-bound overlap CLI/MCP regression'
  $redimPreserveBounds = Run-Xps ./tests/ast-compile-probe/redim-preserve-bounds.xps redim-preserve-bounds
  if ($redimPreserveBounds.Output.Trim() -ne 'REDIM_PRESERVE_BOUNDS_OK') { throw "AST ReDim Preserve two-bound regression failed (tests/ast-compile-probe/redim-preserve-bounds.xps).`n$($redimPreserveBounds.Output)" }
  $redimPreserveBoundsMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=redim-preserve-bounds') $compileTimeoutMilliseconds 'ReDim Preserve two-bound CLI/MCP runtime parity'
  if ($redimPreserveBoundsMcp.ExitCode -ne 0 -or $redimPreserveBoundsMcp.TimedOut -or $redimPreserveBoundsMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=redim-preserve-bounds') { throw "AST ReDim Preserve MCP runtime regression failed (tests/ast-compile-probe/redim-preserve-bounds.xps).`n$($redimPreserveBoundsMcp.Output)" }
  Write-Host 'END AST ReDim Preserve two-bound CLI/MCP regression'
  Write-Host 'BEGIN AST ReDim Preserve nonzero lower-bound CLI/MCP regression'
  $redimPreserveNonzeroLower = Run-Xps ./tests/ast-compile-probe/redim-preserve-nonzero-lower-bound.xps redim-preserve-nonzero-lower-bound
  if ($redimPreserveNonzeroLower.Output.Trim() -ne 'REDIM_PRESERVE_NONZERO_LOWER_BOUND_OK') { throw "AST ReDim Preserve nonzero lower-bound regression failed (tests/ast-compile-probe/redim-preserve-nonzero-lower-bound.xps).`n$($redimPreserveNonzeroLower.Output)" }
  $redimPreserveNonzeroLowerMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=redim-preserve-nonzero-lower-bound') $compileTimeoutMilliseconds 'ReDim Preserve nonzero lower-bound CLI/MCP runtime parity'
  if ($redimPreserveNonzeroLowerMcp.ExitCode -ne 0 -or $redimPreserveNonzeroLowerMcp.TimedOut -or $redimPreserveNonzeroLowerMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=redim-preserve-nonzero-lower-bound') { throw "AST ReDim Preserve nonzero lower-bound MCP runtime regression failed (tests/ast-compile-probe/redim-preserve-nonzero-lower-bound.xps).`n$($redimPreserveNonzeroLowerMcp.Output)" }
  Write-Host 'END AST ReDim Preserve nonzero lower-bound CLI/MCP regression'
  Write-Host 'BEGIN AST ReDim Preserve multidimensional CLI/MCP regression'
  $redimPreserveMultidimensional = Run-Xps ./tests/ast-compile-probe/redim-preserve-multidimensional.xps redim-preserve-multidimensional
  if ($redimPreserveMultidimensional.Output.Trim() -ne 'REDIM_PRESERVE_MULTIDIMENSIONAL_OK') { throw "AST ReDim Preserve multidimensional regression failed (tests/ast-compile-probe/redim-preserve-multidimensional.xps).`n$($redimPreserveMultidimensional.Output)" }
  $redimPreserveMultidimensionalMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=redim-preserve-multidimensional') $compileTimeoutMilliseconds 'ReDim Preserve multidimensional CLI/MCP runtime parity'
  if ($redimPreserveMultidimensionalMcp.ExitCode -ne 0 -or $redimPreserveMultidimensionalMcp.TimedOut -or $redimPreserveMultidimensionalMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=redim-preserve-multidimensional') { throw "AST ReDim Preserve multidimensional MCP regression failed (tests/ast-compile-probe/redim-preserve-multidimensional.xps).`n$($redimPreserveMultidimensionalMcp.Output)" }
  Write-Host 'END AST ReDim Preserve multidimensional CLI/MCP regression'
  Write-Host 'BEGIN AST multidimensional Erase CLI/MCP regression'
  $multidimensionalErase = Run-Xps ./tests/ast-compile-probe/multidimensional-erase-runtime.xps multidimensional-erase-runtime
  if ($multidimensionalErase.Output.Trim() -ne 'MULTIDIMENSIONAL_ERASE_RUNTIME=OK') { throw "AST multidimensional Erase regression failed (tests/ast-compile-probe/multidimensional-erase-runtime.xps).`n$($multidimensionalErase.Output)" }
  $multidimensionalEraseMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=multidimensional-erase-runtime') $compileTimeoutMilliseconds 'Multidimensional Erase CLI/MCP runtime parity'
  if ($multidimensionalEraseMcp.ExitCode -ne 0 -or $multidimensionalEraseMcp.TimedOut -or $multidimensionalEraseMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=multidimensional-erase-runtime') { throw "AST multidimensional Erase MCP regression failed (tests/ast-compile-probe/multidimensional-erase-runtime.xps).`n$($multidimensionalEraseMcp.Output)" }
  Write-Host 'END AST multidimensional Erase CLI/MCP regression'
  Write-Host 'BEGIN AST dynamic ReDim rank after Erase error regression'
  $dynamicRedimRankError = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.','--fixture-only=dynamic-redim-rank-after-erase-error') $compileTimeoutMilliseconds 'Dynamic ReDim rank after Erase CLI/MCP error'
  if ($dynamicRedimRankError.ExitCode -ne 0 -or $dynamicRedimRankError.TimedOut -or $dynamicRedimRankError.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=dynamic-redim-rank-after-erase-error') { throw "AST dynamic ReDim rank after Erase error regression failed (tests/ast-compile-probe/dynamic-redim-rank-after-erase-error.xps).`n$($dynamicRedimRankError.Output)" }
  Write-Host 'END AST dynamic ReDim rank after Erase error regression'
  Write-Host 'BEGIN AST Notes runtime text-only dependency gate'
  $notesTextOnly = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=notes-runtime-text-only-next') $compileTimeoutMilliseconds 'AST Notes runtime text-only CLI/MCP parity'
  if ($notesTextOnly.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=notes-runtime-text-only-next') { throw 'AST Notes runtime text-only dependency check did not complete.' }
  Write-Host 'END AST Notes runtime text-only dependency gate'
  $baselineWorktree = $null
  $baselineCompiler = $env:XPSCRIPT_LEGACY_COMPILER_PATH
  $compatibilityOutputRoot = Join-Path $env:XPSCRIPT_TEMP_ROOT 'ast-compat-output'
  $previousTestOutputRoot = $env:XPSCRIPT_TEST_OUTPUT_ROOT
  $env:XPSCRIPT_TEST_OUTPUT_ROOT = Join-Path $env:XPSCRIPT_TEMP_ROOT 'ast-cli-output'
  try {
    if (-not [string]::IsNullOrWhiteSpace($env:XPSCRIPT_AST_COMPAT_BASELINE_REF)) {
      $baselineRef = $env:XPSCRIPT_AST_COMPAT_BASELINE_REF
      if ($baselineRef -notmatch '^[0-9a-fA-F]{40}$') { throw "Invalid AST compatibility baseline commit: $baselineRef" }
      $baselineTempRoot = if (-not [string]::IsNullOrWhiteSpace($env:RUNNER_TEMP)) { $env:RUNNER_TEMP }
        elseif (-not [string]::IsNullOrWhiteSpace($env:TEMP)) { $env:TEMP }
        elseif (-not [string]::IsNullOrWhiteSpace($env:TMPDIR)) { $env:TMPDIR }
        else { Join-Path $fullTestTempRoot 'ast-compat-baseline-temp' }
      New-Item -ItemType Directory -Force -Path $baselineTempRoot | Out-Null
      $baselineWorktree = Join-Path $baselineTempRoot "xpscript-ast-compat-$($baselineRef.Substring(0,12))"
      if (Test-Path -LiteralPath $baselineWorktree) { throw "AST compatibility baseline path already exists: $baselineWorktree" }
      $fetch = Invoke-Bounded 'git' @('-C',(Get-Location).Path,'fetch','--no-tags','--depth=1','origin',$baselineRef) 120000 'fetch pre-migration main reference source'
      if ($fetch.ExitCode -ne 0) { throw "Could not fetch pre-migration main reference source.`n$($fetch.Output)" }
      $add = Invoke-Bounded 'git' @('-C',(Get-Location).Path,'worktree','add','--detach',$baselineWorktree,$baselineRef) 120000 'create pre-migration main reference worktree'
      if ($add.ExitCode -ne 0) { throw "Could not create pre-migration main reference worktree.`n$($add.Output)" }
      $baselineProject = Join-Path $baselineWorktree 'src/XPScript.Compiler/XPScript.Compiler.csproj'
      $build = Invoke-Bounded 'dotnet' @('build',$baselineProject,'-c','Release','--verbosity','quiet') 600000 'build pre-migration main reference compiler'
      if ($build.ExitCode -ne 0) { throw "Could not build pre-migration main reference compiler.`n$($build.Output)" }
      $baselineCompiler = Join-Path $baselineWorktree 'src/XPScript.Compiler/bin/Release/net10.0/xpscriptc.dll'
      if (-not (Test-Path -LiteralPath $baselineCompiler)) { throw "Pre-migration reference compiler was not produced: $baselineCompiler" }
      Write-Host "AST_COMPAT_PRE_MIGRATION_BASELINE=$baselineRef"
    }

    $compatibilityArguments = @('-NoProfile','-File','./tests/ast-compat/run-ast-compat.ps1','-OutputRoot',$compatibilityOutputRoot)
    if (-not [string]::IsNullOrWhiteSpace($baselineCompiler)) {
      $compatibilityArguments += @('-PublishedCompilerPath',$baselineCompiler)
    }
    $includeCompatibilityArguments = @($compatibilityArguments + @('-OnlyName','include-nested-relative-and-bare'))
    $includeCompatibility = Invoke-Bounded 'pwsh' $includeCompatibilityArguments 300000 'focused nested relative and bare Include compatibility regression'
    if ($includeCompatibility.ExitCode -ne 0 -or $includeCompatibility.Output -notmatch 'AST compatibility baseline passed: 1 deterministic programs') {
      throw "Focused nested relative and bare Include compatibility regression failed.`n$($includeCompatibility.Output)"
    }
    Write-Host 'AST_COMPATIBILITY_FOCUSED_INCLUDE=OK'
    $sectionSize = 14
    $sectionListArguments = @($compatibilityArguments + @('-SectionSize', $sectionSize, '-ListSections'))
    $sectionList = Invoke-Bounded 'pwsh' $sectionListArguments 30000 'list AST compatibility corpus sections'
    if ($sectionList.ExitCode -ne 0 -or $sectionList.Output -notmatch 'AST_COMPATIBILITY_SECTION_COUNT=(\d+)') {
      throw "Could not determine AST compatibility corpus sections.`n$($sectionList.Output)"
    }
    $sectionCount = [int]$Matches[1]
    for ($section = 1; $section -le $sectionCount; $section++) {
      Write-Host "BEGIN AST compatibility FullTest section $section/$sectionCount"
      $sectionArguments = @($compatibilityArguments + @('-SectionSize', $sectionSize, '-Section', $section))
      $sectionResult = Invoke-Bounded 'pwsh' $sectionArguments 600000 "AST compatibility corpus section $section/$sectionCount"
      $sectionMarker = "AST_COMPATIBILITY_SECTION_PASSED=$section/$sectionCount"
      if ($sectionResult.ExitCode -ne 0 -or $sectionResult.Output -notmatch [regex]::Escape($sectionMarker)) {
        throw "AST compatibility corpus section $section/$sectionCount failed.`n$($sectionResult.Output)"
      }
      Write-Host "END AST compatibility FullTest section $section/$sectionCount"
    }
    Write-Host "AST_COMPATIBILITY_CORPUS_PASSED sections=$sectionCount section_size=$sectionSize"
    if ($sectionCount -lt 1) {
      throw 'AST compatibility corpus did not contain any sections.'
    }
    $diagnosticArguments = @('-NoProfile','-File','./tests/ast-compat/run-diagnostic-compat.ps1','-OutputRoot',$compatibilityOutputRoot)
    if (-not [string]::IsNullOrWhiteSpace($baselineCompiler)) {
      $diagnosticArguments += @('-PublishedCompilerPath',$baselineCompiler)
    }
    $diagnosticCompatibility = Invoke-Bounded 'pwsh' $diagnosticArguments 300000 'pre-migration main/AST diagnostic compatibility'
    if ($diagnosticCompatibility.ExitCode -ne 0 -or $diagnosticCompatibility.Output -notmatch 'AST_DIAGNOSTIC=OK' -or
        $diagnosticCompatibility.Output -notmatch 'AST_DIAGNOSTIC_STRUCTURED=OK' -or
        ($baselineCompiler -and $diagnosticCompatibility.Output -notmatch 'LEGACY_DIAGNOSTIC=OK')) {
      throw "Pre-migration main/AST diagnostic compatibility failed.`n$($diagnosticCompatibility.Output)"
    }
  } finally {
    $env:XPSCRIPT_TEST_OUTPUT_ROOT = $previousTestOutputRoot
    if ($baselineWorktree -and (Test-Path -LiteralPath $baselineWorktree)) {
      $remove = Invoke-Bounded 'git' @('-C',(Get-Location).Path,'worktree','remove','--force',$baselineWorktree) 120000 'remove pre-migration main reference worktree'
      if ($remove.ExitCode -ne 0) { Write-Warning "Could not remove pre-migration main reference worktree: $($remove.Output)" }
    }
  }
}

if ((Should-RunRuntimeSection 'spreadsheet') -and -not [string]::IsNullOrWhiteSpace($baselineRef)) {
  if ($baselineRef -notmatch '^[0-9a-fA-F]{40}$') { throw "Invalid AST compatibility baseline commit: $baselineRef" }
  $baselineTempRoot = if (-not [string]::IsNullOrWhiteSpace($env:RUNNER_TEMP)) { $env:RUNNER_TEMP }
    elseif (-not [string]::IsNullOrWhiteSpace($env:TEMP)) { $env:TEMP }
    elseif (-not [string]::IsNullOrWhiteSpace($env:TMPDIR)) { $env:TMPDIR }
    else { Join-Path $fullTestTempRoot 'ast-compat-baseline-temp' }
  New-Item -ItemType Directory -Force -Path $baselineTempRoot | Out-Null
  $baselineWorktree = Join-Path $baselineTempRoot "xpscript-ast-spreadsheet-reference-$($baselineRef.Substring(0,12))"
  if (Test-Path -LiteralPath $baselineWorktree) { throw "AST Spreadsheet reference path already exists: $baselineWorktree" }
  try {
    $existingBaseline = $env:XPSCRIPT_LEGACY_COMPILER_PATH
    if ([string]::IsNullOrWhiteSpace($existingBaseline)) {
      $fetch = Invoke-Bounded 'git' @('-C',(Get-Location).Path,'fetch','--no-tags','--depth=1','origin',$baselineRef) 120000 'fetch pinned Spreadsheet reference source'
      if ($fetch.ExitCode -ne 0) { throw "Could not fetch pinned Spreadsheet reference source.`n$($fetch.Output)" }
      $add = Invoke-Bounded 'git' @('-C',(Get-Location).Path,'worktree','add','--detach',$baselineWorktree,$baselineRef) 120000 'create pinned Spreadsheet reference worktree'
      if ($add.ExitCode -ne 0) { throw "Could not create pinned Spreadsheet reference worktree.`n$($add.Output)" }
      $baselineProject = Join-Path $baselineWorktree 'src/XPScript.Compiler/XPScript.Compiler.csproj'
      $build = Invoke-Bounded 'dotnet' @('build',$baselineProject,'-c','Release','--verbosity','quiet') 600000 'build pinned Spreadsheet reference compiler'
      if ($build.ExitCode -ne 0) { throw "Could not build pinned Spreadsheet reference compiler.`n$($build.Output)" }
      $baselineCompiler = Join-Path $baselineWorktree 'src/XPScript.Compiler/bin/Release/net10.0/xpscriptc.dll'
    } else {
      $baselineCompiler = $existingBaseline
    }
    if (-not (Test-Path -LiteralPath $baselineCompiler)) { throw "Pinned Spreadsheet reference compiler was not produced: $baselineCompiler" }
    $env:XPSCRIPT_SPREADSHEET_REFERENCE_COMPILER = $baselineCompiler
    Write-Host "AST_SPREADSHEET_REFERENCE_BASELINE=$baselineRef"
    $spreadsheetFixturesRestore = Invoke-Bounded 'dotnet' @('restore','./tests/SpreadsheetSecurityFixtures/SpreadsheetSecurityFixtures.csproj') $compileTimeoutMilliseconds 'Spreadsheet security fixture restore'
    if ($spreadsheetFixturesRestore.ExitCode -ne 0) { throw "Spreadsheet security fixture restore failed.`n$($spreadsheetFixturesRestore.Output)" }
    $spreadsheetArgs = @('run','--project','./tests/AstSpreadsheetRuntimeProbe','-c','Release')
    $sheetAst = Invoke-Bounded 'dotnet' $spreadsheetArgs 300000 'native spreadsheet AST/pinned-reference/normal, XLSX safety and CSV parity'
    if ($sheetAst.ExitCode -ne 0 -or $sheetAst.Output -notmatch 'AST_SPREADSHEET_RUNTIME_OK' -or $sheetAst.Output -notmatch 'AST_SPREADSHEET_PINNED_REFERENCE_PARITY_OK') { throw "Pinned Spreadsheet compatibility comparison failed.`n$($sheetAst.Output)" }
    Write-Host 'AST_SPREADSHEET_PINNED_REFERENCE_PARITY=OK'
  } finally {
    Remove-Item Env:XPSCRIPT_SPREADSHEET_REFERENCE_COMPILER -ErrorAction SilentlyContinue
    if ((-not $existingBaseline) -and (Test-Path -LiteralPath $baselineWorktree)) {
      $remove = Invoke-Bounded 'git' @('-C',(Get-Location).Path,'worktree','remove','--force',$baselineWorktree) 120000 'remove pinned Spreadsheet reference worktree'
      if ($remove.ExitCode -ne 0) { Write-Warning "Could not remove pinned Spreadsheet reference worktree: $($remove.Output)" }
    }
  }
}

Write-Host "FULLTEST_SUITE=$Suite"
if (($env:GITHUB_ACTIONS -eq 'true' -or -not $isWindowsHost) -and ($Suite -eq 'all' -or $Suite -eq 'notes')) {
  Write-Host 'NOTES_FULLTEST_SKIPPED=LOCAL_WINDOWS_ONLY'
}
if ($Suite -eq 'notes' -and -not $isWindowsHost -and $env:GITHUB_ACTIONS -ne 'true') {
  throw 'Notes FullTest is local Windows-only.'
}

if ((Should-Run 'language' -and $Suite -notin @('language-runtime','language-diagnostics','language-pipeline','language-functions','language-runtime-semantics')) -or $Suite -in @('language-diagnostics','language-pipeline','language-functions','language-runtime-semantics')) {
  Write-Host '=== LANGUAGE FULLTEST ==='
  Write-Host 'FULLTEST_CHECKPOINT=option-charset-source-encoding-start'
  $charsetSourceProbe = Invoke-Bounded 'pwsh' @('-NoProfile','-File',(Resolve-Path './tests/ast-compile-probe/option-charset-source-encoding.ps1').Path,'-CompilerPath',$compilerDll) 180000 'Option Charset source decoding and BOM'
  if ($charsetSourceProbe.ExitCode -ne 0 -or $charsetSourceProbe.TimedOut -or $charsetSourceProbe.Output -notmatch 'OPTION_CHARSET_SOURCE_ENCODING_OK') { throw "Option Charset source encoding regression failed.`n$($charsetSourceProbe.Output)" }
  Write-Host 'FULLTEST_CHECKPOINT=option-charset-source-encoding-complete'
  Write-Host 'BEGIN AST Android SDK/JDK and adb path resolution'
  $androidPrerequisites = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--android-prerequisite-validation-only') $compileTimeoutMilliseconds 'AST Android SDK/JDK and adb path resolution'
  if ($androidPrerequisites.ExitCode -ne 0 -or $androidPrerequisites.TimedOut -or $androidPrerequisites.Output -notmatch 'AST_ANDROID_PREREQUISITE_VALIDATION_OK') { throw "Android SDK/JDK and adb path resolution regression failed (TargetPrerequisiteValidator.cs).`n$($androidPrerequisites.Output)" }
  Write-Host 'END AST Android SDK/JDK and adb path resolution'
  Write-Host 'BEGIN removed source preprocessor option diagnostic'
  $removedPreprocessorCli = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/application-newline.xps','-o',(Join-Path $fullTestOutputRoot 'removed-preprocessor'),'--preprocessor','identity','--result-format','json') 30000 'Removed source preprocessor CLI diagnostic'
  if ($removedPreprocessorCli.ExitCode -ne 2 -or $removedPreprocessorCli.TimedOut -or $removedPreprocessorCli.Output -notmatch 'XPS8010' -or $removedPreprocessorCli.Output -notmatch 'source preprocessor option has been removed') { throw "Removed source preprocessor CLI diagnostic failed (XPScriptCompilerCommandLine.cs).`n$($removedPreprocessorCli.Output)" }
  Write-Host 'END removed source preprocessor option diagnostic'
  Write-Host 'BEGIN AST source directive syntax'
  $sourceDirectiveSyntax = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--source-directive-parser-only') $compileTimeoutMilliseconds 'AST source directive syntax parser'
  if ($sourceDirectiveSyntax.ExitCode -ne 0 -or $sourceDirectiveSyntax.TimedOut -or $sourceDirectiveSyntax.Output -notmatch 'AST_SOURCE_DIRECTIVE_PARSE_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_REFERENCE_DIRECTIVE_COLLECTION_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_INCLUDE_CROSS_FILE_PROCEDURE_BINDING_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_INCLUDE_BINDING_DIAGNOSTIC_SOURCE_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_INCLUDE_OPTIONAL_DIAGNOSTIC_SOURCE_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_INCLUDE_CLASS_METHOD_BINDING_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_INCLUDE_CLASS_DIAGNOSTIC_SOURCE_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_INCLUDE_CONSTRUCTOR_DIAGNOSTIC_SOURCE_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_INCLUDE_MODULE_INITIALIZER_DIAGNOSTIC_SOURCE_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_INCLUDE_MODULE_INITIALIZER_BINDING_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_INCLUDE_SYNTAX_DIAGNOSTIC_SOURCE_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_INCLUDE_CLASS_OVERRIDE_DIAGNOSTIC_SOURCE_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_INCLUDE_PARENT_ACCESS_DIAGNOSTIC_SOURCE_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_INCLUDE_UNKNOWN_BASE_DIAGNOSTIC_SOURCE_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_INCLUDE_INHERITANCE_CYCLE_DIAGNOSTIC_SOURCE_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_INCLUDE_TYPE_LOWERING_DIAGNOSTIC_SOURCE_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_INCLUDE_APPLICATION_DECLARATIONS_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_TOP_LEVEL_STATEMENTS_RUNTIME_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_TOP_LEVEL_MODULE_SCOPE_ORDER_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_TOP_LEVEL_MULTILINE_BLOCKS_RUNTIME_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_TOP_LEVEL_RUNTIME_ERROR_HANDLING_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_INCLUDE_TOP_LEVEL_DIAGNOSTIC_SOURCE_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_INCLUDE_TOP_LEVEL_RUNTIME_SOURCE_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_INCLUDE_TOP_LEVEL_EXECUTION_ORDER_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_INCLUDE_TOP_LEVEL_DUPLICATE_EXECUTION_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_INCLUDE_DIRECTIVE_EXPANSION_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_NATIVE_DECLARE_PACKAGE_COLLECTION_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_PACKAGE_CROSS_FILE_SYSTEM_INVENTORY_WARNING_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_OPTION_BASE_PACKAGE_SYNTAX_OK' -or $sourceDirectiveSyntax.Output -notmatch 'AST_DEFTYPE_PACKAGE_SYNTAX_OK') { throw "AST source, dependency, include, cross-file binding, and package-wide metadata checks failed (tests/ast-compile-probe/Program.cs).`n$($sourceDirectiveSyntax.Output)" }
  Write-Host 'END AST source directive syntax'
  Write-Host 'BEGIN AST Type lowering runtime semantics'
  $typeLoweringRuntime = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--type-lowering-runtime-only') $compileTimeoutMilliseconds 'AST Type lowering runtime semantics'
  $typeLoweringMarkers = @('type-array-member-index.xps','type-array-fixed-multidimensional.xps','type-array-redim-option-base.xps','type-nested-value-copy.xps','type-value-copy.xps','module-nested-type-value-copy.xps','type-byval-copy.xps')
  if ($typeLoweringRuntime.ExitCode -ne 0 -or $typeLoweringRuntime.TimedOut -or @($typeLoweringMarkers | Where-Object { $typeLoweringRuntime.Output -notmatch [regex]::Escape("AST_TYPE_LOWERING_RUNTIME_OK $_") }).Count -gt 0) { throw "AST Type lowering runtime regression failed.`n$($typeLoweringRuntime.Output)" }
  Write-Host 'END AST Type lowering runtime semantics'
  Write-Host 'BEGIN AST declaration and DefType parser regression'
  $declarationSyntax = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--type-declaration-parser-only','--debug') $compileTimeoutMilliseconds 'AST declaration and DefType parser regression'
  if ($declarationSyntax.ExitCode -ne 0 -or $declarationSyntax.TimedOut -or $declarationSyntax.Output -notmatch 'AST_TYPE_DECLARATION_PARSE_OK' -or $declarationSyntax.Output -notmatch 'AST_MODULE_ARRAY_BOUNDS_PARSE_OK' -or $declarationSyntax.Output -notmatch 'AST_DEFTYPE_DECLARATION_PARSE_OK' -or $declarationSyntax.Output -notmatch 'AST_DEFTYPE_NATIVE_EMISSION_OK') { throw "AST Type, module array, or DefType parser regression failed (tests/ast-compile-probe/Program.cs).`n$($declarationSyntax.Output)" }
  Write-Host 'END AST declaration and DefType parser regression'
  Write-Host 'BEGIN AST native Declare lowering regression'
  $nativeDeclareRuntime = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--native-declare-runtime-only') $compileTimeoutMilliseconds 'AST native Declare generated wrapper runtime'
  if ($nativeDeclareRuntime.ExitCode -ne 0 -or $nativeDeclareRuntime.TimedOut -or $nativeDeclareRuntime.Output -notmatch 'AST_NATIVE_DECLARE_RUNTIME_OK' -or $nativeDeclareRuntime.Output -notmatch 'AST_NATIVE_DECLARE_BYREF_REJECTED_OK' -or $nativeDeclareRuntime.Output -notmatch 'AST_NATIVE_DECLARE_INCLUDED_SOURCE_OK') { throw "AST native Declare lowering regression failed (tests/ast-compile-probe/Program.cs).`n$($nativeDeclareRuntime.Output)" }
  Write-Host 'END AST native Declare lowering regression'
  Write-Host 'BEGIN AST managed/native reference directive deployment regression'
  $referenceDirectives = Invoke-Bounded 'dotnet' @('run','--project','./tests/ManagedReferenceDeploymentProbe/ManagedReferenceDeploymentProbe.csproj','-c','Release','--') 900000 'AST managed/native reference directive deployment regression'
  if ($referenceDirectives.ExitCode -ne 0 -or $referenceDirectives.TimedOut -or $referenceDirectives.Output -notmatch 'PROJECT-LOCAL-DEPENDENCY-SECURITY=OK') { throw "AST managed/native reference directive deployment regression failed (tests/ManagedReferenceDeploymentProbe/Program.cs).`n$($referenceDirectives.Output)" }
  Write-Host 'END AST managed/native reference directive deployment regression'
  if ($Suite -eq 'language-diagnostics') { Write-Host '=== LANGUAGE DIAGNOSTICS FULLTEST ===' }
  $runLanguageDiagnostics = $Suite -eq 'language-diagnostics' -or
    ($Suite -in @('all','language') -and $env:XPSCRIPT_LANGUAGE_DIAGNOSTICS_EXTERNAL -ne 'true')
  if ($runLanguageDiagnostics) {
    Write-Host 'BEGIN AST filesystem diagnostic regression'
    $filesystemDiagnostics = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMachineInterfaceProbe/CompilerMachineInterfaceProbe.csproj','-c','Release','--','.') $compileTimeoutMilliseconds 'AST filesystem path/access/create diagnostic regression'
    if ($filesystemDiagnostics.ExitCode -ne 0 -or $filesystemDiagnostics.TimedOut -or $filesystemDiagnostics.Output -notmatch 'CompilerMachineInterfaceProbe OK' -or $filesystemDiagnostics.Output -notmatch 'INCLUDED_NOTES_DIAGNOSTIC_PHYSICAL_FILE_OK') { throw "AST filesystem and physical include diagnostic regression failed.`n$($filesystemDiagnostics.Output)" }
    Write-Host 'END AST filesystem diagnostic regression'
    Write-Host 'BEGIN AST generated-build failure diagnostics'
    $generatedBuildDiagnostics = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--generated-build-failure-diagnostics-only') $compileTimeoutMilliseconds 'AST generated-build failure diagnostics'
    if ($generatedBuildDiagnostics.ExitCode -ne 0 -or $generatedBuildDiagnostics.TimedOut -or $generatedBuildDiagnostics.Output -notmatch 'AST_GENERATED_BUILD_FAILURE_DIAGNOSTICS_OK' -or $generatedBuildDiagnostics.Output -notmatch 'AST_DEBUG_GENERATED_EXCEPTION_DETAILS_OK') { throw "AST generated-build diagnostic regression failed.`n$($generatedBuildDiagnostics.Output)" }
    Write-Host 'END AST generated-build failure diagnostics'
    Write-Host 'BEGIN MCP debug exception detail parity'
    $mcpDebugDiagnostics = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--debug-diagnostics-only', "--compiler=$compilerDll") $compileTimeoutMilliseconds 'MCP debug exception details'
    if ($mcpDebugDiagnostics.ExitCode -ne 0 -or $mcpDebugDiagnostics.TimedOut -or $mcpDebugDiagnostics.Output -notmatch 'MCP_DEBUG_EXCEPTION_DETAILS_OK') { throw "MCP debug exception details regression failed.`n$($mcpDebugDiagnostics.Output)" }
    Write-Host 'END MCP debug exception detail parity'
    Write-Host 'BEGIN AST MCP debug exception detail parity'
    $mcpAstDebugDetails = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--no-build','--','.', '--ast-debug-details-only', "--compiler=$compilerDll") $compileTimeoutMilliseconds 'AST MCP debug exception details'
    if ($mcpAstDebugDetails.ExitCode -ne 0 -or $mcpAstDebugDetails.TimedOut -or $mcpAstDebugDetails.Output -notmatch 'MCP_AST_DEBUG_DETAILS_OK') { throw "AST MCP debug exception detail regression failed.`n$($mcpAstDebugDetails.Output)" }
    Write-Host 'END AST MCP debug exception detail parity'
    Write-Host 'BEGIN DefType CLI and MCP runtime parity'
    $deftypeRuntime = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--no-build','--','.', '--deftype-runtime-only', "--compiler=$compilerDll") $compileTimeoutMilliseconds 'DefType CLI/MCP runtime parity'
    if ($deftypeRuntime.ExitCode -ne 0 -or $deftypeRuntime.TimedOut -or $deftypeRuntime.Output -notmatch 'DEFTYPE_CLI_MCP_RUNTIME_OK') { throw "DefType CLI/MCP runtime parity failed (tests/ast-compile-probe/deftype-native-defaults.xps).`n$($deftypeRuntime.Output)" }
    Write-Host 'END DefType CLI and MCP runtime parity'
    Write-Host 'BEGIN AST reserved-identifier syntax ownership'
    $reservedSyntax = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--reserved-identifier-syntax-only') $compileTimeoutMilliseconds 'AST reserved-identifier syntax ownership'
    if ($reservedSyntax.ExitCode -ne 0 -or $reservedSyntax.TimedOut -or $reservedSyntax.Output -notmatch 'AST_RESERVED_IDENTIFIER_SYNTAX_OK') { throw "AST reserved-identifier syntax ownership failed.`n$($reservedSyntax.Output)" }
    Write-Host 'END AST reserved-identifier syntax ownership'
    $reservedFixtures = @('reserved-identifier-error','reserved-identifier-application-local-error','reserved-identifier-body-parameter-error','reserved-identifier-type-error','reserved-identifier-module-global-error','reserved-identifier-enum-error','reserved-identifier-function-error','reserved-identifier-property-error')
    foreach ($fixture in $reservedFixtures) {
      Write-Host "BEGIN AST reserved-identifier CLI/MCP diagnostic $fixture"
      $reservedDiagnostic = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--no-build','--','.', "--diagnostic-fixture-only=$fixture") $compileTimeoutMilliseconds "AST reserved-identifier CLI/MCP $fixture"
      if ($reservedDiagnostic.ExitCode -ne 0 -or $reservedDiagnostic.TimedOut -or $reservedDiagnostic.Output -notmatch "MCP_FOCUSED_DIAGNOSTIC_OK fixture=$fixture") { throw "AST reserved-identifier diagnostic failed for $fixture.`n$($reservedDiagnostic.Output)" }
      Write-Host "END AST reserved-identifier CLI/MCP diagnostic $fixture"
    }
    Write-Host 'BEGIN AST escaped quote lexer and CLI/MCP parity'
    $escapedQuote = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--no-build','--','.', '--diagnostic-fixture-only=string-quote-invalid-variable') $compileTimeoutMilliseconds 'AST escaped quote CLI/MCP diagnostic parity'
    if ($escapedQuote.ExitCode -ne 0 -or $escapedQuote.TimedOut -or $escapedQuote.Output -notmatch 'MCP_FOCUSED_DIAGNOSTIC_OK fixture=string-quote-invalid-variable') { throw "AST escaped quote diagnostic parity failed.`n$($escapedQuote.Output)" }
    Write-Host 'END AST escaped quote lexer and CLI/MCP parity'
    Write-Host 'BEGIN AST DefType syntax diagnostics'
    $invalidDefType = Invoke-Bounded 'dotnet' @($compilerDll, 'ast-compile', './samples/core-invalid-deftype-range-error.xps', '-o', (Join-Path $fullTestOutputRoot 'core-invalid-deftype-range-error'), '--runtime=false', '--debug') $compileTimeoutMilliseconds 'AST invalid DefType range'
    if ($invalidDefType.TimedOut -or $invalidDefType.ExitCode -eq 0 -or
        $invalidDefType.Output -notmatch 'XPS1012' -or
        $invalidDefType.Output -notmatch 'core-invalid-deftype-range-error\.xps:1:' -or
        $invalidDefType.Output -notmatch 'A-1') {
      throw "Invalid DefType range did not produce the expected AST syntax diagnostic.`n$($invalidDefType.Output)"
    }
    Write-Host 'END AST DefType syntax diagnostics'
    Write-Host 'BEGIN AST size-literal invalid diagnostics CLI/MCP'
    $sizeLiteralDiagnostics = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--no-build','--','.', '--size-literals-diagnostics-only', "--compiler=$compilerDll") $compileTimeoutMilliseconds 'AST size-literal invalid diagnostics CLI/MCP parity'
    if ($sizeLiteralDiagnostics.ExitCode -ne 0 -or $sizeLiteralDiagnostics.TimedOut -or $sizeLiteralDiagnostics.Output -notmatch 'SIZE_LITERAL_DIAGNOSTICS_OK') { throw "AST size-literal invalid diagnostics CLI/MCP parity failed.`n$($sizeLiteralDiagnostics.Output)" }
    Write-Host 'END AST size-literal invalid diagnostics CLI/MCP'
  }
  if ($Suite -eq 'language-diagnostics') {
    Write-Host 'LANGUAGE_DIAGNOSTICS_FULLTEST: passed'
    return
  }
  $runLanguagePipeline = $Suite -eq 'language-pipeline' -or
    ($Suite -in @('all','language') -and $env:XPSCRIPT_LANGUAGE_PIPELINE_EXTERNAL -ne 'true')
  if ($runLanguagePipeline) {
    Write-Host 'BEGIN AST nested Replace runtime regression'
    $replaceRegression = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--multiline-string-replace-runtime-only','--debug') $compileTimeoutMilliseconds 'AST nested Replace regression'
    if ($replaceRegression.ExitCode -ne 0 -or $replaceRegression.TimedOut -or $replaceRegression.Output -notmatch 'AST_MULTILINE_REPLACE_RUNTIME_OK') { throw "AST nested Replace regression failed.`n$($replaceRegression.Output)" }
    Write-Host 'END AST nested Replace runtime regression'
    Write-Host 'BEGIN AST lexer and compatibility regression'
    $astLexer = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-lexer/AstLexerProbe.csproj','-c','Release') $compileTimeoutMilliseconds 'AST lexer and compatibility regression'
    if ($astLexer.ExitCode -ne 0 -or $astLexer.TimedOut) { throw "AST lexer and compatibility regression failed.`n$($astLexer.Output)" }
    Write-Host 'END AST lexer and compatibility regression'
    Write-Host 'BEGIN AST semantic binder regression'
    $astBinding = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-binding/AstBindingProbe.csproj','-c','Release') $compileTimeoutMilliseconds 'AST semantic binder regression'
    if ($astBinding.ExitCode -ne 0 -or $astBinding.TimedOut) { throw "AST semantic binder regression failed.`n$($astBinding.Output)" }
    if ($astBinding.Output -notmatch 'AST_BINDING_NOTES_NATIVE_ROUTES_OK') { throw 'AST native Notes routing regression missing.' }
    foreach ($marker in @('AST_BINDING_INT32_LONG_ARITHMETIC_OK','AST_BINDING_APPLICATION_NATIVE_OK','AST_BINDING_SPREADSHEET_NATIVE_OK','AST_BINDING_HTTP_NATIVE_OK','AST_BINDING_XML_NATIVE_OK','AST_BINDING_CSV_NATIVE_OK','AST_BINDING_RECEIVER_DIAGNOSTICS_OK','AST_BINDING_DECLARED_CALL_DIAGNOSTICS_OK','AST_BINDING_TYPE_DIAGNOSTICS_OK','AST_BINDING_COLLECTION_TYPES_OK','AST_BINDING_VARIANT_SEMANTICS_OK','AST_BINDING_OBJECT_SEMANTICS_OK','AST_BINDING_NULL_EMPTY_NOTHING_SEMANTICS_OK','AST_BINDING_BRIDGE_RUNTIME_FEATURE_DETECTION_OK')) {
      if ($astBinding.Output -notmatch $marker) { throw "AST semantic binder regression missing: $marker" }
    }
    Write-Host 'END AST semantic binder regression'
    Write-Host 'BEGIN bound C# emission regression'
    $emission = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-emission/AstEmissionProbe.csproj','-c','Release') $compileTimeoutMilliseconds 'bound C# emission'
    if ($emission.ExitCode -ne 0 -or $emission.TimedOut -or $emission.Output -notmatch 'AST_EMISSION_OK') { throw "Bound C# emission regression failed.`n$($emission.Output)" }
    Write-Host 'END bound C# emission regression'
    Write-Host 'BEGIN AST XPscript compile probe'
    $astCompile = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release') 600000 'AST XPscript compile probe'
    if ($astCompile.ExitCode -ne 0 -or $astCompile.TimedOut -or $astCompile.Output -notmatch 'AST_XPS_COMPILE_OK' -or $astCompile.Output -notmatch 'AST_COMPILATION_UNIT_OK') { throw "AST XPscript compile probe failed.`n$($astCompile.Output)" }
    Write-Host 'END AST XPscript compile probe'
    Write-Host 'LANGUAGE_PIPELINE_FULLTEST: passed'
  }
  if ($Suite -eq 'language-pipeline') { return }
  $runLanguageFunctions = $Suite -eq 'language-functions' -or
    ($Suite -in @('all','language') -and $env:XPSCRIPT_LANGUAGE_FUNCTIONS_EXTERNAL -ne 'true')
  if ($runLanguageFunctions) {
    Write-Host 'BEGIN default-ByRef Not function regression'
    $functionNotByRef = Run-Xps ./samples/function-not-byref-regression.xps function-not-byref-regression
    if ($functionNotByRef.Output -notmatch 'FUNCTION-NOT-BYREF=OK') { throw 'Boolean default-ByRef function under Not regression failed.' }
    Write-Host 'END default-ByRef Not function regression'
    Write-Host 'BEGIN Variant ForAll array runtime regression'
    $variantForAllArray = Run-Xps ./tests/ast-compile-probe/variant-forall-array.xps variant-forall-array
    if ($variantForAllArray.Output -notmatch '(?m)^VARIANT_FORALL_OK\r?$') { throw "AST Variant ForAll array CLI runtime failed.`n$($variantForAllArray.Output)" }
    Write-Host 'END Variant ForAll array runtime regression'
    if ($isWindowsHost) {
      Write-Host 'BEGIN AST ByRef focused regression matrix'
      $byrefFocused = Invoke-Bounded 'pwsh' @('-NoProfile','-File','./tests/ast-compile-probe/run-ast-byref-cross-platform.ps1') 600000 'AST ByRef focused regression'
      if ($byrefFocused.ExitCode -ne 0 -or $byrefFocused.TimedOut -or $byrefFocused.Output -notmatch 'AST_CLI_CHECKPOINT=byref-cross-platform-complete') { throw "AST ByRef focused regression failed: $($byrefFocused.Output)" }
      Write-Host 'END AST ByRef focused regression matrix'
    } else {
      Write-Host 'AST_BYREF_FOCUSED_REGRESSION_SKIPPED=dependency-free Windows coverage is authoritative'
    }
    Write-Host 'BEGIN AST array signature regression matrix'
    $arraySignatures = Invoke-Bounded 'pwsh' @('-NoProfile','-File','./tests/ast-compile-probe/run-ast-array-signature.ps1') 180000 'AST array parameter syntax and explicit migration guards'
    if ($arraySignatures.ExitCode -ne 0 -or $arraySignatures.TimedOut -or $arraySignatures.Output -notmatch 'AST_ARRAY_SIGNATURES_OK') { throw "AST array signature regression failed.`n$($arraySignatures.Output)" }
    Write-Host 'END AST array signature regression matrix'
    Write-Host 'LANGUAGE_FUNCTIONS_FULLTEST: passed'
  }
  if ($Suite -eq 'language-functions') { return }
  $runLanguageRuntimeSemantics = $Suite -eq 'language-runtime-semantics' -or
    ($Suite -in @('all','language') -and $env:XPSCRIPT_LANGUAGE_RUNTIME_SEMANTICS_EXTERNAL -ne 'true')
  if ($runLanguageRuntimeSemantics) {
    Write-Host 'BEGIN JsonParse member scope regression'
    $jsonParseScope = Invoke-Bounded 'dotnet' @($compilerDll,'ast-run','./tests/ast-compile-probe/jsonparse-member-scope.xps','--no-daemon','--debug') $compileTimeoutMilliseconds 'AST JsonParse member scope'
    if ($jsonParseScope.ExitCode -ne 0 -or $jsonParseScope.TimedOut -or $jsonParseScope.Output -notmatch '(?m)^JSONPARSE_MEMBER_SCOPE_OK\r?$') { throw "JsonParse member scope regression failed.`n$($jsonParseScope.Output)" }
    Write-Host 'END JsonParse member scope regression'
    Write-Host 'BEGIN MCP runtime feature selection regression'
    $runtimeFeatureSelection = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.','--fixture-only=runtime-feature-selection',"--compiler=$compilerDll") $compileTimeoutMilliseconds 'AST runtime-feature selection CLI/MCP runtime'
    if ($runtimeFeatureSelection.ExitCode -ne 0 -or $runtimeFeatureSelection.TimedOut -or $runtimeFeatureSelection.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=runtime-feature-selection') { throw "AST runtime-feature selection CLI/MCP runtime regression failed.`n$($runtimeFeatureSelection.Output)" }
    Write-Host 'END MCP runtime feature selection regression'
    Write-Host 'LANGUAGE_RUNTIME_SEMANTICS_FULLTEST: passed'
  }
  if ($Suite -eq 'language-runtime-semantics') { return }
  Write-Host 'BEGIN AST allowed reserved-name member-scope CLI runtime'
  $reservedMemberScope = Invoke-Bounded 'dotnet' @($compilerDll,'ast-run','./tests/ast-compile-probe/reserved-identifier-member-scope.xps','--debug') $compileTimeoutMilliseconds 'AST allowed reserved-name member-scope CLI runtime'
  if ($reservedMemberScope.ExitCode -ne 0 -or $reservedMemberScope.TimedOut -or $reservedMemberScope.Output -notmatch 'RESERVED_IDENTIFIER_MEMBER_SCOPE_OK') { throw "AST allowed reserved-name member-scope CLI runtime failed.`n$($reservedMemberScope.Output)" }
  Write-Host 'END AST allowed reserved-name member-scope CLI runtime'
  Write-Host 'BEGIN AST size-literal positive CLI runtime'
  $sizeLiteralRuntime = Run-Xps './tests/ast-compile-probe/size-literals.xps' 'size-literals'
  if ($sizeLiteralRuntime.Output -notmatch '(?m)^SIZE_LITERALS_OK=2048:104857600:3221225472\r?$') { throw 'AST size-literal positive CLI runtime failed.' }
  Write-Host 'END AST size-literal positive CLI runtime'
  Write-Host 'BEGIN AST size-literal positive MCP runtime'
  $sizeLiteralMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=size-literals', "--compiler=$compilerDll") $compileTimeoutMilliseconds 'AST size-literal positive CLI/MCP runtime parity'
  if ($sizeLiteralMcp.ExitCode -ne 0 -or $sizeLiteralMcp.TimedOut -or $sizeLiteralMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=size-literals') { throw "AST size-literal positive MCP runtime failed.`n$($sizeLiteralMcp.Output)" }
  Write-Host 'END AST size-literal positive MCP runtime'
  $astCliShards = @(
    @{ Name = 'shard-1'; Script = 'run-ast-cli.ps1'; Arguments = @('-Shard', '1'); Completion = 'AST_CLI_CHECKPOINT=shard-1-complete' },
    @{ Name = 'shard-2'; Script = 'run-ast-cli-shard-2.ps1'; Arguments = @(); Completion = 'AST_CLI_CHECKPOINT=shard-2-complete' },
    @{ Name = 'shard-3'; Script = 'run-ast-cli-shard-3.ps1'; Arguments = @(); Completion = 'AST_CLI_CHECKPOINT=shard-3-complete' },
    @{ Name = 'shard-4'; Script = 'run-ast-cli-shard-4.ps1'; Arguments = @(); Completion = 'AST_CLI_CHECKPOINT=shard-4-complete' },
    @{ Name = 'shard-5'; Script = 'run-ast-cli-shard-5.ps1'; Arguments = @(); Completion = 'AST_CLI_CHECKPOINT=shard-5-complete' },
    @{ Name = 'shard-6'; Script = 'run-ast-cli-shard-6.ps1'; Arguments = @(); Completion = 'AST_CLI_CHECKPOINT=shard-6-complete' }
  )
  if ($env:XPSCRIPT_LANGUAGE_CLI_SHARDS_EXTERNAL -eq 'true') {
    Write-Host 'AST_CLI_SHARDS_DELEGATED_TO_LANGUAGE_WORKFLOW_MATRIX=OK'
  } else {
    foreach ($shard in $astCliShards) {
      $shardArguments = @('-NoProfile', '-File', "./tests/ast-compile-probe/$($shard.Script)") + $shard.Arguments
      $shardResult = Invoke-Bounded 'pwsh' $shardArguments 1800000 "AST CLI $($shard.Name)"
      if ($shardResult.ExitCode -ne 0 -or $shardResult.Output -notmatch [regex]::Escape($shard.Completion)) {
        throw "AST CLI $($shard.Name) failed or omitted its completion marker.`n$($shardResult.Output)"
      }
      Write-Host "AST_CLI_SHARD_OK=$($shard.Name)"
    }
  }
  Write-Host 'FULLTEST_CHECKPOINT=ast-finalizer-seam-start'
  $finalizerFixture = (Resolve-Path './tests/ast-compile-probe/class-lifecycle.xps').Path
  $finalizerTestTarget = Join-Path $env:XPSCRIPT_TEMP_ROOT 'ast-finalizer-seam'
  $finalizerNormalTarget = Join-Path $env:XPSCRIPT_TEMP_ROOT 'ast-finalizer-normal'
  $previousFinalizerMode = $env:XPSCRIPT_AST_FINALIZER_TEST
  try {
    $env:XPSCRIPT_AST_FINALIZER_TEST = '1'
    $finalizerTestCompile = Invoke-Bounded 'dotnet' @($compilerDll, 'ast-compile', $finalizerFixture, '-o', $finalizerTestTarget, '--debug') 180000 'AST finalizer test-seam compile'
  } finally {
    if ($null -eq $previousFinalizerMode) { Remove-Item Env:\XPSCRIPT_AST_FINALIZER_TEST -ErrorAction SilentlyContinue }
    else { $env:XPSCRIPT_AST_FINALIZER_TEST = $previousFinalizerMode }
  }
  if ($finalizerTestCompile.ExitCode -ne 0) { throw "AST finalizer test-seam compilation failed.`n$($finalizerTestCompile.Output)" }
  $previousFinalizerMode = $env:XPSCRIPT_AST_FINALIZER_TEST
  try {
    $env:XPSCRIPT_AST_FINALIZER_TEST = '1'
    $finalizerTestRun = Invoke-Bounded 'dotnet' @((Join-Path $finalizerTestTarget 'Generated.dll')) 30000 'AST finalizer test-seam execution'
  } finally {
    if ($null -eq $previousFinalizerMode) { Remove-Item Env:\XPSCRIPT_AST_FINALIZER_TEST -ErrorAction SilentlyContinue }
    else { $env:XPSCRIPT_AST_FINALIZER_TEST = $previousFinalizerMode }
  }
  if ($finalizerTestRun.ExitCode -ne 0 -or $finalizerTestRun.Output -notmatch 'AST_FINALIZER_SEAM_ENABLED') { throw "AST finalizer test seam was not enabled.`n$($finalizerTestRun.Output)" }
  $previousFinalizerMode = $env:XPSCRIPT_AST_FINALIZER_TEST
  try {
    Remove-Item Env:\XPSCRIPT_AST_FINALIZER_TEST -ErrorAction SilentlyContinue
    $finalizerNormalCompile = Invoke-Bounded 'dotnet' @($compilerDll, 'ast-compile', $finalizerFixture, '-o', $finalizerNormalTarget, '--debug') 180000 'AST normal finalizer compile'
  } finally {
    if ($null -eq $previousFinalizerMode) { Remove-Item Env:\XPSCRIPT_AST_FINALIZER_TEST -ErrorAction SilentlyContinue }
    else { $env:XPSCRIPT_AST_FINALIZER_TEST = $previousFinalizerMode }
  }
  if ($finalizerNormalCompile.ExitCode -ne 0) { throw "AST normal finalizer compilation failed.`n$($finalizerNormalCompile.Output)" }
  $previousFinalizerMode = $env:XPSCRIPT_AST_FINALIZER_TEST
  try {
    $env:XPSCRIPT_AST_FINALIZER_TEST = '1'
    $finalizerNormalRun = Invoke-Bounded 'dotnet' @((Join-Path $finalizerNormalTarget 'Generated.dll')) 30000 'AST normal finalizer execution'
  } finally {
    if ($null -eq $previousFinalizerMode) { Remove-Item Env:\XPSCRIPT_AST_FINALIZER_TEST -ErrorAction SilentlyContinue }
    else { $env:XPSCRIPT_AST_FINALIZER_TEST = $previousFinalizerMode }
  }
  if ($finalizerNormalRun.ExitCode -ne 0 -or $finalizerNormalRun.Output -match 'AST_FINALIZER_SEAM_ENABLED') { throw "AST finalizer test seam leaked into a normal compile.`n$($finalizerNormalRun.Output)" }
  Write-Host 'FULLTEST_CHECKPOINT=ast-finalizer-seam-complete'
  # Keep incompatible override signature regression first while inheritance semantics are active.
  $overrideBad = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./samples/class-override-signature-error.xps','-o',(Join-Path $fullTestOutputRoot 'class-override-signature-error'),'--runtime=false','--debug') $compileTimeoutMilliseconds 'incompatible class override diagnostic'
  if ($overrideBad.ExitCode -eq 0) { throw 'Incompatible class override unexpectedly compiled.' }
  if ($overrideBad.Output -notmatch 'XPS2007' -or $overrideBad.Output -notmatch 'incompatible override') { throw 'Incompatible class override did not produce XPS2007.' }
  $overrideGood = Run-Xps ./samples/class-override-signature-ok.xps class-override-signature-ok
  if ($overrideGood.Output -notmatch "(?m)^7\s*$") { throw 'Compatible class override regression failed.' }

  # Cover property overrides separately from method overrides.
  $propertyOverrideBad = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./samples/class-property-override-signature-error.xps','-o',(Join-Path $fullTestOutputRoot 'class-property-override-signature-error'),'--runtime=false','--debug') $compileTimeoutMilliseconds 'incompatible property override diagnostic'
  if ($propertyOverrideBad.ExitCode -eq 0) { throw 'Incompatible property override unexpectedly compiled.' }
  if ($propertyOverrideBad.Output -notmatch 'XPS2007' -or $propertyOverrideBad.Output -notmatch 'incompatible override') { throw 'Incompatible property override did not produce XPS2007.' }
  $propertyOverrideGood = Run-Xps ./samples/class-property-override-signature-ok.xps class-property-override-signature-ok
  if ($propertyOverrideGood.Output -notmatch "(?m)^base:child\s*$") { throw 'Compatible property override regression failed.' }

  # Keep the smallest Parent visibility regression first while inheritance semantics are active.
  $parentPrivate = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./samples/class-parent-private-error.xps','-o',(Join-Path $fullTestOutputRoot 'class-parent-private-error'),'--runtime=false','--debug') $compileTimeoutMilliseconds 'Parent private access diagnostic'
  if ($parentPrivate.ExitCode -eq 0) { throw 'Parent private access unexpectedly compiled.' }
  if ($parentPrivate.Output -notmatch 'XPS2009' -or $parentPrivate.Output -notmatch 'Private base member') { throw 'Parent private access did not produce XPS2009.' }

  # Keep the focused inheritance contract near the front while class migration is active.
  $inheritance = Run-Xps ./samples/class-inheritance-contract.xps class-inheritance-contract
  if ($inheritance.Output -notmatch 'INHERIT=base:touch\|base:touch\|base:touch:property') { throw 'Class inheritance Me/Parent contract regression failed.' }
  if ($inheritance.Output -notmatch 'CHILD_DELETE[\s\S]*BASE_DELETE') { throw 'Class Delete inheritance order regression failed.' }

  # Keep the smallest regression for the latest compiler failure first.
  $isNothing = Run-Xps ./samples/is-nothing-unary-not-regression.xps is-nothing-unary-not-regression
  if ($isNothing.Output -notmatch 'IS-NOTHING=OK') { throw 'Is Nothing unary-Not rewrite regression failed.' }

  # Keep the smallest regression for the latest compiler failure first.
  $r = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./samples/function-result-name-conflict-error.xps','-o',(Join-Path $fullTestOutputRoot 'function-result-name-conflict-error'),'--runtime=false','--debug') $compileTimeoutMilliseconds 'function result name conflict'
  if ($r.ExitCode -eq 0) { throw 'Function result name conflict unexpectedly compiled.' }
  if ($r.Output -notmatch 'XPS2014' -or $r.Output -notmatch 'conflicts with the function result name') { throw 'Function result name conflict did not produce XPS2014.' }

  # Keep the actively developed scope isolation regression early so CI surfaces failures immediately.
  $scope = Run-Xps ./samples/scope-isolation.xps scope-isolation
  foreach ($expected in @('LOCAL=40','STATIC=1','STATIC=2','GLOBAL=7','BYREF=4','ARRAY=22:3','LIST=kept:2')) { if ($scope.Output -notmatch [regex]::Escape($expected)) { throw "Scope isolation regression missing: $expected" } }
  Run-Xps ./samples/array-sort-regression.xps array-sort-regression | Out-Null
  Run-Xps ./samples/statement-layout-audit.xps statement-layout-audit | Out-Null
  Write-Host 'LANGUAGE_FULLTEST: passed'
}

if ((Should-Run 'notes') -and $Suite -ne 'language-runtime') {
  Write-Host '=== NOTES FULLTEST ==='
  $notesCollectionCountSource = './tests/ast-compile-probe/notes-document-collection-count-arithmetic.xps'
  $r = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile',$notesCollectionCountSource,'-o',(Join-Path $fullTestOutputRoot 'notes-document-collection-count-arithmetic'),'--runtime=false','--debug') $compileTimeoutMilliseconds 'Notes collection Count Long arithmetic'; if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  Write-Host 'NOTES_COLLECTION_COUNT_LONG_ARITHMETIC_OK'
  $r = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./samples/notes-document-send-surface.xps','-o',(Join-Path $fullTestOutputRoot 'ast-notes-send'),'--runtime=false','--debug') $compileTimeoutMilliseconds 'NotesDocument.Send diagnostics'; if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  if ($r.Output -notmatch 'warning: NotesDocument\.Send attachForm=True is not supported') { throw 'Expected NotesDocument.Send attachForm compiler warning was not emitted.' }
  $notesSendInclude = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/notes-send-warning-included-root.xps','-o',(Join-Path $fullTestOutputRoot 'ast-notes-send-included'),'--runtime=false','--debug') $compileTimeoutMilliseconds 'Included NotesDocument.Send diagnostics'
  if ($notesSendInclude.ExitCode -ne 0 -or $notesSendInclude.Output -notmatch 'warning: NotesDocument\.Send attachForm=True is not supported') { throw "Included NotesDocument.Send warning was not emitted from package syntax (tests/ast-compile-probe/notes-send-warning-included.xps).`n$($notesSendInclude.Output)" }
  Write-Host 'NOTES_SEND_WARNING_INCLUDED_FILE_OK'
  Write-Host 'BEGIN NotesDocument.Send MCP warning parity'
  $notesSendWarningMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--notes-send-warning-only') $compileTimeoutMilliseconds 'NotesDocument.Send CLI/MCP warning parity'
  if ($notesSendWarningMcp.ExitCode -ne 0 -or $notesSendWarningMcp.Output -notmatch 'MCP_NOTES_SEND_WARNING_OK') { throw "NotesDocument.Send MCP warning parity failed.`n$($notesSendWarningMcp.Output)" }
  Write-Host 'END NotesDocument.Send MCP warning parity'
  # A core-only Notes program must compile without activating MIME dependencies
  # or initializing an installed Notes client. This also covers server companions.
  $notesCoreAstPath = Join-Path $fullTestOutputRoot 'notes-session-core-ast'
  $notesCoreAst = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/notes-session-core-next.xps','-o',$notesCoreAstPath,'--debug') $compileTimeoutMilliseconds 'Core-only Notes AST compile'
  if ($notesCoreAst.ExitCode -ne 0) { exit $notesCoreAst.ExitCode }
  $notesCoreAstRun = Invoke-Bounded 'dotnet' @("$notesCoreAstPath/Generated.dll") $runtimeTimeoutMilliseconds 'Core-only Notes AST run'
  if ($notesCoreAstRun.ExitCode -ne 0 -or $notesCoreAstRun.Output.Trim() -ne 'NOTES_SESSION_CORE_OK') { throw 'Core-only Notes AST regression failed.' }
  Write-Host 'BEGIN Notes Is Nothing AST CLI/MCP parity'
  $notesNothingParity = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=notes-session-core-next') $compileTimeoutMilliseconds 'Notes Is Nothing AST CLI/MCP parity'
  if ($notesNothingParity.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=notes-session-core-next') { throw 'Notes Is Nothing CLI/MCP parity probe did not complete.' }
  Write-Host 'END Notes Is Nothing AST CLI/MCP parity'
  $notesTypedLocalsParity = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=notes-session-identity') $compileTimeoutMilliseconds 'Typed Notes local CLI/MCP compile parity'
  if ($notesTypedLocalsParity.Output -notmatch 'MCP_FOCUSED_COMPILE_OK fixture=notes-session-identity') { throw 'Typed Notes local CLI/MCP compile parity probe did not complete.' }
  Write-Host 'TYPED_NOTES_LOCAL_CLI_MCP_COMPILE_PARITY_OK'
  Write-Host 'BEGIN Variant Notes value reads CLI/MCP compile parity'
  $notesVariantDocumentRead = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=notes-variant-document-value-read') $compileTimeoutMilliseconds 'Variant Notes value-read compile parity'
  if ($notesVariantDocumentRead.ExitCode -ne 0 -or $notesVariantDocumentRead.TimedOut -or $notesVariantDocumentRead.Output -notmatch 'MCP_FOCUSED_COMPILE_OK fixture=notes-variant-document-value-read') { throw "Variant Notes value-read compile parity failed.`n$($notesVariantDocumentRead.Output)" }
  Write-Host 'NOTES_VARIANT_VALUE_READS_CLI_MCP_COMPILE_PARITY_OK'
  $notesVariantSourceDispatch = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--notes-variant-source-only') $compileTimeoutMilliseconds 'Variant Notes generated C# dynamic dispatch ownership'
  if ($notesVariantSourceDispatch.ExitCode -ne 0 -or $notesVariantSourceDispatch.Output -notmatch 'AST_NOTES_VARIANT_DYNAMIC_SOURCE_OK' -or $notesVariantSourceDispatch.Output -notmatch 'AST_NOTES_VARIANT_SET_NOTHING_SOURCE_OK') { throw "Variant Notes AST generated-source dispatch audit failed.`n$($notesVariantSourceDispatch.Output)" }
  Write-Host 'NOTES_VARIANT_AST_DYNAMIC_SOURCE_OWNERSHIP_OK'
  Write-Host 'NOTES_VARIANT_SET_NOTHING_AST_SOURCE_OK'
  Write-Host 'END Variant Notes value reads CLI/MCP compile parity'
  Write-Host 'BEGIN NotesAgent RunOnServer CLI/MCP compile parity'
  $notesAgentParity = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=notes-agent-runtime-test') $compileTimeoutMilliseconds 'NotesAgent RunOnServer CLI/MCP compile parity'
  if ($notesAgentParity.ExitCode -ne 0 -or $notesAgentParity.TimedOut -or $notesAgentParity.Output -notmatch 'MCP_FOCUSED_COMPILE_OK fixture=notes-agent-runtime-test') { throw "NotesAgent RunOnServer CLI/MCP compile parity failed.`n$($notesAgentParity.Output)" }
  Write-Host 'NOTES_AGENT_RUN_ON_SERVER_CLI_MCP_COMPILE_PARITY_OK'
  Write-Host 'END NotesAgent RunOnServer CLI/MCP compile parity'
  Write-Host 'BEGIN Notes module initializer type validation'
  $notesModuleInitializerSource = './tests/ast-compile-probe/notes-module-initializer-type-error.xps'
  $notesModuleInitializer = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile',$notesModuleInitializerSource,'-o',(Join-Path $fullTestOutputRoot 'notes-module-initializer-type-error'),'--runtime=false','--debug') $compileTimeoutMilliseconds 'Notes module initializer type diagnostic'
  if ($notesModuleInitializer.ExitCode -eq 0 -or $notesModuleInitializer.Output -notmatch 'XPS2001' -or $notesModuleInitializer.Output -notmatch 'notes-module-initializer-type-error\.xps:3:') { throw 'Notes module initializer type mismatch diagnostic did not preserve XPS2001 and its source line.' }
  $notesModulePropertyInitializerSource = './tests/ast-compile-probe/notes-module-initializer-property-type-error.xps'
  $notesModulePropertyInitializer = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile',$notesModulePropertyInitializerSource,'-o',(Join-Path $fullTestOutputRoot 'notes-module-initializer-property-type-error'),'--runtime=false','--debug') $compileTimeoutMilliseconds 'Notes module property initializer type diagnostic'
  if ($notesModulePropertyInitializer.ExitCode -eq 0 -or $notesModulePropertyInitializer.Output -notmatch 'XPS2001' -or $notesModulePropertyInitializer.Output -notmatch 'notes-module-initializer-property-type-error\.xps:3:') { throw 'Notes module property initializer type mismatch diagnostic did not preserve XPS2001 and its source line.' }
  Write-Host 'NOTES_MODULE_INITIALIZER_TYPE_DIAGNOSTIC_OK'
  $notesLocalInitializerSource = './tests/ast-compile-probe/notes-local-initializer-type-error.xps'
  $notesLocalInitializer = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile',$notesLocalInitializerSource,'-o',(Join-Path $fullTestOutputRoot 'notes-local-initializer-type-error'),'--runtime=false','--debug') $compileTimeoutMilliseconds 'Notes local initializer type diagnostic'
  if ($notesLocalInitializer.ExitCode -eq 0 -or $notesLocalInitializer.Output -notmatch 'XPS2001' -or $notesLocalInitializer.Output -notmatch 'notes-local-initializer-type-error\.xps:3:29') { throw 'Notes local initializer type mismatch diagnostic did not preserve XPS2001 and its source location.' }
  $notesLocalInitializerParity = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--diagnostic-fixture-only=notes-local-initializer-type-error') $compileTimeoutMilliseconds 'Notes local initializer CLI/MCP diagnostic parity'
  if ($notesLocalInitializerParity.ExitCode -ne 0 -or $notesLocalInitializerParity.Output -notmatch 'MCP_FOCUSED_DIAGNOSTIC_OK fixture=notes-local-initializer-type-error') { throw 'Notes local initializer CLI/MCP diagnostic parity failed.' }
  Write-Host 'NOTES_LOCAL_INITIALIZER_TYPE_DIAGNOSTIC_OK'
  Write-Host 'END Notes module initializer type validation'
  $notesPasswordOpenSource = './samples/notes-session-password-local-open-runtime-test.xps'
  $notesPasswordOpen = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile',$notesPasswordOpenSource,'-o',(Join-Path $fullTestOutputRoot 'notes-session-password-local-open'),'--runtime=false','--debug') $compileTimeoutMilliseconds 'Notes password local NSF open regression'
  if ($notesPasswordOpen.ExitCode -ne 0) { exit $notesPasswordOpen.ExitCode }
  Write-Host 'NOTES_PASSWORD_LOCAL_NSF_OPEN_COMPILE_OK'
  $notesCountArithmeticSource = './tests/ast-compile-probe/notes-count-long-arithmetic.xps'
  $r = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile',$notesCountArithmeticSource,'-o',(Join-Path $fullTestOutputRoot 'notes-count-long-arithmetic'),'--runtime=false','--debug') $compileTimeoutMilliseconds 'Notes collection count Long arithmetic'
  if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  Write-Host 'NOTES_COUNT_LONG_ARITHMETIC_OK'
  $notesStreamPositionSource = './tests/ast-compile-probe/notes-stream-position-int32.xps'
  $r = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile',$notesStreamPositionSource,'-o',(Join-Path $fullTestOutputRoot 'notes-stream-position-int32'),'--runtime=false','--debug') $compileTimeoutMilliseconds 'Typed NotesStream Int32 property assignment'
  if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  Write-Host 'NOTES_STREAM_TYPED_INT32_PROPERTY_OK'
  foreach ($sample in @('notes-dxl-import-export-surface','notes-stream-runtime-test','notes-view-key-runtime-test','notes-richtext-numeric-setters-runtime-test','notes-item-array-runtime-test','notes-dxl-log-runtime-test','notes-modified-documents-runtime-test','notes-computewithform-byref-runtime-test','notes-full-domino-runtime-test','notes-session-full-runtime-test','notes-mail-surface','notes-mail-no-mime-surface','notes-ping-server-runtime-test')) {
    $source = "./samples/$sample.xps"
    $r = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile',$source,'-o',(Join-Path $fullTestOutputRoot "ast-$sample"),'--runtime=false','--debug') $compileTimeoutMilliseconds "Notes AST compile $source"
    if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  }
  $r = Invoke-Bounded 'dotnet' @('run','--project','./tests/NotesRichTextDiagnostic/NotesRichTextDiagnostic.csproj','-c','Release','-p:BuildInParallel=false','--','./samples/notes-database-query-access-runtime-test.xps',(Join-Path $fullTestOutputRoot 'notes-query-access')) $compileTimeoutMilliseconds 'Notes QueryAccess surface'; if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  if ($isWindowsHost) { $r = Invoke-Bounded 'dotnet' @('run','--project','./tests/NotesFullRuntimeSurfaceAudit/NotesFullRuntimeSurfaceAudit.csproj','-c','Release','-p:BuildInParallel=false','--','NotesSession','NotesDocument','NotesDatabase','NotesDXLImporter','NotesDXLExporter') $compileTimeoutMilliseconds 'Notes surface audit'; if ($r.ExitCode -ne 0) { exit $r.ExitCode } }
  Write-Host 'NOTES_FULLTEST: passed'
}

if (Should-RunRuntimeSection 'core') {
  Write-Host "=== XP RUNTIME FULLTEST: $Suite ==="
  Write-Host 'FULLTEST_CHECKPOINT=api-property-smoke-start'
  $apiPropertyOutput = Join-Path $fullTestOutputRoot ('api-property-smoke-' + [Guid]::NewGuid().ToString('N'))
  $apiPropertySmoke = Invoke-Bounded 'pwsh' @('-NoProfile','-File','./tests/ApiSurfaceAudit/run-api-surface-audit.ps1','-PropertySmokeOnly','-PropertySmokeOutputRoot',$apiPropertyOutput) 900000 'focused runtime API property smoke across 11 families'
  if ($apiPropertySmoke.ExitCode -ne 0 -or $apiPropertySmoke.Output -notmatch 'API_PROPERTY_SMOKE_SUMMARY passed=12 total=12' -or $apiPropertySmoke.Output -notmatch 'API_PROPERTY_SMOKE_OK family=xpimage' -or $apiPropertySmoke.Output -notmatch 'API_PROPERTY_SMOKE_OK family=network-tools' -or $apiPropertySmoke.Output -notmatch 'API_PROPERTY_SMOKE_OK family=notes-domino' -or $apiPropertySmoke.Output -notmatch 'API_PROPERTY_SMOKE_OK family=http-database-integrations marker=domino=12\+supabase=7' -or $apiPropertySmoke.Output -notmatch 'API_PROPERTY_SMOKE_OK family=ui-form-and-list marker=UIFORM_UILISTVIEW_XPJSON_COMBINED=OK rows=2 selection=1 removal=1 columns=2 fields=6 controls=5') { throw "Focused runtime API property smoke failed.`n$($apiPropertySmoke.Output)" }
  Write-Host 'FULLTEST_CHECKPOINT=api-property-smoke-complete'
  Write-Host 'FULLTEST_CHECKPOINT=api-property-family-selector-start'
  $apiPropertyFamilyOutput = Join-Path $fullTestOutputRoot ('api-property-smoke-native-json-' + [Guid]::NewGuid().ToString('N'))
  $apiPropertyFamilySmoke = Invoke-Bounded 'pwsh' @('-NoProfile','-File','./tests/ApiSurfaceAudit/run-api-surface-audit.ps1','-PropertySmokeOnly','-PropertySmokeFamily','native-json','-PropertySmokeOutputRoot',$apiPropertyFamilyOutput) 180000 'selected runtime API family property smoke'
  if ($apiPropertyFamilySmoke.ExitCode -ne 0 -or $apiPropertyFamilySmoke.TimedOut -or $apiPropertyFamilySmoke.Output -notmatch 'API_PROPERTY_SMOKE_OK family=native-json' -or $apiPropertyFamilySmoke.Output -notmatch 'API_PROPERTY_SMOKE_SUMMARY passed=1 total=1 family=native-json' -or $apiPropertyFamilySmoke.Output -match 'API_PROPERTY_SMOKE_OK family=(process-execution|application-runtime)') { throw "Selected API property-family smoke did not run exactly native-json.`n$($apiPropertyFamilySmoke.Output)" }
  Write-Host 'FULLTEST_CHECKPOINT=api-property-family-selector-complete'
  $applicationDebug = Invoke-Bounded 'dotnet' @('run','--project','./tests/ApplicationDebugRuntimeProbe','-c','Release') 180000 'Application.Debug AST emission'
  if ($applicationDebug.ExitCode -ne 0 -or $applicationDebug.Output -notmatch 'APPLICATION-DEBUG-RUNTIME=OK') {
    throw 'ApplicationDebugRuntimeProbe failed.'
  }
  $applicationApi = Invoke-Bounded 'dotnet' @('run','--project','./tests/WebObjectsSmoke','-c','Release') 600000 'web object and application state API runtime'
  if ($applicationApi.ExitCode -ne 0 -or $applicationApi.Output -notmatch 'WEB-OBJECTS-SMOKE=OK') { throw "Web object and application state API runtime failed for samples/web-application-api.xps.`n$($applicationApi.Output)" }
  Write-Host 'FULLTEST_CHECKPOINT=runtime-core-start'
  Write-Host 'FULLTEST_CHECKPOINT=console-error-start'
  Compile-Xps ./samples/runtime-error-stacktrace-regression.xps runtime-error-stacktrace-regression
  $previousRuntimeDebug = $env:XPSCRIPT_RUNTIME_DEBUG
  try {
    $env:XPSCRIPT_RUNTIME_DEBUG = '0'
    $runtimeError = Invoke-CompiledXps 'runtime-error-stacktrace-regression' @() 'runtime error without debug'
    if ($runtimeError.ExitCode -ne 1 -or $runtimeError.Output.Trim() -ne 'error: runtime stacktrace regression') {
      throw './samples/runtime-error-stacktrace-regression.xps: expected a clean runtime error without managed stack details.'
    }
    $env:XPSCRIPT_RUNTIME_DEBUG = '1'
    $runtimeError = Invoke-CompiledXps 'runtime-error-stacktrace-regression' @() 'runtime error with debug'
    if ($runtimeError.ExitCode -ne 1 -or $runtimeError.Output -notmatch 'Program\.Main') {
      throw './samples/runtime-error-stacktrace-regression.xps: expected a managed stack trace in debug mode.'
    }
  } finally {
    $env:XPSCRIPT_RUNTIME_DEBUG = $previousRuntimeDebug
  }
  Write-Host 'FULLTEST_CHECKPOINT=console-error-complete'
  foreach ($case in @(@('array-storage-bounds','ARRAY_STORAGE_BOUNDS_OK'), @('class-constructor-list','LIST_CONSTRUCTORS_OK'), @('class-constructor-variant','VARIANT_CONSTRUCTORS_OK'), @('class-constructor-native','NATIVE_CONSTRUCTORS_OK'))) {
    $target = Join-Path $fullTestOutputRoot "ast-$($case[0])"
    $compiled = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile',"./tests/ast-compile-probe/$($case[0]).xps",'-o',$target) 180000 "AST constructor $($case[0])"
    if ($compiled.ExitCode -ne 0) { throw "AST constructor compilation failed: $($case[0])" }
    $executed = Invoke-Bounded 'dotnet' @("$target/Generated.dll") 30000 "AST constructor execution $($case[0])"
    if ($executed.ExitCode -ne 0 -or $executed.Output -notmatch $case[1]) { throw "AST constructor execution failed: $($case[0])" }
  }
  Write-Host 'FULLTEST_CHECKPOINT=ast-image-ownership-start'
  $imageGetters = Invoke-Bounded 'pwsh' @('-NoProfile','-File','./tests/ast-compile-probe/run-ast-image-get.ps1') 900000 'AST image ownership, accessors, constructors and cleanup'
  if ($imageGetters.ExitCode -ne 0 -or $imageGetters.Output -notmatch 'AST_IMAGE_GETTERS_OK' -or $imageGetters.Output -notmatch 'AST_IMAGE_SETTERS_OK' -or $imageGetters.Output -notmatch 'AST_IMAGE_FIELD_DELETE_OK' -or $imageGetters.Output -notmatch 'AST_IMAGE_DESTRUCTORS_OK' -or $imageGetters.Output -notmatch 'AST_IMAGE_DERIVED_DESTRUCTORS_OK' -or $imageGetters.Output -notmatch 'AST_IMAGE_CONSTRUCTORS_OK' -or $imageGetters.Output -notmatch 'AST_IMAGE_DERIVED_CONSTRUCTORS_OK' -or $imageGetters.Output -notmatch 'AST_IMAGE_OPTIONAL_CONSTRUCTORS_OK' -or $imageGetters.Output -notmatch 'AST_IMAGE_BYREF_CONSTRUCTORS_OK' -or $imageGetters.Output -notmatch 'AST_IMAGE_MIXED_CONSTRUCTORS_OK' -or $imageGetters.Output -notmatch 'AST_IMAGE_OPTIONAL_BYREF_CONSTRUCTORS_OK' -or $imageGetters.Output -notmatch 'AST_IMAGE_REFERENCE_CONSTRUCTORS_OK' -or $imageGetters.Output -notmatch 'AST_IMAGE_BYREF_REFERENCE_CONSTRUCTORS_OK' -or $imageGetters.Output -notmatch 'AST_IMAGE_OPTIONAL_REFERENCE_CONSTRUCTORS_OK' -or $imageGetters.Output -notmatch 'AST_IMAGE_OPTIONAL_REFREF_CONSTRUCTORS_OK' -or $imageGetters.Output -notmatch 'AST_IMAGE_VARIANT_CONSTRUCTORS_OK' -or $imageGetters.Output -notmatch 'AST_IMAGE_LIST_CONSTRUCTORS_OK') { throw 'AST image accessor/field/destructor lifetime regression failed.' }
  if ($imageGetters.Output -notmatch 'AST_IMAGE_ARRAY_BYTE_INTEROP_OK' -or $imageGetters.Output -notmatch 'AST_IMAGE_INDEXED_PROPERTY_OK') { throw 'AST native Byte array/indexed image property regression missing.' }
  Write-Host 'FULLTEST_CHECKPOINT=ast-image-ownership-complete'
  $applicationAst = Invoke-Bounded 'dotnet' @('run','--project','./tests/AstApplicationRuntimeProbe','-c','Release') 180000 'native Application AST/normal runtime, services, metadata and diagnostics'
  if ($applicationAst.ExitCode -ne 0 -or $applicationAst.Output -notmatch 'AST_APPLICATION_RUNTIME_OK' -or $applicationAst.Output -notmatch 'AST_FRAMEWORK_CACHE_IDENTITY_OK' -or $applicationAst.Output -notmatch 'AST_APPLICATION_ICON_SNAPSHOT_OK') { throw 'Native Application runtime parity, icon snapshot dependency, or framework cache invalidation failed.' }
  Write-Host 'FULLTEST_CHECKPOINT=application-ui-metadata-start'
  $applicationUi = Invoke-Bounded 'dotnet' @('run','--project','./tests/ApplicationUiMetadataProbe','-c','Release') 300000 'Application UI AST metadata, icon validation and Windows executable output'
  if ($applicationUi.ExitCode -ne 0 -or $applicationUi.Output -notmatch 'APPLICATION-UI-METADATA=OK') { throw 'Application UI AST metadata regression failed: tests/ApplicationUiMetadataProbe/Program.cs' }
  Write-Host 'FULLTEST_CHECKPOINT=application-ui-metadata-complete'
  foreach ($applicationProbe in @('ApplicationRuntimeIsolationProbe','ApplicationRuntimeConcurrencyProbe')) {
    $probe = Invoke-Bounded 'dotnet' @('run','--project',"./tests/$applicationProbe",'-c','Release') 180000 $applicationProbe
    if ($probe.ExitCode -ne 0) { throw "$applicationProbe failed.`n$($probe.Output)" }
  }
  Write-Host 'FULLTEST_CHECKPOINT=runtime-core-complete'
}

if (Should-RunRuntimeSection 'http') {
  Write-Host 'FULLTEST_CHECKPOINT=runtime-http-start'
  Write-Host 'FULLTEST_CHECKPOINT=http-runtime-probe-start'
  $uiFileWeb = Invoke-Bounded 'dotnet' @('run','--project','./tests/AstHttpRuntimeProbe','-c','Release','--','.', '--uifile-web-only') 60000 'UIFile multipart Accept and Multiple validation'
  if ($uiFileWeb.ExitCode -ne 0 -or $uiFileWeb.TimedOut -or $uiFileWeb.Output -notmatch 'AST_UIFILE_WEB_UPLOAD_VALIDATION_OK') { throw "UIFile web upload validation regression failed (XpsUIWebRuntimeBridge.FileJson).`n$($uiFileWeb.Output)" }
  $httpAst = Invoke-Bounded 'dotnet' @('run','--project','./tests/AstHttpRuntimeProbe','-c','Release') 180000 'native HTTP accessor reference/multipart/disposal/security coverage and HTTP/TLS AST/normal parity'
  if ($httpAst.ExitCode -ne 0) { throw "Native HTTP/XPAI/Notes HTTP runtime probe failed; inspect the named source fixture and captured compiler/runtime diagnostics.`n$($httpAst.Output)" }
  foreach ($marker in @('AST_XPAI_STREAM_OK','AST_XPAI_CANCEL_OK','AST_XPAI_PROVIDER_TOOL_OK','AST_NOTES_HTTP_REQUEST_OK','AST_HTTP_ACCESSORS_OK','AST_HTTP_TLS_RUNTIME_OK')) {
    if ($httpAst.Output -notmatch [regex]::Escape($marker)) { throw "Native HTTP/XPAI/Notes HTTP runtime probe omitted expected marker $marker.`n$($httpAst.Output)" }
  }
  Write-Host 'FULLTEST_CHECKPOINT=http-runtime-probe-complete'
  Write-Host 'FULLTEST_CHECKPOINT=mcp-http-runtime-start'
  $httpMcpRuntime = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=http-mcp-runtime') $compileTimeoutMilliseconds 'MCP-generated native HTTP runtime against loopback mock'
  if ($httpMcpRuntime.ExitCode -ne 0 -or $httpMcpRuntime.TimedOut -or $httpMcpRuntime.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=http-mcp-runtime') { throw "MCP-generated HTTP runtime failed (tests/ast-compile-probe/http-mcp-runtime.xps).`n$($httpMcpRuntime.Output)" }
  Write-Host 'FULLTEST_CHECKPOINT=mcp-http-runtime-complete'
  Write-Host 'FULLTEST_CHECKPOINT=runtime-http-complete'
}

if (Should-RunRuntimeSection 'objects') {
  Write-Host 'FULLTEST_CHECKPOINT=runtime-objects-start'
  $desktopGrid = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--desktop-grid-only','--debug') $compileTimeoutMilliseconds 'Avalonia nested UI grid and UIListView selection interaction'
  if ($desktopGrid.ExitCode -ne 0 -or $desktopGrid.TimedOut -or $desktopGrid.Output -notmatch 'DESKTOP_GRID_RESTORE_OK' -or $desktopGrid.Output -notmatch 'DESKTOP_GRID_CALLBACK_STATE_OK' -or $desktopGrid.Output -notmatch 'DESKTOP_GRID_FIELD_PATCH_INHERITANCE_OK' -or $desktopGrid.Output -notmatch 'DESKTOP_LISTVIEW_EVENT_OK' -or $desktopGrid.Output -notmatch 'DESKTOP_LISTVIEW_RIGHT_CLICK_POINTER_ROW_OK' -or $desktopGrid.Output -notmatch 'DESKTOP_UIFORM_RIGHTCLICK_ALL_COMPONENTS_OK' -or $desktopGrid.Output -notmatch 'DESKTOP_AUTOCOMPLETE_PROVIDER_OK' -or $desktopGrid.Output -notmatch 'DESKTOP_PANEL_COMPOSITION_OK' -or $desktopGrid.Output -notmatch 'DESKTOP_CHOICE_GROUP_EVENT_OK' -or $desktopGrid.Output -notmatch 'DESKTOP_CHOICE_STATE_PATCH_OK' -or $desktopGrid.Output -notmatch 'DESKTOP_CHOICE_ENABLED_PATCH_OK' -or $desktopGrid.Output -notmatch 'DESKTOP_MEDIA_EVENT_DOCUMENT_OK' -or $desktopGrid.Output -notmatch 'DESKTOP_CAROUSEL_EVENT_BRIDGE_OK') { throw ('Desktop UI grid, panel composition, media events, carousel or UIListView regression failed (tests/ast-compile-probe/DesktopGridProbe.cs).' + [Environment]::NewLine + $desktopGrid.Output) }
  $desktopMultiSelect = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--desktop-multiselect-submit-runtime-only','--debug') $compileTimeoutMilliseconds 'Desktop MultiSelect and CheckBoxGroup submitted arrays'
  if ($desktopMultiSelect.ExitCode -ne 0 -or $desktopMultiSelect.TimedOut -or $desktopMultiSelect.Output -notmatch 'AST_DESKTOP_MULTISELECT_SUBMIT_ARRAYS_OK') { throw "Desktop multi-choice submit values must preserve selected arrays (src/XPScript.UI.Desktop/DesktopFormHost.cs).`n$($desktopMultiSelect.Output)" }
  $desktopAccessibilityFocus = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--headless-ast-generated') $compileTimeoutMilliseconds 'Generated UIForm desktop focus bridge'
  if ($desktopAccessibilityFocus.ExitCode -ne 0 -or $desktopAccessibilityFocus.TimedOut -or $desktopAccessibilityFocus.Output -notmatch 'HEADLESS_AST_GENERATED_FOCUS_OK') { throw ('Generated UIForm desktop focus bridge failed (tests/DesktopUIFormLifecycleSmoke/Program.cs).`n' + $desktopAccessibilityFocus.Output) }
  $desktopColorField = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--headless-uiform-color-field') $compileTimeoutMilliseconds 'Desktop UIForm ColorField swatch selection and submitted value'
  if ($desktopColorField.ExitCode -ne 0 -or $desktopColorField.TimedOut -or $desktopColorField.Output -notmatch 'DESKTOP_COLORFIELD_PICKER_SUBMIT_OK') { throw ('Desktop UIForm ColorField picker regression failed (tests/DesktopUIFormLifecycleSmoke/Program.cs).' + [Environment]::NewLine + $desktopColorField.Output) }
  $carouselImages = Run-Xps ./samples/android-carousel-api.xps ui-carousel-images
  if ($carouselImages.Output -notmatch 'ANDROID-CAROUSEL-API=ready') { throw "Carousel XPImage regression failed (samples/android-carousel-api.xps). $($carouselImages.Output)" }
  $uiImageSource = Run-Xps ./samples/ui-image-xpimage-source.xps ui-image-xpimage-source
  if ($uiImageSource.Output -notmatch 'UI_IMAGE_XPIMAGE_SOURCE_OK') { throw "UIImage XPImage source regression failed (samples/ui-image-xpimage-source.xps). $($uiImageSource.Output)" }
  $uiImageDataUriLimit = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--uiform-image-data-uri-limit-only') $compileTimeoutMilliseconds 'UIForm bounded image data URI size policy'
  if ($uiImageDataUriLimit.ExitCode -ne 0 -or $uiImageDataUriLimit.TimedOut -or $uiImageDataUriLimit.Output -notmatch 'AST_UI_IMAGE_DATA_URI_SIZE_LIMIT_OK') { throw "UIForm image data URI source size policy regression failed (src/XPScript.Compiler/UIFormMediaButtonsPostProcessor.cs).`n$($uiImageDataUriLimit.Output)" }
  $uiImageRuntime = Get-Content -LiteralPath './src/XPScript.Compiler/UIExtensionRuntimeSource.cs' -Raw
  $uiImageCompiler = Get-Content -LiteralPath './src/XPScript.Compiler/AstCompiler.cs' -Raw
  $uiImageBridge = Get-Content -LiteralPath './src/XPScript.Compiler/UIExtensionDesktopRuntimeSource.cs' -Raw
  $uiImageBrowserHost = Get-Content -LiteralPath './src/XPScript.UI.Browser/BrowserRichMediaHost.cs' -Raw
  $uiImageCatalog = Get-Content -LiteralPath './src/XPScript.Compiler/AstUiFormSupport.cs' -Raw
  if ($uiImageRuntime -notmatch 'static partial void EncodeImageSource\(object\? value, ref string\? source\)' -or
      $uiImageRuntime -notmatch 'if \(source is null\) EncodeImageSource\(value, ref source\)' -or
      $uiImageCompiler -notmatch 'if \(value is XPImage image\)' -or
      $uiImageCompiler -notmatch 'source = "data:image/png;base64," \+ Convert.ToBase64String\(image.ToBytes\("png"\)\)' -or
      $uiImageCatalog -notmatch 'new AstNativeObjectSurface\.Member\("UIImage", "Source", "object"' -or
      $uiImageBridge -notmatch 'imageSource = field\.ImageSource' -or
      $uiImageBrowserHost -notmatch 'Read\(field, "imageSource"\)') {
    throw 'UIImage.Source XPImage encoding or UI renderer transport contract failed.'
  }
  Write-Host 'AST_UI_IMAGE_XPIMAGE_SOURCE_SURFACE_OK'
  $uiWebViewSurface = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/ui-webview-component-surface.xps','-o',(Join-Path $fullTestOutputRoot 'ui-webview-component-surface'),'--runtime=false','--debug') $compileTimeoutMilliseconds 'strict AST UIWebView documented component surface'
  if ($uiWebViewSurface.ExitCode -ne 0 -or $uiWebViewSurface.TimedOut) { throw "UIWebView documented component surface failed (tests/ast-compile-probe/ui-webview-component-surface.xps).`n$($uiWebViewSurface.Output)" }
  Write-Host 'AST_UI_WEBVIEW_COMPONENT_SURFACE_OK'
  $androidListViewState = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--android-listview-source-only') $compileTimeoutMilliseconds 'Android UIListView JSON rows and selection state'
  if ($androidListViewState.ExitCode -ne 0 -or $androidListViewState.TimedOut -or $androidListViewState.Output -notmatch 'AST_ANDROID_UI_LISTVIEW_STATE_SOURCE_OK' -or $androidListViewState.Output -notmatch 'AST_ANDROID_UI_LISTVIEW_NO_ROW_CLICK_PRESERVED_OK') { throw "Android UIListView source contract failed (src/XPScript.Compiler/AndroidUIHostSource.cs).`n$($androidListViewState.Output)" }
  $uiGridColumns = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--ui-grid-columns-component-only') $compileTimeoutMilliseconds 'UI default grid component API migration'
  if ($uiGridColumns.ExitCode -ne 0 -or $uiGridColumns.TimedOut -or $uiGridColumns.Output -notmatch 'AST_UI_GRID_COLUMNS_COMPONENT_OK' -or $uiGridColumns.Output -notmatch 'AST_UIFORM_LEGACY_GRID_COLUMNS_REJECTED') { throw "UI grid columns component migration failed (tests/ast-compile-probe/ui-grid-columns-component.xps).`n$($uiGridColumns.Output)" }
  $uiEventSetter = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--ui-event-setter-retired-only') $compileTimeoutMilliseconds 'UIEventObject retired named field setter rejection'
  if ($uiEventSetter.ExitCode -ne 0 -or $uiEventSetter.TimedOut -or $uiEventSetter.Output -notmatch 'AST_UI_EVENT_SET_FIELD_VALUE_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_LISTVIEW_SET_KEY_FIELD_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UIFORM_ADD_OPTION_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_COMPONENT_ADD_CHILD_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_COMPONENT_ADD_UI_ELEMENT_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_AUTOCOMPLETE_MISSING_HANDLER_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_AUTOCOMPLETE_LEGACY_PROVIDER_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_AUTOCOMPLETE_ON_SEARCH_OK' -or $uiEventSetter.Output -notmatch 'AST_UI_AUTOCOMPLETE_ON_SEARCH_RUNTIME_OK' -or $uiEventSetter.Output -notmatch 'AST_UI_AUTOCOMPLETE_CHANGE_INDEPENDENT_OK' -or $uiEventSetter.Output -notmatch 'AST_UI_DATE_RANGE_STRING_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_DATE_RANGE_WRONG_COMPONENT_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_PASSWORD_OWNER_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_SELECTION_MODE_OWNER_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_LENGTH_OWNER_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_REGEX_OWNER_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_REQUIRED_HIDDEN_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_HIDDEN_EVENT_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_HIDDEN_CLICK_EVENT_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_GRID_EVENT_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_WEBVIEW_EVENT_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_PROGRESS_EVENT_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_CARD_EVENT_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_OPTIONS_OWNER_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_ADD_OPTION_OWNER_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_LISTVIEW_OPTIONS_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_LISTVIEW_ADD_OPTION_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_IMAGE_CHANGE_EVENT_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_SEPARATOR_EVENT_REJECTED' -or $uiEventSetter.Output -notmatch 'AST_UI_IMAGE_READONLY_REJECTED') { throw "Retired named-field or inapplicable UI APIs were accepted or the probe failed.`n$($uiEventSetter.Output)" }
  $uiComponentConstructAdd = Run-Xps ./samples/ui-component-construct-add.xps ui-component-construct-add
  if ($uiComponentConstructAdd.Output -notmatch 'UI_COMPONENT_CONSTRUCT_ADD_OK' -or $uiComponentConstructAdd.Output -notmatch 'UI_COMPONENT_PANEL_COMPOSITION_OK' -or $uiComponentConstructAdd.Output -notmatch 'UI_COMPONENT_INSERT_REORDER_OK' -or $uiComponentConstructAdd.Output -notmatch 'UI_COMPONENT_CROSS_PARENT_MOVE_OK' -or $uiComponentConstructAdd.Output -notmatch 'UI_COMPONENT_CROSS_PARENT_INSERT_OK' -or $uiComponentConstructAdd.Output -notmatch 'UI_COMPONENT_POPULATED_GRID_MOVE_OK' -or $uiComponentConstructAdd.Output -notmatch 'UI_COMPONENT_DETACHED_CONTAINER_ATTACH_OK' -or $uiComponentConstructAdd.Output -notmatch 'UI_COMPONENT_DETACHED_CONFLICT_REJECTED_OK' -or $uiComponentConstructAdd.Output -notmatch 'UI_COMPONENT_DETACHED_DUPLICATE_ID_REJECTED_OK' -or $uiComponentConstructAdd.Output -notmatch 'UI_COMPONENT_DETACHED_OWNER_REJECTED_OK') { throw "UI component construction, panel composition or component move regression failed (samples/ui-component-construct-add.xps).`n$($uiComponentConstructAdd.Output)" }
  $uiEventTypeNormalization = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--ui-event-dispatch-only','--debug') $compileTimeoutMilliseconds 'UIEventObject event type normalization'
  if ($uiEventTypeNormalization.ExitCode -ne 0 -or $uiEventTypeNormalization.TimedOut -or $uiEventTypeNormalization.Output -notmatch 'AST_UI_EVENT_NOARG_HANDLER_OK' -or $uiEventTypeNormalization.Output -notmatch 'AST_UI_EVENT_TYPE_NORMALIZATION_OK' -or $uiEventTypeNormalization.Output -notmatch 'AST_UI_KEYBOARD_MODIFIER_PAYLOAD_OK' -or $uiEventTypeNormalization.Output -notmatch 'AST_UI_CAROUSEL_ONCHANGE_OK' -or $uiEventTypeNormalization.Output -notmatch 'AST_UIFILE_DISPATCH_VALIDATION_OK') { throw "UIEventObject/UIFile dispatch validation failed (tests/ast-compile-probe/ui-event-type-normalization.xps, UIFormEventDispatcherPostProcessor).`n$($uiEventTypeNormalization.Output)" }
  $browserWasmCarouselEvent = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--browser-wasm-carousel-event-only','--debug') $compileTimeoutMilliseconds 'Browser-WASM UICarousel change event runtime'
  if ($browserWasmCarouselEvent.ExitCode -ne 0 -or $browserWasmCarouselEvent.TimedOut -or $browserWasmCarouselEvent.Output -notmatch 'AST_BROWSER_WASM_CAROUSEL_CHANGE_RUNTIME_OK' -or $browserWasmCarouselEvent.Output -notmatch 'BROWSER_WASM_MAP_DOCUMENT_VIEWER_CAPABILITY_OK' -or $browserWasmCarouselEvent.Output -notmatch 'BROWSER_WASM_PROGRESS_ACTIVITY_RENDER_OK') { throw "Browser-WASM carousel, progress/activity or capability regression failed (src/XPScript.Web.Compiler/XpsBrowserWasmCompiler.cs).`n$($browserWasmCarouselEvent.Output)" }
  $uiRegexPattern = Run-Xps ./samples/ui-form-core.xps ui-form-core-regex-pattern
  if ($uiRegexPattern.Output -notmatch 'REGEX_VALIDATION_CONFIGURED=True' -or $uiRegexPattern.Output -notmatch 'BOUND_ENABLED=True') { throw "UIComponent.RegexPattern or UICheckBox boolean binding regression failed (samples/ui-form-core.xps).`n$($uiRegexPattern.Output)" }
  $browserWasmButtonResult = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--browser-wasm-button-result-only','--debug') $compileTimeoutMilliseconds 'Browser-WASM custom button result and event completion runtime'
  if ($browserWasmButtonResult.ExitCode -ne 0 -or $browserWasmButtonResult.TimedOut -or $browserWasmButtonResult.Output -notmatch 'AST_BROWSER_WASM_BUTTON_RESULT_RUNTIME_OK' -or $browserWasmButtonResult.Output -notmatch 'AST_BROWSER_WASM_LISTVIEW_POINTER_EVENTS_OK' -or $browserWasmButtonResult.Output -notmatch 'AST_BROWSER_WASM_UI_CONTAINER_APPEARANCE_OK' -or $browserWasmButtonResult.Output -notmatch 'AST_BROWSER_WASM_NESTED_SCROLLVIEW_BOUNDS_OK') { throw "Browser-WASM button result/ListView/container appearance/ScrollView regression failed (tests/ast-compile-probe/browser-wasm-autocomplete-search.cjs).`n$($browserWasmButtonResult.Output)" }
  $uiComponentConstructionSurface = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--uiform-component-construction-only') $compileTimeoutMilliseconds 'UI component-first API and retired UIFormField regression'
  if ($uiComponentConstructionSurface.ExitCode -ne 0 -or $uiComponentConstructionSurface.TimedOut -or $uiComponentConstructionSurface.Output -notmatch 'AST_UIFORMFIELD_LEGACY_TYPE_REJECTED' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UIFORM_LEGACY_REGEX_VALIDATION_REJECTED' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UIFORM_LEGACY_SET_LENGTH_REJECTED' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UIFORM_LEGACY_SET_REQUIRED_REJECTED' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_LISTVIEW_STANDALONE_DIALOG_REJECTED' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_LISTVIEW_RUNTIME_SURFACE_MATCH_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_COMPONENT_SIZING_SURFACE_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_COMPONENT_CHILDREN_ARRAY_TYPE_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_CAROUSEL_XPIMAGE_SOURCE_FIXTURE_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_SCROLLVIEW_CHILD_HOST_WIRING_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_IMAGE_XPIMAGE_SOURCE_SURFACE_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_SERVER_CONTAINER_STATE_INHERITANCE_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_COMPONENT_JSON_SELECTED_VALUES_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_COMPONENT_VALUES_ALIAS_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_COMPONENT_PREBOUND_VALUE_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_COMPONENT_REBOUND_VALUES_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_BUTTON_CUSTOM_RESULT_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_BUTTON_RESULT_CROSS_HOST_SERIALIZATION_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_BUTTON_RESULT_PUBLISH_ORDER_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_COMPONENT_TEXT_JSON_PERSISTENCE_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_COMPONENT_SCALAR_JSON_PERSISTENCE_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_COMPONENT_DATETIME_JSON_PERSISTENCE_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_COMPONENT_OPTIONS_LIFECYCLE_RECONCILIATION_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_COMPONENT_ADD_OPTION_RECONCILIATION_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_COMPONENT_ADD_OPTION_DUPLICATE_STABLE_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_AUTOCOMPLETE_ADD_OPTION_OVERLOADS_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UI_COMPONENT_OPTIONS_REPLACEMENT_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UIFORM_INSERT_EQUAL_TABINDEX_RUNTIME_OK' -or $uiComponentConstructionSurface.Output -notmatch 'AST_UIFORM_COMPONENT_CONSTRUCTION_OK') { throw "UI component-first API regression failed (tests/ast-compile-probe/ui-form-legacy-type-negative.xps).`n$($uiComponentConstructionSurface.Output)" }
  $uiComponentSizing = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--ui-component-sizing-only','--debug') $compileTimeoutMilliseconds 'typed UI component sizing compile check'
  if ($uiComponentSizing.ExitCode -ne 0 -or $uiComponentSizing.TimedOut -or $uiComponentSizing.Output -notmatch 'AST_UI_COMPONENT_SIZING_COMPILE_OK' -or $uiComponentSizing.Output -notmatch 'AST_UI_GRID_TYPOGRAPHY_CROSS_HOST_OK') { throw "Typed UI component sizing regression failed (tests/ast-compile-probe/ui-component-sizing.xps).`n$($uiComponentSizing.Output)" }
  $uiGridEnabledInheritance = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--ui-grid-enabled-source-only') $compileTimeoutMilliseconds 'UI grid inherited enabled-state regression'
  if ($uiGridEnabledInheritance.ExitCode -ne 0 -or $uiGridEnabledInheritance.TimedOut -or $uiGridEnabledInheritance.Output -notmatch 'AST_UI_GRID_ENABLED_INHERITANCE_SOURCE_OK') { throw "UI grid inherited enabled-state regression failed.`n$($uiGridEnabledInheritance.Output)" }
  $uiGridOwnState = Run-Xps ./tests/ast-compile-probe/ui-grid-enabled-state.xps ui-grid-enabled-own-state
  if ($uiGridOwnState.Output -notmatch 'UI_GRID_ENABLED_OWN_STATE_OK') { throw "UI grid disabled-state preservation regression failed (tests/ast-compile-probe/ui-grid-enabled-state.xps).`n$($uiGridOwnState.Output)" }
  $uiGridPositionCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/ui-grid-position-component.xps','-o',(Join-Path $fullTestOutputRoot 'ui-grid-position-component'),'--runtime=false','--debug') $compileTimeoutMilliseconds 'UIGrid component Position regression'
  if ($uiGridPositionCompile.ExitCode -ne 0 -or $uiGridPositionCompile.TimedOut) { throw "UIGrid component Position regression failed (tests/ast-compile-probe/ui-grid-position-component.xps).`n$($uiGridPositionCompile.Output)" }
  $uiStructuralElements = Run-Xps ./samples/ui-form-structural-elements.xps ui-form-structural-elements
  if ($uiStructuralElements.Output -notmatch 'FIELD_COUNT=5') { throw "UI structural element component-position regression failed (samples/ui-form-structural-elements.xps).`n$($uiStructuralElements.Output)" }
  foreach ($uiComponentSource in @('./samples/ui-form-core.xps','./samples/ui-form-additional-fields.xps','./samples/ui-form-listboxes.xps','./samples/ui-form-radio-hidden.xps','./samples/ui-form-datetime-range.xps','./samples/ui-showcase-desktop.xps','./samples/ui-form-dirty-tracking.xps','./samples/ui-form-actions.xps','./samples/customer-form.xps','./samples/android-uiform-expanded-test.xps','./samples/android-slider-api.xps','./samples/android-switch-api.xps','./samples/android-progress-activity-api.xps','./samples/android-scrollview-api.xps','./samples/android-card-panel-api.xps','./samples/android-icon-api.xps','./samples/android-audio-api.xps','./samples/android-video-api.xps','./samples/android-listview-api.xps','./samples/android-uiform-camera-preview.xps','./samples/ui-list-view-core.xps','./samples/ui-list-view-events.xps','./samples/ui-list-view-web.xps','./samples/ui-list-view-desktop.xps')) {
    $uiComponentName = [IO.Path]::GetFileNameWithoutExtension($uiComponentSource)
    $uiComponentCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile',$uiComponentSource,'-o',(Join-Path $fullTestOutputRoot "ui-component-$uiComponentName"),'--runtime=false','--debug') $compileTimeoutMilliseconds "UI component-first compile $uiComponentSource"
    if ($uiComponentCompile.ExitCode -ne 0 -or $uiComponentCompile.TimedOut) { throw "UI component-first sample failed to compile ($uiComponentSource).`n$($uiComponentCompile.Output)" }
  }
  foreach ($uiLayoutSource in @('./samples/ui-layout-reactive.xps')) {
    $uiLayoutName = [IO.Path]::GetFileNameWithoutExtension($uiLayoutSource)
    $uiLayoutCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile',$uiLayoutSource,'-o',(Join-Path $fullTestOutputRoot "ui-layout-$uiLayoutName"),'--runtime=false','--debug') $compileTimeoutMilliseconds "UI component Position/reactive API compile $uiLayoutSource"
    if ($uiLayoutCompile.ExitCode -ne 0 -or $uiLayoutCompile.TimedOut) { throw "UI component Position/reactive API failed to compile ($uiLayoutSource).`n$($uiLayoutCompile.Output)" }
  }
  foreach ($uiComponentSource in @('./samples/browser-wasm-uiform.xps','./demo/browser-wasm/customer-form.xps','./samples/ui-form-structural-web.xps','./samples/android-uiform-controls-api.xps')) {
    $uiComponentName = [IO.Path]::GetFileNameWithoutExtension($uiComponentSource)
    $uiComponentCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile',$uiComponentSource,'-o',(Join-Path $fullTestOutputRoot "ui-component-$uiComponentName"),'--runtime=false','--debug') $compileTimeoutMilliseconds "UI component-first compile $uiComponentSource"
    if ($uiComponentCompile.ExitCode -ne 0 -or $uiComponentCompile.TimedOut) { throw "UI component-first sample failed to compile ($uiComponentSource).`n$($uiComponentCompile.Output)" }
  }
  $uiChoiceComponents = Run-Xps ./samples/ui-form-password-select.xps ui-form-password-select
  if ($uiChoiceComponents.Output -notmatch 'COUNTRY=SE' -or $uiChoiceComponents.Output -notmatch 'FIELD_COUNT=2') { throw "UI component-owned choice options regression failed (samples/ui-form-password-select.xps).`n$($uiChoiceComponents.Output)" }
  $uiFileComponent = Run-Xps ./samples/ui-form-additional-fields.xps ui-form-file-component
  if ($uiFileComponent.Output -notmatch 'UIFORM_ADDITIONAL_FIELDS=OK') { throw "UIFile component options regression failed (samples/ui-form-additional-fields.xps).`n$($uiFileComponent.Output)" }
  $uiFileSetFiles = Run-Xps ./tests/ast-compile-probe/ui-file-set-files.xps ui-file-set-files
  if ($uiFileSetFiles.Output -notmatch 'AST_UIFILE_SET_FILES_OK') { throw "UIFile SetFiles JSON, size or option validation regression failed (tests/ast-compile-probe/ui-file-set-files.xps).`n$($uiFileSetFiles.Output)" }
  $uiLookupComponents = Run-Xps ./samples/ui-form-lookup-fields.xps ui-form-lookup-components
  if ($uiLookupComponents.Output -notmatch 'UIFORM_LOOKUP_FIELDS=OK') { throw "UILookup/UIAutoComplete component source and members regression failed (samples/ui-form-lookup-fields.xps).`n$($uiLookupComponents.Output)" }
  $uiComponentEventOutput = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--ui-component-events-only') $compileTimeoutMilliseconds 'UI component event dispatch probe'
  if ($uiComponentEventOutput.ExitCode -ne 0 -or $uiComponentEventOutput.TimedOut -or $uiComponentEventOutput.Output -notmatch 'AST_UI_LIST_VIEW_EVENT_DISPATCH_OK' -or $uiComponentEventOutput.Output -notmatch 'AST_UI_CHOICE_ONCHANGE_EVENT_OK' -or $uiComponentEventOutput.Output -notmatch 'AST_UI_CHOICE_GROUP_EVENT_VALUES_OK' -or $uiComponentEventOutput.Output -notmatch 'AST_UI_LISTBOX_RADIO_ONCHANGE_OK' -or $uiComponentEventOutput.Output -notmatch 'AST_UI_MEDIA_EVENT_OBJECT_OK' -or $uiComponentEventOutput.Output -notmatch 'AST_UI_FILE_CHANGE_EVENT_COMPILES_OK' -or $uiComponentEventOutput.Output -notmatch 'AST_UI_WEB_READONLY_STATE_OK' -or $uiComponentEventOutput.Output -notmatch 'AST_UI_SERVER_PROGRESS_ACTIVITY_RENDER_OK' -or $uiComponentEventOutput.Output -notmatch 'AST_OBJECT_ROUTES_OK') { throw "UI component event dispatch regression failed (tests/ast-compile-probe/ui-list-view-event-dispatch.xps).`n$($uiComponentEventOutput.Output)" }
  $uiCheckSwitch = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--ui-checkbox-switch-web-only','--debug') $compileTimeoutMilliseconds 'UIForm server checkbox/switch boolean state and event regression'
  if ($uiCheckSwitch.ExitCode -ne 0 -or $uiCheckSwitch.TimedOut -or $uiCheckSwitch.Output -notmatch 'AST_UI_WEB_CHECKBOX_SWITCH_BOOL_STATE_OK') { throw "UIForm checkbox/switch cross-platform runtime regression failed (tests/ast-compile-probe/ui-list-view-event-dispatch.xps).`n$($uiCheckSwitch.Output)" }
  $uiAccessibilityRuntime = Run-Xps ./tests/ast-compile-probe/ui-form-accessibility-runtime.xps ui-form-accessibility-runtime
  if ($uiAccessibilityRuntime.Output -notmatch 'UI_ACCESSIBILITY_RUNTIME_OK') { throw "UI accessibility and validation runtime regression failed (tests/ast-compile-probe/ui-form-accessibility-runtime.xps).`n$($uiAccessibilityRuntime.Output)" }
  $uiIcon = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--ui-icon-server-render-only','--debug') $compileTimeoutMilliseconds 'UIIcon accessibility and server renderer semantics'
  if ($uiIcon.ExitCode -ne 0 -or $uiIcon.TimedOut -or $uiIcon.Output -notmatch 'AST_UI_ICON_ACCESSIBILITY_SEMANTICS_OK') { throw "UIIcon accessibility regression failed (tests/ast-compile-probe/ui-icon-accessibility.xps).`n$($uiIcon.Output)" }
  $desktopUiIcon = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--headless-uiform-icon') $compileTimeoutMilliseconds 'Desktop UIIcon sizing and display-only accessibility'
  $desktopUiTextArea = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--headless-uiform-textarea') $compileTimeoutMilliseconds 'Desktop UIForm TextArea accessibility, focus and sizing'
  if ($desktopUiTextArea.ExitCode -ne 0 -or $desktopUiTextArea.TimedOut -or $desktopUiTextArea.Output -notmatch 'DESKTOP_UIFORM_TEXTAREA_ACCESSIBILITY_SIZING_OK') { throw "Desktop TextArea accessibility/focus/sizing regression failed.`n$($desktopUiTextArea.Output)" }
  $desktopUiTextAreaModal = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--headless-uiform-textarea-modal') $compileTimeoutMilliseconds 'Desktop modal UIForm TextArea accessibility, focus and sizing'
  if ($desktopUiTextAreaModal.ExitCode -ne 0 -or $desktopUiTextAreaModal.TimedOut -or $desktopUiTextAreaModal.Output -notmatch 'DESKTOP_UIFORM_TEXTAREA_MODAL_OK') { throw "Desktop modal TextArea regression failed.`n$($desktopUiTextAreaModal.Output)" }
  $desktopUiDecimal = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--headless-uiform-decimal') $compileTimeoutMilliseconds 'Desktop Decimal/Currency precision, validation and JSON binding'
  if ($desktopUiDecimal.ExitCode -ne 0 -or $desktopUiDecimal.TimedOut -or $desktopUiDecimal.Output -notmatch 'DESKTOP_UIFORM_DECIMAL_CURRENCY_EXACT_JSON_OK') { throw "Desktop Decimal/Currency precision or binding regression failed.`n$($desktopUiDecimal.Output)" }
  $desktopUiDatePicker = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--headless-uiform-date-picker') $compileTimeoutMilliseconds 'Desktop DateField picker bounds and selected date'
  if ($desktopUiDatePicker.ExitCode -ne 0 -or $desktopUiDatePicker.TimedOut -or $desktopUiDatePicker.Output -notmatch 'DESKTOP_UIFORM_DATE_PICKER_BOUNDS_OK') { throw "Desktop DateField picker regression failed.`n$($desktopUiDatePicker.Output)" }
  $desktopUiLifecycleDateTime = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--headless-uiform-lifecycle-date-time') $compileTimeoutMilliseconds 'Desktop modeless UIForm native date/time pickers and DateField bounds'
  if ($desktopUiLifecycleDateTime.ExitCode -ne 0 -or $desktopUiLifecycleDateTime.TimedOut -or $desktopUiLifecycleDateTime.Output -notmatch 'DESKTOP_UIFORM_LIFECYCLE_DATE_TIME_PICKERS_OK') { throw "Desktop modeless date/time picker regression failed.`n$($desktopUiLifecycleDateTime.Output)" }
  $desktopUiLifecycleColor = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--headless-uiform-lifecycle-color') $compileTimeoutMilliseconds 'Desktop modeless UIForm ColorField HSV picker and change event'
  if ($desktopUiLifecycleColor.ExitCode -ne 0 -or $desktopUiLifecycleColor.TimedOut -or $desktopUiLifecycleColor.Output -notmatch 'DESKTOP_UIFORM_LIFECYCLE_COLOR_PICKER_OK') { throw "Desktop modeless ColorField picker regression failed.`n$($desktopUiLifecycleColor.Output)" }
  $desktopUiLifecycleSpecialText = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--headless-uiform-lifecycle-special-text') $compileTimeoutMilliseconds 'Desktop modeless EmailField/UrlField rendering and value binding'
  if ($desktopUiLifecycleSpecialText.ExitCode -ne 0 -or $desktopUiLifecycleSpecialText.TimedOut -or $desktopUiLifecycleSpecialText.Output -notmatch 'DESKTOP_UIFORM_LIFECYCLE_SPECIAL_TEXT_OK') { throw "Desktop modeless EmailField/UrlField regression failed.`n$($desktopUiLifecycleSpecialText.Output)" }
  $desktopUiLifecycleHidden = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--headless-uiform-lifecycle-hidden') $compileTimeoutMilliseconds 'Desktop modeless UIForm HiddenField callback value preservation'
  if ($desktopUiLifecycleHidden.ExitCode -ne 0 -or $desktopUiLifecycleHidden.TimedOut -or $desktopUiLifecycleHidden.Output -notmatch 'DESKTOP_UIFORM_LIFECYCLE_HIDDEN_VALUE_OK') { throw "Desktop modeless HiddenField regression failed.`n$($desktopUiLifecycleHidden.Output)" }
  $desktopUiLifecycleScrollView = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--headless-uiform-lifecycle-scrollview') $compileTimeoutMilliseconds 'Desktop modeless UIForm nested ScrollView child attachment'
  if ($desktopUiLifecycleScrollView.ExitCode -ne 0 -or $desktopUiLifecycleScrollView.TimedOut -or $desktopUiLifecycleScrollView.Output -notmatch 'DESKTOP_UIFORM_LIFECYCLE_SCROLLVIEW_OK') { throw "Desktop modeless ScrollView regression failed.`n$($desktopUiLifecycleScrollView.Output)" }
  $desktopUiLifecycleImage = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--headless-uiform-lifecycle-image') $compileTimeoutMilliseconds 'Desktop modeless UIForm Image source and accessible name'
  if ($desktopUiLifecycleImage.ExitCode -ne 0 -or $desktopUiLifecycleImage.TimedOut -or $desktopUiLifecycleImage.Output -notmatch 'DESKTOP_UIFORM_LIFECYCLE_IMAGE_OK' -or $desktopUiLifecycleImage.Output -notmatch 'DESKTOP_UIFORM_LIFECYCLE_IMAGE_ERROR_PLACEHOLDER_OK') { throw "Desktop modeless Image regression failed.`n$($desktopUiLifecycleImage.Output)" }
  $desktopImageBoundedDownload = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--desktop-image-bounded-download') $compileTimeoutMilliseconds 'Desktop image unknown-length 32 MiB download cap'
  if ($desktopImageBoundedDownload.ExitCode -ne 0 -or $desktopImageBoundedDownload.TimedOut -or $desktopImageBoundedDownload.Output -notmatch 'DESKTOP_IMAGE_BOUNDED_DOWNLOAD_OK') { throw "Desktop image bounded-download regression failed (src/XPScript.UI.Desktop/DesktopImageHost.cs).`n$($desktopImageBoundedDownload.Output)" }
  $desktopImageDataSizeLimit = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--desktop-image-data-size-limit') $compileTimeoutMilliseconds 'Desktop image data URL size cap'
  if ($desktopImageDataSizeLimit.ExitCode -ne 0 -or $desktopImageDataSizeLimit.TimedOut -or $desktopImageDataSizeLimit.Output -notmatch 'DESKTOP_IMAGE_DATA_SIZE_LIMIT_OK' -or $desktopImageDataSizeLimit.Output -notmatch 'DESKTOP_IMAGE_OVERSIZED_PLACEHOLDER_OK') { throw "Desktop image data URL size regression failed (src/XPScript.UI.Desktop/DesktopImageHost.cs).`n$($desktopImageDataSizeLimit.Output)" }
  $androidImagePathSafety = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--android-image-path-source-only') $compileTimeoutMilliseconds 'Generated Android UIForm image rooted-path safety'
  if ($androidImagePathSafety.ExitCode -ne 0 -or $androidImagePathSafety.TimedOut -or $androidImagePathSafety.Output -notmatch 'AST_ANDROID_UIFORM_IMAGE_PATH_SAFETY_OK') { throw "Generated Android UIForm image path safety regression failed (src/XPScript.Compiler/AndroidUIHostSource.cs).`n$($androidImagePathSafety.Output)" }
  $desktopUiLifecycleProgress = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--headless-uiform-lifecycle-progress') $compileTimeoutMilliseconds 'Desktop modeless UIForm ProgressBar and ActivityIndicator state'
  if ($desktopUiLifecycleProgress.ExitCode -ne 0 -or $desktopUiLifecycleProgress.TimedOut -or $desktopUiLifecycleProgress.Output -notmatch 'DESKTOP_UIFORM_LIFECYCLE_PROGRESS_OK') { throw "Desktop modeless progress control regression failed.`n$($desktopUiLifecycleProgress.Output)" }
  $desktopUiLifecycleMedia = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--headless-uiform-lifecycle-media') $compileTimeoutMilliseconds 'Desktop modeless UIForm Audio/Video controls and source handling'
  if ($desktopUiLifecycleMedia.ExitCode -ne 0 -or $desktopUiLifecycleMedia.TimedOut -or $desktopUiLifecycleMedia.Output -notmatch 'DESKTOP_UIFORM_LIFECYCLE_MEDIA_OK') { throw "Desktop modeless Audio/Video regression failed.`n$($desktopUiLifecycleMedia.Output)" }
  $desktopDocumentViewerSource = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--desktop-document-viewer-source') $compileTimeoutMilliseconds 'Desktop UIDocumentViewer URL and local path policy'
  if ($desktopDocumentViewerSource.ExitCode -ne 0 -or $desktopDocumentViewerSource.TimedOut -or $desktopDocumentViewerSource.Output -notmatch 'DESKTOP_DOCUMENT_VIEWER_SOURCE_PATH_POLICY_OK') { throw "Desktop UIDocumentViewer source policy regression failed (src/XPScript.UI.Desktop/DesktopWebViewHost.cs).`n$($desktopDocumentViewerSource.Output)" }
  Invoke-MauiRegression '--desktop-multiselect-submit-runtime-only' 'AST_DESKTOP_MULTISELECT_SUBMIT_ARRAYS_OK' 'Desktop MultiSelect and CheckBoxGroup submitted arrays'
  $desktopUiLifecycleFileFields = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--headless-uiform-lifecycle-file-fields') $compileTimeoutMilliseconds 'Desktop modeless UIForm FileField/CameraPreview callback state'
  if ($desktopUiLifecycleFileFields.ExitCode -ne 0 -or $desktopUiLifecycleFileFields.TimedOut -or $desktopUiLifecycleFileFields.Output -notmatch 'DESKTOP_UIFORM_LIFECYCLE_FILE_FIELDS_OK') { throw "Desktop modeless file-fields regression failed.`n$($desktopUiLifecycleFileFields.Output)" }
  if ($desktopUiIcon.ExitCode -ne 0 -or $desktopUiIcon.TimedOut -or $desktopUiIcon.Output -notmatch 'DESKTOP_UIFORM_ICON_DISPLAY_ONLY_OK') { throw "Desktop UIIcon host regression failed (src/XPScript.UI.Desktop/DesktopFormLifecycleHost.cs).`n$($desktopUiIcon.Output)" }
  $uiAccessibilityRenderer = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--ui-accessibility-renderer-source-only') $compileTimeoutMilliseconds 'UI first validation error web focus ordering'
  $uiTemporalPickerBounds = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--uiform-temporal-picker-source-only','--debug') $compileTimeoutMilliseconds 'UIForm server-web and Browser-WASM temporal picker bounds'
  if ($uiTemporalPickerBounds.ExitCode -ne 0 -or $uiTemporalPickerBounds.TimedOut -or $uiTemporalPickerBounds.Output -notmatch 'AST_UIFORM_TEMPORAL_PICKER_BOUNDS_OK') { throw "UIForm temporal picker bounds regression failed (server-web and Browser-WASM renderers).`n$($uiTemporalPickerBounds.Output)" }
  $androidTemporalPickerBounds = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--android-temporal-picker-bounds-source-only','--debug') $compileTimeoutMilliseconds 'Android UIForm temporal picker bounds'
  if ($androidTemporalPickerBounds.ExitCode -ne 0 -or $androidTemporalPickerBounds.TimedOut -or $androidTemporalPickerBounds.Output -notmatch 'AST_ANDROID_TEMPORAL_PICKER_BOUNDS_OK') { throw "Android UIForm temporal picker bounds regression failed (src/XPScript.Compiler/AndroidUIHostSource.cs).`n$($androidTemporalPickerBounds.Output)" }
  $androidColorPickerPalette = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--android-color-picker-palette-source-only','--debug') $compileTimeoutMilliseconds 'Android UIForm ColorField shared palette and change value'
  if ($androidColorPickerPalette.ExitCode -ne 0 -or $androidColorPickerPalette.TimedOut -or $androidColorPickerPalette.Output -notmatch 'AST_ANDROID_COLOR_PICKER_SHARED_PALETTE_OK') { throw "Android UIForm ColorField palette regression failed (src/XPScript.Compiler/AndroidUIHostSource.cs, XPImageRuntimeSource.cs).`n$($androidColorPickerPalette.Output)" }
  $uiTextArea = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--ui-textarea-contract-only') $compileTimeoutMilliseconds 'UIForm TextArea web and Android focus/accessibility/sizing contracts'
  if ($uiTextArea.ExitCode -ne 0 -or $uiTextArea.TimedOut -or $uiTextArea.Output -notmatch 'AST_UI_TEXTAREA_CROSS_HOST_CONTRACT_OK') { throw "UIForm TextArea cross-host contract regression failed (tests/ast-compile-probe/ui-textarea-cross-host.xps).`n$($uiTextArea.Output)" }
  $uiDecimalWeb = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--ui-decimal-web-contract-only','--debug') $compileTimeoutMilliseconds 'UIForm Decimal/Currency locale-independent web input mode'
  if ($uiDecimalWeb.ExitCode -ne 0 -or $uiDecimalWeb.TimedOut -or $uiDecimalWeb.Output -notmatch 'AST_UI_DECIMAL_CURRENCY_WEB_INPUTMODE_OK') { throw "UIForm Decimal/Currency web input-mode regression failed.`n$($uiDecimalWeb.Output)" }
  if ($uiAccessibilityRenderer.ExitCode -ne 0 -or $uiAccessibilityRenderer.TimedOut -or $uiAccessibilityRenderer.Output -notmatch 'AST_UI_ACCESSIBILITY_FIRST_ERROR_RENDER_ORDER_OK') { throw "UI first validation error render order regression failed (src/XPScript.Compiler/UIFormAccessibilityPostProcessor.cs).`n$($uiAccessibilityRenderer.Output)" }
  $uiEventApplicability = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--ui-event-applicability-only','--debug') $compileTimeoutMilliseconds 'strict UI event applicability positive matrix'
  if ($uiEventApplicability.ExitCode -ne 0 -or $uiEventApplicability.TimedOut -or $uiEventApplicability.Output -notmatch 'AST_UI_EVENT_APPLICABILITY_POSITIVE_OK') { throw "Strict UI event applicability matrix failed (tests/ast-compile-probe/ui-event-applicability-positive.xps).`n$($uiEventApplicability.Output)" }
  $uiEventDispatch = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--ui-event-dispatch-only','--debug') $compileTimeoutMilliseconds 'UIForm event dispatch and global/component right-click routing'
  if ($uiEventDispatch.ExitCode -ne 0 -or $uiEventDispatch.TimedOut -or $uiEventDispatch.Output -notmatch 'AST_UIFORM_GLOBAL_RIGHTCLICK_RUNTIME_OK') { throw "UIForm right-click dispatch regression failed (src/XPScript.Compiler/UIFormEventDispatcherPostProcessor.cs, tests/ast-compile-probe/ui-event-type-normalization.xps).`n$($uiEventDispatch.Output)" }
  $uiRangeStep = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--ui-range-step-web-only','--debug') $compileTimeoutMilliseconds 'UIForm RangeField web tick/snap step rendering'
  if ($uiRangeStep.ExitCode -ne 0 -or $uiRangeStep.TimedOut -or $uiRangeStep.Output -notmatch 'AST_UI_RANGEFIELD_WEB_STEP_OK') { throw "UIForm RangeField web step regression failed (tests/ast-compile-probe/ui-range-step.xps).`n$($uiRangeStep.Output)" }
  $uiDateTimeRanges = Run-Xps ./samples/ui-form-datetime-range.xps ui-form-datetime-range
  if ($uiDateTimeRanges.Output -notmatch 'MEETING=2026-08-18T18:30:00' -or $uiDateTimeRanges.Output -notmatch 'START_TIME=09:30:00' -or $uiDateTimeRanges.Output -notmatch 'BILLING_MONTH=2026-08' -or $uiDateTimeRanges.Output -notmatch 'FIELD_COUNT=4') { throw "UIForm temporal typed value and range regression failed (samples/ui-form-datetime-range.xps).`n$($uiDateTimeRanges.Output)" }
  $generatedDependencies = Invoke-Bounded 'dotnet' @('run','--project','./tests/GeneratedDependencyProbe/GeneratedDependencyProbe.csproj','-c','Release') 240000 'generated addon packages, native runtime assets and exact license graph'
  if ($generatedDependencies.ExitCode -ne 0 -or $generatedDependencies.Output -notmatch 'GENERATED_DEPENDENCIES_OK') { throw 'Generated addon dependency packaging regression failed.' }
  $imageFixtureDirectory = Join-Path (Resolve-Path $fullTestOutputRoot).Path ('xpimage-' + [Guid]::NewGuid().ToString('N'))
  New-Item -ItemType Directory -Force -Path $imageFixtureDirectory | Out-Null
  $imageFixture = Join-Path $imageFixtureDirectory 'xpimage-parity.xps'
  Copy-Item './tests/ast-compile-probe/xpimage-parity.xps' $imageFixture
  $imageParity = Run-Xps $imageFixture xpimage-shared-runtime
  if ($imageParity.Output.Trim().Replace("
", "`n") -ne "4`n6`n0`n0`n3`n2`nXPIMAGE_PARITY_OK") { throw 'Shared XPImage runtime parity regression did not complete.' }
  $imageSources = Run-Xps ./tests/ast-compile-probe/xpimage-source-loaders.xps xpimage-source-loaders
  if ($imageSources.Output.Trim() -ne 'XPIMAGE_SOURCE_LOADERS_OK') { throw 'XPImage source loading, error state or MIME type regression failed.' }
  $readOnlyImageProperty = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/xpimage-readonly-property-error.xps','-o',(Join-Path $fullTestOutputRoot 'xpimage-readonly-property-error'),'--debug') $compileTimeoutMilliseconds 'XPImage read-only property diagnostic'
  if ($readOnlyImageProperty.ExitCode -ne 2 -or $readOnlyImageProperty.Output -notmatch 'xpimage-readonly-property-error.xps:3:\d+: XPS2001:') { throw "XPImage Width assignment did not retain its source-mapped read-only diagnostic.`n$($readOnlyImageProperty.Output)" }
  Write-Host 'FULLTEST_CHECKPOINT=runtime-objects-complete'
}

if (Should-RunRuntimeSection 'data') {
  Write-Host 'FULLTEST_CHECKPOINT=runtime-data-start'
  $scalarRuntime = Run-Xps ./tests/ast-compile-probe/shared-runtime.xps shared-scalar-runtime
  if ($scalarRuntime.Output -notmatch 'OVERFLOW=6' -or $scalarRuntime.Output -notmatch 'CONTINUED') { throw 'Shared scalar runtime conversion/overflow regression did not complete.' }
  $nativeJson = Run-Xps ./tests/ast-compile-probe/json-runtime.xps native-json-shared-runtime
  if ($nativeJson.Output -notmatch 'Invalid JSON input\.' -or $nativeJson.Output -notmatch 'JSON array index out of range\.') { throw 'Shared native JSON runtime regression did not complete.' }
  $jsonDepth = Run-Xps ./tests/ast-compile-probe/json-depth-limit.xps json-depth-limit
  if ($jsonDepth.Output -notmatch 'JSON_DEPTH_LIMIT_OK') { throw 'Native JSON parse-depth limit regression did not complete.' }
  $jsonMcpParity = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=json-api-parity') $compileTimeoutMilliseconds 'JSON API CLI/MCP runtime parity'
  if ($jsonMcpParity.ExitCode -ne 0 -or $jsonMcpParity.TimedOut -or $jsonMcpParity.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=json-api-parity') { throw "JSON API MCP artifact execution parity failed (tests/ast-compile-probe/json-api-parity.xps).`n$($jsonMcpParity.Output)" }
  $jsonDepthMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=json-depth-limit') $compileTimeoutMilliseconds 'JSON parse-depth CLI/MCP runtime parity'
  if ($jsonDepthMcp.ExitCode -ne 0 -or $jsonDepthMcp.TimedOut -or $jsonDepthMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=json-depth-limit') { throw "JSON parse-depth MCP artifact execution failed (tests/ast-compile-probe/json-depth-limit.xps).`n$($jsonDepthMcp.Output)" }
  $jsonMutationBudget = Run-Xps ./tests/ast-compile-probe/json-mutation-budget.xps json-mutation-budget
  if ($jsonMutationBudget.Output -notmatch 'JSON_MUTATION_BUDGET_OK') { throw 'Native JSON mutation payload budget rollback regression did not complete.' }
  Write-Host 'FULLTEST_CHECKPOINT=json-sizebytes-cli-mcp-start'
  $jsonMutationBudgetMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=json-mutation-budget') $compileTimeoutMilliseconds 'JSON SizeBytes CLI/MCP runtime parity'
  if ($jsonMutationBudgetMcp.ExitCode -ne 0 -or $jsonMutationBudgetMcp.TimedOut -or $jsonMutationBudgetMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=json-mutation-budget') { throw "JSON SizeBytes MCP artifact execution failed (tests/ast-compile-probe/json-mutation-budget.xps).`n$($jsonMutationBudgetMcp.Output)" }
  Write-Host 'FULLTEST_CHECKPOINT=json-sizebytes-cli-mcp-complete'
  $xmlSurface = Run-Xps ./tests/ast-compile-probe/xml-full-surface.xps xml-full-surface
  if ($xmlSurface.Output -notmatch 'XML_FULL_SURFACE_AST_OK') { throw 'AST XML Size/full-surface regression did not complete.' }
  $xmlSurfaceMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=xml-full-surface') $compileTimeoutMilliseconds 'XML Size CLI/MCP runtime parity'
  if ($xmlSurfaceMcp.ExitCode -ne 0 -or $xmlSurfaceMcp.TimedOut -or $xmlSurfaceMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=xml-full-surface') { throw "XML Size MCP artifact execution failed (tests/ast-compile-probe/xml-full-surface.xps).`n$($xmlSurfaceMcp.Output)" }
  $jsonMemberDiagnostic = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--diagnostic-fixture-only=json-member-error') $compileTimeoutMilliseconds 'JSON unknown-member CLI/MCP diagnostic parity'
  if ($jsonMemberDiagnostic.ExitCode -ne 0 -or $jsonMemberDiagnostic.TimedOut -or $jsonMemberDiagnostic.Output -notmatch 'MCP_FOCUSED_DIAGNOSTIC_OK fixture=json-member-error') { throw "JSON unknown-member CLI/MCP diagnostic parity failed (tests/ast-compile-probe/json-member-error.xps).`n$($jsonMemberDiagnostic.Output)" }
  $jsonSchema = Run-Xps ./samples/xpjsonschema-runtime.xps xpjsonschema-runtime
  if ($jsonSchema.Output -notmatch 'XPJSONSCHEMA-RUNTIME=OK') { throw 'XPJsonSchema runtime regression did not complete.' }
  $xpaiSymbols = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', $compilerDll, '--xpai-symbols-only') $compileTimeoutMilliseconds 'XPAi MCP symbol discovery'
  if ($xpaiSymbols.ExitCode -ne 0 -or $xpaiSymbols.Output -notmatch 'MCP_XPAI_SYMBOLS_OK') { throw "XPAi MCP symbol discovery failed.`n$($xpaiSymbols.Output)" }
  Write-Host 'FULLTEST_CHECKPOINT=xpai-overloads-start'
  $xpaiOverloads = Invoke-Bounded 'dotnet' @('run','--project','./tests/AstHttpRuntimeProbe/AstHttpRuntimeProbe.csproj','-c','Release','--','.', '--xpai-overloads-only') $compileTimeoutMilliseconds 'XPAi request/callback overload runtime'
  if ($xpaiOverloads.ExitCode -ne 0 -or $xpaiOverloads.Output -notmatch 'AST_XPAI_OVERLOADS_OK') { throw "XPAi overload runtime failed.`n$($xpaiOverloads.Output)" }
  Write-Host 'FULLTEST_CHECKPOINT=xpai-overloads-complete'
  Write-Host 'FULLTEST_CHECKPOINT=xpai-api-surface-start'
  $xpaiApiSurface = Invoke-Bounded 'dotnet' @('run','--project','./tests/AstHttpRuntimeProbe/AstHttpRuntimeProbe.csproj','-c','Release','--','.', '--xpai-api-surface-only') $compileTimeoutMilliseconds 'XPAi API boundary and tool-function runtime'
  if ($xpaiApiSurface.ExitCode -ne 0 -or $xpaiApiSurface.TimedOut -or $xpaiApiSurface.Output -notmatch 'AST_XPAI_API_SURFACE_OK') { throw "XPAi API surface runtime failed (tests/ast-compile-probe/ai-api-surface-missing-next.xps).`n$($xpaiApiSurface.Output)" }
  Write-Host 'FULLTEST_CHECKPOINT=xpai-api-surface-complete'
  Write-Host 'FULLTEST_CHECKPOINT=xpai-overloads-mcp-start'
  $xpaiOverloadsMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=xpai-overloads-next') $compileTimeoutMilliseconds 'XPAi MCP request/callback overload runtime'
  if ($xpaiOverloadsMcp.ExitCode -ne 0 -or $xpaiOverloadsMcp.TimedOut -or $xpaiOverloadsMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=xpai-overloads-next') { throw "XPAi MCP overload runtime failed (tests/ast-compile-probe/xpai-overloads-next.xps).`n$($xpaiOverloadsMcp.Output)" }
  Write-Host 'FULLTEST_CHECKPOINT=xpai-overloads-mcp-complete'
  Write-Host 'FULLTEST_CHECKPOINT=xpai-api-surface-mcp-start'
  $xpaiApiSurfaceMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=ai-api-surface-missing-next') $compileTimeoutMilliseconds 'XPAi API surface and XPAITool MCP runtime'
  if ($xpaiApiSurfaceMcp.ExitCode -ne 0 -or $xpaiApiSurfaceMcp.TimedOut -or $xpaiApiSurfaceMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=ai-api-surface-missing-next') { throw "XPAi API surface MCP runtime failed (tests/ast-compile-probe/ai-api-surface-missing-next.xps).`n$($xpaiApiSurfaceMcp.Output)" }
  Write-Host 'FULLTEST_CHECKPOINT=xpai-api-surface-mcp-complete'
  $jsonSchemaMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=xpjsonschema-runtime') $compileTimeoutMilliseconds 'AST JSON Schema CLI/MCP runtime parity'
  if ($jsonSchemaMcp.ExitCode -ne 0 -or $jsonSchemaMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=xpjsonschema-runtime') { throw "AST JSON Schema CLI/MCP runtime regression failed: $($jsonSchemaMcp.Output)" }
  $jsonSchemaBoolean = Run-Xps ./samples/xpjsonschema-boolean-runtime.xps xpjsonschema-boolean-runtime
  if ($jsonSchemaBoolean.Output -notmatch 'XPJSONSCHEMA-BOOLEAN-RUNTIME=OK') { throw 'XPJsonSchema boolean-schema regression did not complete.' }
  $xpaiStructured = Run-Xps ./samples/xpai-structured-output.xps xpai-structured
  if ($xpaiStructured.Output -notmatch 'XPAI-STRUCTURED-RUNTIME=OK') { throw 'XPAi structured output runtime regression did not complete.' }
  Write-Host 'FULLTEST_CHECKPOINT=runtime-data-complete'
}

if (Should-RunRuntimeSection 'spreadsheet') {
  Write-Host 'FULLTEST_CHECKPOINT=runtime-spreadsheet-start'
    $spreadsheetCapability = Invoke-Bounded 'dotnet' @('run','--project','./tests/SpreadsheetCapabilityProbe/SpreadsheetCapabilityProbe.csproj','-c','Release') $compileTimeoutMilliseconds 'Spreadsheet AST capability'
  if ($spreadsheetCapability.ExitCode -ne 0 -or $spreadsheetCapability.Output -notmatch 'XPSPREADSHEET-CAPABILITY-PROBE=OK') { throw 'SpreadsheetCapabilityProbe failed.' }
  $spreadsheetFixturesRestore = Invoke-Bounded 'dotnet' @('restore','./tests/SpreadsheetSecurityFixtures/SpreadsheetSecurityFixtures.csproj') $compileTimeoutMilliseconds 'Spreadsheet security fixture restore'
  if ($spreadsheetFixturesRestore.ExitCode -ne 0) { throw "Spreadsheet security fixture restore failed.`n$($spreadsheetFixturesRestore.Output)" }
  $sheetAst = Invoke-Bounded 'dotnet' @('run','--project','./tests/AstSpreadsheetRuntimeProbe','-c','Release') 300000 'native spreadsheet AST/normal, XLSX safety and CSV parity'
  if ($sheetAst.ExitCode -ne 0 -or $sheetAst.Output -notmatch 'AST_SPREADSHEET_RUNTIME_OK') { throw "Native spreadsheet runtime parity failed.`n$($sheetAst.Output)" }
  Write-Host 'FULLTEST_CHECKPOINT=mcp-spreadsheet-file-io-start'
  $spreadsheetMcpFileIo = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=spreadsheet-mcp-file-io') $compileTimeoutMilliseconds 'MCP-generated Spreadsheet file roundtrip'
  if ($spreadsheetMcpFileIo.ExitCode -ne 0 -or $spreadsheetMcpFileIo.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=spreadsheet-mcp-file-io') { throw "MCP-generated Spreadsheet file roundtrip failed (tests/ast-compile-probe/spreadsheet-mcp-file-io.xps).`n$($spreadsheetMcpFileIo.Output)" }
  # Keep the most recently failing regression first so CI surfaces it immediately.
  Write-Host 'FULLTEST_CHECKPOINT=xpspreadsheet-invalid-format-first'
  Compile-Xps ./demo/spreadsheet/xpspreadsheet-invalid-format.xps xpspreadsheet-invalid-format
  $r = Invoke-CompiledXps xpspreadsheet-invalid-format @() 'unsupported spreadsheet format'
  if ($r.ExitCode -eq 0 -or $r.Output -notmatch 'supports only \.xlsx files') { throw 'XPSpreadsheet unsupported-format regression failed.' }
  Write-Host 'FULLTEST_CHECKPOINT=xpspreadsheet-invalid-format-passed'

  # Keep the main-branch spreadsheet styles regression early as well.
  Run-Xps ./demo/spreadsheet/xpspreadsheet-styles.xps xpspreadsheet-styles | Out-Null

  $spreadsheetFixtureRoot = Join-Path $fullTestOutputRoot 'spreadsheet-security-fixtures'
  $r = Invoke-Bounded 'dotnet' @('run','--project','./tests/SpreadsheetSecurityFixtures/SpreadsheetSecurityFixtures.csproj','-c','Release','--',$spreadsheetFixtureRoot) $compileTimeoutMilliseconds 'Spreadsheet security fixtures'; if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  Compile-Xps ./samples/xpspreadsheet-security-reject.xps xpspreadsheet-security-reject
  foreach ($fixture in @('malformed.xlsx','missing-workbook.xlsx','too-many-parts.xlsx','oversized-part.xlsx')) { Expect-XpsFailure xpspreadsheet-security-reject @((Join-Path $spreadsheetFixtureRoot $fixture)) "XLSX $fixture" }
  foreach ($sample in @('xpspreadsheet-basic','xpspreadsheet-worksheets','xpspreadsheet-ranges','xpspreadsheet-formatting','xpspreadsheet-autofilter','xpspreadsheet-csv-interop')) { Run-Xps "./demo/spreadsheet/$sample.xps" $sample | Out-Null }
  if (-not $isWindowsHost) {
    $xlsx = Get-ChildItem -Path . -Filter 'xpspreadsheet-basic.xlsx' -File -Recurse | Select-Object -First 1; if ($null -eq $xlsx) { throw 'XPSpreadsheet round-trip did not create expected XLSX.' }
    Add-Type -AssemblyName System.IO.Compression; $zip = [System.IO.Compression.ZipFile]::OpenRead($xlsx.FullName)
    try { $marker = $zip.GetEntry('docProps/custom.xml'); if ($null -eq $marker) { throw 'XPSpreadsheet workbook marker is missing' }; $reader = [System.IO.StreamReader]::new($marker.Open()); try { $text = $reader.ReadToEnd() } finally { $reader.Dispose() }; if ($text -notmatch 'XPScriptWorkbookVersion' -or $text -notmatch '>2<') { throw 'XPSpreadsheet workbook marker is invalid.' } } finally { $zip.Dispose() }
  }
  Write-Host 'FULLTEST_CHECKPOINT=runtime-spreadsheet-complete'
  Write-Host 'XP_RUNTIME_FULLTEST: passed'
}

if (Should-Run 'archive') {
  Write-Host '=== ARCHIVE FOCUSED TEST ==='
  # Keep compressed TAR regression first here: it is the current focused Archive failure.
  Run-Xps ./demo/archive/archive-compressed-tar.xps archive-compressed-tar | Out-Null
  Test-ArchiveReadOnlyBzip2
}

if ($Suite -in @('platform-maui','platform-maui-headless')) {
  $runMauiNativeUi = $Suite -eq 'platform-maui'
  $mauiNativeFailures = [System.Collections.Generic.List[string]]::new()
  $script:mauiNativeDesktopLocked = $false
  $script:mauiNativeSkippedCount = 0
  $script:mauiNativeDesktopBlocker = ''
  Write-Host "=== MAUI WINDOWS FOCUSED PLATFORM FULLTEST (native UI: $runMauiNativeUi) ==="
  if (-not $isWindowsHost) { throw 'MAUI Windows FullTest is local Windows-only.' }
  if (-not $runMauiNativeUi) { Write-Host 'Native UI Automation steps are skipped by the explicit platform-maui-headless selector.' }
  if ($runMauiNativeUi) {
  Write-Host 'BEGIN MAUI native TextField edit and button event smoke'
  $mauiEarlyTextOutput = Join-Path $fullTestOutputRoot 'maui-windows-uiform-text'
  $mauiEarlyTextCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./samples/maui-windows-uiform-text.xps','--platform','maui-windows','-o',$mauiEarlyTextOutput,'--debug','--runtime','false') 300000 'MAUI native TextField fixture compile'
  if ($mauiEarlyTextCompile.ExitCode -ne 0 -or $mauiEarlyTextCompile.TimedOut -or $mauiEarlyTextCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiEarlyTextCompile.Output -notmatch [regex]::Escape((Join-Path $mauiEarlyTextOutput 'Generated.exe'))) { throw "MAUI native TextField fixture compilation failed (samples/maui-windows-uiform-text.xps).`n$($mauiEarlyTextCompile.Output)" }
  Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiEarlyTextOutput 'Generated.exe'),'text') @('AST_MAUI_TEXT_EDIT_AND_SAVE_EVENT_OK|value=Maui typed') 'MAUI native TextField edit and Save events'
  Write-Host 'END MAUI native TextField edit and button event smoke'
  }
  $desktopDocumentViewerSource = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--desktop-document-viewer-source') $compileTimeoutMilliseconds 'Desktop UIDocumentViewer URL and local path policy'
  if ($desktopDocumentViewerSource.ExitCode -ne 0 -or $desktopDocumentViewerSource.TimedOut -or $desktopDocumentViewerSource.Output -notmatch 'DESKTOP_DOCUMENT_VIEWER_SOURCE_PATH_POLICY_OK') { throw "Desktop UIDocumentViewer source policy regression failed (src/XPScript.UI.Desktop/DesktopWebViewHost.cs).`n$($desktopDocumentViewerSource.Output)" }
  $uiWebViewSurface = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/ui-webview-component-surface.xps','-o',(Join-Path $fullTestOutputRoot 'ui-webview-component-surface'),'--runtime=false','--debug') $compileTimeoutMilliseconds 'UIWebView and UIDocumentViewer executable API surface'
  if ($uiWebViewSurface.ExitCode -ne 0 -or $uiWebViewSurface.TimedOut -or $uiWebViewSurface.Output -notmatch 'AST compilation succeeded:') { throw "WebView and DocumentViewer API surface regression failed (tests/ast-compile-probe/ui-webview-component-surface.xps).`n$($uiWebViewSurface.Output)" }
  $mauiSource = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--maui-windows-source-only','--debug') $compileTimeoutMilliseconds 'MAUI host source contract'
  if ($mauiSource.ExitCode -ne 0 -or $mauiSource.TimedOut -or $mauiSource.Output -notmatch 'AST_MAUI_WINDOWS_UIFORM_TEXT_SOURCE_OK' -or $mauiSource.Output -notmatch 'AST_MAUI_BUTTON_TABINDEX_HOTKEY_RUNTIME_OK' -or $mauiSource.Output -notmatch 'AST_MAUI_BUTTON_EVENT_ROUTING_CONTRACT_OK' -or $mauiSource.Output -notmatch 'AST_UIFORM_DOCUMENT_VIEWER_SHARED_DESKTOP_MAUI_OK' -or $mauiSource.Output -notmatch 'AST_UIFORM_GLOBAL_RIGHTCLICK_SOURCE_OK' -or $mauiSource.Output -notmatch 'AST_MAUI_WEEKFIELD_ISO_RUNTIME_OK') { throw "MAUI host source/button focus/event-routing/DocumentViewer/WeekField contract failed (src/XPScript.Compiler/MauiWindowsProgramSource.cs, src/XPScript.Compiler/UIExtensionRuntimeSource.cs, tests/ast-compile-probe/Program.cs).`n$($mauiSource.Output)" }
  Invoke-MauiRegression '--maui-request-runtime-only' 'AST_MAUI_WEBVIEW_REQUEST_BUTTON_RUNTIME_OK' 'MAUI WebView button and field request serialization'
  Invoke-MauiRegression '--maui-windows-source-only' 'AST_MAUI_WEEKFIELD_ISO_RUNTIME_OK' 'MAUI WeekField ISO parsing, child accessibility IDs/names, state, and change callback'
  Invoke-MauiRegression '--maui-media-source-runtime-only' 'AST_MAUI_MEDIA_SOURCE_RUNTIME_OK' 'MAUI Audio/Video source validation and path safety'
  Invoke-MauiRegression '--maui-image-source-runtime-only' 'AST_MAUI_IMAGE_SOURCE_SIZE_PATH_POLICY_RUNTIME_OK' 'MAUI UIImage byte source, size, and path safety'
  Invoke-MauiRegression '--maui-media-html-runtime-only' 'AST_MAUI_MEDIA_STATE_MESSAGE_RUNTIME_OK' 'MAUI Audio/Video state message, callback routing, disposal, command, and HTML events' @('AST_MAUI_MEDIA_DISPOSAL_RUNTIME_OK','AST_MAUI_MEDIA_COMMAND_CACHE_STATE_RUNTIME_OK','AST_MAUI_MEDIA_EVENT_CALLBACK_RUNTIME_OK','AST_MAUI_MEDIA_HTML_EVENTS_RUNTIME_OK')
  Invoke-MauiRegression '--maui-carousel-runtime-only' 'AST_MAUI_CAROUSEL_NAVIGATION_RUNTIME_OK' 'MAUI Carousel navigation, dispatch, enabled state, and auto-advance'
  Invoke-MauiRegression '--maui-webview-path-runtime-only' 'AST_MAUI_WEBVIEW_DOCUMENT_PATH_RUNTIME_OK' 'MAUI WebView and DocumentViewer local path safety'
  Invoke-MauiRegression '--maui-webview-navigation-runtime-only' 'AST_MAUI_WEBVIEW_NAVIGATION_HTML_RUNTIME_OK' 'MAUI WebView navigation, HTML, and app-local source resolution'
  Invoke-MauiRegression '--maui-webview-readiness-runtime-only' 'AST_MAUI_WEBVIEW_READINESS_RUNTIME_OK' 'MAUI WebView2 readiness, initialization failure, and timeout handling'
  $documentViewerPdf = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--document-viewer-pdf-source-runtime-only','--debug') $compileTimeoutMilliseconds 'UIForm DocumentViewer PDF byte source'
  if ($documentViewerPdf.ExitCode -ne 0 -or $documentViewerPdf.TimedOut -or $documentViewerPdf.Output -notmatch 'AST_UIFORM_DOCUMENT_VIEWER_PDF_BYTE_SOURCE_RUNTIME_OK') { throw "UIForm DocumentViewer PDF byte source failed (src/XPScript.Compiler/UIExtensionRuntimeSource.cs, tests/ast-compile-probe/Program.cs).`n$($documentViewerPdf.Output)" }
  $componentConstruction = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--uiform-component-construction-only','--debug') $compileTimeoutMilliseconds 'UIForm runtime component construction and DocumentViewer Source/Html'
  if ($componentConstruction.ExitCode -ne 0 -or $componentConstruction.TimedOut -or $componentConstruction.Output -notmatch 'AST_UIFORM_DOCUMENT_VIEWER_SOURCE_HTML_RUNTIME_OK' -or $componentConstruction.Output -notmatch 'AST_UIFORM_COMPONENT_CONSTRUCTION_OK') { throw "UIForm component construction/DocumentViewer Source and Html runtime failed (src/XPScript.Compiler/UIExtensionRuntimeSource.cs, src/XPScript.Compiler/Emission/BoundStatementEmitter.cs, tests/ast-compile-probe/ui-component-options.xps).`n$($componentConstruction.Output)" }
  $mauiFocusOrder = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--maui-focus-order-runtime-only','--debug') $compileTimeoutMilliseconds 'MAUI field and button TabIndex traversal order'
  if ($mauiFocusOrder.ExitCode -ne 0 -or $mauiFocusOrder.TimedOut -or $mauiFocusOrder.Output -notmatch 'AST_MAUI_FOCUS_ORDER_RUNTIME_OK' -or $mauiFocusOrder.Output -notmatch 'AST_MAUI_HOTKEY_MATCH_RUNTIME_OK' -or $mauiFocusOrder.Output -notmatch 'AST_UIFORM_DISABLED_FIELD_TAB_SKIP_AND_EQUAL_TABINDEX_INSERT_ORDER_OK') { throw "MAUI or shared UIForm keyboard focus/shortcut behavior failed (src/XPScript.Compiler/MauiWindowsProgramSource.cs, src/XPScript.Compiler/UIExtensionRuntimeSource.cs).`n$($mauiFocusOrder.Output)" }
  $sharedUiFocusOrder = Invoke-Bounded 'dotnet' @('run','--project','./tests/UIFormFocusOrderSmoke/UIFormFocusOrderSmoke.csproj','-c','Release','--','--debug') $compileTimeoutMilliseconds 'Shared UIForm disabled-field tab traversal'
  if ($sharedUiFocusOrder.ExitCode -ne 0 -or $sharedUiFocusOrder.TimedOut -or $sharedUiFocusOrder.Output -notmatch 'UIFORM_DISABLED_FIELD_TAB_SKIP_AND_EQUAL_TABINDEX_INSERT_ORDER_OK' -or $sharedUiFocusOrder.Output -notmatch 'MAUI_BUTTON_TABINDEX_HOTKEY_WIRING_OK') { throw "Shared UIForm/MAUI button focus traversal failed (src/XPScript.Compiler/UIExtensionRuntimeSource.cs, src/XPScript.Compiler/MauiWindowsProgramSource.cs).`n$($sharedUiFocusOrder.Output)" }
  Invoke-MauiRegression '--maui-datetime-clamp-runtime-only' 'AST_MAUI_DATETIME_CLAMP_RUNTIME_OK' 'MAUI DateTimeField bounds'
  Invoke-MauiRegression '--maui-time-clamp-runtime-only' 'AST_MAUI_TIME_CLAMP_RUNTIME_OK' 'MAUI TimeField bounds'
  Invoke-MauiRegression '--maui-time-serialization-runtime-only' 'AST_MAUI_TIME_SERIALIZATION_RUNTIME_OK' 'MAUI time serialization'
  Invoke-MauiRegression '--maui-event-value-serialization-runtime-only' 'AST_MAUI_EVENT_VALUE_SERIALIZATION_RUNTIME_OK' 'MAUI event payload and static lookup option serialization' @('AST_MAUI_STATIC_LOOKUP_OPTIONS_SERIALIZATION_OK','AST_MAUI_STATIC_LOOKUP_MEMBER_MAPPING_RUNTIME_OK')
  Invoke-MauiRegression '--maui-key-event-payload-runtime-only' 'AST_MAUI_KEY_EVENT_PAYLOAD_RUNTIME_OK' 'MAUI key event payload and modifier flags'
  Invoke-MauiRegression '--maui-initial-focus-runtime-only' 'AST_MAUI_INITIAL_FOCUS_RETRY_RUNTIME_OK' 'MAUI initial focus retry and one-shot behavior'
  Invoke-MauiRegression '--maui-request-runtime-only' 'AST_MAUI_PASSWORD_REQUEST_REDACTION_AND_SUBMIT_OK' 'MAUI request/value/redaction contracts' @('AST_MAUI_TAB_REQUEST_RUNTIME_OK','AST_MAUI_INITIAL_FOCUS_NATIVE_FIXTURE_CONTRACT_OK')
  Invoke-MauiRegression '--maui-numeric-clamp-runtime-only' 'AST_MAUI_NUMERIC_CLAMP_RUNTIME_OK' 'MAUI numeric field bounds'
  Invoke-MauiRegression '--maui-single-choice-runtime-only' 'AST_MAUI_SINGLE_CHOICE_VALUE_CHANGE_RUNTIME_OK' 'MAUI Select value/change behavior'
  Invoke-MauiRegression '--maui-radio-group-runtime-only' 'AST_MAUI_RADIO_GROUP_SINGLE_CHANGE_RUNTIME_OK' 'MAUI RadioGroup and CheckBoxGroup selection behavior'
  Invoke-MauiRegression '--maui-choice-state-runtime-only' 'AST_MAUI_FIELD_EVENT_QUEUE_RUNTIME_OK' 'MAUI sequential per-field event dispatch, duplicate suppression, and deferred option-change callbacks' @('AST_MAUI_CHECKBOX_GROUP_SELECTION_RUNTIME_OK','AST_MAUI_CHOICE_OPTIONS_REFRESH_RUNTIME_OK')
  Invoke-MauiRegression '--maui-list-choice-runtime-only' 'AST_MAUI_LIST_CHOICE_SINGLE_MULTI_RUNTIME_OK' 'MAUI ListBox and MultiListBox selection behavior' @('MAUI callback observes current selected values')
  Invoke-MauiRegression '--maui-slider-bounds-runtime-only' 'AST_MAUI_SLIDER_BOUNDS_RUNTIME_OK' 'MAUI Slider and RangeField bounds/step behavior'
  Invoke-MauiRegression '--maui-slider-step-runtime-only' 'AST_MAUI_SLIDER_STEP_RUNTIME_OK' 'MAUI Slider and RangeField step snapping'
  Invoke-MauiRegression '--maui-date-clamp-runtime-only' 'AST_MAUI_DATE_CLAMP_RUNTIME_OK' 'MAUI DateField bounds'
  Invoke-MauiRegression '--maui-layout-runtime-only' 'AST_MAUI_IMPLICIT_LAYOUT_RUNTIME_OK' 'MAUI nested/default grid layout'
  Invoke-MauiRegression '--maui-positioned-layout-runtime-only' 'AST_MAUI_POSITIONED_LAYOUT_RUNTIME_OK' 'MAUI positioned/nested grid layout'
  Invoke-MauiRegression '--maui-grid-background-reactive-runtime-only' 'AST_MAUI_GRID_APPEARANCE_REACTIVE_RUNTIME_OK' 'MAUI reactive grid background and padding'
  Invoke-MauiRegression '--maui-layout-render-runtime-only' 'AST_MAUI_LAYOUT_RENDER_LABEL_EDITOR_ORDER_OK' 'MAUI label/editor render order'
  Invoke-MauiRegression '--maui-readonly-enabled-runtime-only' 'AST_MAUI_READONLY_ENABLED_STATE_RUNTIME_OK' 'MAUI inherited enabled and read-only state'
  Invoke-MauiRegression '--maui-required-help-runtime-only' 'AST_MAUI_REQUIRED_ACCESSIBILITY_HELP_RUNTIME_OK' 'MAUI required accessibility help'
  Invoke-MauiRegression '--maui-accessibility-runtime-only' 'AST_MAUI_ACCESSIBILITY_PROPERTIES_RUNTIME_OK' 'MAUI accessibility name, hint, help, and hidden-tree behavior'
  Invoke-MauiRegression '--maui-announcement-priority-runtime-only' 'AST_MAUI_ANNOUNCEMENT_PRIORITY_RUNTIME_OK' 'MAUI assertive/polite live-region announcement priority'
  Invoke-MauiRegression '--maui-progress-reactive-runtime-only' 'AST_MAUI_PROGRESS_ACTIVITY_REACTIVE_STATE_OK' 'MAUI progress/activity reactive state'
  Invoke-MauiRegression '--maui-button-result-runtime-only' 'AST_MAUI_BUTTON_RESULT_PARITY_OK' 'MAUI button result mapping'
  Invoke-MauiRegression '--maui-access-key-runtime-only' 'AST_MAUI_ACCESS_KEY_DISPATCH_RUNTIME_OK' 'MAUI native button AccessKey dispatch and enabled state'
  $mauiFixtureOutput = Join-Path $fullTestOutputRoot 'maui-windows-uiform-text'
  Invoke-MauiRegression '--maui-color-palette-runtime-only' 'AST_MAUI_COLOR_PALETTE_RUNTIME_OK' 'MAUI color palette mapping'
  $mauiColorOutput = Join-Path $mauiFixtureOutput 'Color'
  $mauiColorCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-color-interaction.xps','--platform','maui-windows','-o',$mauiColorOutput,'--debug','--runtime','false') 300000 'MAUI ColorField native interaction fixture compile'
  if ($mauiColorCompile.ExitCode -ne 0 -or $mauiColorCompile.TimedOut -or $mauiColorCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiColorCompile.Output -notmatch [regex]::Escape((Join-Path $mauiColorOutput 'Generated.exe'))) { throw "MAUI ColorField fixture compilation failed (tests/ast-compile-probe/maui-color-interaction.xps).`n$($mauiColorCompile.Output)" }
  Invoke-MauiRegression '--maui-listview-rightclick-runtime-only' 'AST_MAUI_LISTVIEW_ROW_RIGHTCLICK_RUNTIME_OK' 'MAUI ListView pointer selection, sorting, and filtering' @('AST_MAUI_LISTVIEW_SORT_FILTER_SELECTION_RUNTIME_OK')
  Invoke-MauiRegression '--maui-file-accept-runtime-only' 'AST_MAUI_FILE_ACCEPT_FILTER_RUNTIME_OK' 'MAUI FileField accept filters'
  Invoke-MauiRegression '--maui-choice-state-runtime-only' 'AST_MAUI_CHECKBOX_GROUP_SELECTION_RUNTIME_OK' 'MAUI sequential field-event queue, choice state submission, and deferred option changes' @('AST_MAUI_FIELD_EVENT_QUEUE_RUNTIME_OK','AST_MAUI_CHOICE_OPTIONS_REFRESH_RUNTIME_OK')
  Invoke-MauiRegression '--ui-regex-submit-runtime-only' 'AST_UI_REGEX_SUBMIT_RUNTIME_OK' 'MAUI-backed UIForm regex reject and accept submit cycle' @('AST_UI_TELFIELD_SUBMIT_RUNTIME_OK')
  Invoke-MauiRegression '--maui-validation-submit-runtime-only' 'AST_MAUI_VALIDATION_SUBMIT_RUNTIME_OK' 'MAUI validation submit behavior'
  $mauiFixtureCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./samples/maui-windows-uiform-text.xps','--platform','maui-windows','-o',$mauiFixtureOutput,'--debug','--runtime','false') 300000 'MAUI Windows UIForm fixture compile'
  if ($mauiFixtureCompile.ExitCode -ne 0 -or $mauiFixtureCompile.TimedOut -or $mauiFixtureCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiFixtureCompile.Output -notmatch [regex]::Escape((Join-Path $mauiFixtureOutput 'Generated.exe'))) { throw "MAUI Windows UIForm fixture compilation failed (samples/maui-windows-uiform-text.xps).`n$($mauiFixtureCompile.Output)" }
  $mauiButtonOutput = Join-Path $mauiFixtureOutput 'Button'
  $mauiButtonCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-button-interaction.xps','--platform','maui-windows','-o',$mauiButtonOutput,'--debug','--runtime','false') 300000 'MAUI Button native result fixture compile'
  if ($mauiButtonCompile.ExitCode -ne 0 -or $mauiButtonCompile.TimedOut -or $mauiButtonCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiButtonCompile.Output -notmatch [regex]::Escape((Join-Path $mauiButtonOutput 'Generated.exe'))) { throw "MAUI Button fixture compilation failed (tests/ast-compile-probe/maui-button-interaction.xps).`n$($mauiButtonCompile.Output)" }
  $mauiListBoxOutput = Join-Path $mauiFixtureOutput 'ListBox'
  $mauiListBoxCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-listbox-interaction.xps','--platform','maui-windows','-o',$mauiListBoxOutput,'--debug','--runtime','false') 300000 'MAUI ListBox native cancel fixture compile'
  if ($mauiListBoxCompile.ExitCode -ne 0 -or $mauiListBoxCompile.TimedOut -or $mauiListBoxCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiListBoxCompile.Output -notmatch [regex]::Escape((Join-Path $mauiListBoxOutput 'Generated.exe'))) { throw "MAUI ListBox fixture compilation failed (tests/ast-compile-probe/maui-listbox-interaction.xps).`n$($mauiListBoxCompile.Output)" }
  $mauiWeekOutput = Join-Path $mauiFixtureOutput 'WeekField'
  $mauiWeekCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-weekfield-interaction.xps','--platform','maui-windows','-o',$mauiWeekOutput,'--debug','--runtime','false') 300000 'MAUI UIWeek composite editor fixture compile'
  if ($mauiWeekCompile.ExitCode -ne 0 -or $mauiWeekCompile.TimedOut -or $mauiWeekCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiWeekCompile.Output -notmatch [regex]::Escape((Join-Path $mauiWeekOutput 'Generated.exe'))) { throw "MAUI UIWeek composite editor fixture compilation failed (tests/ast-compile-probe/maui-weekfield-interaction.xps).`n$($mauiWeekCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiWeekOutput 'Generated.exe'),'week') @('AST_MAUI_WEEKFIELD_NATIVE_CHANGE_SUBMIT_OK') 'MAUI native WeekField edit, OnChange, and submit'
  }
  $mauiProgressOutput = Join-Path $mauiFixtureOutput 'ProgressActivity'
  $mauiProgressCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-progress-activity-interaction.xps','--platform','maui-windows','-o',$mauiProgressOutput,'--debug','--runtime','false') 300000 'MAUI ProgressBar and ActivityIndicator native fixture compile'
  if ($mauiProgressCompile.ExitCode -ne 0 -or $mauiProgressCompile.TimedOut -or $mauiProgressCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiProgressCompile.Output -notmatch [regex]::Escape((Join-Path $mauiProgressOutput 'Generated.exe'))) { throw "MAUI ProgressBar and ActivityIndicator fixture compilation failed (tests/ast-compile-probe/maui-progress-activity-interaction.xps).`n$($mauiProgressCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiProgressOutput 'Generated.exe'),'progress') @('AST_MAUI_NATIVE_PROGRESS_ACTIVITY_VISIBLE_OK','AST_MAUI_NATIVE_ACTIVITY_BUSY_ACCESSIBILITY_OK') 'MAUI native ProgressBar value and ActivityIndicator running accessibility state'
  }
  $mauiCloseOutput = Join-Path $fullTestOutputRoot 'maui-window-close-probe'
  $mauiCloseCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/MauiWindowCloseSmoke/maui-window-close-probe.xps','--platform','maui-windows','-o',$mauiCloseOutput,'--debug','--runtime','false') 300000 'MAUI native main/child window close fixture compile'
  if ($mauiCloseCompile.ExitCode -ne 0 -or $mauiCloseCompile.TimedOut -or $mauiCloseCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiCloseCompile.Output -notmatch [regex]::Escape((Join-Path $mauiCloseOutput 'Generated.exe'))) { throw "MAUI native window-close fixture compilation failed (tests/MauiWindowCloseSmoke/maui-window-close-probe.xps).`n$($mauiCloseCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowCloseSmoke/MauiWindowCloseSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiCloseOutput 'Generated.exe')) @('AST_MAUI_NATIVE_MAIN_CLOSE_SHUTS_CHILD_WINDOWS_OK') 'MAUI native main-window closes modal/modeless children'
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiButtonOutput 'Generated.exe'),'button-result') @('AST_MAUI_BUTTON_NATIVE_RESULT_OK|result=saved') 'MAUI native custom button result and modal close'
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiListBoxOutput 'Generated.exe'),'cancel') @('AST_MAUI_NATIVE_CANCEL_RESULT_OK') 'MAUI native modal Cancel result'
  }
  $mauiKeyboardOutput = Join-Path $mauiFixtureOutput 'KeyboardShortcuts'
  $mauiKeyboardCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./samples/maui-windows-keyboard-shortcuts.xps','--platform','maui-windows','-o',$mauiKeyboardOutput,'--debug','--runtime','false') 300000 'MAUI keyboard focus and shortcut fixture compile'
  if ($mauiKeyboardCompile.ExitCode -ne 0 -or $mauiKeyboardCompile.TimedOut -or $mauiKeyboardCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiKeyboardCompile.Output -notmatch [regex]::Escape((Join-Path $mauiKeyboardOutput 'Generated.exe'))) { throw "MAUI keyboard focus/shortcut fixture compilation failed (samples/maui-windows-keyboard-shortcuts.xps).`n$($mauiKeyboardCompile.Output)" }
  if ($runMauiNativeUi) {
    Write-Host 'BEGIN MAUI native TabIndex and keyboard shortcut interaction'
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiKeyboardOutput 'Generated.exe'),'hotkey') @('AST_MAUI_NATIVE_TABINDEX_FORWARD_REVERSE_OK','AST_MAUI_NATIVE_DISABLED_TAB_SKIP_OK','AST_MAUI_NATIVE_FOCUS_BLUR_EVENTS_OK','AST_MAUI_NATIVE_EQUAL_TABINDEX_INSERT_ORDER_OK','AST_MAUI_NATIVE_KEY_EVENT_PAYLOAD_OK','AST_MAUI_NATIVE_HOTKEY_OK') 'MAUI native TabIndex, disabled skip, ties, focus/blur, key payload, and Ctrl+S shortcut'
  }
  $mauiReactiveEnabledOutput = Join-Path $mauiFixtureOutput 'ReactiveEnabled'
  $mauiReactiveEnabledCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-reactive-enabled.xps','--platform','maui-windows','-o',$mauiReactiveEnabledOutput,'--debug','--runtime','false') 300000 'MAUI reactive enabled state fixture compile'
  if ($mauiReactiveEnabledCompile.ExitCode -ne 0 -or $mauiReactiveEnabledCompile.TimedOut -or $mauiReactiveEnabledCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiReactiveEnabledCompile.Output -notmatch [regex]::Escape((Join-Path $mauiReactiveEnabledOutput 'Generated.exe'))) { throw "MAUI reactive enabled state fixture compilation failed (tests/ast-compile-probe/maui-reactive-enabled.xps).`n$($mauiReactiveEnabledCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiReactiveEnabledOutput 'Generated.exe'),'reactive-enabled') @('AST_MAUI_NATIVE_REACTIVE_ENABLED_TOGGLE_OK','AST_MAUI_NATIVE_READONLY_FIELD_OK','AST_MAUI_NATIVE_HIDDEN_VALUE_PRESERVED_OK','AST_MAUI_NATIVE_GRID_SPAN_ORDER_OK') 'MAUI native grid spans, hidden/read-only fields, and inherited/reactive state'
  }
  $mauiContainerOutput = Join-Path $mauiFixtureOutput 'Containers'
  $mauiContainerCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-containers-probe.xps','--platform','maui-windows','-o',$mauiContainerOutput,'--debug','--runtime','false') 300000 'MAUI container dimensions and field padding fixture compile'
  if ($mauiContainerCompile.ExitCode -ne 0 -or $mauiContainerCompile.TimedOut -or $mauiContainerCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiContainerCompile.Output -notmatch [regex]::Escape((Join-Path $mauiContainerOutput 'Generated.exe'))) { throw "MAUI container dimensions/field padding fixture compilation failed (tests/ast-compile-probe/maui-containers-probe.xps).`n$($mauiContainerCompile.Output)" }
  $mauiContainerSource = Get-Content './tests/ast-compile-probe/maui-containers-probe.xps' -Raw
  if ($mauiContainerSource -notmatch 'AST_MAUI_NATIVE_CAROUSEL_FIXTURE_COMPILE_OK') { throw 'MAUI container fixture source is missing its Carousel/Image contract marker (tests/ast-compile-probe/maui-containers-probe.xps).' }
  $mauiCarouselOutput = Join-Path $mauiFixtureOutput 'Carousel'
  $mauiCarouselCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-carousel-interaction.xps','--platform','maui-windows','-o',$mauiCarouselOutput,'--debug','--runtime','false') 300000 'MAUI isolated Carousel native fixture compile'
  if ($mauiCarouselCompile.ExitCode -ne 0 -or $mauiCarouselCompile.TimedOut -or $mauiCarouselCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiCarouselCompile.Output -notmatch [regex]::Escape((Join-Path $mauiCarouselOutput 'Generated.exe'))) { throw "MAUI isolated Carousel fixture compilation failed (tests/ast-compile-probe/maui-carousel-interaction.xps).`n$($mauiCarouselCompile.Output)" }
  $mauiImageOutput = Join-Path $mauiFixtureOutput 'Image'
  $mauiImageCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-image-interaction.xps','--platform','maui-windows','-o',$mauiImageOutput,'--debug','--runtime','false') 300000 'MAUI isolated UIImage accessibility fixture compile'
  if ($mauiImageCompile.ExitCode -ne 0 -or $mauiImageCompile.TimedOut -or $mauiImageCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiImageCompile.Output -notmatch [regex]::Escape((Join-Path $mauiImageOutput 'Generated.exe'))) { throw "MAUI isolated UIImage fixture compilation failed (tests/ast-compile-probe/maui-image-interaction.xps).`n$($mauiImageCompile.Output)" }
  $mauiScrollOutput = Join-Path $mauiFixtureOutput 'ScrollView'
  $mauiScrollCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-scrollview-interaction.xps','--platform','maui-windows','-o',$mauiScrollOutput,'--debug','--runtime','false') 300000 'MAUI ScrollView bounds fixture compile'
  if ($mauiScrollCompile.ExitCode -ne 0 -or $mauiScrollCompile.TimedOut -or $mauiScrollCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiScrollCompile.Output -notmatch [regex]::Escape((Join-Path $mauiScrollOutput 'Generated.exe'))) { throw "MAUI ScrollView fixture compilation failed (tests/ast-compile-probe/maui-scrollview-interaction.xps).`n$($mauiScrollCompile.Output)" }
  $mauiScrollFocusOutput = Join-Path $mauiFixtureOutput 'ScrollFocus'
  $mauiScrollFocusCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-scroll-focus-probe.xps','--platform','maui-windows','-o',$mauiScrollFocusOutput,'--debug','--runtime','false') 300000 'MAUI lower-field focus-scroll fixture compile'
  if ($mauiScrollFocusCompile.ExitCode -ne 0 -or $mauiScrollFocusCompile.TimedOut -or $mauiScrollFocusCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiScrollFocusCompile.Output -notmatch [regex]::Escape((Join-Path $mauiScrollFocusOutput 'Generated.exe'))) { throw "MAUI scroll-focus fixture compilation failed (tests/ast-compile-probe/maui-scroll-focus-probe.xps).`n$($mauiScrollFocusCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiScrollFocusOutput 'Generated.exe'),'scroll') @('AST_MAUI_SCROLL_FOCUS_INTERACTION_OK|last-focused') 'MAUI native focus scrolls to last form field'
  }
  $mauiNestedScrollOutput = Join-Path $mauiFixtureOutput 'NestedScrollView'
  $mauiNestedScrollCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-scrollview-overflow-interaction.xps','--platform','maui-windows','-o',$mauiNestedScrollOutput,'--debug','--runtime','false') 300000 'MAUI nested ScrollView overflow fixture compile'
  if ($mauiNestedScrollCompile.ExitCode -ne 0 -or $mauiNestedScrollCompile.TimedOut -or $mauiNestedScrollCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiNestedScrollCompile.Output -notmatch [regex]::Escape((Join-Path $mauiNestedScrollOutput 'Generated.exe'))) { throw "MAUI nested ScrollView fixture compilation failed (tests/ast-compile-probe/maui-scrollview-overflow-interaction.xps).`n$($mauiNestedScrollCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiNestedScrollOutput 'Generated.exe'),'scroll-overflow') @('AST_MAUI_NATIVE_NESTED_SCROLLVIEW_FOCUS_SCROLL_OK') 'MAUI native focus scrolls within nested UIScrollView'
  }
  $mauiListViewOutput = Join-Path $mauiFixtureOutput 'ListView'
  $mauiListViewCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-listview-interaction.xps','--platform','maui-windows','-o',$mauiListViewOutput,'--debug','--runtime','false') 300000 'MAUI ListView native fixture compile'
  if ($mauiListViewCompile.ExitCode -ne 0 -or $mauiListViewCompile.TimedOut -or $mauiListViewCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiListViewCompile.Output -notmatch [regex]::Escape((Join-Path $mauiListViewOutput 'Generated.exe'))) { throw "MAUI ListView fixture compilation failed (tests/ast-compile-probe/maui-listview-interaction.xps).`n$($mauiListViewCompile.Output)" }
  $mauiListViewDoubleClickOutput = Join-Path $mauiFixtureOutput 'ListViewDoubleClick'
  $mauiListViewDoubleClickCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-listview-doubleclick.xps','--platform','maui-windows','-o',$mauiListViewDoubleClickOutput,'--debug','--runtime','false') 300000 'MAUI ListView double-click fixture compile'
  if ($mauiListViewDoubleClickCompile.ExitCode -ne 0 -or $mauiListViewDoubleClickCompile.TimedOut -or $mauiListViewDoubleClickCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiListViewDoubleClickCompile.Output -notmatch [regex]::Escape((Join-Path $mauiListViewDoubleClickOutput 'Generated.exe'))) { throw "MAUI ListView double-click fixture compilation failed (tests/ast-compile-probe/maui-listview-doubleclick.xps).`n$($mauiListViewDoubleClickCompile.Output)" }
  $mauiListViewSortFilterOutput = Join-Path $mauiFixtureOutput 'ListViewSortFilter'
  $mauiListViewSortFilterCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-listview-sort-filter.xps','--platform','maui-windows','-o',$mauiListViewSortFilterOutput,'--debug','--runtime','false') 300000 'MAUI ListView sort/filter fixture compile'
  if ($mauiListViewSortFilterCompile.ExitCode -ne 0 -or $mauiListViewSortFilterCompile.TimedOut -or $mauiListViewSortFilterCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiListViewSortFilterCompile.Output -notmatch [regex]::Escape((Join-Path $mauiListViewSortFilterOutput 'Generated.exe'))) { throw "MAUI ListView sort/filter fixture compilation failed (tests/ast-compile-probe/maui-listview-sort-filter.xps).`n$($mauiListViewSortFilterCompile.Output)" }
  $mauiListViewRightClickOutput = Join-Path $mauiFixtureOutput 'ListViewRightClick'
  $mauiListViewRightClickCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-listview-rightclick.xps','--platform','maui-windows','-o',$mauiListViewRightClickOutput,'--debug','--runtime','false') 300000 'MAUI ListView right-click fixture compile'
  if ($mauiListViewRightClickCompile.ExitCode -ne 0 -or $mauiListViewRightClickCompile.TimedOut -or $mauiListViewRightClickCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiListViewRightClickCompile.Output -notmatch [regex]::Escape((Join-Path $mauiListViewRightClickOutput 'Generated.exe'))) { throw "MAUI ListView right-click fixture compilation failed (tests/ast-compile-probe/maui-listview-rightclick.xps).`n$($mauiListViewRightClickCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiListViewOutput 'Generated.exe'),'listview') @('AST_MAUI_NATIVE_LISTVIEW_MULTISELECT_SUBMIT_OK') 'MAUI native ListView multi-select and submit'
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiListViewDoubleClickOutput 'Generated.exe'),'listview-doubleclick') @('AST_MAUI_NATIVE_LISTVIEW_DOUBLECLICK_ROW_JSON_OK') 'MAUI native ListView double-click row payload'
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiListViewSortFilterOutput 'Generated.exe'),'listview-sort-filter') @('AST_MAUI_NATIVE_LISTVIEW_SORT_FILTER_OK') 'MAUI native ListView sorting and filtering'
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiListViewRightClickOutput 'Generated.exe'),'listview-rightclick') @('AST_MAUI_NATIVE_LISTVIEW_RIGHTCLICK_ROW_JSON_OK') 'MAUI native ListView right-click row payload'
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiScrollOutput 'Generated.exe'),'scroll-bounds') @('AST_MAUI_NATIVE_SCROLL_FIELD_LAYOUT_OK') 'MAUI native ScrollView field layout and child bounds'
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiContainerOutput 'Generated.exe'),'containers') @('AST_MAUI_NATIVE_CONTAINER_CHILD_BOUNDS_OK') 'MAUI native Card, Panel, ScrollView field, and child bounds'
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiCarouselOutput 'Generated.exe'),'carousel') @('AST_MAUI_NATIVE_CAROUSEL_NAVIGATION_EVENTS_OK') 'MAUI native Carousel navigation and change events'
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiImageOutput 'Generated.exe'),'image') @('AST_MAUI_NATIVE_IMAGE_VISIBLE_ALT_TEXT_OK') 'MAUI native UIImage visible bounds and alt text'
  }
  $mauiScalarOutput = Join-Path $mauiFixtureOutput 'ScalarSubmit'
  $mauiScalarCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-scalar-submit-interaction.xps','--platform','maui-windows','-o',$mauiScalarOutput,'--debug','--runtime','false') 300000 'MAUI mixed scalar submit fixture compile'
  if ($mauiScalarCompile.ExitCode -ne 0 -or $mauiScalarCompile.TimedOut -or $mauiScalarCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiScalarCompile.Output -notmatch [regex]::Escape((Join-Path $mauiScalarOutput 'Generated.exe'))) { throw "MAUI mixed scalar submit fixture compilation failed (tests/ast-compile-probe/maui-scalar-submit-interaction.xps).`n$($mauiScalarCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiColorOutput 'Generated.exe'),'color') @('AST_MAUI_COLORFIELD_NATIVE_CHANGE_SUBMIT_OK') 'MAUI native ColorField palette selection and submit'
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiScalarOutput 'Generated.exe'),'scalar-submit') @('AST_MAUI_NATIVE_SCALAR_NUMBER_DECIMAL_SUBMIT_OK') 'MAUI native Checkbox, Switch, Number, Decimal, and RangeField submit round trip'
  }
  $mauiRangeOutput = Join-Path $mauiFixtureOutput 'Range'
  $mauiRangeCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-range-interaction.xps','--platform','maui-windows','-o',$mauiRangeOutput,'--debug','--runtime','false') 300000 'MAUI RangeField native OnChange and submit fixture compile'
  if ($mauiRangeCompile.ExitCode -ne 0 -or $mauiRangeCompile.TimedOut -or $mauiRangeCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiRangeCompile.Output -notmatch [regex]::Escape((Join-Path $mauiRangeOutput 'Generated.exe'))) { throw "MAUI RangeField fixture compilation failed (tests/ast-compile-probe/maui-range-interaction.xps).`n$($mauiRangeCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiRangeOutput 'Generated.exe'),'slider') @('AST_MAUI_RANGEFIELD_NATIVE_CHANGE_EVENT_OK') 'MAUI native RangeField OnChange and submitted value'
  }
  foreach ($fixture in @(@{Name='Button';Source='./tests/ast-compile-probe/maui-button-interaction.xps'},@{Name='ListBox';Source='./tests/ast-compile-probe/maui-listbox-interaction.xps'},@{Name='TextInputs';Source='./tests/ast-compile-probe/maui-text-input-interaction.xps'})) {
    $fixtureOutput = Join-Path $mauiFixtureOutput $fixture.Name
    $fixtureCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile',$fixture.Source,'--platform','maui-windows','-o',$fixtureOutput,'--debug','--runtime','false') 300000 "MAUI $($fixture.Name) native interaction fixture compile"
    if ($fixtureCompile.ExitCode -ne 0 -or $fixtureCompile.TimedOut -or $fixtureCompile.Output -notmatch 'AST compilation succeeded:' -or $fixtureCompile.Output -notmatch [regex]::Escape((Join-Path $fixtureOutput 'Generated.exe'))) { throw "MAUI $($fixture.Name) native interaction fixture compilation failed ($($fixture.Source)).`n$($fixtureCompile.Output)" }
  }
  $mauiWebViewOutput = Join-Path $mauiFixtureOutput 'WebView'
  $mauiWebViewCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-webview-interaction.xps','--platform','maui-windows','-o',$mauiWebViewOutput,'--debug','--runtime','false') 300000 'MAUI WebView HTML/script/navigation fixture compile'
  if ($mauiWebViewCompile.ExitCode -ne 0 -or $mauiWebViewCompile.TimedOut -or $mauiWebViewCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiWebViewCompile.Output -notmatch [regex]::Escape((Join-Path $mauiWebViewOutput 'Generated.exe'))) { throw "MAUI WebView interaction fixture compilation failed (tests/ast-compile-probe/maui-webview-interaction.xps).`n$($mauiWebViewCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiWebViewOutput 'Generated.exe'),'webview') @('AST_MAUI_NATIVE_WEBVIEW_HTML_SCRIPT_NAVIGATION_OK') 'MAUI native WebView HTML, script, and NavigateToString'
  }
  $mauiMediaOutput = Join-Path $mauiFixtureOutput 'Media'
  $mauiMediaCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-media-interaction.xps','--platform','maui-windows','-o',$mauiMediaOutput,'--debug','--runtime','false') 300000 'MAUI local Audio media interaction fixture compile'
  if ($mauiMediaCompile.ExitCode -ne 0 -or $mauiMediaCompile.TimedOut -or $mauiMediaCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiMediaCompile.Output -notmatch [regex]::Escape((Join-Path $mauiMediaOutput 'Generated.exe'))) { throw "MAUI media interaction fixture compilation failed (tests/ast-compile-probe/maui-media-interaction.xps).`n$($mauiMediaCompile.Output)" }
  Invoke-MauiRegression '--maui-media-html-runtime-only' 'AST_MAUI_MEDIA_EVENT_CALLBACK_RUNTIME_OK' 'MAUI media callback routing and teardown contract'
  $mauiAcceptedValuesOutput = Join-Path $mauiFixtureOutput 'AcceptedValues'
  $mauiAcceptedValuesCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-accepted-values-interaction.xps','--platform','maui-windows','-o',$mauiAcceptedValuesOutput,'--debug','--runtime','false') 300000 'MAUI accepted modal values fixture compile'
  if ($mauiAcceptedValuesCompile.ExitCode -ne 0 -or $mauiAcceptedValuesCompile.TimedOut -or $mauiAcceptedValuesCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiAcceptedValuesCompile.Output -notmatch [regex]::Escape((Join-Path $mauiAcceptedValuesOutput 'Generated.exe'))) { throw "MAUI accepted modal values fixture compilation failed (tests/ast-compile-probe/maui-accepted-values-interaction.xps).`n$($mauiAcceptedValuesCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiAcceptedValuesOutput 'Generated.exe'),'accepted-values') @('AST_MAUI_NATIVE_ACCEPTED_DIALOG_VALUES_OK') 'MAUI native accepted ShowDialog values'
  }
  $mauiCustomResultValuesOutput = Join-Path $mauiFixtureOutput 'CustomResultValues'
  $mauiCustomResultValuesCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-custom-result-values-interaction.xps','--platform','maui-windows','-o',$mauiCustomResultValuesOutput,'--debug','--runtime','false') 300000 'MAUI custom-result and accepted-values fixture compile'
  if ($mauiCustomResultValuesCompile.ExitCode -ne 0 -or $mauiCustomResultValuesCompile.TimedOut -or $mauiCustomResultValuesCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiCustomResultValuesCompile.Output -notmatch [regex]::Escape((Join-Path $mauiCustomResultValuesOutput 'Generated.exe'))) { throw "MAUI custom-result and accepted-values fixture compilation failed (tests/ast-compile-probe/maui-custom-result-values-interaction.xps).`n$($mauiCustomResultValuesCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiCustomResultValuesOutput 'Generated.exe'),'result-values') @('AST_MAUI_NATIVE_CUSTOM_RESULT_AND_VALUES_OK') 'MAUI native custom result with accepted field values'
  }
  $mauiValidationOutput = Join-Path $mauiFixtureOutput 'Validation'
  $mauiValidationCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-validation-interaction.xps','--platform','maui-windows','-o',$mauiValidationOutput,'--debug','--runtime','false') 300000 'MAUI validation reject/correct fixture compile'
  if ($mauiValidationCompile.ExitCode -ne 0 -or $mauiValidationCompile.TimedOut -or $mauiValidationCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiValidationCompile.Output -notmatch [regex]::Escape((Join-Path $mauiValidationOutput 'Generated.exe'))) { throw "MAUI validation fixture compilation failed (tests/ast-compile-probe/maui-validation-interaction.xps).`n$($mauiValidationCompile.Output)" }
  foreach ($fixture in @(@{Name='DateTime';Source='./tests/ast-compile-probe/maui-datetime-interaction.xps';Mode='datetime';Marker='AST_MAUI_DATETIMEFIELD_NATIVE_CHANGE_SUBMIT_OK'},@{Name='Time';Source='./tests/ast-compile-probe/maui-time-interaction.xps';Mode='time';Marker='AST_MAUI_TIMEFIELD_NATIVE_CHANGE_SUBMIT_OK'})) {
    $pickerOutput = Join-Path $mauiFixtureOutput $fixture.Name
    $pickerCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile',$fixture.Source,'--platform','maui-windows','-o',$pickerOutput,'--debug','--runtime','false') 300000 "MAUI $($fixture.Name) native picker fixture compile"
    if ($pickerCompile.ExitCode -ne 0 -or $pickerCompile.TimedOut -or $pickerCompile.Output -notmatch 'AST compilation succeeded:' -or $pickerCompile.Output -notmatch [regex]::Escape((Join-Path $pickerOutput 'Generated.exe'))) { throw "MAUI $($fixture.Name) native picker fixture compilation failed ($($fixture.Source)).`n$($pickerCompile.Output)" }
    if ($runMauiNativeUi) {
      Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $pickerOutput 'Generated.exe'),$fixture.Mode) @($fixture.Marker) "MAUI native $($fixture.Name) picker change and submit"
    }
  }
  $mauiTabsOutput = Join-Path $mauiFixtureOutput 'Tabs'
  $mauiTabsCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-tabs-interaction.xps','--platform','maui-windows','-o',$mauiTabsOutput,'--debug','--runtime','false') 300000 'MAUI tab switch and values fixture compile'
  if ($mauiTabsCompile.ExitCode -ne 0 -or $mauiTabsCompile.TimedOut -or $mauiTabsCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiTabsCompile.Output -notmatch [regex]::Escape((Join-Path $mauiTabsOutput 'Generated.exe'))) { throw "MAUI tabs fixture compilation failed (tests/ast-compile-probe/maui-tabs-interaction.xps).`n$($mauiTabsCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiTabsOutput 'Generated.exe'),'tabs') @('AST_MAUI_NATIVE_TABS_SWITCH_AND_SUBMIT_OK') 'MAUI native tabs switch and values submit'
  }
  $mauiInitialFocusOutput = Join-Path $mauiFixtureOutput 'InitialFocus'
  $mauiInitialFocusCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-initial-focus-interaction.xps','--platform','maui-windows','-o',$mauiInitialFocusOutput,'--debug','--runtime','false') 300000 'MAUI InitialFocus native fixture compile'
  if ($mauiInitialFocusCompile.ExitCode -ne 0 -or $mauiInitialFocusCompile.TimedOut -or $mauiInitialFocusCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiInitialFocusCompile.Output -notmatch [regex]::Escape((Join-Path $mauiInitialFocusOutput 'Generated.exe'))) { throw "MAUI InitialFocus fixture compilation failed (tests/ast-compile-probe/maui-initial-focus-interaction.xps).`n$($mauiInitialFocusCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiInitialFocusOutput 'Generated.exe'),'initial-focus') @('AST_MAUI_NATIVE_INITIAL_FOCUS_OK|email') 'MAUI native UIForm InitialFocus on first activation'
  }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiFixtureOutput 'TextInputs'),'text-inputs') @('AST_MAUI_NATIVE_PASSWORD_TEXTAREA_RICHTEXT_EMAIL_URL_TEL_SUBMIT_OK') 'MAUI native password, RichTextField, TextArea, Email, URL, and Tel input submit'
  }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiValidationOutput 'Generated.exe'),'validation') @('AST_MAUI_NATIVE_VALIDATION_REJECT_CORRECT_SUBMIT_OK') 'MAUI native validation reject, correction, and resubmit'
  }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiFixtureOutput 'ListBox'),'listbox-keyboard') @('AST_MAUI_LISTBOX_NATIVE_KEYBOARD_SINGLE_MULTI_SUBMIT_OK') 'MAUI native keyboard ListBox and MultiListBox selection/submit'
  }
  $mauiAutoCompleteOutput = Join-Path $fullTestOutputRoot 'maui-windows-autocomplete'
  $mauiAutoCompleteCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-autocomplete-interaction.xps','--platform','maui-windows','-o',$mauiAutoCompleteOutput,'--debug','--runtime','false') 300000 'MAUI AutoComplete native fixture compile'
  if ($mauiAutoCompleteCompile.ExitCode -ne 0 -or $mauiAutoCompleteCompile.TimedOut -or $mauiAutoCompleteCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiAutoCompleteCompile.Output -notmatch [regex]::Escape((Join-Path $mauiAutoCompleteOutput 'Generated.exe'))) { throw "MAUI AutoComplete fixture compilation failed (tests/ast-compile-probe/maui-autocomplete-interaction.xps).`n$($mauiAutoCompleteCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiAutoCompleteOutput 'Generated.exe'),'autocomplete') @('AST_MAUI_NATIVE_AUTOCOMPLETE_SEARCH_CHANGE_SUBMIT_OK') 'MAUI native AutoComplete provider search, selection, OnChange, and submit'
  }
  $mauiLookupOutput = Join-Path $fullTestOutputRoot 'maui-windows-lookup'
  $mauiLookupCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-lookup-interaction.xps','--platform','maui-windows','-o',$mauiLookupOutput,'--debug','--runtime','false') 300000 'MAUI UILookup native fixture compile'
  if ($mauiLookupCompile.ExitCode -ne 0 -or $mauiLookupCompile.TimedOut -or $mauiLookupCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiLookupCompile.Output -notmatch [regex]::Escape((Join-Path $mauiLookupOutput 'Generated.exe'))) { throw "MAUI UILookup fixture compilation failed (tests/ast-compile-probe/maui-lookup-interaction.xps).`n$($mauiLookupCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiLookupOutput 'Generated.exe'),'lookup') @('AST_MAUI_NATIVE_LOOKUP_OPTION_LABEL_VALUE_SUBMIT_OK') 'MAUI native UILookup query, option selection, label/value submit'
  }
  $mauiStaticLookupOutput = Join-Path $fullTestOutputRoot 'maui-windows-static-lookup'
  $mauiStaticLookupCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-static-lookup-interaction.xps','--platform','maui-windows','-o',$mauiStaticLookupOutput,'--debug','--runtime','false') 300000 'MAUI static UILookup HTTP source fixture compile'
  if ($mauiStaticLookupCompile.ExitCode -ne 0 -or $mauiStaticLookupCompile.TimedOut -or $mauiStaticLookupCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiStaticLookupCompile.Output -notmatch [regex]::Escape((Join-Path $mauiStaticLookupOutput 'Generated.exe'))) { throw "MAUI static UILookup fixture compilation failed (tests/ast-compile-probe/maui-static-lookup-interaction.xps).`n$($mauiStaticLookupCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiStaticLookupOutput 'Generated.exe'),'static-lookup') @('AST_MAUI_NATIVE_STATIC_LOOKUP_SOURCE_OPTIONS_CHANGE_SUBMIT_OK') 'MAUI native static UILookup HTTP source, label/value, OnChange, and submit'
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-build','--',(Join-Path $mauiStaticLookupOutput 'Generated.exe'),'static-lookup-http-error') @('AST_MAUI_NATIVE_STATIC_LOOKUP_HTTP_ERROR_CLEAR_OK') 'MAUI native static UILookup HTTP error diagnostic'
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-build','--',(Join-Path $mauiStaticLookupOutput 'Generated.exe'),'static-lookup-invalid-json') @('AST_MAUI_NATIVE_STATIC_LOOKUP_INVALID_JSON_CLEAR_OK') 'MAUI native static UILookup invalid JSON diagnostic'
  }
  $mauiRemoteLookupOutput = Join-Path $fullTestOutputRoot 'maui-windows-remote-lookup'
  $mauiRemoteLookupCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-remote-lookup-interaction.xps','--platform','maui-windows','-o',$mauiRemoteLookupOutput,'--debug','--runtime','false') 300000 'MAUI remote UILookup native fixture compile'
  if ($mauiRemoteLookupCompile.ExitCode -ne 0 -or $mauiRemoteLookupCompile.TimedOut -or $mauiRemoteLookupCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiRemoteLookupCompile.Output -notmatch [regex]::Escape((Join-Path $mauiRemoteLookupOutput 'Generated.exe'))) { throw "MAUI remote UILookup fixture compilation failed (tests/ast-compile-probe/maui-remote-lookup-interaction.xps).`n$($mauiRemoteLookupCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiRemoteLookupOutput 'Generated.exe'),'remote-lookup') @('AST_MAUI_NATIVE_REMOTE_LOOKUP_QUERY_LIMIT_SELECT_SUBMIT_OK') 'MAUI native remote lookup HTTP query, limit, selection, and submit'
  }
  $mauiChoiceGroupsOutput = Join-Path $fullTestOutputRoot 'maui-windows-choice-groups'
  $mauiComboBoxOutput = Join-Path $fullTestOutputRoot 'maui-windows-combobox'
  $mauiComboBoxCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-combobox-interaction.xps','--platform','maui-windows','-o',$mauiComboBoxOutput,'--debug','--runtime','false') 300000 'MAUI ComboBox native fixture compile'
  if ($mauiComboBoxCompile.ExitCode -ne 0 -or $mauiComboBoxCompile.TimedOut -or $mauiComboBoxCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiComboBoxCompile.Output -notmatch [regex]::Escape((Join-Path $mauiComboBoxOutput 'Generated.exe'))) { throw "MAUI ComboBox fixture compilation failed (tests/ast-compile-probe/maui-combobox-interaction.xps).`n$($mauiComboBoxCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiComboBoxOutput 'Generated.exe'),'combobox') @('AST_MAUI_NATIVE_COMBOBOX_CHANGE_AND_SUBMIT_OK') 'MAUI native ComboBox label/value selection, OnChange, and submit'
  }
  $mauiChoiceGroupsCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-choice-groups-interaction.xps','--platform','maui-windows','-o',$mauiChoiceGroupsOutput,'--debug','--runtime','false') 300000 'MAUI RadioGroup and CheckBoxGroup native fixture compile'
  if ($mauiChoiceGroupsCompile.ExitCode -ne 0 -or $mauiChoiceGroupsCompile.TimedOut -or $mauiChoiceGroupsCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiChoiceGroupsCompile.Output -notmatch [regex]::Escape((Join-Path $mauiChoiceGroupsOutput 'Generated.exe'))) { throw "MAUI choice-group fixture compilation failed (tests/ast-compile-probe/maui-choice-groups-interaction.xps).`n$($mauiChoiceGroupsCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiChoiceGroupsOutput 'Generated.exe'),'choice-groups') @('AST_MAUI_NATIVE_CHOICE_GROUPS_CALLBACK_AND_SUBMIT_OK') 'MAUI native RadioGroup and CheckBoxGroup change/submit'
  }
  Invoke-MauiRegression '--maui-submit-value-runtime-only' 'AST_MAUI_SUBMIT_VALUE_TYPES_RUNTIME_OK' 'MAUI submit value serialization' @('AST_MAUI_CAROUSEL_SELECTED_INDEX_SUBMIT_RUNTIME_OK','AST_MAUI_LISTVIEW_SELECTED_ROWS_SUBMIT_JSON_OK')
  Invoke-MauiRegression '--maui-window-position-runtime-only' 'AST_MAUI_WINDOW_POSITION_WORKAREA_DPI_RUNTIME_OK' 'MAUI window working-area placement and DPI conversion'
  $mauiGeometryOutput = Join-Path $fullTestOutputRoot 'maui-windows-geometry'
  $mauiGeometryCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-window-geometry-interaction.xps','--platform','maui-windows','-o',$mauiGeometryOutput,'--debug','--runtime','false') 300000 'MAUI native window geometry fixture compile'
  if ($mauiGeometryCompile.ExitCode -ne 0 -or $mauiGeometryCompile.TimedOut -or $mauiGeometryCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiGeometryCompile.Output -notmatch [regex]::Escape((Join-Path $mauiGeometryOutput 'Generated.exe'))) { throw "MAUI native window geometry fixture compilation failed (tests/ast-compile-probe/maui-window-geometry-interaction.xps).`n$($mauiGeometryCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiGeometryOutput 'Generated.exe'),'geometry') @('AST_MAUI_NATIVE_WINDOW_SIZE_AND_CENTER_OK') 'MAUI native window requested size and centered work-area placement'
  }
  $mauiEdgePositionOutput = Join-Path $fullTestOutputRoot 'maui-windows-edge-position'
  $mauiEdgePositionCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-window-edge-position-interaction.xps','--platform','maui-windows','-o',$mauiEdgePositionOutput,'--debug','--runtime','false') 300000 'MAUI native window edge-offset fixture compile'
  if ($mauiEdgePositionCompile.ExitCode -ne 0 -or $mauiEdgePositionCompile.TimedOut -or $mauiEdgePositionCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiEdgePositionCompile.Output -notmatch [regex]::Escape((Join-Path $mauiEdgePositionOutput 'Generated.exe'))) { throw "MAUI native window edge-offset fixture compilation failed (tests/ast-compile-probe/maui-window-edge-position-interaction.xps).`n$($mauiEdgePositionCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiEdgePositionOutput 'Generated.exe'),'edge-position') @('AST_MAUI_NATIVE_WINDOW_EDGE_POSITION_OK') 'MAUI native window left/top edge offsets'
  }
  Invoke-MauiRegression '--maui-form-values-runtime-only' 'AST_MAUI_FORM_VALUES_JSON_RUNTIME_OK' 'MAUI form values JSON assembly'
  Invoke-MauiRegression '--maui-password-state-runtime-only' 'AST_MAUI_PASSWORD_INITIAL_AND_REACTIVE_REDACTION_OK' 'MAUI password initial/reactive value protection'
  Invoke-MauiRegression '--maui-hints-reactive-runtime-only' 'AST_MAUI_HINTS_REACTIVE_RUNTIME_OK' 'MAUI reactive text/search placeholders and tooltips'
  Invoke-MauiRegression '--maui-search-choice-reactive-runtime-only' 'AST_MAUI_SEARCH_CHOICE_REACTIVE_VALUE_RUNTIME_OK' 'MAUI reactive lookup values' @('AST_MAUI_SEARCH_CHOICE_DISPOSAL_RUNTIME_OK')
  Invoke-MauiRegression '--maui-search-choice-reactive-runtime-only' 'AST_MAUI_SEARCH_CHOICE_DISPOSAL_RUNTIME_OK' 'MAUI lookup cleanup on form close'
  Invoke-MauiRegression '--maui-search-dispatch-runtime-only' 'AST_MAUI_SEARCH_DISPATCH_ERROR_STALE_RUNTIME_OK' 'MAUI lookup provider errors and stale response cancellation'
  Invoke-MauiRegression '--maui-webview-settings-runtime-only' 'AST_MAUI_WEBVIEW_SETTINGS_RUNTIME_OK' 'MAUI WebView settings'
  Invoke-MauiRegression '--maui-webview-settings-runtime-only' 'AST_MAUI_WEBVIEW_SCRIPT_RESULT_NORMALIZATION_OK' 'MAUI WebView InvokeScript result normalization'
  Invoke-MauiRegression '--maui-filefield-empty-value-runtime-only' 'AST_MAUI_FILEFIELD_EMPTY_VALUE_RUNTIME_OK' 'MAUI FileField empty values'
  Invoke-MauiRegression '--maui-filefield-picker-commit-runtime-only' 'AST_MAUI_FILEFIELD_PICKER_COMMIT_RUNTIME_OK' 'MAUI FileField picker cancellation and validated commit'
  $mauiWindowLifecycle = Invoke-Bounded 'dotnet' @('run','--project','./tests/MauiWindowLifecycleProbe/MauiWindowLifecycleProbe.csproj','-c','Release') $compileTimeoutMilliseconds 'MAUI dialog and main-window lifecycle runtime'
  if ($mauiWindowLifecycle.ExitCode -ne 0 -or $mauiWindowLifecycle.TimedOut -or $mauiWindowLifecycle.Output -notmatch 'AST_MAUI_DIALOG_CLOSE_AND_MAIN_WINDOW_CHILD_SHUTDOWN_OK' -or $mauiWindowLifecycle.Output -notmatch 'AST_MAUI_INHERITED_VISIBILITY_RUNTIME_OK') { throw "MAUI dialog/main-window lifecycle or inherited visibility regression failed (src/XPScript.Compiler/MauiWindowsProgramSource.cs, tests/MauiWindowLifecycleProbe/Program.cs).`n$($mauiWindowLifecycle.Output)" }
  if ($runMauiNativeUi -and $mauiNativeFailures.Count -gt 0) {
    Write-Host "MAUI_NATIVE_SMOKE_FAILURE_COUNT=$($mauiNativeFailures.Count)"
    foreach ($failure in $mauiNativeFailures) { Write-Host $failure }
    throw 'One or more MAUI native UIA smokes failed; see MAUI_NATIVE_SMOKE_FAILURE_COUNT and individual output above.'
  }
  if ($runMauiNativeUi -and $script:mauiNativeDesktopLocked) {
    Write-Host "MAUI_NATIVE_SMOKE_SKIPPED_COUNT=$mauiNativeSkippedCount"
    Write-Host 'FULLTEST_SUITE_INCOMPLETE=platform-maui (native UI not verified; Windows desktop is locked)'
    Write-Host $mauiNativeDesktopBlocker
    throw 'Native MAUI interaction checks were skipped because the Windows desktop is locked.'
  }
  if ($runMauiNativeUi) { Write-Host 'FULLTEST_SUITE_PASSED=platform-maui' }
  else { Write-Host 'FULLTEST_SUITE_PASSED=platform-maui-headless (native UI not verified)' }
  return
}

if (Should-Run 'platform') {
  Write-Host '=== PLATFORM FULLTEST ==='
  $desktopButtonHotKey = Invoke-Bounded 'dotnet' @('run','--project','./tests/DesktopUIFormLifecycleSmoke/DesktopUIFormLifecycleSmoke.csproj','-c','Release','--','--headless-uiform-button-hotkey') $compileTimeoutMilliseconds 'Desktop UIForm TabIndex and button HotKey interaction'
  if ($desktopButtonHotKey.ExitCode -ne 0 -or $desktopButtonHotKey.TimedOut -or $desktopButtonHotKey.Output -notmatch 'HEADLESS_DESKTOP_TABINDEX_DISABLED_TIE_BUTTON_AND_HOTKEY_OK') { throw ('Desktop UIForm TabIndex traversal or button HotKey regression failed (tests/DesktopUIFormLifecycleSmoke/Program.cs).' + [Environment]::NewLine + $desktopButtonHotKey.Output) }
  Write-Host 'BEGIN MAUI dialog and main-window lifecycle regression'
  $mauiWindowLifecycle = Invoke-Bounded 'dotnet' @('run','--project','./tests/MauiWindowLifecycleProbe/MauiWindowLifecycleProbe.csproj','-c','Release') $compileTimeoutMilliseconds 'MAUI dialog and main-window lifecycle runtime'
  if ($mauiWindowLifecycle.ExitCode -ne 0 -or $mauiWindowLifecycle.TimedOut -or $mauiWindowLifecycle.Output -notmatch 'AST_MAUI_DIALOG_CLOSE_AND_MAIN_WINDOW_CHILD_SHUTDOWN_OK' -or $mauiWindowLifecycle.Output -notmatch 'AST_MAUI_INHERITED_VISIBILITY_RUNTIME_OK') { throw "MAUI dialog/main-window lifecycle or inherited visibility regression failed (src/XPScript.Compiler/MauiWindowsProgramSource.cs, tests/MauiWindowLifecycleProbe/Program.cs).`n$($mauiWindowLifecycle.Output)" }
  Write-Host 'END MAUI dialog and main-window lifecycle regression'
  Invoke-MauiRegression '--maui-submit-value-runtime-only' 'AST_MAUI_SUBMIT_VALUE_TYPES_RUNTIME_OK' 'MAUI submit value serialization'
  Invoke-MauiRegression '--maui-search-choice-reactive-runtime-only' 'AST_MAUI_SEARCH_CHOICE_REACTIVE_VALUE_RUNTIME_OK' 'MAUI reactive lookup values' @('AST_MAUI_SEARCH_CHOICE_DISPOSAL_RUNTIME_OK')
  Invoke-MauiRegression '--maui-search-choice-reactive-runtime-only' 'AST_MAUI_SEARCH_CHOICE_DISPOSAL_RUNTIME_OK' 'MAUI lookup cleanup on form close'
  Invoke-MauiRegression '--maui-webview-settings-runtime-only' 'AST_MAUI_WEBVIEW_SETTINGS_RUNTIME_OK' 'MAUI WebView settings'
  Invoke-MauiRegression '--maui-webview-settings-runtime-only' 'AST_MAUI_WEBVIEW_SCRIPT_RESULT_NORMALIZATION_OK' 'MAUI WebView InvokeScript result normalization'
  Write-Host 'BEGIN AST ServerSide source directive and web compiler regression'
  $serverSideSyntax = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--serverside-directive-parser-only','--debug') $compileTimeoutMilliseconds 'AST ServerSide source directive parsing'
  if ($serverSideSyntax.ExitCode -ne 0 -or $serverSideSyntax.TimedOut -or $serverSideSyntax.Output -notmatch 'AST_SOURCE_DIRECTIVE_PARSE_OK' -or $serverSideSyntax.Output -notmatch 'AST_INCLUDE_DIRECTIVE_EXPANSION_OK') { throw "AST ServerSide directive or Include regression failed (tests/ast-compile-probe/Program.cs).`n$($serverSideSyntax.Output)" }
  $webCompilerServerSide = Invoke-Bounded 'dotnet' @('run','--project','./tests/WebCompilerSmoke/WebCompilerSmoke.csproj','-c','Release') 600000 'Web compiler ServerSide metadata regression'
  if ($webCompilerServerSide.ExitCode -ne 0 -or $webCompilerServerSide.TimedOut -or $webCompilerServerSide.Output -notmatch 'WEB_ROUTE_METADATA_AST=OK' -or $webCompilerServerSide.Output -notmatch 'WEB_SOURCE_TRANSFORMS_AST=OK' -or $webCompilerServerSide.Output -notmatch 'WEB_RECURSION_AST_CYCLE_REJECTED' -or $webCompilerServerSide.Output -notmatch 'WEB_RECURSION_AST_FALSE_POSITIVES_IGNORED' -or $webCompilerServerSide.Output -notmatch 'WEB-COMPILER-SMOKE=OK') { throw "Web compiler ServerSide metadata, AST route projection/transforms or recursion regression failed (tests/WebCompilerSmoke/Program.cs).`n$($webCompilerServerSide.Output)" }
  Write-Host 'END AST ServerSide source directive and web compiler regression'
  Write-Host 'BEGIN Browser-WASM client/server/client Playwright smoke'
  Write-Host 'BEGIN focused server-rendered UI event Playwright regression'
  $serverUiSmoke = Invoke-Bounded 'dotnet' @('run','--project','./tests/WebBrowserWasmServerSideBrowserSmoke/WebBrowserWasmServerSideBrowserSmoke.csproj','-c','Release','--','--server-only') 300000 'Server-rendered UI event Playwright smoke'
  if ($serverUiSmoke.ExitCode -ne 0 -or $serverUiSmoke.TimedOut -or $serverUiSmoke.Output -notmatch 'SERVER_WEB_COMPONENT_EVENT_OK' -or $serverUiSmoke.Output -notmatch 'SERVER_WEB_EVENT_PAYLOADS_OK' -or $serverUiSmoke.Output -notmatch 'SERVER_WEB_BUTTON_NO_SUBMIT_OK' -or $serverUiSmoke.Output -notmatch 'SERVER_WEB_RIGHT_CLICK_CANCEL_OK' -or $serverUiSmoke.Output -notmatch 'SERVER_WEB_LISTVIEW_ROW_EVENTS_OK' -or $serverUiSmoke.Output -notmatch 'SERVER_WEB_SCALAR_CHECKBOX_EVENT_OK' -or $serverUiSmoke.Output -notmatch 'SERVER_WEB_RADIO_EVENT_VALUE_OK' -or $serverUiSmoke.Output -notmatch 'SERVER_WEB_CHECKBOX_GROUP_EVENT_VALUES_OK' -or $serverUiSmoke.Output -notmatch 'SERVER_WEB_CHOICE_STATE_PATCH_OK') { throw "Focused server-rendered web UI event Playwright smoke failed (tests/WebBrowserWasmServerSideBrowserSmoke/Program.cs --server-only).`n$($serverUiSmoke.Output)" }
  Write-Host 'END focused server-rendered UI event Playwright regression'
  Write-Host 'BEGIN focused server-rendered UI invalid-focus Playwright regression'
  $serverUiAccessibilitySmoke = Invoke-Bounded 'dotnet' @('run','--project','./tests/WebBrowserWasmServerSideBrowserSmoke/WebBrowserWasmServerSideBrowserSmoke.csproj','-c','Release','--','--accessibility-only') 300000 'Server-rendered UI invalid-focus Playwright smoke'
  if ($serverUiAccessibilitySmoke.ExitCode -ne 0 -or $serverUiAccessibilitySmoke.TimedOut -or $serverUiAccessibilitySmoke.Output -notmatch 'SERVER_WEB_ACCESSIBILITY_FIRST_INVALID_FOCUS_OK') { throw "Focused server-rendered UI invalid-focus Playwright smoke failed (tests/WebBrowserWasmServerSideBrowserSmoke/Program.cs --accessibility-only).`n$($serverUiAccessibilitySmoke.Output)" }
  Write-Host 'END focused server-rendered UI invalid-focus Playwright regression'
  Write-Host 'BEGIN focused server-rendered UI read-only Playwright regression'
  $serverUiReadOnlySmoke = Invoke-Bounded 'dotnet' @('run','--project','./tests/WebBrowserWasmServerSideBrowserSmoke/WebBrowserWasmServerSideBrowserSmoke.csproj','-c','Release','--','--readonly-only') 300000 'Server-rendered read-only UI Playwright smoke'
  if ($serverUiReadOnlySmoke.ExitCode -ne 0 -or $serverUiReadOnlySmoke.TimedOut -or $serverUiReadOnlySmoke.Output -notmatch 'SERVER_WEB_READONLY_CHOICE_OK') { throw "Focused server-rendered UI read-only Playwright smoke failed (tests/WebBrowserWasmServerSideBrowserSmoke/Program.cs --readonly-only).`n$($serverUiReadOnlySmoke.Output)" }
  Write-Host 'END focused server-rendered UI read-only Playwright regression'
  Write-Host 'BEGIN focused server-rendered UI OnSearch Playwright regression'
  $serverUiSearchSmoke = Invoke-Bounded 'dotnet' @('run','--project','./tests/WebBrowserWasmServerSideBrowserSmoke/WebBrowserWasmServerSideBrowserSmoke.csproj','-c','Release','--','--search-only') 300000 'Server-rendered UI OnSearch Playwright smoke'
  if ($serverUiSearchSmoke.ExitCode -ne 0 -or $serverUiSearchSmoke.TimedOut -or $serverUiSearchSmoke.Output -notmatch 'SERVER_WEB_ON_SEARCH_OPTIONS_OK' -or $serverUiSearchSmoke.Output -notmatch 'SERVER_WEB_ON_SEARCH_ONCHANGE_INDEPENDENT_OK') { throw "Focused server-rendered UI OnSearch Playwright smoke failed (tests/WebBrowserWasmServerSideBrowserSmoke/Program.cs --search-only).`n$($serverUiSearchSmoke.Output)" }
  Write-Host 'END focused server-rendered UI OnSearch Playwright regression'
  Write-Host 'BEGIN focused server-rendered UI grid inheritance Playwright regression'
  $serverUiGridSmoke = Invoke-Bounded 'dotnet' @('run','--project','./tests/WebBrowserWasmServerSideBrowserSmoke/WebBrowserWasmServerSideBrowserSmoke.csproj','-c','Release','--','--grid-only') 300000 'Server-rendered UI grid inheritance Playwright smoke'
  if ($serverUiGridSmoke.ExitCode -ne 0 -or $serverUiGridSmoke.TimedOut -or $serverUiGridSmoke.Output -notmatch 'SERVER_WEB_GRID_INHERITED_STATE_OK' -or $serverUiGridSmoke.Output -notmatch 'SERVER_WEB_GRID_CHILD_EVENT_OK') { throw "Focused server-rendered UI grid inheritance smoke failed.`n$($serverUiGridSmoke.Output)" }
  Write-Host 'END focused server-rendered UI grid inheritance Playwright regression'
  Write-Host 'BEGIN Browser-WASM client UI Playwright smoke'
  $browserWasmSmoke = Invoke-Bounded 'dotnet' @('run','--project','./tests/WebBrowserWasmBrowserSmoke/WebBrowserWasmBrowserSmoke.csproj','-c','Release') 900000 'Browser-WASM client UI Playwright smoke'
  if ($browserWasmSmoke.ExitCode -ne 0 -or $browserWasmSmoke.TimedOut -or $browserWasmSmoke.Output -notmatch 'WASM_BROWSER_AUTOCOMPLETE_ON_SEARCH_OK' -or $browserWasmSmoke.Output -notmatch 'WASM_BROWSER_AUTOCOMPLETE_ON_CHANGE_VERIFIED' -or $browserWasmSmoke.Output -notmatch 'WASM_BROWSER_CALLBACK_PRESERVES_MULTISELECT_OK' -or $browserWasmSmoke.Output -notmatch 'WASM_BROWSER_MULTISELECT_ON_CHANGE_VALUES_OK' -or $browserWasmSmoke.Output -notmatch 'WASM_BROWSER_CAROUSEL_ON_CHANGE_OK' -or $browserWasmSmoke.Output -notmatch 'WASM_BROWSER_ACTIVITY_NORMAL_MOTION_OK' -or $browserWasmSmoke.Output -notmatch 'WASM_BROWSER_ACTIVITY_REDUCED_MOTION_OK' -or $browserWasmSmoke.Output -notmatch 'WASM_BROWSER_TEXT_OK' -or $browserWasmSmoke.Output -notmatch 'WASM_BROWSER_BUTTON_OK') { throw "Browser-WASM client UI Playwright smoke failed (tests/WebBrowserWasmBrowserSmoke/Program.cs).`n$($browserWasmSmoke.Output)" }
  Write-Host 'END Browser-WASM client UI Playwright smoke'
  Write-Host 'BEGIN focused server-rendered UI carousel Playwright regression'
  $serverCarouselSmoke = Invoke-Bounded 'dotnet' @('run','--project','./tests/WebBrowserWasmServerSideBrowserSmoke/WebBrowserWasmServerSideBrowserSmoke.csproj','-c','Release','--','--carousel-only') 300000 'Server-rendered UI carousel Playwright smoke'
  if ($serverCarouselSmoke.ExitCode -ne 0 -or $serverCarouselSmoke.TimedOut -or $serverCarouselSmoke.Output -notmatch 'SERVER_WEB_CAROUSEL_NAVIGATION_OK') { throw "Server-rendered UI carousel Playwright smoke failed (tests/WebBrowserWasmServerSideBrowserSmoke/Program.cs).`n$($serverCarouselSmoke.Output)" }
  Write-Host 'END focused server-rendered UI carousel Playwright regression'
  $uiListViewEventSmoke = Invoke-Bounded 'dotnet' @('run','--project','./tests/WebBrowserWasmServerSideBrowserSmoke/WebBrowserWasmServerSideBrowserSmoke.csproj','-c','Release','--','--events-only') 900000 'Browser-WASM UIListView right-click cancellation Playwright smoke'
  if ($uiListViewEventSmoke.ExitCode -ne 0 -or $uiListViewEventSmoke.TimedOut -or $uiListViewEventSmoke.Output -notmatch 'WASM_LISTVIEW_RIGHT_CLICK_CANCEL_OK') { throw "Browser-WASM UIListView right-click cancellation regression failed (tests/WebBrowserWasmServerSideBrowserSmoke/Program.cs --events-only).`n$($uiListViewEventSmoke.Output)" }
  $wasmButtonResultSmoke = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--browser-wasm-button-result-only','--debug') $compileTimeoutMilliseconds 'Browser-WASM custom button result Playwright smoke'
  if ($wasmButtonResultSmoke.ExitCode -ne 0 -or $wasmButtonResultSmoke.TimedOut -or $wasmButtonResultSmoke.Output -notmatch 'BROWSER_WASM_CUSTOM_BUTTON_RESULT_AND_VALUES_OK' -or $wasmButtonResultSmoke.Output -notmatch 'BROWSER_WASM_EVENT_BUTTON_DOES_NOT_COMPLETE_OK') { throw "Browser-WASM custom button result regression failed (tests/ast-compile-probe/browser-wasm-autocomplete-search.cjs).`n$($wasmButtonResultSmoke.Output)" }
  $wasmServerSideSmoke = Invoke-Bounded 'dotnet' @('run','--project','./tests/WebBrowserWasmServerSideBrowserSmoke/WebBrowserWasmServerSideBrowserSmoke.csproj','-c','Release') 900000 'Browser-WASM ServerSide Playwright smoke'
  if ($wasmServerSideSmoke.ExitCode -ne 0 -or $wasmServerSideSmoke.TimedOut -or $wasmServerSideSmoke.Output -notmatch 'WASM_PLAYWRIGHT_PAGE_OK' -or $wasmServerSideSmoke.Output -notmatch 'WASM_SERVERSIDE_EVENT_OK' -or $wasmServerSideSmoke.Output -notmatch 'WASM_BACKEND_PARTIAL_REFRESH_OK' -or $wasmServerSideSmoke.Output -notmatch 'WASM_LISTVIEW_KEY_FOCUS_EVENTS_OK' -or $wasmServerSideSmoke.Output -notmatch 'WASM_LISTVIEW_POINTER_EVENT_OK' -or $wasmServerSideSmoke.Output -notmatch 'WASM_LISTVIEW_RIGHT_CLICK_CANCEL_OK' -or $wasmServerSideSmoke.Output -notmatch 'WASM_DIRECT_BUTTON_EVENT_OK' -or $wasmServerSideSmoke.Output -notmatch 'WASM_DIRECT_BUTTON_RIGHT_CLICK_CANCEL_OK' -or $wasmServerSideSmoke.Output -notmatch 'WASM_FIELD_EVENT_VALUE_OK' -or $wasmServerSideSmoke.Output -notmatch 'WASM_FIELD_KEY_EVENTS_OK' -or $wasmServerSideSmoke.Output -notmatch 'WASM_CHOICE_GROUP_EVENT_OK' -or $wasmServerSideSmoke.Output -notmatch 'WASM_CHOICE_GROUP_EVENT_VALUES_OK' -or $wasmServerSideSmoke.Output -notmatch 'WASM_GRID_CALLBACK_STATE_OK' -or $wasmServerSideSmoke.Output -notmatch 'SERVER_WEB_COMPONENT_EVENT_OK' -or $wasmServerSideSmoke.Output -notmatch 'SERVER_WEB_SCALAR_CHECKBOX_EVENT_OK' -or $wasmServerSideSmoke.Output -notmatch 'SERVER_WEB_RADIO_EVENT_VALUE_OK' -or $wasmServerSideSmoke.Output -notmatch 'SERVER_WEB_CHECKBOX_GROUP_EVENT_VALUES_OK' -or $wasmServerSideSmoke.Output -notmatch 'SERVER_WEB_EVENT_PAYLOADS_OK' -or $wasmServerSideSmoke.Output -notmatch 'SERVER_WEB_BUTTON_NO_SUBMIT_OK' -or $wasmServerSideSmoke.Output -notmatch 'SERVER_WEB_RIGHT_CLICK_CANCEL_OK' -or $wasmServerSideSmoke.Output -notmatch 'SERVER_WEB_LISTVIEW_ROW_EVENTS_OK') { throw "Browser-WASM and server-rendered web UI event Playwright smoke failed (tests/WebBrowserWasmServerSideBrowserSmoke/Program.cs).`n$($wasmServerSideSmoke.Output)" }
  Write-Host 'END Browser-WASM client/server/client Playwright smoke'
  # Android setup performs real installations when run; in CI verify the
  # future-default AST compiler without executing the installer. The legacy
  # transpiler emits platform-specific nullable/unreachable diagnostics for
  # this intentionally guarded bootstrap script, so it is not the useful
  # compatibility gate here.
  $androidAst = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./Android/setup-android-dev.xps','-o',(Join-Path $fullTestOutputRoot 'android-setup-dev-ast')) $compileTimeoutMilliseconds 'AST compile Android setup'
  if ($androidAst.ExitCode -ne 0) { throw 'AST Android setup compilation failed.' }
  Write-Host 'BEGIN AST Android SDK/JDK-independent backend and property regression'
  $androidCompiler = Invoke-Bounded 'dotnet' @('run','--project','./tests/AndroidCompilerProbe/AndroidCompilerProbe.csproj','-c','Release') $compileTimeoutMilliseconds 'AST Android generated project contract'
  if ($androidCompiler.ExitCode -ne 0 -or $androidCompiler.TimedOut -or $androidCompiler.Output -notmatch 'ANDROID-COMPILER-PROBE=OK') { throw "Android target project contract regression failed (tests/AndroidCompilerProbe/Program.cs).`n$($androidCompiler.Output)" }
  $androidComponentEvents = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--android-component-events-source-only') $compileTimeoutMilliseconds 'Android UI component event wiring and callback state'
  if ($androidComponentEvents.ExitCode -ne 0 -or $androidComponentEvents.TimedOut -or $androidComponentEvents.Output -notmatch 'AST_ANDROID_COMPONENT_EVENTS_SOURCE_OK' -or $androidComponentEvents.Output -notmatch 'AST_ANDROID_STANDALONE_LISTVIEW_KEY_EVENTS_OK' -or $androidComponentEvents.Output -notmatch 'AST_ANDROID_COMPONENT_EVENT_PAYLOAD_CONTRACT_OK' -or $androidComponentEvents.Output -notmatch 'AST_ANDROID_KEYBOARD_MODIFIER_SERIALIZER_OK' -or $androidComponentEvents.Output -notmatch 'AST_ANDROID_BUTTON_EVENT_ROUTES_OK' -or $androidComponentEvents.Output -notmatch 'AST_ANDROID_EDITOR_EVENT_ROUTES_OK' -or $androidComponentEvents.Output -notmatch 'AST_ANDROID_CLICK_COMPLETED_TAP_OK' -or $androidComponentEvents.Output -notmatch 'AST_ANDROID_AUTOCOMPLETE_SEARCH_ROUTE_OK' -or $androidComponentEvents.Output -notmatch 'AST_ANDROID_CHOICE_TEXT_VALUE_OK' -or $androidComponentEvents.Output -notmatch 'AST_ANDROID_GRID_ANCESTOR_STATE_OK' -or $androidComponentEvents.Output -notmatch 'AST_ANDROID_UIFILE_BASE64_PICKER_OK' -or $androidComponentEvents.Output -notmatch 'AST_BROWSER_LISTVIEW_CLICKED_ROW_PAYLOAD_OK' -or $androidComponentEvents.Output -notmatch 'AST_ANDROID_MULTI_CHOICE_CHANGE_CALLBACK_OK' -or $androidComponentEvents.Output -notmatch 'AST_ANDROID_CHANGE_HANDLER_SUPPRESSION_TRUTH_TABLE_OK' -or $androidComponentEvents.Output -notmatch 'carousel change routes selected index') { throw "Android or browser UI component event, choice-value, file-transfer and grid-state source contract failed (src/XPScript.Compiler/AndroidUIHostSource.cs, UIExtensionRuntimeSource.cs).`n$($androidComponentEvents.Output)" }
  if ($isWindowsHost -and (Test-Path "$env:LOCALAPPDATA/Android/Sdk/platforms/android-36.1/android.jar")) {
    $androidUiBuild = Invoke-Bounded 'dotnet' @('build','./src/XPScript.UI.Android/XPScript.UI.Android.csproj','-c','Release','--no-restore','-p:TargetPlatformVersion=36.1','-p:AndroidApiLevel=36.1') 300000 'Android UIForm host compile against installed API 36.1'
    if ($androidUiBuild.ExitCode -ne 0 -or $androidUiBuild.TimedOut -or $androidUiBuild.Output -notmatch 'Build succeeded\.') { throw "Android UIForm host build failed (src/XPScript.UI.Android/AndroidFormHost.cs).`n$($androidUiBuild.Output)" }
    Write-Host 'AST_ANDROID_UIFORM_HOST_BUILD_OK api=36.1'
    $androidManualUi = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./samples/android-uiform-manual-test.xps','-o',(Join-Path $fullTestOutputRoot 'android-uiform-manual-test-android-x64'),'--runtime=false','--platform','android-x64','--debug') 300000 'Android UIForm manual sample APK build against installed API 36.1'
    if ($androidManualUi.ExitCode -ne 0 -or $androidManualUi.TimedOut -or $androidManualUi.Output -notmatch 'AST compilation succeeded:' -or $androidManualUi.Output -notmatch 'android-uiform-manual-test-android-x64.*-Signed\.apk') { throw "Android UIForm manual sample failed to compile for Android (samples/android-uiform-manual-test.xps).`n$($androidManualUi.Output)" }
    Write-Host 'AST_ANDROID_UIFORM_MANUAL_SAMPLE_APK_OK api=36.1'
    $androidFileUi = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/ui-file-set-files.xps','-o',(Join-Path $fullTestOutputRoot 'ui-file-set-files-android-x64'),'--runtime=false','--platform','android-x64','--debug') 300000 'Android UIFile picker and Base64 generated APK build'
    if ($androidFileUi.ExitCode -ne 0 -or $androidFileUi.TimedOut -or $androidFileUi.Output -notmatch 'AST compilation succeeded:' -or $androidFileUi.Output -notmatch 'ui-file-set-files-android-x64.*-Signed\.apk') { throw "Android UIFile generated host failed to compile (src/XPScript.Compiler/AndroidUIHostSource.cs).`n$($androidFileUi.Output)" }
    Write-Host 'AST_ANDROID_UIFILE_APK_OK api=36.1'
  } else {
    Write-Host 'AST_ANDROID_UIFORM_HOST_BUILD_SKIPPED=API36_PLATFORM_NOT_INSTALLED'
  }
  Write-Host 'END AST Android SDK/JDK-independent backend and property regression'
  Write-Host 'BEGIN MAUI Windows FileField empty-value regression'
  $mauiFileEmptyValue = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--maui-filefield-empty-value-runtime-only','--debug') $compileTimeoutMilliseconds 'MAUI FileField empty single and multiple values'
  if ($mauiFileEmptyValue.ExitCode -ne 0 -or $mauiFileEmptyValue.TimedOut -or $mauiFileEmptyValue.Output -notmatch 'AST_MAUI_FILEFIELD_EMPTY_VALUE_RUNTIME_OK') { throw "MAUI FileField empty value regression failed (src/XPScript.Compiler/MauiWindowsProgramSource.cs).`n$($mauiFileEmptyValue.Output)" }
  Write-Host 'END MAUI Windows FileField empty-value regression'
  $mauiFileOutput = Join-Path $mauiFixtureOutput 'FileField'
  $mauiFileCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-filefield-interaction.xps','--platform','maui-windows','-o',$mauiFileOutput,'--debug','--runtime','false') 300000 'MAUI FileField native picker fixture compile'
  if ($mauiFileCompile.ExitCode -ne 0 -or $mauiFileCompile.TimedOut -or $mauiFileCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiFileCompile.Output -notmatch [regex]::Escape((Join-Path $mauiFileOutput 'Generated.exe'))) { throw "MAUI FileField fixture compilation failed (tests/ast-compile-probe/maui-filefield-interaction.xps).`n$($mauiFileCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiFileOutput 'Generated.exe'),'file') @('AST_MAUI_NATIVE_FILEFIELD_BUTTON_VISIBLE_OK','AST_MAUI_NATIVE_FILEFIELD_PICKER_OPEN_OK','AST_MAUI_NATIVE_FILEFIELD_PICKER_CANCEL_OK') 'MAUI native FileField picker open and cancel'
  }
  $mauiCameraOutput = Join-Path $mauiFixtureOutput 'CameraPreview'
  $mauiCameraCompile = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/maui-camerapreview-interaction.xps','--platform','maui-windows','-o',$mauiCameraOutput,'--debug','--runtime','false') 300000 'MAUI CameraPreview native fixture compile'
  if ($mauiCameraCompile.ExitCode -ne 0 -or $mauiCameraCompile.TimedOut -or $mauiCameraCompile.Output -notmatch 'AST compilation succeeded:' -or $mauiCameraCompile.Output -notmatch [regex]::Escape((Join-Path $mauiCameraOutput 'Generated.exe'))) { throw "MAUI CameraPreview fixture compilation failed (tests/ast-compile-probe/maui-camerapreview-interaction.xps).`n$($mauiCameraCompile.Output)" }
  if ($runMauiNativeUi) {
    Invoke-MauiNativeSmoke @('run','--project','./tests/MauiWindowsScrollFocusSmoke/MauiWindowsScrollFocusSmoke.csproj','-c','Release','--no-restore','--',(Join-Path $mauiCameraOutput 'Generated.exe'),'camera') @('AST_MAUI_NATIVE_CAMERAPREVIEW_PICKER_OPEN_OK','AST_MAUI_NATIVE_CAMERAPREVIEW_PICKER_CANCEL_OK') 'MAUI native CameraPreview image picker open and cancel'
  }
  Write-Host 'BEGIN MAUI Windows CameraPreview selected and cleared path regression'
  $mauiCameraPath = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--maui-camera-preview-path-runtime-only','--debug') $compileTimeoutMilliseconds 'MAUI CameraPreview path, visible state, and error clearing'
  if ($mauiCameraPath.ExitCode -ne 0 -or $mauiCameraPath.TimedOut -or $mauiCameraPath.Output -notmatch 'AST_MAUI_CAMERAPREVIEW_PATH_RUNTIME_OK') { throw "MAUI CameraPreview path regression failed (src/XPScript.Compiler/MauiWindowsProgramSource.cs, tests/ast-compile-probe/Program.cs).`n$($mauiCameraPath.Output)" }
  Write-Host 'END MAUI Windows CameraPreview selected and cleared path regression'
  Write-Host 'BEGIN MAUI Windows FileField accept-filter regression'
  $mauiFileAccept = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--maui-file-accept-runtime-only','--debug') $compileTimeoutMilliseconds 'MAUI FileField extension and MIME accept filters'
  if ($mauiFileAccept.ExitCode -ne 0 -or $mauiFileAccept.TimedOut -or $mauiFileAccept.Output -notmatch 'AST_MAUI_FILE_ACCEPT_FILTER_RUNTIME_OK') { throw "MAUI FileField accept-filter regression failed (src/XPScript.Compiler/MauiWindowsProgramSource.cs, tests/ast-compile-probe/Program.cs).`n$($mauiFileAccept.Output)" }
  Write-Host 'END MAUI Windows FileField accept-filter regression'
  Write-Host 'BEGIN MAUI Windows CameraPreview selected and cleared path regression'
  $mauiCameraPath = Invoke-Bounded 'dotnet' @('run','--project','./tests/ast-compile-probe/AstCompileProbe.csproj','-c','Release','--','--maui-camera-preview-path-runtime-only','--debug') $compileTimeoutMilliseconds 'MAUI CameraPreview path, visible state, and error clearing'
  if ($mauiCameraPath.ExitCode -ne 0 -or $mauiCameraPath.TimedOut -or $mauiCameraPath.Output -notmatch 'AST_MAUI_CAMERAPREVIEW_PATH_RUNTIME_OK') { throw "MAUI CameraPreview path regression failed (src/XPScript.Compiler/MauiWindowsProgramSource.cs, tests/ast-compile-probe/Program.cs).`n$($mauiCameraPath.Output)" }
  Write-Host 'END MAUI Windows CameraPreview selected and cleared path regression'
  Write-Host 'BEGIN AST desktop and web state scope isolation'
  $stateScopes = Invoke-Bounded 'dotnet' @('run','--project','./tests/StateScopeObjectProbe/StateScopeObjectProbe.csproj','-c','Release') 300000 'AST state scope isolation'
  if ($stateScopes.ExitCode -ne 0 -or $stateScopes.Output -notmatch 'STATE-SCOPES-OK') {
    throw "AST state scope isolation failed.`n$($stateScopes.Output)"
  }
  Write-Host 'END AST desktop and web state scope isolation'
  # Process execution is a core platform primitive. Keep its smallest regression first.
  $shellExecuteMissing = Run-Xps ./samples/shellexecute-missing.xps shellexecute-missing
  if ($shellExecuteMissing.Output -notmatch 'SHELLEXECUTE-MISSING=OK') { throw 'ShellExecute missing executable regression did not complete.' }
  $shellExecuteArgvSmoke = Run-Xps ./samples/shellexecute-argv-smoke.xps shellexecute-argv-smoke
  if ($shellExecuteArgvSmoke.Output -notmatch 'SHELLEXECUTE-ARGV-SMOKE=OK') { throw 'ShellExecute argv smoke regression did not complete.' }
  $shellExecute = Run-Xps ./samples/shellexecute-basic.xps shellexecute-basic
  if ($shellExecute.Output -notmatch 'SHELLEXECUTE-BASIC=OK') { throw 'ShellExecute basic regression did not complete.' }
  $shellExecuteArgs = Run-Xps ./samples/shellexecute-arguments.xps shellexecute-arguments
  if ($shellExecuteArgs.Output -notmatch 'SHELLEXECUTE-ARGS=OK') { throw 'ShellExecute structured argument regression did not complete.' }
  $shellExecuteTimeout = Run-Xps ./samples/shellexecute-timeout.xps shellexecute-timeout
  if ($shellExecuteTimeout.Output -notmatch 'SHELLEXECUTE-TIMEOUT=OK') { throw 'ShellExecute timeout regression did not complete.' }
  $shellExecutePressure = Run-Xps ./samples/shellexecute-pressure.xps shellexecute-pressure
  if ($shellExecutePressure.Output -notmatch 'SHELLEXECUTE-PRESSURE=OK') { throw 'ShellExecute stdout/stderr pressure regression did not complete.' }
  # Focused first regression: keep the most recently failing corrupt ZIP behavior at the front of the platform suite.
  $archiveFixtureRoot = Join-Path $fullTestOutputRoot 'archive-security-fixtures'
  $r = Invoke-Bounded 'dotnet' @('run','--project','./tests/ArchiveSecurityFixtures/ArchiveSecurityFixtures.csproj','-c','Release','--',$archiveFixtureRoot) $compileTimeoutMilliseconds 'Archive corrupt stream fixture first'; if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  Compile-Xps ./demo/archive/archive-corrupt-stream-regression.xps archive-corrupt-stream-regression
  Expect-XpsFailure archive-corrupt-stream-regression @((Join-Path $archiveFixtureRoot 'corrupt-stream.zip')) 'corrupt compressed stream focused regression'
  Expect-XpsFailure archive-corrupt-stream-regression @((Join-Path $archiveFixtureRoot 'incorrect-size-metadata.zip')) 'incorrect archive size metadata focused regression'
  # Focused extraction-commit rollback regression: a failed commit must restore the destination.
  $rollbackArchive = Join-Path $fullTestOutputRoot 'archive-extraction-rollback.zip'
  $rollbackSource = Join-Path $fullTestOutputRoot 'archive-extraction-rollback-source'
  $rollbackTarget = Join-Path $fullTestOutputRoot 'archive-extraction-rollback-target'
  Remove-Item -Recurse -Force $rollbackSource,$rollbackTarget -ErrorAction SilentlyContinue
  Remove-Item -Force $rollbackArchive -ErrorAction SilentlyContinue
  New-Item -ItemType Directory -Force $rollbackSource,$rollbackTarget | Out-Null
  Set-Content -NoNewline -Path (Join-Path $rollbackSource 'a-new.txt') -Value 'new'
  Set-Content -NoNewline -Path (Join-Path $rollbackSource 'b-existing.txt') -Value 'replacement'
  Set-Content -NoNewline -Path (Join-Path $rollbackSource 'z-blocked.txt') -Value 'blocked'
  Compress-Archive -Path (Join-Path $rollbackSource '*') -DestinationPath $rollbackArchive
  Set-Content -NoNewline -Path (Join-Path $rollbackTarget 'b-existing.txt') -Value 'original'
  New-Item -ItemType Directory -Force (Join-Path $rollbackTarget 'z-blocked.txt') | Out-Null
  Compile-Xps ./demo/archive/archive-extraction-rollback-regression.xps archive-extraction-rollback-regression
  $rollbackFailure = Invoke-CompiledXps 'archive-extraction-rollback-regression' @((Resolve-Path $rollbackArchive).Path,(Resolve-Path $rollbackTarget).Path) 'archive extraction commit rollback'
  if ($rollbackFailure.ExitCode -eq 0 -or [string]::IsNullOrWhiteSpace($rollbackFailure.Output) -or
      $rollbackFailure.Output -match 'not found|ZIP only|SharpCompress') {
    throw 'Archive rollback probe failed before reaching the destination conflict.'
  }
  if (Test-Path (Join-Path $rollbackTarget 'a-new.txt')) { throw 'Failed Archive extraction left a newly committed file behind.' }
  if ((Get-Content -Raw (Join-Path $rollbackTarget 'b-existing.txt')) -ne 'original') { throw 'Failed Archive extraction did not restore an overwritten file.' }
  if (-not (Test-Path (Join-Path $rollbackTarget 'z-blocked.txt') -PathType Container)) { throw 'Failed Archive extraction changed the blocking destination directory.' }
  # Practical large-file Archive regression: round-trip a 16 MiB file and verify it byte-for-byte.
  $largeSource = Join-Path $fullTestOutputRoot 'archive-large-source.bin'
  $largeExtract = Join-Path $fullTestOutputRoot 'archive-large-extract'
  Remove-Item -Recurse -Force $largeExtract -ErrorAction SilentlyContinue
  $largeBytes = New-Object byte[] (16MB)
  for ($i = 0; $i -lt $largeBytes.Length; $i += 4096) { $largeBytes[$i] = [byte](($i / 4096) % 251) }
  [System.IO.File]::WriteAllBytes($largeSource, $largeBytes)
  $largeHashBefore = (Get-FileHash $largeSource -Algorithm SHA256).Hash
  Compile-Xps ./demo/archive/archive-large-file-regression.xps archive-large-file-regression
  $largeRun = Run-Xps ./demo/archive/archive-large-file-regression.xps archive-large-file-regression @($largeSource,$largeExtract)
  if ($largeRun.Output -notmatch 'ARCHIVE_LARGE_FILE=OK') { throw 'Archive large-file regression did not complete.' }
  $largeHashAfter = (Get-FileHash (Join-Path $largeExtract 'large.bin') -Algorithm SHA256).Hash
  if ($largeHashAfter -ne $largeHashBefore) { throw 'Archive large-file round-trip changed file contents.' }
  $r = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMachineInterfaceProbe/CompilerMachineInterfaceProbe.csproj','-c','Release','--','.') $compileTimeoutMilliseconds 'Compiler machine interface probe'; if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  # Keep writable extended in-memory format coverage focused and early when it regresses.
  Compile-Xps ./demo/archive/archive-extended-memory-write.xps archive-extended-memory-write-focused
  $archiveWriteFocused = Run-Xps ./demo/archive/archive-extended-memory-write.xps archive-extended-memory-write-focused
  if ($archiveWriteFocused.Output -notmatch 'ARCHIVE_EXTENDED_MEMORY_WRITE=OK') { throw 'Archive writable format round-trip regression did not complete.' }
  $archiveExtendedMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=archive-extended-memory-write') $compileTimeoutMilliseconds 'AST Archive extended constructor CLI/MCP runtime parity'
  if ($archiveExtendedMcp.ExitCode -ne 0 -or $archiveExtendedMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=archive-extended-memory-write') { throw "Archive extended constructor CLI/MCP runtime regression failed: $($archiveExtendedMcp.Output)" }

  # Keep read-only format coverage mandatory even without platform tools.
  Test-ArchiveReadOnlyBzip2


  # Build the probe against this checkout's compiler so its MCP checks exercise
  # the same implementation that the CLI FullTest just used.
  Write-Host 'FULLTEST_CHECKPOINT=archive-capability-probe-start'
  $r = Invoke-Bounded 'dotnet' @('run','--project','./tests/ArchiveCapabilityProbe/ArchiveCapabilityProbe.csproj','-c','Release','-p:UseSharedCompilation=false') $compileTimeoutMilliseconds 'Archive compiler probes'; if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  Write-Host 'FULLTEST_CHECKPOINT=archive-capability-probe-complete'
  $r = Invoke-Bounded 'dotnet' @('run','--project','./tests/ArchiveSecurityFixtures/ArchiveSecurityFixtures.csproj','-c','Release','--',$archiveFixtureRoot) $compileTimeoutMilliseconds 'Archive security fixtures'; if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  foreach ($sample in @('archive-zip','archive-memory','archive-iterator','archive-edge-cases')) { Run-Xps "./demo/archive/$sample.xps" $sample | Out-Null }
  $archiveCaseSensitivity = Run-Xps './demo/archive/archive-case-sensitivity-regression.xps' archive-case-sensitivity-regression
  if ($archiveCaseSensitivity.Output -notmatch 'ARCHIVE_LITERAL=ARCHIVE\.Path' -or $archiveCaseSensitivity.Output -notmatch 'ARCHIVE_CASE_SENSITIVITY=OK') { throw "Archive case-sensitivity and literal-preservation regression failed: $($archiveCaseSensitivity.Output)" }
  $archiveCaseMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=archive-case-sensitivity-regression') $compileTimeoutMilliseconds 'AST Archive CLI/MCP literal and case parity'
  if ($archiveCaseMcp.ExitCode -ne 0 -or $archiveCaseMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=archive-case-sensitivity-regression') { throw "Archive CLI/MCP literal-preservation regression failed: $($archiveCaseMcp.Output)" }
  $archiveIteratorMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=archive-iterator') $compileTimeoutMilliseconds 'AST Archive iterator alias CLI/MCP parity'
  if ($archiveIteratorMcp.ExitCode -ne 0 -or $archiveIteratorMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=archive-iterator') { throw "Archive iterator alias CLI/MCP regression failed: $($archiveIteratorMcp.Output)" }
  Run-Xps ./demo/archive/archive-security-fixtures.xps archive-security-fixtures @((Join-Path $archiveFixtureRoot 'duplicate-names.zip'),$archiveFixtureRoot) | Out-Null
  $astArchiveOutput = Join-Path $fullTestOutputRoot 'archive-memory-ast'
  $r = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./demo/archive/archive-memory.xps','-o',$astArchiveOutput) $compileTimeoutMilliseconds 'AST Archive memory compile'; if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  $r = Invoke-Bounded 'dotnet' @((Join-Path $astArchiveOutput 'Generated.dll')) $runtimeTimeoutMilliseconds 'AST Archive memory runtime'; if ($r.ExitCode -ne 0 -or $r.Output -notmatch 'Format: ZIP' -or $r.Output -notmatch 'Files: 2' -or $r.Output -notmatch 'hello from memory') { throw 'AST Archive memory regression did not complete.' }
  $astExtendedArchiveOutput = Join-Path $fullTestOutputRoot 'archive-extended-memory-ast'
  $r = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./demo/archive/archive-extended-memory.xps','-o',$astExtendedArchiveOutput) $compileTimeoutMilliseconds 'AST extended Archive memory compile'; if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  $r = Invoke-Bounded 'dotnet' @((Join-Path $astExtendedArchiveOutput 'Generated.dll')) $runtimeTimeoutMilliseconds 'AST extended Archive memory runtime'; if ($r.ExitCode -ne 0 -or $r.Output -notmatch 'ARCHIVE_EXTENDED_MEMORY_OK') { throw 'AST extended Archive memory regression did not complete.' }
  Compile-Xps ./demo/archive/archive-security-reject-zip.xps archive-security-reject-zip
  Expect-XpsFailure archive-security-reject-zip @((Join-Path $archiveFixtureRoot 'traversal.zip'),'10000','2147483647','1000') 'path traversal'
  Expect-XpsFailure archive-security-reject-zip @((Join-Path $archiveFixtureRoot 'absolute-unix.zip'),'10000','2147483647','1000') 'absolute Unix path'
  Expect-XpsFailure archive-security-reject-zip @((Join-Path $archiveFixtureRoot 'absolute-windows.zip'),'10000','2147483647','1000') 'absolute Windows path'
  Expect-XpsFailure archive-security-reject-zip @((Join-Path $archiveFixtureRoot 'unc.zip'),'10000','2147483647','1000') 'UNC path'
  Expect-XpsFailure archive-security-reject-zip @((Join-Path $archiveFixtureRoot 'mixed-separator-traversal.zip'),'10000','2147483647','1000') 'mixed separator traversal'
  Expect-XpsFailure archive-security-reject-zip @((Join-Path $archiveFixtureRoot 'corrupt-stream.zip'),'10000','2147483647','1000','read') 'corrupt compressed stream'
  Expect-XpsFailure archive-security-reject-zip @((Join-Path $archiveFixtureRoot 'incorrect-size-metadata.zip'),'10000','2147483647','1000','read') 'incorrect archive size metadata'
  Expect-XpsFailure archive-security-reject-zip @((Join-Path $archiveFixtureRoot 'malformed.zip'),'10000','2147483647','1000') 'malformed archive'
  Expect-XpsFailure archive-security-reject-zip @((Join-Path $archiveFixtureRoot 'symlink-entry.zip'),'10000','2147483647','1000') 'symbolic link entry'
  Expect-XpsFailure archive-security-reject-zip @((Join-Path $archiveFixtureRoot 'max-entries.zip'),'2','2147483647','1000') 'MaxEntries'
  Expect-XpsFailure archive-security-reject-zip @((Join-Path $archiveFixtureRoot 'max-size.zip'),'10000','100','1000') 'MaxExtractSize'
  Expect-XpsFailure archive-security-reject-zip @((Join-Path $archiveFixtureRoot 'compression-ratio.zip'),'10000','2147483647','10') 'MaxCompressionRatio'
  Compile-Xps ./demo/archive/archive-security-reject-extended.xps archive-security-reject-extended
  Expect-XpsFailure archive-security-reject-extended @((Join-Path $archiveFixtureRoot 'traversal.tar')) 'extended TAR path traversal'
  Expect-XpsFailure archive-security-reject-extended @((Join-Path $archiveFixtureRoot 'absolute.tar')) 'extended TAR absolute path'
  Expect-XpsFailure archive-security-reject-extended @((Join-Path $archiveFixtureRoot 'symlink-entry.tar')) 'extended TAR symbolic link entry'
  if (Test-Path (Join-Path $archiveFixtureRoot 'extraction-symlink-ready.txt')) { Compile-Xps ./demo/archive/archive-security-reject-extract.xps archive-security-reject-extract; Expect-XpsFailure archive-security-reject-extract @((Join-Path $archiveFixtureRoot 'extraction-symlink.zip'),(Join-Path $archiveFixtureRoot 'extract-root')) 'destination symbolic link extraction'; if (Test-Path (Join-Path $archiveFixtureRoot 'outside/escape.txt')) { throw 'Archive extraction escaped through destination symbolic link' } }
  foreach ($sample in @('archive-extended-memory','archive-extended-memory-write','archive-gzip','archive-rebuild','archive-targzip','archive-compressed-tar','archive-format-detection')) { Run-Xps "./demo/archive/$sample.xps" $sample | Out-Null }
  Run-Xps ./samples/application-runtime.xps application-runtime @('fulltest') | Out-Null
  foreach ($sample in @('networktools-native-local-smoke','networktools-phase2-local-smoke')) { Run-Xps "./samples/$sample.xps" $sample | Out-Null }
  $astNetworkOutput = Join-Path $fullTestOutputRoot 'networktools-ast-safe'
  $r = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/networktools-local-safe.xps','-o',$astNetworkOutput) $compileTimeoutMilliseconds 'AST NetworkTools safe compile'; if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  $astNetworkRun = Invoke-Bounded 'dotnet' @((Join-Path $astNetworkOutput 'Generated.dll')) $runtimeTimeoutMilliseconds 'AST NetworkTools safe runtime'
  if ($astNetworkRun.ExitCode -ne 0 -or $astNetworkRun.Output -notmatch 'NETWORKTOOLS_AST_SAFE_OK') { throw 'AST NetworkTools safe regression did not complete.' }
  $astNetworkMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=networktools-local-safe') $compileTimeoutMilliseconds 'AST NetworkTools CLI/MCP runtime parity'
  if ($astNetworkMcp.ExitCode -ne 0 -or $astNetworkMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=networktools-local-safe') { throw "AST NetworkTools CLI/MCP regression failed: $($astNetworkMcp.Output)" }
  $astHttpDbOutput = Join-Path $fullTestOutputRoot 'http-database-ast-safe'
  $r = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/http-database-native-safe.xps','-o',$astHttpDbOutput) $compileTimeoutMilliseconds 'AST HTTP database safe compile'; if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  $astHttpDbRun = Invoke-Bounded 'dotnet' @((Join-Path $astHttpDbOutput 'Generated.dll')) $runtimeTimeoutMilliseconds 'AST HTTP database safe runtime'
  if ($astHttpDbRun.ExitCode -ne 0 -or $astHttpDbRun.Output -notmatch 'HTTP_DATABASE_AST_SAFE_OK') { throw 'AST HTTP database safe regression did not complete.' }
  $astMsSqlAliasOutput = Join-Path $fullTestOutputRoot 'mssql-alias-ast-safe'
  $r = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/mssql-alias-native-safe.xps','-o',$astMsSqlAliasOutput) $compileTimeoutMilliseconds 'AST MSSQL alias safe compile'; if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  $astMsSqlAliasRun = Invoke-Bounded 'dotnet' @((Join-Path $astMsSqlAliasOutput 'Generated.dll')) $runtimeTimeoutMilliseconds 'AST MSSQL alias safe runtime'
  if ($astMsSqlAliasRun.ExitCode -ne 0 -or $astMsSqlAliasRun.Output -notmatch 'MSSQL_ALIAS_AST_SAFE_OK') { throw 'AST MSSQL alias safe regression did not complete.' }
  $astAiToolOutput = Join-Path $fullTestOutputRoot 'ai-tool-ast-safe'
  $r = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/ai-tool-native-safe.xps','-o',$astAiToolOutput) $compileTimeoutMilliseconds 'AST AI tool safe compile'; if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  $astAiToolRun = Invoke-Bounded 'dotnet' @((Join-Path $astAiToolOutput 'Generated.dll')) $runtimeTimeoutMilliseconds 'AST AI tool safe runtime'
  if ($astAiToolRun.ExitCode -ne 0 -or $astAiToolRun.Output -notmatch 'AI_TOOL_AST_SAFE_OK') { throw 'AST AI tool safe regression did not complete.' }
  $astValidationOutput = Join-Path $fullTestOutputRoot 'json-validation-result-ast-safe'
  $r = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/json-validation-result-native-safe.xps','-o',$astValidationOutput) $compileTimeoutMilliseconds 'AST JSON validation result safe compile'; if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  $astValidationRun = Invoke-Bounded 'dotnet' @((Join-Path $astValidationOutput 'Generated.dll')) $runtimeTimeoutMilliseconds 'AST JSON validation result safe runtime'
  if ($astValidationRun.ExitCode -ne 0 -or $astValidationRun.Output -notmatch 'JSON_VALIDATION_RESULT_AST_SAFE_OK') { throw 'AST JSON validation result safe regression did not complete.' }
  $astShellOutput = Join-Path $fullTestOutputRoot 'shell-result-ast-safe'
  $r = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/shell-result-native-safe.xps','-o',$astShellOutput) $compileTimeoutMilliseconds 'AST shell result safe compile'; if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  $astShellRun = Invoke-Bounded 'dotnet' @((Join-Path $astShellOutput 'Generated.dll')) $runtimeTimeoutMilliseconds 'AST shell result safe runtime'
  if ($astShellRun.ExitCode -ne 0 -or $astShellRun.Output -notmatch 'SHELL_RESULT_AST_SAFE_OK') { throw 'AST shell result safe regression did not complete.' }
  $astPathOutput = Join-Path $fullTestOutputRoot 'path-value-ast-safe'
  $r = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/path-value-native-safe.xps','-o',$astPathOutput) $compileTimeoutMilliseconds 'AST path value safe compile'; if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  $astPathRun = Invoke-Bounded 'dotnet' @((Join-Path $astPathOutput 'Generated.dll')) $runtimeTimeoutMilliseconds 'AST path value safe runtime'
  if ($astPathRun.ExitCode -ne 0 -or $astPathRun.Output -notmatch 'PATH_VALUE_AST_SAFE_OK') { throw 'AST path value safe regression did not complete.' }
  $astFileInfoOutput = Join-Path $fullTestOutputRoot 'file-info-ast-safe'
  $r = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./tests/ast-compile-probe/file-info-native-safe.xps','-o',$astFileInfoOutput) $compileTimeoutMilliseconds 'AST file info safe compile'; if ($r.ExitCode -ne 0) { exit $r.ExitCode }
  $astFileInfoRun = Invoke-Bounded 'dotnet' @((Join-Path $astFileInfoOutput 'Generated.dll')) $runtimeTimeoutMilliseconds 'AST file info safe runtime'
  if ($astFileInfoRun.ExitCode -ne 0 -or $astFileInfoRun.Output -notmatch 'FILE_INFO_AST_SAFE_OK') { throw 'AST file info safe regression did not complete.' }
  Run-Xps ./samples/systeminventory-local-smoke.xps systeminventory-local-smoke | Out-Null
  $systemInventoryMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=systeminventory-local-smoke') $compileTimeoutMilliseconds 'AST SystemInventory CLI/MCP runtime parity'
  if ($systemInventoryMcp.ExitCode -ne 0 -or $systemInventoryMcp.Output -notmatch 'MCP_FOCUSED_RUNTIME_OK fixture=systeminventory-local-smoke') { throw "AST SystemInventory CLI/MCP regression failed: $($systemInventoryMcp.Output)" }
  $uiDialogOutput = Join-Path $fullTestOutputRoot 'ui-dialog-functions-ast'
  $uiDialogCli = Invoke-Bounded 'dotnet' @($compilerDll,'ast-compile','./samples/ui-dialog-functions.xps','-o',$uiDialogOutput,'--runtime=false','--debug') $compileTimeoutMilliseconds 'AST desktop dialog CLI compile'
  if ($uiDialogCli.ExitCode -ne 0) { throw "AST desktop dialog CLI compile failed: $($uiDialogCli.Output)" }
  $uiDialogMcp = Invoke-Bounded 'dotnet' @('run','--project','./tests/CompilerMcpProtocolProbe/CompilerMcpProtocolProbe.csproj','-c','Release','--','.', '--fixture-only=ui-dialog-functions') $compileTimeoutMilliseconds 'AST desktop dialog CLI/MCP compile parity'
  if ($uiDialogMcp.ExitCode -ne 0 -or $uiDialogMcp.Output -notmatch 'MCP_FOCUSED_COMPILE_OK fixture=ui-dialog-functions') { throw "AST desktop dialog CLI/MCP compile regression failed: $($uiDialogMcp.Output)" }
  Write-Host 'PLATFORM_FULLTEST: passed'
}

if ($Suite -eq 'language-runtime') { Write-Host 'LANGUAGE_RUNTIME_FULLTEST: passed' }
if ($Suite -eq 'all') { Write-Host 'ALL_FULLTESTS: passed' } else { Write-Host "FULLTEST_SUITE_PASSED=$Suite" }
