[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$LegacyCompilerPath,
    [int]$Iterations = 5,
    [string]$OutputRoot = 'out/cli-compiler-benchmark'
)

$ErrorActionPreference = 'Stop'
if ($Iterations -lt 5) { throw 'The benchmark requires at least five iterations.' }
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
Set-Location $root
$astCompiler = Join-Path $root 'src/XPScript.Compiler/bin/Release/net10.0/xpscriptc.dll'
$legacyCompiler = [IO.Path]::GetFullPath($LegacyCompilerPath)
if (-not (Test-Path -LiteralPath $astCompiler)) { throw "AST compiler DLL not found: $astCompiler" }
if (-not (Test-Path -LiteralPath $legacyCompiler)) { throw "Pinned legacy compiler DLL not found: $legacyCompiler" }
$source = Join-Path $PSScriptRoot 'string-number-array-500.xps'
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
Set-Content -LiteralPath $source -Value $lines -Encoding utf8
Write-Output "CLI_BENCHMARK_SOURCE_LINES=$($lines.Count)"

function Invoke-Compiler([string]$name, [string]$compilerPath, [string]$command, [int]$iteration) {
    $output = Join-Path $resultRoot "$name/run-$iteration"
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output -Recurse -Force }
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $text = & dotnet $compilerPath $command $source --output $output --runtime=false --single-file=false --rid win-x64 --security=off 2>&1 | Out-String
    $timer.Stop()
    if ($LASTEXITCODE -ne 0) { throw "$name benchmark iteration $iteration failed.`n$text" }
    $outputItem = Get-Item -LiteralPath $output -ErrorAction SilentlyContinue
    $artifact = if ($outputItem -and -not $outputItem.PSIsContainer) {
        $outputItem
    } else {
        $generatedDll = Get-ChildItem -LiteralPath $output -Recurse -File -Filter 'Generated.dll' | Select-Object -First 1
        if ($generatedDll) { $generatedDll } else {
            Get-ChildItem -LiteralPath $output -Recurse -File -Filter '*.exe' | Select-Object -First 1
        }
    }
    if (-not $artifact) { throw "$name benchmark iteration $iteration produced no executable artifact." }
    $runOutput = if ($artifact.Extension -eq '.dll') {
        & dotnet $artifact.FullName 2>&1 | Out-String
    } else {
        $stdoutPath = Join-Path $resultRoot "$name-run-$iteration.stdout.txt"
        $stderrPath = Join-Path $resultRoot "$name-run-$iteration.stderr.txt"
        $process = Start-Process -FilePath $artifact.FullName -WorkingDirectory (Split-Path -Parent $artifact.FullName) -RedirectStandardOutput $stdoutPath -RedirectStandardError $stderrPath -PassThru
        if (-not $process.WaitForExit(60000)) {
            $process.Kill()
            throw "$name benchmark iteration $iteration runtime check timed out after 60000 ms."
        }
        Get-Content -LiteralPath $stdoutPath, $stderrPath -Raw -ErrorAction SilentlyContinue
    }
    if ($LASTEXITCODE -ne 0 -or $runOutput -notmatch 'CLI_BENCHMARK_OK') {
        throw "$name benchmark iteration $iteration runtime check failed.`n$runOutput"
    }
    [pscustomobject]@{ Compiler = $name; Iteration = $iteration; Milliseconds = [Math]::Round($timer.Elapsed.TotalMilliseconds, 3); ArtifactBytes = $artifact.Length }
}

$measurements = @()
for ($iteration = 1; $iteration -le $Iterations; $iteration++) {
    $measurements += Invoke-Compiler 'ast' $astCompiler 'ast-compile' $iteration
    $measurements += Invoke-Compiler 'legacy' $legacyCompiler 'compile' $iteration
}

foreach ($name in @('ast', 'legacy')) {
    $rows = @($measurements | Where-Object Compiler -eq $name)
    $sorted = @($rows.Milliseconds | Sort-Object)
    $median = $sorted[[int][Math]::Floor($sorted.Count / 2)]
    $min = $sorted[0]
    $max = $sorted[-1]
    $runs = ($rows | ForEach-Object { $_.Milliseconds.ToString('F3', [Globalization.CultureInfo]::InvariantCulture) }) -join ','
    $medianText = $median.ToString('F3', [Globalization.CultureInfo]::InvariantCulture)
    $minText = $min.ToString('F3', [Globalization.CultureInfo]::InvariantCulture)
    $maxText = $max.ToString('F3', [Globalization.CultureInfo]::InvariantCulture)
    Write-Output "CLI_BENCHMARK compiler=$name iterations=$($rows.Count) runs_ms=$runs median_ms=$medianText min_ms=$minText max_ms=$maxText"
}

$measurements | Export-Csv -Encoding utf8 -LiteralPath (Join-Path $resultRoot 'cli-compiler-benchmark.csv')
