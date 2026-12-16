param([string]$CompilerPath)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
if ([string]::IsNullOrWhiteSpace($CompilerPath)) {
    $CompilerPath = Join-Path $root 'src/XPScript.Compiler/bin/Release/net10.0/xpscriptc.dll'
}
$tempRoot = Join-Path $root ('out/charset-source-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $tempRoot | Out-Null

function Invoke-SourceFixture([string]$source, [string]$name, [string]$marker) {
    $output = Join-Path $tempRoot $name
    & dotnet $CompilerPath ast-compile $source -o $output --debug
    if ($LASTEXITCODE -ne 0) { throw "Source charset fixture compilation failed: $name" }
    $result = @(& dotnet (Join-Path $output 'Generated.dll') 2>&1 | Out-String)
    if ($LASTEXITCODE -ne 0 -or ($result -join "`n") -notmatch [regex]::Escape($marker)) {
        throw "Source charset fixture failed: $name`n$($result -join "`n")"
    }
}

try {
    $latinPrefix = [Text.Encoding]::ASCII.GetBytes("Option Declare`nOption Charset `"iso-8859-1`"`n`nSub Main()`n    Print `"")
    $latinSuffix = [Text.Encoding]::ASCII.GetBytes("`"`nEnd Sub")
    $latinSource = $latinPrefix + [byte[]](0xC5) + $latinSuffix
    $latinPath = Join-Path $tempRoot 'latin-source.xps'
    [IO.File]::WriteAllBytes($latinPath, $latinSource)
    Invoke-SourceFixture $latinPath 'latin-source' 'Å'

    $bomPrefix = [Text.Encoding]::ASCII.GetBytes("Option Declare`nOption Charset `"latin-1`"`n`nSub Main()`n    If LenB(`"")
    $bomValue = ([Text.UTF8Encoding]::new($false)).GetBytes('Å')
    $bomMiddle = [Text.Encoding]::ASCII.GetBytes("`") <> 1 Then Error 1403, `"Option Charset did not control runtime byte encoding`"`n    Print `"")
    $bomSuffix = [Text.Encoding]::ASCII.GetBytes("`"`nEnd Sub")
    $bomBody = $bomPrefix + $bomValue + $bomMiddle + $bomValue + $bomSuffix
    $bomPath = Join-Path $tempRoot 'bom-source.xps'
    [IO.File]::WriteAllBytes($bomPath, ([Text.UTF8Encoding]::new($true)).GetPreamble() + $bomBody)
    Invoke-SourceFixture $bomPath 'bom-source' 'Å'

    $utf8BomPath = Join-Path $tempRoot 'utf8-bom-default.xps'
    $utf8BomText = [Text.Encoding]::ASCII.GetBytes("Option Declare`n`nSub Main()`n    Print `"SOURCE_BOM_UTF8_DEFAULT_OK`"`nEnd Sub")
    [IO.File]::WriteAllBytes($utf8BomPath, ([Text.UTF8Encoding]::new($true)).GetPreamble() + $utf8BomText)
    Invoke-SourceFixture $utf8BomPath 'utf8-bom-default' 'SOURCE_BOM_UTF8_DEFAULT_OK'

    foreach ($case in @(
        @{ Name = 'utf16-le'; Encoding = [Text.UnicodeEncoding]::new($false, $true, $true) },
        @{ Name = 'utf16-be'; Encoding = [Text.UnicodeEncoding]::new($true, $true, $true) },
        @{ Name = 'utf32-le'; Encoding = [Text.UTF32Encoding]::new($false, $true, $true) },
        @{ Name = 'utf32-be'; Encoding = [Text.UTF32Encoding]::new($true, $true, $true) }
    )) {
        $text = "Option Declare`nOption Charset `"latin-1`"`n`nSub Main()`n    Print `"SOURCE_BOM_$($case.Name.ToUpperInvariant().Replace('-', '_'))_OK`"`nEnd Sub"
        $path = Join-Path $tempRoot ($case.Name + '.xps')
        [IO.File]::WriteAllBytes($path, $case.Encoding.GetPreamble() + $case.Encoding.GetBytes($text))
        Invoke-SourceFixture $path ($case.Name + '-bom') ('SOURCE_BOM_' + $case.Name.ToUpperInvariant().Replace('-', '_') + '_OK')
    }

    $includedMain = Join-Path $tempRoot 'include-main.xps'
    $includedSource = Join-Path $tempRoot 'include-latin1.xps'
    @('Option Declare', 'Sub Main()', '    Call IncludedText()', 'End Sub', ('Include "' + [IO.Path]::GetFileName($includedSource) + '"')) | Set-Content -LiteralPath $includedMain -Encoding utf8
    $includePrefix = [Text.Encoding]::ASCII.GetBytes("Option Charset `"latin-1`"`nSub IncludedText()`n    Print `"")
    $includeSuffix = [Text.Encoding]::ASCII.GetBytes("`"`n    Print `"INCLUDE_CHARSET_OK`"`nEnd Sub")
    $includeBytes = $includePrefix + [byte[]](0xC5) + $includeSuffix
    [IO.File]::WriteAllBytes($includedSource, $includeBytes)
    Invoke-SourceFixture $includedMain 'include-charset' 'INCLUDE_CHARSET_OK'

    $invalidPath = Join-Path $tempRoot 'invalid-utf8.xps'
    $invalidPrefix = [Text.Encoding]::ASCII.GetBytes("Option Charset `"utf-8`"`nSub Main()`n")
    [IO.File]::WriteAllBytes($invalidPath, $invalidPrefix + [byte[]](0xFF, 0xFE, 0x41))
    $invalidOutput = Join-Path $tempRoot 'invalid-utf8-output'
    $stdoutPath = Join-Path $tempRoot 'invalid-utf8.stdout'
    $stderrPath = Join-Path $tempRoot 'invalid-utf8.stderr'
    $arguments = @($CompilerPath, 'ast-compile', $invalidPath, '-o', $invalidOutput, '--debug')
    $quotedArguments = ($arguments | ForEach-Object { '"' + ([string]$_).Replace('"', '\"') + '"' }) -join ' '
    $invalidProcess = Start-Process -FilePath 'dotnet' -ArgumentList $quotedArguments -NoNewWindow -Wait -PassThru -RedirectStandardOutput $stdoutPath -RedirectStandardError $stderrPath
    $invalidResult = [IO.File]::ReadAllText($stdoutPath, [Text.Encoding]::UTF8) + [IO.File]::ReadAllText($stderrPath, [Text.Encoding]::UTF8)
    if ($invalidProcess.ExitCode -eq 0 -or $invalidResult -notmatch 'invalid bytes for charset ''utf-8''') {
        throw "Invalid UTF-8 diagnostic mismatch.`n$invalidResult"
    }

    Write-Host 'OPTION_CHARSET_SOURCE_ENCODING_OK'
}
finally {
    if (Test-Path -LiteralPath $tempRoot) { Remove-Item -LiteralPath $tempRoot -Recurse -Force }
}
