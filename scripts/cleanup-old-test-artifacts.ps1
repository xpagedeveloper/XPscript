# Schedule with Task Scheduler to run every 12 hours:
# powershell.exe -NoProfile -File "<repo>\scripts\cleanup-old-test-artifacts.ps1"
# Only generated artifacts under out are considered, and files created or
# modified during the preceding hour are always retained.
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string] $OutputRoot = (Join-Path (Split-Path -Parent $PSScriptRoot) 'out')
)

$ErrorActionPreference = 'Stop'

$repositoryRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$resolvedOutputRoot = [IO.Path]::GetFullPath($OutputRoot)
$rootPrefix = $repositoryRoot.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
if (-not $resolvedOutputRoot.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase)) {
    throw "OutputRoot must be inside the repository: $resolvedOutputRoot"
}
if (-not (Test-Path -LiteralPath $resolvedOutputRoot -PathType Container)) {
    throw "OutputRoot does not exist: $resolvedOutputRoot"
}
$resolvedOutputRoot = (Resolve-Path -LiteralPath $resolvedOutputRoot).Path.TrimEnd([IO.Path]::DirectorySeparatorChar)
$protectedDirectories = @(
    'ast-compat-baseline-394720a6',
    'legacy-main-394720a6',
    'Dot-NET-to-Domino-reference'
) | ForEach-Object { [IO.Path]::GetFullPath((Join-Path $resolvedOutputRoot $_)) }
$protectedFiles = @(
    'notes-absolute-keyfile.ini',
    'testxp-open-probe-copy.nsf',
    'legacy-main-394720a6.zip'
) | ForEach-Object { [IO.Path]::GetFullPath((Join-Path $resolvedOutputRoot $_)) }
$generatedExtensions = @(
    '.exe', '.dll', '.pdb', '.deps.json', '.runtimeconfig.json',
    '.binlog', '.xlsx', '.png', '.tmp', '.so', '.dylib', '.a'
)

# Resolve the safety window at invocation time. A file is eligible only when
# both timestamps are older than one hour, so a recently copied or touched file
# is protected as well.
$cutoffUtc = [DateTime]::UtcNow.AddHours(-1)
$driveRoot = [IO.Path]::GetPathRoot($resolvedOutputRoot)
$driveName = $driveRoot.TrimEnd('\', '/')
$drive = Get-PSDrive -Name $driveName.TrimEnd(':') -ErrorAction Stop
$initialFreeBytes = [long]$drive.Free
$candidates = 0
$deleted = 0
$deletedBytes = [long]0
$skippedRecent = 0
$skippedProtected = 0
$failed = 0

foreach ($file in Get-ChildItem -LiteralPath $resolvedOutputRoot -Recurse -File -Force -ErrorAction SilentlyContinue) {
    $fullPath = [IO.Path]::GetFullPath($file.FullName)
    if (-not $fullPath.StartsWith($resolvedOutputRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        continue
    }

    if ($fullPath -match '(?i)(^|[\\\\/])\\.git([\\\\/]|$)' -or
        $protectedFiles -contains $fullPath -or
        ($protectedDirectories | Where-Object {
            $fullPath.StartsWith($_ + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)
        })) {
        $skippedProtected++
        continue
    }

    $isGeneratedArtifact = $generatedExtensions -contains $file.Extension.ToLowerInvariant() -or
        $file.Name.EndsWith('.deps.json', [StringComparison]::OrdinalIgnoreCase) -or
        $file.Name.EndsWith('.runtimeconfig.json', [StringComparison]::OrdinalIgnoreCase)
    if (-not $isGeneratedArtifact) {
        continue
    }

    if ($file.CreationTimeUtc -ge $cutoffUtc -or $file.LastWriteTimeUtc -ge $cutoffUtc) {
        $skippedRecent++
        continue
    }

    $candidates++
    if ($PSCmdlet.ShouldProcess($fullPath, 'Delete old generated test artifact')) {
        try {
            $length = [long]$file.Length
            [IO.File]::Delete($fullPath)
            if (-not (Test-Path -LiteralPath $fullPath)) {
                $deleted++
                $deletedBytes += $length
                $drive = Get-PSDrive -Name $driveName.TrimEnd(':') -ErrorAction Stop
            }
        }
        catch {
            $failed++
            Write-Warning "Could not remove '$fullPath': $($_.Exception.Message)"
        }
    }
}

$drive = Get-PSDrive -Name $driveName.TrimEnd(':') -ErrorAction Stop
[pscustomobject]@{
    OutputRoot = $resolvedOutputRoot
    CutoffUtc = $cutoffUtc.ToString('O')
    InitialFreeSpaceGB = [math]::Round($initialFreeBytes / 1GB, 2)
    FinalFreeSpaceGB = [math]::Round($drive.Free / 1GB, 2)
    EligibleArtifacts = $candidates
    DeletedArtifacts = $deleted
    DeletedGB = [math]::Round($deletedBytes / 1GB, 2)
    SkippedRecentFiles = $skippedRecent
    ProtectedFilesOrTrees = $skippedProtected
    FailedDeletes = $failed
    WhatIf = [bool]$WhatIfPreference
}
