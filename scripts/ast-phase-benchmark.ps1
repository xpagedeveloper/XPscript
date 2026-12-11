[CmdletBinding()]
param(
    [int]$Iterations = 5,
    [string]$Sources = 'samples/hello.xps;samples/reference-runtime-batch5.xps;tests/cli-compiler-benchmark/string-number-array-500.xps',
    [string]$OutputRoot = "out/ast-phase-benchmark"
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Set-Location $repo
$env:XPSCRIPT_TEMP_ROOT = (Join-Path $repo 'out/ast-phase-temp')
New-Item -ItemType Directory -Force -Path $env:XPSCRIPT_TEMP_ROOT | Out-Null
$results = @()

foreach ($source in ($Sources -split ';' | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })) {
    $sourcePath = (Resolve-Path $source).Path
    $rows = @()
    $sourceKey = [IO.Path]::GetFileNameWithoutExtension($sourcePath)

    for ($i = 1; $i -le $Iterations; $i++) {
        $output = Join-Path $OutputRoot (Join-Path $sourceKey ("run-{0}" -f $i))
        if (Test-Path $output) { Remove-Item -LiteralPath $output -Recurse -Force }
        $env:XPSCRIPT_AST_PHASE_TIMINGS = '1'
        $text = & dotnet run --project src/XPScript.Compiler/XPScript.Compiler.csproj -c Release --no-build -- ast-compile $sourcePath -o $output --runtime=true 2>&1 | Out-String
        if ($LASTEXITCODE -ne 0) { throw "AST benchmark source '$source' iteration $i failed.`n$text" }
        $line = $text -split "`r?`n" | Where-Object { $_ -like 'AST_PHASE_TIMINGS=*' } | Select-Object -Last 1
        if (-not $line) { throw "AST benchmark source '$source' iteration $i produced no AST_PHASE_TIMINGS marker.`n$text" }
        $rows += ($line.Substring('AST_PHASE_TIMINGS='.Length) | ConvertFrom-Json)
    }

    $results += [pscustomobject]@{ Source = $source; Rows = $rows }
}

Remove-Item Env:XPSCRIPT_AST_PHASE_TIMINGS -ErrorAction SilentlyContinue
$phaseRows = foreach ($result in $results) {
    foreach ($row in $result.Rows) {
        $cacheMilliseconds = if ($null -eq $row.persistent_cache) { 0.0 } else { [double]$row.persistent_cache }
        [pscustomobject]@{
            Source = $result.Source
            preprocessing = ([double]$row.preprocessing).ToString('F3', [Globalization.CultureInfo]::InvariantCulture)
            persistent_cache = $cacheMilliseconds.ToString('F3', [Globalization.CultureInfo]::InvariantCulture)
            lexing_parsing = ([double]$row.lexing_parsing).ToString('F3', [Globalization.CultureInfo]::InvariantCulture)
            binding = ([double]$row.binding).ToString('F3', [Globalization.CultureInfo]::InvariantCulture)
            emission = ([double]$row.emission).ToString('F3', [Globalization.CultureInfo]::InvariantCulture)
            roslyn_build = ([double]$row.roslyn_build).ToString('F3', [Globalization.CultureInfo]::InvariantCulture)
            total_ms = ([double]$row.total_ms).ToString('F3', [Globalization.CultureInfo]::InvariantCulture)
        }
    }
}
$csvPath = Join-Path $OutputRoot 'ast-phase-benchmark.csv'
$csvParent = Split-Path -Parent $csvPath
$null = New-Item -ItemType Directory -Force -Path $csvParent
$phaseRows | Export-Csv -Encoding utf8 -LiteralPath $csvPath
$invariant = [Globalization.CultureInfo]::InvariantCulture
$properties = @('preprocessing','persistent_cache','lexing_parsing','binding','emission','roslyn_build','total_ms')
foreach ($result in $results) {
    Write-Output ("AST_PHASE_BENCHMARK iterations={0} source={1}" -f $Iterations, (Split-Path $result.Source -Leaf))
    foreach ($property in $properties) {
        $values = @($result.Rows | ForEach-Object { [double]($_.$property) } | Sort-Object)
        if ($values.Count -eq 0) { continue }
        $median = $values[[int][Math]::Floor(($values.Count - 1) / 2)]
        Write-Output ("AST_PHASE_BENCHMARK phase={0} median_ms={1} min_ms={2} max_ms={3}" -f $property, $median.ToString('F3', $invariant), $values[0].ToString('F3', $invariant), $values[-1].ToString('F3', $invariant))
    }
}
