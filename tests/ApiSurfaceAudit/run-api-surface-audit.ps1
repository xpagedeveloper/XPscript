param(
    [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path,
    [string]$CompilerPath = (Join-Path (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path 'src/XPScript.Compiler/bin/Release/net10.0/xpscriptc.dll'),
    [switch]$PropertySmokeOnly,
    [switch]$HttpDatabaseFixtureOnly,
    [string]$HttpDatabaseFixturePath,
    [string]$HttpDatabaseOutputPath,
    [string]$PropertySmokeOutputRoot,
    [ValidateSet('process-execution','application-runtime','native-http-and-response','native-json','database-apis','xpai-and-tools','ui-form-and-list','web-state-and-response','xpimage','network-tools','notes-domino')]
    [string]$PropertySmokeFamily
)

$ErrorActionPreference = 'Stop'
if ($HttpDatabaseFixtureOnly) {
    $rootPath = (Resolve-Path $Root).Path
    $fixture = [IO.Path]::GetFullPath($HttpDatabaseFixturePath)
    $output = [IO.Path]::GetFullPath($HttpDatabaseOutputPath)
    Write-Host "BEGIN API_PROPERTY_SMOKE family=http-database-integrations source=$fixture"
    $mockPath = Join-Path $rootPath 'tests/httpdb_mock_server.py'
    $python = @('python','python3') | Where-Object { Get-Command $_ -ErrorAction SilentlyContinue } | Select-Object -First 1
    if (-not $python) { throw 'Python is required for the HTTP database mock server.' }
    $server = Start-Process -FilePath $python -ArgumentList @($mockPath) -PassThru -WindowStyle Hidden
    try {
        $deadline = [DateTime]::UtcNow.AddSeconds(10)
        $ready = $false
        while ([DateTime]::UtcNow -lt $deadline) {
            try { $client = [Net.Sockets.TcpClient]::new('127.0.0.1',18082); $client.Dispose(); $ready = $true; break } catch { Start-Sleep -Milliseconds 100 }
        }
        if (-not $ready) { throw 'HTTP database mock server did not start listening on 127.0.0.1:18082.' }
        $result = & dotnet $CompilerPath run $fixture --security=off --debug 2>&1 | Out-String
        if ($LASTEXITCODE -ne 0 -or $result -notmatch 'HTTPDB_DOMINO_SUPABASE_COMBINED=OK domino=12 supabase=7') {
            throw "HTTP database integration property smoke failed.`n$result"
        }
    } finally {
        if ($server -and -not $server.HasExited) { Stop-Process -Id $server.Id -Force -ErrorAction SilentlyContinue }
    }
    Write-Host 'API_PROPERTY_SMOKE_OK family=http-database-integrations marker=domino=12+supabase=7'
    Write-Host 'END API_PROPERTY_SMOKE family=http-database-integrations'
    exit 0
}
if ($PropertySmokeOnly) {
    $probeRoot = if ([string]::IsNullOrWhiteSpace($PropertySmokeOutputRoot)) { Join-Path $Root 'out/api-property-smoke' } else { [IO.Path]::GetFullPath($PropertySmokeOutputRoot) }
    if (Test-Path -LiteralPath $probeRoot) { throw "Property smoke output already exists: $probeRoot" }
    New-Item -ItemType Directory -Force -Path $probeRoot | Out-Null
    $env:XPSCRIPT_TEST_OUTPUT_ROOT = Join-Path $probeRoot 'artifacts'
    $env:XPSCRIPT_TEMP_ROOT = Join-Path $probeRoot 'temp'
    New-Item -ItemType Directory -Force -Path $env:XPSCRIPT_TEST_OUTPUT_ROOT,$env:XPSCRIPT_TEMP_ROOT | Out-Null
    if (-not (Test-Path -LiteralPath $CompilerPath)) { throw "Compiler DLL not found: $CompilerPath" }

    function Invoke-PropertyProcess([string]$name, [string]$fileName, [string[]]$arguments, [int]$timeoutMilliseconds = 120000) {
        $info = [Diagnostics.ProcessStartInfo]::new($fileName)
        $info.UseShellExecute = $false
        $info.RedirectStandardOutput = $true
        $info.RedirectStandardError = $true
        $info.Environment['XPSCRIPT_TEST_OUTPUT_ROOT'] = $env:XPSCRIPT_TEST_OUTPUT_ROOT
        $info.Environment['XPSCRIPT_TEMP_ROOT'] = $env:XPSCRIPT_TEMP_ROOT
        $info.Arguments = ($arguments | ForEach-Object {
            $argument = [string]$_
            if (-not $argument.Length -or $argument -match '[\s"]') {
                '"' + [regex]::Replace($argument, '(\\*)("|$)', {
                    param($match)
                    $slashes = $match.Groups[1].Value
                    $slashes + $slashes + $(if ($match.Groups[2].Value) { '\"' })
                }) + '"'
            } else { $argument }
        }) -join ' '
        $process = [Diagnostics.Process]::new()
        $process.StartInfo = $info
        [void]$process.Start()
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        try {
            if (-not $process.WaitForExit($timeoutMilliseconds)) {
                $process.Kill($true)
                [void]$process.WaitForExit(5000)
                throw "API property process timed out: $name after ${timeoutMilliseconds}ms"
            }
            return [pscustomobject]@{ ExitCode = $process.ExitCode; Output = $stdout.GetAwaiter().GetResult() + $stderr.GetAwaiter().GetResult() }
        } finally { $process.Dispose() }
    }
    function Invoke-PropertyFixture([string]$name, [string]$relativePath, [string]$marker, [string[]]$arguments = @()) {
        if ($PropertySmokeFamily -and $PropertySmokeFamily -ne $name) { return }
        $source = Join-Path $Root $relativePath
        if (-not (Test-Path -LiteralPath $source)) { throw "Property fixture missing: $relativePath" }
        Write-Host "BEGIN API_PROPERTY_SMOKE family=$name source=$relativePath"
        $runArguments = @($CompilerPath,'run',$source,'--security=off') + $arguments
        $result = Invoke-PropertyProcess $name 'dotnet' $runArguments 300000
        if ($result.ExitCode -ne 0 -or $result.Output -notmatch [regex]::Escape($marker)) {
            throw "API property smoke failed: family=$name source=$relativePath expected=$marker`n$($result.Output)"
        }
        Write-Host "API_PROPERTY_SMOKE_OK family=$name marker=$marker"
        $script:propertySmokePassed++
        Write-Host "END API_PROPERTY_SMOKE family=$name"
    }
    function Test-PropertySmokeFamily([string]$name) {
        return [string]::IsNullOrWhiteSpace($PropertySmokeFamily) -or $PropertySmokeFamily -eq $name
    }
    function Invoke-HttpDatabasePropertySmoke {
        $fixture = Join-Path $Root 'tests/ApiSurfaceAudit/httpdb-domino-supabase-combined.xps'
        $work = Join-Path $probeRoot ('http-database-' + [Guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $work | Out-Null
        $isolatedFixture = Join-Path $work 'httpdb-domino-supabase-combined.xps'
        $generatedOutput = Join-Path $work 'generated'
        (Get-Content -LiteralPath $fixture -Raw) | Set-Content -LiteralPath $isolatedFixture -Encoding UTF8
        $runnerPath = Join-Path $Root 'tests/ApiSurfaceAudit/run-api-surface-audit.ps1'
        $result = Invoke-PropertyProcess 'http-database-integrations' 'pwsh' @('-NoProfile','-File',$runnerPath,'-HttpDatabaseFixtureOnly','-HttpDatabaseFixturePath',$isolatedFixture,'-HttpDatabaseOutputPath',$generatedOutput,'-CompilerPath',$CompilerPath,'-Root',$Root) 240000
        if ($result.ExitCode -ne 0 -or $result.Output -notmatch 'API_PROPERTY_SMOKE_OK family=http-database-integrations marker=domino=12\+supabase=7') {
            throw "HTTP database integration property smoke failed.`n$($result.Output)"
        }
        Write-Host 'API_PROPERTY_SMOKE_OK family=http-database-integrations marker=domino=12+supabase=7'
        $script:propertySmokePassed++
    }
    $script:propertySmokePassed = 0

    try {
        if (Test-PropertySmokeFamily 'process-execution') { Invoke-PropertyFixture 'process-execution' 'samples/shellexecute-basic.xps' 'SHELLEXECUTE-BASIC=OK' }
        if (Test-PropertySmokeFamily 'application-runtime') { Invoke-PropertyFixture 'application-runtime' 'tests/ast-compile-probe/application-native.xps' 'APPLICATION_NATIVE_OK' @('--Args','Åsa "two words"') }
        if (Test-PropertySmokeFamily 'native-http-and-response') {
            $httpProject = Join-Path $Root 'tests/AstHttpRuntimeProbe/AstHttpRuntimeProbe.csproj'
            $http = Invoke-PropertyProcess 'native-http-and-response' 'dotnet' @('run','--project',$httpProject,'-c','Release') 180000
            if ($http.ExitCode -ne 0 -or $http.Output -notmatch 'AST_HTTP_ACCESSORS_OK') { throw "Native HTTP property smoke failed.`n$($http.Output)" }
            Write-Host 'API_PROPERTY_SMOKE_OK family=native-http-and-response marker=AST_HTTP_ACCESSORS_OK'
            $script:propertySmokePassed++
        }
        Invoke-PropertyFixture 'native-json' 'tests/ast-compile-probe/json-mutation-budget.xps' 'JSON_MUTATION_BUDGET_OK'
        if (Test-PropertySmokeFamily 'database-apis') {
            Invoke-PropertyFixture 'database-apis' 'tests/ApiSurfaceAudit/xpdbsqlite-full-surface.xps' 'XPDBSQLITE_FULL_SURFACE=OK'
            Invoke-HttpDatabasePropertySmoke
        }
        Invoke-PropertyFixture 'xpai-and-tools' 'tests/ast-compile-probe/ai-api-surface-missing-next.xps' 'AST_AI_API_SURFACE_OK'
        Invoke-PropertyFixture 'ui-form-and-list' 'tests/ApiSurfaceAudit/uiform-uijson-combined.xps' 'UIFORM_UILISTVIEW_XPJSON_COMBINED=OK rows=2 selection=1 removal=1 columns=2 fields=6 controls=5'
        Invoke-PropertyFixture 'web-state-and-response' 'tests/ApiSurfaceAudit/application-session-combined.xps' 'APPLICATION_SESSION_COMBINED=OK'
        Invoke-PropertyFixture 'network-tools' 'tests/ast-compile-probe/networktools-local-safe.xps' 'NETWORKTOOLS_AST_SAFE_OK'
        if (Test-PropertySmokeFamily 'xpimage') {
            Write-Host 'BEGIN API_PROPERTY_SMOKE family=xpimage harness=run-ast-image-get.ps1'
            $image = Invoke-PropertyProcess 'xpimage' 'pwsh' @('-NoProfile','-File',(Join-Path $Root 'tests/ast-compile-probe/run-ast-image-get.ps1')) 300000
            if ($image.ExitCode -ne 0 -or $image.Output -notmatch 'AST_IMAGE_GETTERS_OK' -or $image.Output -notmatch 'AST_IMAGE_SETTERS_OK' -or $image.Output -notmatch 'AST_IMAGE_INDEXED_PROPERTY_OK') { throw "XPImage property smoke failed.`n$($image.Output)" }
            Write-Host 'API_PROPERTY_SMOKE_OK family=xpimage marker=AST_IMAGE_GETTERS_OK+AST_IMAGE_SETTERS_OK+AST_IMAGE_INDEXED_PROPERTY_OK'
            $script:propertySmokePassed++
            Write-Host 'END API_PROPERTY_SMOKE family=xpimage'
        }
        if (Test-PropertySmokeFamily 'notes-domino') {
            Write-Host 'API_PROPERTY_SMOKE_BOUNDARY family=notes-domino level=compile-and-surface-audit only; live runtime requires local Windows Notes/Domino'
            foreach ($relative in @('samples/notes-session-full-runtime-test.xps','samples/notes-full-domino-runtime-test.xps')) {
                $source = Join-Path $Root $relative
                if (-not (Test-Path -LiteralPath $source)) { throw "Notes surface fixture missing: $relative" }
                $notesOutput = Join-Path $env:XPSCRIPT_TEST_OUTPUT_ROOT ([IO.Path]::GetFileNameWithoutExtension($relative) + '-' + [Guid]::NewGuid().ToString('N'))
                $compile = Invoke-PropertyProcess 'notes-domino' 'dotnet' @($CompilerPath,'ast-compile',$source,'-o',$notesOutput,'--runtime=false','--debug') 180000
                if ($compile.ExitCode -ne 0) { throw "Notes property surface compile failed: $relative`n$($compile.Output)" }
            }
            Write-Host 'API_PROPERTY_SMOKE_OK family=notes-domino marker=compile-surface-only'
            $script:propertySmokePassed++
        }
        $expectedSmokeCount = if ($PropertySmokeFamily) { if ($PropertySmokeFamily -eq 'database-apis') { 2 } else { 1 } } else { 12 }
        if ($script:propertySmokePassed -ne $expectedSmokeCount) {
            throw "API property smoke selected $expectedSmokeCount family/families but passed $script:propertySmokePassed."
        }
        $summary = if ($PropertySmokeFamily) { "API_PROPERTY_SMOKE_SUMMARY passed=$script:propertySmokePassed total=$expectedSmokeCount family=$PropertySmokeFamily" } else { "API_PROPERTY_SMOKE_SUMMARY passed=$script:propertySmokePassed total=$expectedSmokeCount notes=compile-surface-only" }
        Write-Host $summary
    } finally {
        Remove-Item Env:XPSCRIPT_TEST_OUTPUT_ROOT -ErrorAction SilentlyContinue
        Remove-Item Env:XPSCRIPT_TEMP_ROOT -ErrorAction SilentlyContinue
    }
    exit 0
}
$docs = @(
    'docs/api-reference.md',
    'docs/xpspreadsheet.md',
    'docs/native-xml.md',
    'docs/systeminventory.md',
    'docs/ai-tools-sessions.md',
    'docs/intellisense-api-reference.md',
    'docs/uiform.md',
    'docs/uiform-fields.md',
    'docs/uiform-media.md'
)
function Get-AuditPaths([string[]]$Pathspecs) {
    $paths = @(git -C $Root -c core.quotePath=false ls-files --cached --others --exclude-standard -- $Pathspecs)
    if ($LASTEXITCODE -ne 0) { throw 'Failed to enumerate repository files for the API-surface audit.' }
    return @($paths | Where-Object {
        (Test-Path -LiteralPath (Join-Path $Root $_)) -and
        $_ -notmatch '(^|/)(?:out|graphify-out|bin|obj)/' -and $_ -notmatch '(^|/)\.'
    } | ForEach-Object { Join-Path $Root $_ })
}

$corpus = @(Get-AuditPaths @('*.xps', '*.cs', '*.md'))
$corpusText = (($corpus | ForEach-Object { Get-Content -LiteralPath $_ -Raw }) -join "`n")
$fixtureFiles = @(Get-AuditPaths @('tests/*.xps', 'samples/*.xps', 'demo/*.xps'))
$fixtureText = (($fixtureFiles | ForEach-Object { Get-Content -LiteralPath $_ -Raw }) -join "`n")
$fixtureCode = (($fixtureText -split "`r?`n" | Where-Object { $_ -notmatch '^\s*''' }) -join "`n")
$members = [System.Collections.Generic.List[object]]::new()
foreach ($relative in $docs) {
    $path = Join-Path $Root $relative
    if (-not (Test-Path -LiteralPath $path)) { continue }
    $owner = ''
    foreach ($line in Get-Content -LiteralPath $path) {
        if ($line -match '^#{2,4}\s+`?(?<owner>[A-Za-z_][A-Za-z0-9_]*)`?(?:\s|$)') { $owner = $Matches.owner }
        if ($line -match '^\|\s*`(?<member>[A-Za-z_][A-Za-z0-9_. ]*)`\s*\|' -or
            $line -match '^\s*-\s*`(?<member>[A-Za-z_][A-Za-z0-9_. ]*)`') {
            $member = $Matches.member.Trim()
            if ($member -in @('JsonSchema','JsonValidationResult')) { continue }
            if ($member -in @('FromRoute','FromQuery','FromHeader','FromCookie','FromBody','Required','MaxLength','FileSystem','required')) { continue }
            if ($member -notin @('Member','Syntax','Parameters','Description','Example') -and
                $member -notmatch '^(Get|Set|Add|Remove|Clear|Open|Save|Close|From|To|New|Create|Delete|Update|Query|List|Find|Run|Execute|Complete|Stream|Cancel|Dispose|Bind|Show|Cell|Range|Worksheet|AutoFilter|Input|Output|Name|Path|Index|Address|Value|Text|Formula|Type|Title|Description|Timeout|Model|Endpoint|Provider|Session|Has|Is|Can|Created|XPScript|Used|Column|Row|Font|Background|Foreground|Horizontal|Vertical|Wrap|Border|Number|Auto|Grid|Dirty|Data|Body|Status|Content|Json|Root|Count|Length|Width|Height|Format|Filter|Sort|Select|Function|Parameter|Tool|Request|Response|Property|Options|Headers|Messages|Option|Temperature|Max|Certificate|Throw|Collect|System|User|EndpointPath|Authorization|Encode|Decode|Version|Read|Write|Lock|Unlock|Copy|Move|File|Dir|Date|Time|Month|Week|Currency|Decimal|Radio|ListBox|Select|Lookup|AutoComplete|Required|Placeholder|Tooltip|Validation|Schema|Field|Fields|Map|Document|YouTube|Separator|Spacer|Navigation|Selected|RowAction|Dialog)') {
                continue
            }
            $qualified = if ($member -match '\.' -or [string]::IsNullOrWhiteSpace($owner)) { $member } else { "$owner.$member" }
            $members.Add([pscustomobject]@{ Doc = $relative; Member = $member; Qualified = $qualified })
        }
    }
}
$unique = $members | Sort-Object Member,Doc -Unique
$missing = @()
$uninvoked = @()
$fixtureReferences = [System.Collections.Generic.List[object]]::new()
foreach ($item in $unique) {
    $needle = [regex]::Escape(($item.Member -split '\.')[-1])
    $found = $false
    $found = $corpusText -match "(?i)\b$needle\b"
    if (-not $found) { $missing += $item }
    # A bare token (especially in a comment or documentation string) is not
    # an executable API probe. Require a call shape for methods, and a read or
    # write expression for properties. This keeps the audit useful without
    # relying on runtime reflection, which XPScript intentionally does not
    # expose.
    $escapedMember = [regex]::Escape(($item.Member -split '\.')[-1])
    $isCall = $fixtureCode -match "(?i)\b$escapedMember\s*\("
    $isProperty = $fixtureCode -match "(?im)(?<![A-Za-z0-9_])$escapedMember(?![A-Za-z0-9_])\s*(?:=|\.|\r?$)|(?im)(?:=|\.|\()\s*$escapedMember(?![A-Za-z0-9_])"
    if (-not ($isCall -or $isProperty)) { $uninvoked += $item }
    else {
        $fixture = $fixtureFiles | Where-Object {
            $text = Get-Content -LiteralPath $_ -Raw
            $code = ($text -split "`r?`n" | Where-Object { $_ -notmatch '^\s*''' }) -join "`n"
            $code -match "(?i)\b$escapedMember\s*\(" -or
            $code -match "(?im)(?<![A-Za-z0-9_])$escapedMember(?![A-Za-z0-9_])\s*(?:=|\.|\r?$)|(?im)(?:=|\.|\()\s*$escapedMember(?![A-Za-z0-9_])"
        } | Select-Object -First 1
        if ($fixture) {
            $fixtureReferences.Add([pscustomobject]@{
                qualified = $item.Qualified
                documentedIn = $item.Doc
                fixture = [IO.Path]::GetRelativePath($Root, $fixture)
                invocationKind = if ($isCall) { 'call' } else { 'property' }
            })
        }
    }
}
$generatedRoot = if (-not [string]::IsNullOrWhiteSpace($env:XPSCRIPT_TEST_OUTPUT_ROOT)) {
    [System.IO.Path]::GetFullPath($env:XPSCRIPT_TEST_OUTPUT_ROOT)
} else {
    Join-Path $Root 'out'
}
$generatedPath = Join-Path $generatedRoot 'api-surface-fixture-references.json'
New-Item -ItemType Directory -Force -Path (Split-Path $generatedPath) | Out-Null
$fixtureReferences | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $generatedPath -Encoding UTF8
$fullTestRunnerPaths = @(
    (Join-Path $Root '.github/scripts/run-fulltests.ps1'),
    (Join-Path $Root 'tests/ApiSurfaceAudit/run-exhaustive-api-surface.ps1'),
    (Join-Path $Root 'tests/ast-compile-probe/run-ast-cli.ps1'),
    (Join-Path $Root 'tests/ast-compat/run-ast-compat.ps1')
) | Where-Object { Test-Path -LiteralPath $_ }
$fullTestRunnerText = ($fullTestRunnerPaths | ForEach-Object { Get-Content -LiteralPath $_ -Raw }) -join "`n"
$fullTestReferences = @($fixtureReferences | Where-Object {
    $relative = ([string]$_.fixture).Replace('\', '/')
    $fullTestRunnerText.Contains($relative) -or $fullTestRunnerText.Contains([IO.Path]::GetFileName($relative))
})
Write-Host ("API_SURFACE_DOCUMENTED_MEMBERS=" + $unique.Count)
Write-Host ("API_SURFACE_MEMBER_REFERENCES_FOUND=" + ($unique.Count - $missing.Count))
Write-Host ("API_SURFACE_MEMBER_REFERENCES_MISSING=" + $missing.Count)
foreach ($item in $missing) { Write-Host ("API_SURFACE_MISSING=" + $item.Doc + ':' + $item.Member) }
Write-Host ("API_SURFACE_MEMBERS_WITHOUT_EXECUTABLE_XPS_REFERENCE=" + $uninvoked.Count)
Write-Host ("API_SURFACE_FIXTURE_REFERENCES=" + $fixtureReferences.Count)
Write-Host ("API_SURFACE_REFERENCES_EXPLICIT_IN_FULLTEST_RUNNERS=" + $fullTestReferences.Count)
Write-Host ("API_SURFACE_REFERENCES_NOT_EXPLICIT_IN_FULLTEST_RUNNERS=" + ($fixtureReferences.Count - $fullTestReferences.Count))
foreach ($item in $uninvoked) { Write-Host ("API_SURFACE_UNINVOKED=" + $item.Doc + ':' + $item.Member) }
$symbolMissing = @()
if (Test-Path -LiteralPath $CompilerPath) {
    $symbolJson = dotnet $CompilerPath symbols --result-format json 2>$null
    if ($LASTEXITCODE -eq 0) {
        $symbols = @($symbolJson -join "`n" | ConvertFrom-Json)
        $symbolNames = @($symbols | ForEach-Object { [string]$_.name })
        foreach ($item in $unique) {
            $leaf = ($item.Member -split '\.')[-1]
            $qualified = [regex]::Escape($item.Qualified)
            $ownerAlias = [regex]::Escape(($item.Qualified -replace '^XP?', ''))
            $foundSymbol = $symbolNames | Where-Object {
                $_ -ieq $item.Qualified -or
                $_ -ieq $leaf -or
                $_ -match "(?i)\.$([regex]::Escape($leaf))$" -or
                $_ -match "(?i)^(?:XP)?$ownerAlias$"
            }
            if (-not $foundSymbol) {
                $symbolMissing += $item
            }
        }
    }
}
Write-Host ("API_SURFACE_SYMBOLS_MISSING=" + $symbolMissing.Count)
foreach ($item in $symbolMissing) { Write-Host ("API_SURFACE_SYMBOL_MISSING=" + $item.Doc + ':' + $item.Member) }
if ($missing.Count -gt 0 -or $uninvoked.Count -gt 0 -or $fixtureReferences.Count -ne $unique.Count) { exit 1 }
Write-Host 'API_SURFACE_AUDIT_OK'
