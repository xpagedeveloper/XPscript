[CmdletBinding()]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [string]$Command,

    [Parameter(Position = 1)]
    [string[]]$Arguments = @(),

    [ValidateRange(1, 86400)]
    [int]$TimeoutSeconds = 1800,

    [ValidateNotNullOrEmpty()]
    [string]$SessionName = 'native-test',

    [string]$WorkingDirectory = $PSScriptRoot
)

$ErrorActionPreference = 'Stop'

function Assert-NoReparsePoint {
    param([Parameter(Mandatory = $true)][string]$Path)

    if (Test-Path -LiteralPath $Path) {
        $item = Get-Item -LiteralPath $Path -Force
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Refusing to use reparse point: $Path"
        }
    }
}

function Assert-RepositoryPath {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)][string]$Root
    )

    if (-not $Path.StartsWith($Root + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -and
        -not $Path.Equals($Root, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Path must stay within the repository: $Path"
    }

    $current = $Root
    $relative = $Path.Substring($Root.Length).TrimStart([IO.Path]::DirectorySeparatorChar)
    foreach ($segment in $relative.Split([IO.Path]::DirectorySeparatorChar, [StringSplitOptions]::RemoveEmptyEntries)) {
        $current = Join-Path $current $segment
        Assert-NoReparsePoint -Path $current
    }
}

$repositoryRoot = [IO.Path]::GetFullPath($PSScriptRoot)
$sessionParent = [IO.Path]::GetFullPath((Join-Path $repositoryRoot 'temptest/sessions'))
$workingPath = [IO.Path]::GetFullPath($WorkingDirectory)
$safeSessionName = [regex]::Replace($SessionName, '[^A-Za-z0-9._-]', '-')
$sessionLeaf = '{0}-{1}-{2}' -f $safeSessionName, (Get-Date -Format 'yyyyMMdd-HHmmss'), ([Guid]::NewGuid().ToString('N').Substring(0, 8))
$sessionRoot = [IO.Path]::GetFullPath((Join-Path $sessionParent $sessionLeaf))

if (-not $sessionRoot.StartsWith($sessionParent + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Session path escaped the repository session directory: $sessionRoot"
}
if (-not (Test-Path -LiteralPath $workingPath -PathType Container)) {
    throw "Working directory does not exist: $workingPath"
}

Assert-NoReparsePoint -Path $repositoryRoot
Assert-NoReparsePoint -Path (Join-Path $repositoryRoot 'temptest')
Assert-NoReparsePoint -Path $sessionParent
Assert-RepositoryPath -Path $workingPath -Root $repositoryRoot
New-Item -ItemType Directory -Force -Path $sessionRoot | Out-Null

$stdoutPath = Join-Path $sessionRoot 'stdout.log'
$stderrPath = Join-Path $sessionRoot 'stderr.log'
$startInfo = [Diagnostics.ProcessStartInfo]::new()
$startInfo.FileName = $Command
$startInfo.WorkingDirectory = $workingPath
$startInfo.UseShellExecute = $false
$startInfo.RedirectStandardOutput = $true
$startInfo.RedirectStandardError = $true
$startInfo.Environment['XPSCRIPT_TEMP_ROOT'] = $sessionRoot
$startInfo.Environment['XPSCRIPT_TEST_OUTPUT_ROOT'] = Join-Path $sessionRoot 'output'
$startInfo.Environment['TEMP'] = $sessionRoot
$startInfo.Environment['TMP'] = $sessionRoot
$startInfo.Environment['MSBUILDDISABLENODEREUSE'] = '1'

foreach ($argument in $Arguments) {
    $startInfo.ArgumentList.Add($argument.Replace('{SessionRoot}', $sessionRoot))
}

$process = [Diagnostics.Process]::new()
$process.StartInfo = $startInfo
$stopwatch = [Diagnostics.Stopwatch]::StartNew()
$timedOut = $false

try {
    if (-not $process.Start()) {
        throw "Could not start command: $Command"
    }

    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $stderrTask = $process.StandardError.ReadToEndAsync()
    while (-not $process.WaitForExit(1000)) {
        if ($stopwatch.Elapsed.TotalSeconds -ge $TimeoutSeconds) {
            $timedOut = $true
            try { $process.Kill($true) } catch { }
            [void]$process.WaitForExit(10000)
            break
        }
        if ([math]::Floor($stopwatch.Elapsed.TotalSeconds) % 30 -eq 0) {
            Write-Host ('CODEX_TEST_WAIT={0}s COMMAND={1}' -f [int]$stopwatch.Elapsed.TotalSeconds, $Command)
        }
    }

    if (-not [System.Threading.Tasks.Task]::WaitAll([System.Threading.Tasks.Task[]]@($stdoutTask, $stderrTask), 30000)) {
        throw "Timed out while draining command output. Session logs retained at $sessionRoot"
    }
    $stdout = $stdoutTask.Result
    $stderr = $stderrTask.Result
    [IO.File]::WriteAllText($stdoutPath, $stdout)
    [IO.File]::WriteAllText($stderrPath, $stderr)

    if ($stdout.Length -gt 0) { [Console]::Out.Write($stdout) }
    if ($stderr.Length -gt 0) { [Console]::Error.Write($stderr) }

    if ($timedOut) {
        throw "Command timed out after $TimeoutSeconds seconds: $Command $($Arguments -join ' ')"
    }
    if ($process.ExitCode -ne 0) {
        throw "Command exited with code $($process.ExitCode). Session logs retained at $sessionRoot"
    }

    Write-Host "CODEX_TEST_EXIT_CODE=$($process.ExitCode)"

    $sessionItems = Get-ChildItem -LiteralPath $sessionRoot -Force -Recurse
    if ($sessionItems.Attributes -contains [IO.FileAttributes]::ReparsePoint) {
        throw "Session contains a reparse point; preserving it: $sessionRoot"
    }
    Remove-Item -LiteralPath $sessionRoot -Recurse -Force
}
catch {
    if ($process -and -not $process.HasExited) {
        try { $process.Kill($true) } catch { }
        [void]$process.WaitForExit(10000)
    }
    if (Test-Path -LiteralPath $sessionRoot) {
        Write-Host ("Session retained: {0}`nstdout: {1}`nstderr: {2}" -f $sessionRoot, $stdoutPath, $stderrPath)
    }
    throw
}
finally {
    $process.Dispose()
}
