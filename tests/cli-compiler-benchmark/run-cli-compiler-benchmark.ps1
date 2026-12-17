[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$LegacyCompilerPath,
    [int]$Iterations = 5,
    [string]$OutputRoot = 'out/cli-compiler-benchmark',
    [string[]]$OnlyCase
)

$ErrorActionPreference = 'Stop'
if ($Iterations -lt 5) { throw 'The benchmark requires at least five iterations.' }
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
Set-Location $root
$astCompiler = Join-Path $root 'src/XPScript.Compiler/bin/Release/net10.0/xpscriptc.dll'
$legacyCompiler = [IO.Path]::GetFullPath($LegacyCompilerPath)
if (-not (Test-Path -LiteralPath $astCompiler)) { throw "AST compiler DLL not found: $astCompiler" }
if (-not (Test-Path -LiteralPath $legacyCompiler)) { throw "Pinned legacy compiler DLL not found: $legacyCompiler" }
$syntheticSource = Join-Path $PSScriptRoot 'string-number-array-500.xps'
$benchmarkCases = @(
    @{ Name = 'date-comparisons'; Source = (Join-Path $root 'tests/ast-compat/date-date-comparison.xps'); Marker = 'DATE_EQ_OK' },
    @{ Name = 'array-sort'; Source = (Join-Path $root 'samples/array-sort-regression.xps'); Marker = 'ARRAY_SORT_OK' },
    @{ Name = 'json-api'; Source = (Join-Path $root 'tests/ast-compile-probe/json-api-parity.xps'); Marker = 'Invalid JSON input.' },
    @{ Name = 'synthetic-500-line'; Source = $syntheticSource; Marker = 'CLI_BENCHMARK_OK' }
)
$benchmarkSources = [ordered]@{}
$benchmarkSources['synthetic-500-line'] = $syntheticSource
$benchmarkSources['date-comparisons'] = Join-Path $root 'tests/ast-compat/date-date-comparison.xps'
$benchmarkSources['array-sort'] = Join-Path $root 'samples/array-sort-regression.xps'
$benchmarkSources['json-api'] = Join-Path $root 'tests/ast-compile-probe/json-api-parity.xps'
if ($OnlyCase) {
    $validCases = @($benchmarkCases | ForEach-Object Name)
    $unknownCases = @($OnlyCase | Where-Object { $_ -notin $validCases })
    if ($unknownCases.Count) { throw "Unknown benchmark case(s): $($unknownCases -join ', '). Valid cases: $($validCases -join ', ')" }
    $benchmarkCases = @($benchmarkCases | Where-Object { $_.Name -in $OnlyCase })
}
$resultRoot = [IO.Path]::GetFullPath($OutputRoot)
$null = New-Item -ItemType Directory -Force -Path $resultRoot
$env:XPSCRIPT_TEMP_ROOT = Join-Path $resultRoot 'temp'
$null = New-Item -ItemType Directory -Force -Path $env:XPSCRIPT_TEMP_ROOT

$lines = [System.Collections.Generic.List[string]]::new()
$lines.Add('Function AddNumber(ByVal value As Long) As Long')
$lines.Add('    AddNumber = value + 7')
$lines.Add('End Function')
$lines.Add('Function AddText(ByVal value As String) As String')
$lines.Add('    AddText = value & "-x"')
$lines.Add('End Function')
$lines.Add('Function ReadArray(ByRef values() As Long, ByVal index As Long) As Long')
$lines.Add('    ReadArray = values(index)')
$lines.Add('End Function')
$lines.Add('Sub Main()')
$lines.Add('    Dim number As Long')
$lines.Add('    number = 0')
$lines.Add('    Dim text As String')
$lines.Add('    text = "start"')
$lines.Add('    Dim values(2) As Long')
for ($i = 0; $i -lt 160; $i++) {
    $lines.Add('    number = AddNumber(number)')
    $lines.Add('    text = AddText(text)')
    $lines.Add('    values(0) = number')
}
$lines.Add('    If number <= 0 Then Error 5, "number function failed"')
$lines.Add('    If text = "" Then Error 5, "string function failed"')
$lines.Add('    If ReadArray(values, 0) <> number Then Error 5, "array function failed"')
$lines.Add('    Print "CLI_BENCHMARK_OK"')
$lines.Add('End Sub')
while ($lines.Count -lt 500) { $lines.Add("' filler line $($lines.Count + 1)") }
if ($lines.Count -ne 500) { throw "Benchmark source has $($lines.Count) lines, expected 500." }
$syntheticDirectory = Join-Path $resultRoot 'sources'
$null = New-Item -ItemType Directory -Force -Path $syntheticDirectory
$syntheticRunSource = Join-Path $syntheticDirectory 'string-number-array-500.xps'
Set-Content -LiteralPath $syntheticRunSource -Value $lines -Encoding utf8
$benchmarkSources['synthetic-500-line'] = $syntheticRunSource
Write-Output "CLI_BENCHMARK_SOURCE_LINES=$($lines.Count)"

function Invoke-Compiler([string]$caseName, [string]$compilerName, [string]$sourcePath, [string]$marker, [string]$compilerPath, [string]$command, [int]$iteration) {
    $output = Join-Path $resultRoot "$caseName/$compilerName/run-$iteration"
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output -Recurse -Force }
    Write-Host "CLI_BENCHMARK_BEGIN case=$caseName compiler=$compilerName iteration=$iteration source=$sourcePath"
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $start = [System.Diagnostics.ProcessStartInfo]::new()
    $start.FileName = 'dotnet'
    $start.WorkingDirectory = $root
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in @($compilerPath, $command, $sourcePath)) { [void]$start.ArgumentList.Add($argument) }
    if ($command -eq 'compile') {
        foreach ($argument in @('--output', $output, '--runtime=false', '--single-file=false', '--security=off')) { [void]$start.ArgumentList.Add($argument) }
    } else {
        foreach ($argument in @('-o', $output, '--runtime=false')) { [void]$start.ArgumentList.Add($argument) }
    }
    $compileProcess = [System.Diagnostics.Process]::new()
    $compileProcess.StartInfo = $start
    [void]$compileProcess.Start()
    $stdoutTask = $compileProcess.StandardOutput.ReadToEndAsync()
    $stderrTask = $compileProcess.StandardError.ReadToEndAsync()
    if (-not $compileProcess.WaitForExit(300000)) {
        $compileProcess.Kill($true)
        [void]$compileProcess.WaitForExit(5000)
        $stdoutReady = $stdoutTask.Wait(5000)
        $stderrReady = $stderrTask.Wait(5000)
        $partialOutput = if ($stdoutReady) { $stdoutTask.Result } else { '<stdout still open>' }
        $partialError = if ($stderrReady) { $stderrTask.Result } else { '<stderr still open>' }
        throw "CLI benchmark compiler timed out after 300000 ms: case=$caseName compiler=$compilerName iteration=$iteration source=$sourcePath`nstdout:`n$partialOutput`nstderr:`n$partialError"
    }
    if (-not [System.Threading.Tasks.Task]::WaitAll(@($stdoutTask, $stderrTask), 5000)) {
        try { $compileProcess.Kill($true) } catch { }
        throw "CLI benchmark compiler descendants kept output handles open: case=$caseName compiler=$compilerName iteration=$iteration source=$sourcePath"
    }
    $text = $stdoutTask.Result + $stderrTask.Result
    $compileExitCode = $compileProcess.ExitCode
    $timer.Stop()
    if ($compileExitCode -ne 0) { throw "$caseName $compilerName benchmark iteration $iteration failed for $sourcePath (exit $compileExitCode).`n$text" }
    $outputItem = Get-Item -LiteralPath $output -ErrorAction SilentlyContinue
    $artifact = if ($outputItem -and -not $outputItem.PSIsContainer) {
        $outputItem
    } else {
        $generatedDll = Get-ChildItem -LiteralPath $output -Recurse -File -Filter 'Generated.dll' | Select-Object -First 1
        if ($generatedDll) { $generatedDll } else {
            Get-ChildItem -LiteralPath $output -Recurse -File -Filter '*.exe' | Select-Object -First 1
        }
    }
    if (-not $artifact) { throw "$caseName $compilerName benchmark iteration $iteration produced no executable artifact." }
    $runOutput = if ($artifact.Extension -eq '.dll') {
        $start = [System.Diagnostics.ProcessStartInfo]::new()
        $start.FileName = 'dotnet'
        $start.WorkingDirectory = Split-Path -Parent $artifact.FullName
        $start.UseShellExecute = $false
        $start.RedirectStandardOutput = $true
        $start.RedirectStandardError = $true
        [void]$start.ArgumentList.Add($artifact.FullName)
        $process = [System.Diagnostics.Process]::new()
        $process.StartInfo = $start
        [void]$process.Start()
        $stdoutTask = $process.StandardOutput.ReadToEndAsync()
        $stderrTask = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit(60000)) {
            $process.Kill($true)
            [void]$process.WaitForExit(5000)
            $stdoutReady = $stdoutTask.Wait(5000)
            $stderrReady = $stderrTask.Wait(5000)
            $partialOutput = if ($stdoutReady) { $stdoutTask.Result } else { '<stdout still open>' }
            $partialError = if ($stderrReady) { $stderrTask.Result } else { '<stderr still open>' }
            throw "$caseName $compilerName benchmark artifact timed out after 60000 ms (source $sourcePath).`nstdout:`n$partialOutput`nstderr:`n$partialError"
        }
        if (-not [System.Threading.Tasks.Task]::WaitAll(@($stdoutTask, $stderrTask), 5000)) { throw "$caseName $compilerName benchmark artifact left output handles open (source $sourcePath)." }
        [pscustomobject]@{ Output = $stdoutTask.Result + $stderrTask.Result; ExitCode = $process.ExitCode }
    } else {
        $stdoutPath = Join-Path $resultRoot "$caseName-$compilerName-run-$iteration.stdout.txt"
        $stderrPath = Join-Path $resultRoot "$caseName-$compilerName-run-$iteration.stderr.txt"
        $start = [System.Diagnostics.ProcessStartInfo]::new()
        $start.FileName = $artifact.FullName
        $start.WorkingDirectory = Split-Path -Parent $artifact.FullName
        $start.UseShellExecute = $false
        $start.RedirectStandardOutput = $true
        $start.RedirectStandardError = $true
        $process = [System.Diagnostics.Process]::new()
        $process.StartInfo = $start
        [void]$process.Start()
        $stdoutTask = $process.StandardOutput.ReadToEndAsync()
        $stderrTask = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit(60000)) {
            $process.Kill($true)
            [void]$process.WaitForExit(5000)
            throw "$caseName $compilerName benchmark iteration $iteration runtime check timed out after 60000 ms."
        }
        if (-not [System.Threading.Tasks.Task]::WaitAll(@($stdoutTask, $stderrTask), 5000)) { throw "$caseName $compilerName benchmark iteration $iteration left output handles open." }
        [pscustomobject]@{ Output = $stdoutTask.Result + $stderrTask.Result; ExitCode = $process.ExitCode }
    }
    if ($runOutput.ExitCode -ne 0 -or $runOutput.Output -notmatch [regex]::Escape($marker)) {
        throw "$caseName $compilerName benchmark iteration $iteration runtime check failed for $sourcePath; expected marker '$marker'.`n$($runOutput.Output)"
    }
    $measurement = [pscustomobject]@{
        Case = $caseName
        Compiler = $compilerName
        Iteration = $iteration
        Milliseconds = ([Math]::Round($timer.Elapsed.TotalMilliseconds, 3)).ToString('F3', [Globalization.CultureInfo]::InvariantCulture)
        ArtifactBytes = $artifact.Length
    }
    Write-Host "CLI_BENCHMARK_END case=$caseName compiler=$compilerName iteration=$iteration elapsed_ms=$($measurement.Milliseconds) artifact_bytes=$($measurement.ArtifactBytes)"
    return $measurement
}

$measurements = @()
for ($iteration = 1; $iteration -le $Iterations; $iteration++) {
    foreach ($benchmarkCase in $benchmarkCases) {
        $caseName = [string]$benchmarkCase.Name
        $sourcePath = [string]$benchmarkSources[$caseName]
        $marker = [string]$benchmarkCase.Marker
        $measurements += Invoke-Compiler $caseName 'ast' $sourcePath $marker $astCompiler 'ast-compile' $iteration
        $measurements += Invoke-Compiler $caseName 'legacy' $sourcePath $marker $legacyCompiler 'compile' $iteration
    }
}

foreach ($caseName in ($benchmarkCases | ForEach-Object Name)) {
  foreach ($name in @('ast', 'legacy')) {
    $rows = @($measurements | Where-Object { $_.Case -eq $caseName -and $_.Compiler -eq $name })
    $values = @($rows | ForEach-Object { [double]::Parse($_.Milliseconds, [Globalization.CultureInfo]::InvariantCulture) })
    $sorted = @($values | Sort-Object)
    $median = $sorted[[int][Math]::Floor($sorted.Count / 2)]
    $min = $sorted[0]
    $max = $sorted[-1]
    $runs = ($sorted | ForEach-Object { $_.ToString('F3', [Globalization.CultureInfo]::InvariantCulture) }) -join ','
    $medianText = $median.ToString('F3', [Globalization.CultureInfo]::InvariantCulture)
    $minText = $min.ToString('F3', [Globalization.CultureInfo]::InvariantCulture)
    $maxText = $max.ToString('F3', [Globalization.CultureInfo]::InvariantCulture)
    Write-Output "CLI_BENCHMARK case=$caseName compiler=$name iterations=$($rows.Count) runs_ms=$runs median_ms=$medianText min_ms=$minText max_ms=$maxText"
  }
}

$measurements | Export-Csv -Encoding utf8 -LiteralPath (Join-Path $resultRoot 'cli-compiler-benchmark.csv')
