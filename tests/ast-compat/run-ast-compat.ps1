param(
    [string]$CompilerPath,
    [string]$OutputRoot,
    [string]$PublishedCompilerPath,
    [string]$OnlyName
)

$ErrorActionPreference = "Stop"

$root = Resolve-Path (Join-Path $PSScriptRoot "../..")
$compatTempRoot = Join-Path $root "out/ast-compat-temp"
if ([string]::IsNullOrWhiteSpace($env:XPSCRIPT_TEMP_ROOT)) {
    $env:XPSCRIPT_TEMP_ROOT = $compatTempRoot
}
$null = New-Item -ItemType Directory -Force -Path $env:XPSCRIPT_TEMP_ROOT
$compiler = if ([string]::IsNullOrWhiteSpace($CompilerPath)) {
    Join-Path $root "src/XPScript.Compiler/bin/Release/net10.0/xpscriptc.dll"
} else {
    [System.IO.Path]::GetFullPath($CompilerPath)
}
if (-not (Test-Path -LiteralPath $compiler)) { throw "Compiler DLL not found: $compiler" }
$outRoot = if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
    Join-Path $root "out/ast-compat"
} else {
    [System.IO.Path]::GetFullPath($OutputRoot)
}
$publishedCompiler = if ([string]::IsNullOrWhiteSpace($PublishedCompilerPath)) {
    $null
} else {
    [System.IO.Path]::GetFullPath($PublishedCompilerPath)
}
if ($publishedCompiler -and -not (Test-Path -LiteralPath $publishedCompiler)) {
    throw "Published compiler not found: $publishedCompiler"
}

New-Item -ItemType Directory -Force -Path $outRoot | Out-Null
$absoluteIncludeRoot = Join-Path $outRoot "absolute-include-source"
New-Item -ItemType Directory -Force -Path $absoluteIncludeRoot | Out-Null
$absoluteIncludeHelper = Join-Path $absoluteIncludeRoot "helper.xps"
$absoluteIncludeMain = Join-Path $absoluteIncludeRoot "main.xps"
[System.IO.File]::WriteAllText($absoluteIncludeHelper, "Function AbsoluteHelperValue() As Integer`n    Return 84`nEnd Function`n")
[System.IO.File]::WriteAllText($absoluteIncludeMain, "Include `"$absoluteIncludeHelper`"`nSub Main()`n    Print AbsoluteHelperValue()`nEnd Sub`n")

$tests = @(
    @{ Name = "date-date-comparison"; File = "date-date-comparison.xps"; Expected = @(
        "DATE_LT_OK", "DATE_LTE_OK", "DATE_GT_OK", "DATE_GTE_OK", "DATE_NE_OK", "DATE_EQ_OK"
    ) },
    @{ Name = "print"; File = "01-print.xps"; Expected = @("AST_PRINT_OK") },
    @{ Name = "arithmetic"; File = "02-arithmetic.xps"; Expected = @("14", "20") },
    @{ Name = "if-single-line"; File = "03-if-single-line.xps"; Expected = @("SINGLE_TRUE") },
    @{ Name = "if-block"; File = "04-if-block.xps"; Expected = @("BLOCK_TRUE") },
    @{ Name = "if-elseif-else"; File = "05-if-elseif-else.xps"; Expected = @("TWO") },
    @{ Name = "if-boolean"; File = "06-if-boolean.xps"; Expected = @("BOOLEAN_OK") },
    @{ Name = "if-nested"; File = "07-if-nested.xps"; Expected = @("NESTED_OK") },
    @{ Name = "function-return"; File = "08-function-return.xps"; Expected = @("42") },
    @{ Name = "function-parameters"; File = "09-function-parameters.xps"; Expected = @("42") },
    @{ Name = "nested-function-calls"; File = "10-nested-function-calls.xps"; Expected = @("42") },
    @{ Name = "if-function-call"; File = "11-if-function-call.xps"; Expected = @("CALL_IF_OK") },
    @{ Name = "comments-and-rem"; File = "12-comments-and-rem.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source rejects Rem comments; packaged 0.9.3 Windows binary accepts this fixture"; Expected = @("COMMENTS_OK") },
    @{ Name = "line-continuation"; File = "13-line-continuation.xps"; Expected = @("3") },
    @{ Name = "application-newline"; File = "14-application-newline.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source lacks Application.NewLine; packaged 0.9.3 Windows binary supports this fixture"; Expected = @("NEWLINE_BEGIN", "A", "B", "NEWLINE_END") },
    @{ Name = "goto-loop"; File = "15-goto-loop.xps"; Expected = @("3", "done") },
    @{ Name = "goto-loop-body"; File = "../ast-compile-probe/goto-loop-body.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source rejects the ForAll expression input and flags statements skipped by same-scope GoTo as unreachable; AST supports the documented For/ForAll transfers"; Expected = @("6", "15") },
    @{ Name = "qualified-p-member-runtime"; File = "../ast-compile-probe/qualified-p-member-runtime.xps"; Expected = @("Kalle") },
    @{ Name = "archive-api-text-literals"; File = "archive-api-text-literals.xps"; LegacyCompatible = $false; LegacyNote = "the pre-migration source treats Archive API-like text inside a string literal as executable Archive usage; AST honors string literal boundaries"; Expected = @('archive.Password = archive.IsEncrypted archive.Create("gzip") archive.AddText') },
    @{ Name = "nested-resume-targets"; File = "../../samples/nested-resume-targets.xps"; Expected = @("outer-before", "middle-before", "middle-handler:7001", "middle-after", "outer-after") },
    @{ Name = "resume-current-next-runtime"; File = "../ast-compile-probe/resume-current-next-runtime.xps"; Expected = @("RESUME_NEXT_RUNTIME=OK") },
    @{ Name = "resume-next-rearm"; File = "../ast-compile-probe/resume-next-rearm.xps"; Expected = @("AFTER_FIRST_ERROR", "AFTER_SECOND_ERROR", "AFTER_THIRD_ERROR", "RESUME_NEXT_REARM=OK") },
    @{ Name = "list-byref-copyback"; File = "../ast-compile-probe/list-byref-copyback.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source rejects List element access in this fixture; packaged 0.9.3 Windows binary supports it"; Expected = @("TAG_EVALUATED_ONCE", "11", "hello!") },
    @{ Name = "list-byref-multiple"; File = "../ast-compile-probe/list-byref-multiple.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source compiles but leaves List values unchanged (1, 2); AST ByRef copy-back updates them (11, 22)"; Expected = @("11", "22") },
    @{ Name = "list-byref-shared-alias-runtime"; File = "../ast-compile-probe/list-byref-shared-alias-runtime.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source uses separate List argument temporaries (1, 32, 1); AST aliases the same writable List element (31, 62, 31)"; Expected = @("31", "62", "31") },
    @{ Name = "array-parameter-runtime-next"; File = "../ast-compile-probe/array-parameter-runtime-next.xps"; Expected = @("41:-2:0") },
    @{ Name = "resume-handler-error"; File = "../ast-compile-probe/resume-handler-error.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source emits missing __ls_stmt_after_* labels and unreachable-code diagnostics; AST supports handler-error propagation"; Expected = @("7001", "PROPAGATION_OK") },
    @{ Name = "file-io-portability"; File = "../../samples/file-io-portability.xps"; Expected = @() },
    @{ Name = "increment-compound-operators"; File = "../../samples/increment-compound-operators.xps"; Expected = @("INCREMENT-COMPOUND-OPERATORS=OK") },
    @{ Name = "array-storage-bounds"; File = "../ast-compile-probe/array-storage-bounds.xps"; LegacyCompatible = $false; Expected = @("ARRAY_STORAGE_BOUNDS_OK") },
    @{ Name = "application-crypto"; File = "../../samples/application-crypto.xps"; Expected = @("APPLICATION_CRYPTO_OK") },
    @{ Name = "xml-parity"; File = "../ast-compile-probe/xml-parity.xps"; Expected = @("root", "Åsa & Anna", "43", "False", '<root id="43"><child>Åsa &amp; Anna</child></root>', "replaced", "5 &lt; 10 &amp; 20 &gt; 10", "XML_PARITY_OK") },
    @{ Name = "json-runtime"; File = "../ast-compile-probe/json-runtime.xps"; LegacyCompatible = $false; Expected = @('{"name":"\u00C5sa","values":[7],"active":true}', "Åsa", "Object", "True", "2", "7", "1", "7", "[null,false,3]", "Invalid JSON input.", "JSON array index out of range.") },
    @{ Name = "date-runtime-api"; File = "../ast-compile-probe/date-runtime-api-next.xps"; Expected = @("DATE_RUNTIME_API_OK") },
    @{ Name = "application-runtime-args"; File = "../../samples/application-runtime-args-copy.xps"; RuntimeArguments = @("alpha", "beta"); Expected = @("LOW=0", "HIGH=1", "TYPE0=STRING", "FIRST0-BEFORE=alpha", "SECOND0-BEFORE=alpha", "TYPE0-AFTER=STRING", "FIRST0-AFTER=123", "SECOND0-AFTER=alpha", "RUNTIME0-AFTER=alpha") },
    @{ Name = "array-sort"; File = "../../samples/array-sort-regression.xps"; Expected = @("ARRAY_SORT_OK") },
    @{ Name = "redim-dynamic-nonzero-runtime"; File = "../ast-compile-probe/redim-dynamic-nonzero-runtime.xps"; Expected = @("REDIM_DYNAMIC_NONZERO_PRESERVE_RUNTIME=OK") },
    @{ Name = "operators-core"; File = "../ast-compile-probe/operators-core.xps"; Expected = @("POW=8", "INTDIV=2", "MOD=2", "XORBOOL=True", "EQVBOOL=True", "IMPBOOL=False", "ANDBITS=0", "ORBITS=15", "XORBITS=255", "LIKE_BINARY=OK", "LIKE_DIGITS=OK", "NOTBITS=-4") },
    @{ Name = "operators-arrays"; File = "../../samples/operators-arrays.xps"; Expected = @("LIKE-DIGITS=OK", "LIKE-QUESTION=OK", "LIKE-RANGE=OK", "LIKE-NEGATE=OK", 'BRACE=Hello "Fredrik"', "BAR=Hello | Fredrik", "LINE-CONTINUE", "POW=64", "INTDIV=2", "MOD=2", "XORBOOL=True", "EQVBOOL=True", "IMPBOOL=False", "ANDBITS=0", "ORBITS=15", "XORBITS=255", "NOTBITS=-4", "TYPEDARRAY=1:4:One|Two|Three|Four", "REDIM=One|Two|Three|Four|Five", "APPEND=1:6:One|Two|Three|Four|Five|Six", "GETINDEX=5", "GETINDEX-MISS-NULL=OK", "EXPLODE=A|a|B|b|B", "UNIQUE=A|B", "SLICE=a|B|b", "SPLICE-REMOVED=a|B", "SPLICE-ARRAY=A|X|Y|b|B") },
    @{ Name = "gosub-parity-audit"; File = "../ast-compile-probe/gosub-parity-audit.xps"; Expected = @("worker", "2", "after") },
    @{ Name = "gosub-error-handler"; File = "../ast-compile-probe/gosub-on-error-goto.xps"; Expected = @("handled", "recovered", "after") },
    @{ Name = "gosub-loop"; File = "../ast-compile-probe/gosub-loop.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source generates invalid labels and unreachable-code diagnostics for GoSub in a For loop; AST supports the documented control flow"; Expected = @("3") },
    @{ Name = "multiple-gosub"; File = "../ast-compile-probe/multiple-gosub.xps"; Expected = @("one", "two", "after") },
    @{ Name = "nested-gosub"; File = "../ast-compile-probe/nested-gosub.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source generates invalid labels and unreachable-code diagnostics for GoSub inside If; AST supports the documented control flow"; Expected = @("worker", "after") },
    @{ Name = "nested-gosub-helper"; File = "../ast-compile-probe/nested-gosub-helper.xps"; Expected = @("outer", "inner", "after") },
    @{ Name = "gosub-resume-next"; File = "../ast-compile-probe/gosub-on-error.xps"; Expected = @("recovered", "after") },
    @{ Name = "static-local-baseline"; File = "../ast-compile-probe/static-local-baseline.xps"; Expected = @("1", "2") },
    @{ Name = "forall-list-alias"; File = "../ast-compile-probe/forall-list-alias.xps"; Expected = @("a", "b", "11", "12", "one:BLUE", "two:GREEN", "a", "a", "b", "b", "12", "13", "5", "1", "2", "2") },
    @{ Name = "list-membership-baseline"; File = "../ast-compile-probe/list-membership-baseline.xps"; Expected = @("True", "False") },
    @{ Name = "list-erase"; File = "../ast-compile-probe/list-erase.xps"; Expected = @("False", "True", "False", "first", "1", "False", "False", "LIST_ERASE_OK") },
    @{ Name = "include-nested-relative-and-bare"; File = "../ast-compile-probe/mcp-include-case/app/sub/main.xps"; Expected = @("42") },
    @{ Name = "include-absolute-path"; SourcePath = $absoluteIncludeMain; Expected = @("84") },
    @{ Name = "if-layouts"; File = "../../samples/if-layouts.xps"; Expected = @(
        "SINGLE_VALUE=KALLE", "SINGLE_IF_ELSE=1", "SINGLE_IF_ELSE_FALSE=2", "SINGLE=OK",
        "SINGLE_ELSE=OK", "STRING_ELSE=OK", "INLINE_ERROR=OK", "COMMENTED_BLOCK_THEN=OK",
        "BLOCK=OK", "MULTILINE_ELSEIF=OK", "SPLIT_THEN=OK", "SPLIT_ELSEIF=OK",
        "INLINE_ELSEIF=OK", "DATE_SINGLE=OK"
    ) }
)

if (-not [string]::IsNullOrWhiteSpace($OnlyName)) {
    $tests = @($tests | Where-Object { $_.Name -eq $OnlyName })
    if ($tests.Count -ne 1) { throw "Expected one compatibility fixture named '$OnlyName'; found $($tests.Count)." }
}

New-Item -ItemType Directory -Force -Path $outRoot | Out-Null
$referenceMatchedCount = 0

foreach ($test in $tests) {
    Write-Host "=== AST compatibility baseline: $($test.Name) ==="
    $source = if ($test.SourcePath) { [System.IO.Path]::GetFullPath($test.SourcePath) } else { [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot $test.File)) }
    $expected = @($test.Expected)
    $runtimeArguments = @($test.RuntimeArguments)
    $publishedActual = $null
    if ($publishedCompiler -and $test.LegacyCompatible -ne $false) {
        $publishedArgs = @('run', $source, '--no-daemon')
        if ($runtimeArguments.Count -gt 0) { $publishedArgs += @('--Args', ($runtimeArguments -join ' ')) }
        $publishedLines = if ($publishedCompiler.EndsWith(".dll", [StringComparison]::OrdinalIgnoreCase)) {
            @(& dotnet $publishedCompiler @publishedArgs 2>&1)
        } else {
            @(& $publishedCompiler @publishedArgs 2>&1)
        }
        if ($LASTEXITCODE -ne 0) {
            throw "Reference compiler failed: $($test.Name), exit code $LASTEXITCODE`n$($publishedLines -join "`n")"
        }
        $publishedActual = @($publishedLines |
            ForEach-Object { "$_".TrimEnd() } |
            Where-Object { $_ -and $_ -notmatch '^XPScript version ' })
        if (($publishedActual -join "`n") -cne ($expected -join "`n")) {
            throw "Reference compiler output mismatch for $($test.Name). Expected [$($expected -join ', ')] but got [$($publishedActual -join ', ')]"
        }
        Write-Host "LEGACY_COMPAT=OK fixture=$($test.Name)"
        $referenceMatchedCount++
    } elseif ($publishedCompiler) {
        $reason = if ($test.LegacyNote) { " reason=`"$($test.LegacyNote)`"" } else { "" }
        Write-Host "LEGACY_REFERENCE_NOT_APPLICABLE fixture=$($test.Name)$reason"
    }
    $output = Join-Path $outRoot $test.Name
    if ($IsWindows) { $output += ".exe" }
    dotnet $compiler ast-compile $source -o $output
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $($test.Name)" }

    $generated = Join-Path $output "Generated.dll"
    if (-not (Test-Path $generated)) { throw "AST compilation produced no executable: $($test.Name)" }
    $lines = @(& dotnet $generated @runtimeArguments)
    if ($LASTEXITCODE -ne 0) { throw "Program failed: $($test.Name), exit code $LASTEXITCODE" }
    $actual = @($lines | ForEach-Object { "$_".TrimEnd() })
    if (($actual -join "\n") -cne ($expected -join "\n")) {
        throw "Output mismatch for $($test.Name). Expected [$($expected -join ', ')] but got [$($actual -join ', ')]"
    }
    if ($publishedActual -and ($actual -join "`n") -cne ($publishedActual -join "`n")) {
        throw "Published/AST runtime mismatch for $($test.Name). Published [$($publishedActual -join ', ')] but AST [$($actual -join ', ')]"
    }
}

$baselineSummary = if ($publishedCompiler) { "; matched $referenceMatchedCount legacy-compatible fixtures to pre-migration compiler $publishedCompiler" } else { " against checked-in output expectations" }
Write-Host "AST compatibility baseline passed: $($tests.Count) deterministic programs compiled and executed through AST$baselineSummary."
