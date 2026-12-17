param(
    [string]$CompilerPath,
    [string]$OutputRoot,
    [string]$PublishedCompilerPath,
    [string]$OnlyName,
    [int]$Section = 0,
    [int]$SectionSize = 21,
    [switch]$ListSections
)

$ErrorActionPreference = "Stop"

$root = Resolve-Path (Join-Path $PSScriptRoot "../..")
$compatTempRoot = if ([string]::IsNullOrWhiteSpace($env:XPSCRIPT_TEMP_ROOT)) { Join-Path $root "out/ast-compat-temp" } else { Join-Path $env:XPSCRIPT_TEMP_ROOT 'ast-compat-temp' }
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
$outRoot = if ([string]::IsNullOrWhiteSpace($OutputRoot) -and -not [string]::IsNullOrWhiteSpace($env:XPSCRIPT_TEST_OUTPUT_ROOT)) {
    [System.IO.Path]::GetFullPath($env:XPSCRIPT_TEST_OUTPUT_ROOT)
} elseif ([string]::IsNullOrWhiteSpace($OutputRoot)) {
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

function Invoke-BoundedReferenceCompiler([string]$compilerPath, [string[]]$arguments, [string]$workingDirectory, [int]$timeoutMilliseconds = 30000) {
    $start = [System.Diagnostics.ProcessStartInfo]::new()
    $referenceArguments = @($arguments)
    if ($compilerPath.EndsWith(".dll", [StringComparison]::OrdinalIgnoreCase)) {
        $start.FileName = "dotnet"
        if ($IsLinux) {
            $start.Environment["XDG_DATA_HOME"] = $env:XDG_DATA_HOME
            $start.Environment["DOTNET_BUNDLE_EXTRACT_BASE_DIR"] = $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR
            if ($arguments.Count -gt 1 -and $arguments[0] -eq 'compile') {
                $referenceArguments = @($arguments[0], $arguments[1], '--single-file', 'false') + @($arguments | Select-Object -Skip 2)
            }
        }
        [void]$start.ArgumentList.Add($compilerPath)
    } else {
        $start.FileName = $compilerPath
    }
    foreach ($argument in $referenceArguments) { [void]$start.ArgumentList.Add($argument) }
    $start.WorkingDirectory = $workingDirectory
    $start.UseShellExecute = $false
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [System.Text.Encoding]::UTF8
    $start.StandardErrorEncoding = [System.Text.Encoding]::UTF8
    $process = [System.Diagnostics.Process]::new()
    $process.StartInfo = $start
    [void]$process.Start()
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    $process.StandardInput.Close()
    if (-not $process.WaitForExit($timeoutMilliseconds)) {
        $process.Kill($true)
        [void]$process.WaitForExit(5000)
        throw "Reference compiler timed out after $timeoutMilliseconds ms: $($arguments -join ' ')"
    }
    $stdoutReady = $stdout.Wait(5000)
    $stderrReady = $stderr.Wait(5000)
    if (-not ($stdoutReady -and $stderrReady)) {
        try { $process.Kill($true) } catch { }
        throw "Reference compiler descendants kept output handles open after exit: $($arguments -join ' ')"
    }
    return @{ ExitCode = $process.ExitCode; Output = $stdout.Result + $stderr.Result }
}

function Invoke-BoundedProcess([string]$fileName, [string[]]$arguments, [string]$workingDirectory, [int]$timeoutMilliseconds, [string]$label) {
    $start = [System.Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $fileName
    $start.WorkingDirectory = $workingDirectory
    $start.UseShellExecute = $false
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [System.Text.Encoding]::UTF8
    $start.StandardErrorEncoding = [System.Text.Encoding]::UTF8
    foreach ($argument in $arguments) { [void]$start.ArgumentList.Add([string]$argument) }
    $process = [System.Diagnostics.Process]::new()
    $process.StartInfo = $start
    [void]$process.Start()
    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $stderrTask = $process.StandardError.ReadToEndAsync()
    $process.StandardInput.Close()
    if (-not $process.WaitForExit($timeoutMilliseconds)) {
        $process.Kill($true)
        [void]$process.WaitForExit(5000)
        $stdoutReady = $stdoutTask.Wait(5000)
        $stderrReady = $stderrTask.Wait(5000)
        $partialOutput = if ($stdoutReady) { $stdoutTask.Result } else { "<stdout still open>" }
        $partialError = if ($stderrReady) { $stderrTask.Result } else { "<stderr still open>" }
        throw "Process timed out after $timeoutMilliseconds ms: $label`nstdout:`n$partialOutput`nstderr:`n$partialError"
    }
    if (-not [System.Threading.Tasks.Task]::WaitAll(@($stdoutTask, $stderrTask), 5000)) {
        try { $process.Kill($true) } catch { }
        $stdoutReady = $stdoutTask.Wait(5000)
        $stderrReady = $stderrTask.Wait(5000)
        $partialOutput = if ($stdoutReady) { $stdoutTask.Result } else { "<stdout still open>" }
        $partialError = if ($stderrReady) { $stderrTask.Result } else { "<stderr still open>" }
        throw "Process descendants kept output handles open after exit: $label`nstdout:`n$partialOutput`nstderr:`n$partialError"
    }
    return [pscustomobject]@{
        ExitCode = $process.ExitCode
        Output = $stdoutTask.Result
        Error = $stderrTask.Result
    }
}

New-Item -ItemType Directory -Force -Path $outRoot | Out-Null
$absoluteIncludeRoot = Join-Path $outRoot "absolute-include-source"
New-Item -ItemType Directory -Force -Path $absoluteIncludeRoot | Out-Null
$absoluteIncludeHelper = Join-Path $absoluteIncludeRoot "helper.xps"
$absoluteIncludeMain = Join-Path $absoluteIncludeRoot "main.xps"
[System.IO.File]::WriteAllText($absoluteIncludeHelper, "Function AbsoluteHelperValue() As Integer`n    Return 84`nEnd Function`n")
[System.IO.File]::WriteAllText($absoluteIncludeMain, "Include `"$absoluteIncludeHelper`"`nSub Main()`n    Print AbsoluteHelperValue()`nEnd Sub`n")
$deleteOpenExpected = if ($IsWindows) { @("DELETE_WHILE_OPEN_BLOCKED") } else { @("DELETE_WHILE_OPEN_SUCCEEDED") }

$tests = @(
    @{ Name = "date-date-comparison"; File = "date-date-comparison.xps"; Expected = @(
        "DATE_LT_OK", "DATE_LTE_OK", "DATE_GT_OK", "DATE_GTE_OK", "DATE_NE_OK", "DATE_EQ_OK"
    ) },
    @{ Name = "size-literals"; File = "../ast-compile-probe/size-literals.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source rejects the documented kb/mb/gb size-literal suffixes"; Expected = @("SIZE_LITERALS_OK=2048:104857600:3221225472") },
    @{ Name = "typename-64bit-runtime"; File = "../ast-compile-probe/typename-64bit-runtime.xps"; LegacyCompatible = $false; LegacyNote = "AST's documented Int64 runtime representation makes integral literals and Integer/Long locals, including DefInt-defaulted Integer locals, report LONG through TypeName; pre-migration reports INTEGER or UINT32 for those values"; Expected = @("LONG", "LONG", "LONG", "LONG", "LONG", "LONG", "DOUBLE", "LONG", "LONG", "LONG", "INTEGER", "LONG") },
    @{ Name = "print"; File = "01-print.xps"; Expected = @("AST_PRINT_OK") },
    @{ Name = "arithmetic"; File = "02-arithmetic.xps"; Expected = @("14", "20") },
    @{ Name = "if-single-line"; File = "03-if-single-line.xps"; Expected = @("SINGLE_TRUE") },
    @{ Name = "if-block"; File = "04-if-block.xps"; Expected = @("BLOCK_TRUE") },
    @{ Name = "if-elseif-else"; File = "05-if-elseif-else.xps"; Expected = @("TWO") },
    @{ Name = "if-boolean"; File = "06-if-boolean.xps"; Expected = @("BOOLEAN_OK") },
    @{ Name = "if-nested"; File = "07-if-nested.xps"; Expected = @("NESTED_OK") },
    @{ Name = "function-return"; File = "08-function-return.xps"; Expected = @("42") },
    @{ Name = "function-parameters"; File = "09-function-parameters.xps"; Expected = @("42") },
    @{ Name = "deftype-runtime-parity"; File = "../ast-compile-probe/deftype-runtime-parity.xps"; Expected = @("40", "41", "42", "1", "2", "PARAM_OK", "CLASS_PARAM_OK") },
    @{ Name = "nested-function-calls"; File = "10-nested-function-calls.xps"; Expected = @("42") },
    @{ Name = "local-multiple-declarations"; File = "../../samples/local-multiple-declarations.xps"; Expected = @("XPscript: 42") },
    @{ Name = "if-function-call"; File = "11-if-function-call.xps"; Expected = @("CALL_IF_OK") },
    @{ Name = "comments-and-rem"; File = "12-comments-and-rem.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source rejects Rem comments; AST matches LotusScript inline Rem behavior"; Expected = @("COMMENTS_OK", "REM_SEPARATOR_OK", "INLINE_REM_OK", "REMEMBER_OK") },
    @{ Name = "line-continuation"; File = "13-line-continuation.xps"; Expected = @("3") },
    @{ Name = "application-newline"; File = "14-application-newline.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source lacks Application.NewLine; packaged AST-routed d56b84b9 build supports this fixture"; Expected = @("NEWLINE_BEGIN", "A", "B", "NEWLINE_END") },
    @{ Name = "goto-loop"; File = "15-goto-loop.xps"; Expected = @("3", "done") },
    @{ Name = "goto-loop-body"; File = "../ast-compile-probe/goto-loop-body.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source rejects the ForAll expression input and flags statements skipped by same-scope GoTo as unreachable; AST supports the documented For/ForAll transfers"; Expected = @("6", "15") },
    @{ Name = "qualified-p-member-runtime"; File = "../ast-compile-probe/qualified-p-member-runtime.xps"; Expected = @("Kalle") },
    @{ Name = "archive-api-text-literals"; File = "archive-api-text-literals.xps"; LegacyCompatible = $false; LegacyNote = "the pre-migration source treats Archive API-like text inside a string literal as executable Archive usage; AST honors string literal boundaries"; Expected = @('New Archive("data.7z", True) archive.Password archive.IsEncrypted archive.Create("gzip") archive.AddText') },
    @{ Name = "nested-resume-targets"; File = "../../samples/nested-resume-targets.xps"; Expected = @("outer-before", "middle-before", "middle-handler:7001", "middle-after", "outer-after") },
    @{ Name = "resume-current-next-runtime"; File = "../ast-compile-probe/resume-current-next-runtime.xps"; Expected = @("RESUME_NEXT_RUNTIME=OK") },
    @{ Name = "resume-next-rearm"; File = "../ast-compile-probe/resume-next-rearm.xps"; Expected = @("AFTER_FIRST_ERROR", "AFTER_SECOND_ERROR", "AFTER_THIRD_ERROR", "RESUME_NEXT_REARM=OK") },
    @{ Name = "list-byref-copyback"; File = "../ast-compile-probe/list-byref-copyback.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source rejects List element access; packaged AST-routed d56b84b9 build accepts it"; Expected = @("TAG_EVALUATED_ONCE", "11", "hello!") },
    @{ Name = "list-byref-copyback-error"; File = "../ast-compile-probe/list-byref-copyback-error.xps"; LegacyCompatible = $false; LegacyNote = "reference 394720a6 compiles the List element argument but loses its update when the ByRef callee raises an error; AST preserves the live alias as required by the documented writable-storage contract"; Expected = @("LIST_BYREF_COPYBACK_ERROR=OK") },
    @{ Name = "list-byref-multiple"; File = "../ast-compile-probe/list-byref-multiple.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source compiles but leaves List values unchanged (1, 2); AST ByRef copy-back updates them (11, 22)"; Expected = @("11", "22") },
    @{ Name = "list-byref-shared-alias-runtime"; File = "../ast-compile-probe/list-byref-shared-alias-runtime.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source uses separate List argument temporaries (1, 32, 1); AST aliases the same writable List element (31, 62, 31)"; Expected = @("31", "62", "31") },
    @{ Name = "array-parameter-runtime-next"; File = "../ast-compile-probe/array-parameter-runtime-next.xps"; Expected = @("41:-2:0") },
    @{ Name = "resume-handler-error"; File = "../ast-compile-probe/resume-handler-error.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source emits missing __ls_stmt_after_* labels and unreachable-code diagnostics; AST supports handler-error propagation"; Expected = @("7001", "PROPAGATION_OK") },
    @{ Name = "file-io-portability"; File = "../../samples/file-io-portability.xps"; Expected = @() },
    @{ Name = "increment-compound-operators"; File = "../../samples/increment-compound-operators.xps"; Expected = @("INCREMENT-COMPOUND-OPERATORS=OK") },
    @{ Name = "file-position-reset"; File = "../../samples/file-position-reset.xps"; Expected = @("LOF=5", "SEEK-AFTER-PUT=6", "LOC-AFTER-PUT=5", "SEEK-RESET=1", "RESET-FREEFILE=1", "FILE-POSITION-RESET=OK") },
    @{ Name = "file-text"; File = "../ast-compile-probe/file-text-next.xps"; Expected = @("FILE_TEXT_OK") },
    @{ Name = "file-get"; File = "../ast-compile-probe/file-get-next.xps"; Expected = @("FILE_GET_OK") },
    @{ Name = "file-input-chars"; File = "../ast-compile-probe/file-input-chars-next.xps"; Expected = @("FILE_INPUT_CHARS_OK") },
    @{ Name = "file-lock"; File = "../ast-compile-probe/file-lock-next.xps"; Expected = @("FILE_LOCK_OK") },
    @{ Name = "file-copy-name"; File = "../ast-compile-probe/file-copy-name-next.xps"; LegacyCompatible = $IsWindows; LegacyNote = $(if ($IsWindows) { $null } else { "pre-migration Linux runtime exits because FileCopy does not create the relative destination; observed in Ubuntu Language FullTest runs 1708 and 1711; AST runtime remains covered" }); Expected = @("FILE_COPY_NAME_AST_OK") },
    @{ Name = "file-attributes"; File = "../ast-compile-probe/file-attributes-next.xps"; Expected = @("FILE_ATTRIBUTES_AST_OK") },
    @{ Name = "inline-kill"; File = "../ast-compile-probe/inline-kill-next.xps"; Expected = @("INLINE_KILL_AST_OK") },
    @{ Name = "file-delete-open"; File = "../../samples/file-delete-open-semantics.xps"; Expected = $deleteOpenExpected },
    @{ Name = "file-runtime"; File = "../ast-compile-probe/file-runtime-next.xps"; Expected = @("FILE_RUNTIME_OK") },
    @{ Name = "array-storage-bounds"; File = "../ast-compile-probe/array-storage-bounds.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source rejects Variant-to-Long-array replacement with XPS2001; AST supports compatible array replacement and preserves bounds"; Expected = @("ARRAY_STORAGE_BOUNDS_OK") },
    @{ Name = "application-crypto"; File = "../../samples/application-crypto.xps"; Expected = @("APPLICATION_CRYPTO_OK") },
    @{ Name = "xml-parity"; File = "../ast-compile-probe/xml-parity.xps"; Expected = @("root", "Åsa & Anna", "43", "False", '<root id="43"><child>Åsa &amp; Anna</child></root>', "replaced", "5 &lt; 10 &amp; 20 &gt; 10", "XML_PARITY_OK") },
    @{ Name = "csv-parity"; File = "../ast-compile-probe/csv-parity.xps"; Expected = @("utf-8-bom", "Åsa", "False", "windows-1252", "utf-8-bom", "001", "CSV_PARITY_OK") },
    @{ Name = "json-runtime"; File = "../ast-compile-probe/json-runtime.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source cannot enumerate XPJsonArray with ForAll and exits with 'ForAll requires a list, array, or enumerable value.'; AST supports the documented enumerable runtime behavior"; Expected = @('{"name":"\u00C5sa","values":[7],"active":true}', "Åsa", "Object", "True", "2", "7", "1", "7", "[null,false,3]", "Invalid JSON input.", "JSON array index out of range.") },
    @{ Name = "json-api-parity"; File = "../ast-compile-probe/json-api-parity.xps"; Expected = @('{"name":"\u00C5sa","values":[7],"active":true}', "Åsa", "Object", "True", "2", "7", "1", '{"name":"\u00C5sa","values":[7]}', "Number", "123", "True", "True", "True", "True", "JSON array index out of range.", "Invalid JSON input.") },
    @{ Name = "class-destructor-derived-parity"; File = "../ast-compile-probe/class-destructor-derived-parity.xps"; LegacyCompatible = $false; LegacyNote = "pinned pre-migration compiler 394720a6 rejects the Class Middle Extend Root inheritance syntax with XPS1012; AST supports derived destructor execution"; Expected = @("LEAF", "MIDDLE", "ROOT", "DERIVED_DESTRUCTOR_PARITY_OK") },
    @{ Name = "date-runtime-api"; File = "../ast-compile-probe/date-runtime-api-next.xps"; Expected = @("DATE_RUNTIME_API_OK") },
    @{ Name = "date-builtins"; File = "../ast-compile-probe/date-builtins-next.xps"; Expected = @("DATE_BUILTINS_OK") },
    @{ Name = "date-parts"; File = "../ast-compile-probe/date-parts-next.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration compiler rejects MonthName(month, abbreviate); AST supports the documented optional abbreviation argument"; Expected = @("DATE_PARTS_OK") },
    @{ Name = "date-values"; File = "../ast-compile-probe/date-values-next.xps"; Expected = @("DATE_VALUES_OK") },
    @{ Name = "application-runtime-args"; File = "../../samples/application-runtime-args-copy.xps"; RuntimeArguments = @("alpha", "beta"); Expected = @("LOW=0", "HIGH=1", "TYPE0=STRING", "FIRST0-BEFORE=alpha", "SECOND0-BEFORE=alpha", "TYPE0-AFTER=STRING", "FIRST0-AFTER=123", "SECOND0-AFTER=alpha", "RUNTIME0-AFTER=alpha") },
    @{ Name = "native-scalar-abi"; File = "../../samples/native-scalar-abi.xps"; Expected = @("NATIVE_SCALAR_ABI=OK") },
    @{ Name = "array-sort"; File = "../../samples/array-sort-regression.xps"; Expected = @("ARRAY_SORT_OK") },
    @{ Name = "redim-array"; File = "../ast-compile-probe/redim-array.xps"; Expected = @("2", "9", "9") },
    @{ Name = "redim-preserve-bounds"; File = "../ast-compile-probe/redim-preserve-bounds.xps"; Expected = @("REDIM_PRESERVE_BOUNDS_OK") },
    @{ Name = "redim-preserve-nonzero-lower-bound"; File = "../ast-compile-probe/redim-preserve-nonzero-lower-bound.xps"; Expected = @("REDIM_PRESERVE_NONZERO_LOWER_BOUND_OK") },
    @{ Name = "redim-preserve-multidimensional"; File = "../ast-compile-probe/redim-preserve-multidimensional.xps"; Expected = @("REDIM_PRESERVE_MULTIDIMENSIONAL_OK") },
    @{ Name = "redim-fixed-array-next"; File = "../ast-compile-probe/redim-fixed-array-next.xps"; Expected = @("0", "3", "7", "REDIM_FIXED_ARRAY=OK") },
    @{ Name = "native-unicode-declaration"; File = "../../samples/native-unicode-declaration.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration parser rejects Alias after Unicode; AST supports the declared syntax"; Expected = @("NATIVE-UNICODE-COMPILE-OK") },
    @{ Name = "redim-dynamic-nonzero-runtime"; File = "../ast-compile-probe/redim-dynamic-nonzero-runtime.xps"; Expected = @("REDIM_DYNAMIC_NONZERO_PRESERVE_RUNTIME=OK") },
    @{ Name = "multidimensional-erase-runtime"; File = "../ast-compile-probe/multidimensional-erase-runtime.xps"; LegacyCompatible = $false; LegacyNote = "pinned pre-migration compiler initializes two-dimensional Date arrays to a nonzero value instead of the LotusScript zero date; AST intentionally follows the documented Date default"; Expected = @("MULTIDIMENSIONAL_ERASE_RUNTIME=OK") },
    @{ Name = "dynamic-redim-rank-after-erase-error"; File = "../ast-compile-probe/dynamic-redim-rank-after-erase-error.xps"; LegacyCompatible = $false; LegacyNote = "pinned pre-migration compiler throws during the invalid rank change; AST reports and recovers from the expected runtime error"; Expected = @() },
    @{ Name = "operators-core"; File = "../ast-compile-probe/operators-core.xps"; Expected = @("POW=8", "INTDIV=2", "MOD=2", "XORBOOL=True", "EQVBOOL=True", "IMPBOOL=False", "ANDBITS=0", "ORBITS=15", "XORBITS=255", "LIKE_BINARY=OK", "LIKE_DIGITS=OK", "NOTBITS=-4") },
    @{ Name = "regex-runtime"; File = "../ast-compile-probe/regex-runtime.xps"; LegacyCompatible = $false; LegacyNote = "pinned pre-migration compiler 394720a6 aborts at runtime with 'Array has not been allocated. Use ReDim first.' while materializing RegexMatch results; AST runtime remains checked through CLI and MCP"; Expected = @("REGEX_FULL_MATCH_AND_ANCHORS=OK", "REGEX_NO_MATCH_EMPTY=OK", "REGEX_EMPTY_UNICODE=OK", "REGEX_RUNTIME=OK", "REGEX_MAX_LENGTH=OK") },
    @{ Name = "instrb-runtime"; File = "../ast-compile-probe/instrb-runtime-next.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration InstrB returns character position 2 for the documented byte-position case Åx, while AST returns byte position 3 as specified"; Expected = @("INSTRB_DEFAULT=2", "INSTRB_START=5", "INSTRB_BYTE_POSITION=3", "INSTRB_MISSING=0", "INSTRB_EMPTY=4") },
    @{ Name = "reference-runtime-batch1"; File = "../../samples/reference-runtime-batch1.xps"; Expected = @("INSTRB=3", "LEFTB=abc", "RIGHTB=def", "MIDB=bcd", "STRLEFT=one", "STRLEFTBACK=one/two", "STRRIGHT=two/three", "STRRIGHTBACK=three", "STRTOKEN=two", "LSET=abc  !", "RSET=  abc!", "UCHR=☃", "UNI=65", "CVDATE=2026", "ISLIST=True", "ISUNKNOWN=True", "ISNUMERIC=True", "REGEXVALIDATE=True", "REGEXINVALID=False", "REGEXMATCHV=12,345,7", "REGEXMATCHS=9,88", "B64ENC=RnJlZHJpaw==", "B64DEC=Fredrik") },
    @{ Name = "reference-runtime-batch2"; File = "../../samples/reference-runtime-batch2.xps"; Expected = @("CCUR=12", "FIX_POSITIVE=3", "FIX_NEGATIVE=-3", "FIX_INTEGER=4", "LTRIM=[x ]", "RTRIM=[ x]", "LTRIM_TAB_NEWLINE=True", "RTRIM_TAB_NEWLINE=True", "LTRIM_ALL_WHITESPACE=True", "RTRIM_ALL_WHITESPACE=True", "STRREVERSE=cba", "ASC=65", "STRPOS= 42", "STRNEG=-42", "STRZERO=[ 0]", "NOW_ISDATE=True") },
    @{ Name = "ccur-currency-rounding"; File = "../../samples/ccur-currency-rounding.xps"; LegacyCompatible = $false; LegacyNote = "HCL documents CCur as rounding to four decimal places; the pre-migration compiler preserves additional decimal places"; Expected = @("CCUR_POSITIVE_PRECISION=True", "CCUR_NEGATIVE_PRECISION=True", "CCUR_TIES_TO_EVEN=True", "CCUR_STRING=True", "CCUR_EMPTY=True", "CCUR_CONSTANT=True", "CCUR_CURRENCY_BOUNDARIES=True", "CCUR_TYPE=CURRENCY") },
    @{ Name = "reference-runtime-batch3"; File = "../../samples/reference-runtime-batch3.xps"; LegacyCompatible = $false; LegacyNote = "pinned pre-migration compiler rejects fractional and negative Round places; LotusScript documents conversion of fractional places and rounding left of the decimal, which AST now implements"; Expected = @("ABS_FRACTION=True", "INT_NEGATIVE=-4", "ROUND_DEFAULT=3", "ROUND_DIGITS=True", "ROUND_TIES_TO_EVEN=True", "ROUND_NEGATIVE_PLACES=True", "ROUND_FRACTIONAL_PLACES=True", "FORMAT_DEFAULT=12345", "FORMAT_MASK=012345") },
    @{ Name = "reference-runtime-batch4"; File = "../../samples/reference-runtime-batch4.xps"; Expected = @("BASE64_ENCODE_CHARSET=QQA=", "BASE64_DECODE_CHARSET=A", "TOBASE64_CHARSET=QQA=", "FROMBASE64_CHARSET=A") },
    @{ Name = "reference-runtime-batch5"; File = "../../samples/reference-runtime-batch5.xps"; LegacyExpected = @("TIMER_RANGE=True", "TIMER_TYPE=DOUBLE", "RANDOMIZE_NO_SEED=True", "RND_ZERO_REPEAT=True", "RND_NEGATIVE_REPEAT=True", "RND_POSITIVE_RANGE=True", "RND_NUMERIC_PROMOTION=True", "RND_TYPE=SINGLE"); LegacyNote = "pinned pre-migration compiler reports Timer as Double and platform-dependent seeded Rnd sequences differ; AST remains checked against LotusScript-documented types and deterministic state within its own runtime"; Expected = @("TIMER_RANGE=True", "TIMER_TYPE=SINGLE", "RANDOMIZE_NO_SEED=True", "RND_ZERO_REPEAT=True", "RND_NEGATIVE_REPEAT=True", "RND_POSITIVE_RANGE=True", "RND_SEEDED_SEQUENCE=True", "RND_SEEDED_NEXT=True", "RND_NUMERIC_PROMOTION=True", "RND_TYPE=SINGLE", "RANDOMIZE_EXPLICIT_TIMER_REPLAY=True") },
    @{ Name = "strcompare-runtime"; File = "../ast-compile-probe/strcompare-runtime-next.xps"; LegacyCompatible = $false; LegacyNote = "pinned pre-migration compiler does not provide the documented StrCompare built-in"; Expected = @("STRCOMPARE_EQUAL=0", "STRCOMPARE_ORDER=-1") },
    @{ Name = "multiline-string-literals"; File = "../../samples/multiline-string-literals.xps"; Expected = @("PIPE=first line<LF>second `"quoted`" line<LF>third | pipe", "BRACE=alpha<LF>beta `"quoted`" line<LF>gamma } brace", "SINGLE-PIPE=single `"pipe`" value", "SINGLE-BRACE=single `"brace`" value", "MULTILINE-STRING=OK") },
    @{ Name = "operators-arrays"; File = "../../samples/operators-arrays.xps"; Expected = @("LIKE-DIGITS=OK", "LIKE-QUESTION=OK", "LIKE-RANGE=OK", "LIKE-NEGATE=OK", 'BRACE=Hello "Fredrik"', "BAR=Hello | Fredrik", "LINE-CONTINUE", "POW=64", "INTDIV=2", "MOD=2", "XORBOOL=True", "EQVBOOL=True", "IMPBOOL=False", "ANDBITS=0", "ORBITS=15", "XORBITS=255", "NOTBITS=-4", "TYPEDARRAY=1:4:One|Two|Three|Four", "REDIM=One|Two|Three|Four|Five", "APPEND=1:6:One|Two|Three|Four|Five|Six", "GETINDEX=5", "GETINDEX-MISS-NULL=OK", "EXPLODE=A|a|B|b|B", "UNIQUE=A|B", "SLICE=a|B|b", "SPLICE-REMOVED=a|B", "SPLICE-ARRAY=A|X|Y|b|B") },
    @{ Name = "gosub-parity-audit"; File = "../ast-compile-probe/gosub-parity-audit.xps"; Expected = @("worker", "2", "after") },
    @{ Name = "gosub-error-handler"; File = "../ast-compile-probe/gosub-on-error-goto.xps"; Expected = @("handled", "recovered", "after") },
    @{ Name = "gosub-loop"; File = "../ast-compile-probe/gosub-loop.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source generates invalid labels and unreachable-code diagnostics for GoSub in a For loop; AST supports the documented control flow"; Expected = @("3") },
    @{ Name = "multiple-gosub"; File = "../ast-compile-probe/multiple-gosub.xps"; Expected = @("one", "two", "after") },
    @{ Name = "nested-gosub"; File = "../ast-compile-probe/nested-gosub.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source generates invalid labels and unreachable-code diagnostics for GoSub inside If; AST supports the documented control flow"; Expected = @("worker", "after") },
    @{ Name = "nested-gosub-helper"; File = "../ast-compile-probe/nested-gosub-helper.xps"; Expected = @("outer", "inner", "after") },
    @{ Name = "gosub-resume-next"; File = "../ast-compile-probe/gosub-on-error.xps"; Expected = @("recovered", "after") },
    @{ Name = "gosub-resume-current"; File = "../ast-compile-probe/gosub-resume-current.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration compiler generates missing __ls_stmt_after_* labels for local GoSub On Error GoTo with Resume retry; AST supports the documented retry behavior"; Expected = @("42", "GOSUB_RESUME_CURRENT_OK") },
    @{ Name = "gosub-caller-resume-next"; File = "../ast-compile-probe/gosub-caller-resume-next.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration compiler generates invalid __ls_stmt_after_* labels for caller-owned On Error Resume Next across GoSub; AST implements the LotusScript call-site resume behavior"; Expected = @("CALLER_CONTINUED", "GOSUB_CALLER_RESUME_NEXT_OK") },
    @{ Name = "gosub-caller-resume-next-loop"; File = "../ast-compile-probe/gosub-caller-resume-next-loop.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration caller-owned Resume Next across a failing GoSub inside a numeric For is not validated; AST verifies call-site recovery in both iterations"; Expected = @("2", "2", "GOSUB_CALLER_RESUME_NEXT_LOOP_OK") },
    @{ Name = "gosub-caller-resume-next-for-loop"; File = "../ast-compile-probe/gosub-caller-resume-next-for-loop.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration caller-owned Resume Next across a failing GoSub inside a numeric For is unsupported by generated labels; AST verifies loop continuation"; Expected = @("2", "GOSUB_CALLER_RESUME_NEXT_FOR_LOOP_OK") },
    @{ Name = "gosub-caller-resume-next-forall-loop"; File = "../ast-compile-probe/gosub-caller-resume-next-forall-loop.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration caller-owned Resume Next across a failing GoSub inside ForAll is unsupported by generated labels; AST verifies iteration continuation"; Expected = @("2", "GOSUB_CALLER_RESUME_NEXT_FORALL_LOOP_OK") },
    @{ Name = "goto-on-error-resume-next"; File = "../ast-compile-probe/goto-on-error-resume-next.xps"; Expected = @("11", "GOTO_ON_ERROR_RESUME_NEXT_OK") },
    @{ Name = "goto-on-error-handler"; File = "../ast-compile-probe/goto-on-error-handler.xps"; LegacyCompatible = $false; LegacyNote = "pinned pre-migration compiler fails with invalid __ls_stmt_after_* labels for supported GoTo plus On Error GoTo handler flow"; Expected = @("11", "GOTO_ON_ERROR_HANDLER_OK") },
    @{ Name = "goto-backward-error-handler"; File = "../ast-compile-probe/goto-backward-error-handler.xps"; LegacyCompatible = $false; LegacyNote = "pinned pre-migration compiler does not support backward GoTo inside an If and reports XPS1012"; Expected = @("2", "1", "GOTO_BACKWARD_ERROR_HANDLER_OK") },
    @{ Name = "nested-handler-exit-do"; File = "../ast-compile-probe/nested-handler-exit-do.xps"; LegacyCompatible = $false; LegacyNote = "pinned pre-migration compiler emits invalid generated labels for nested On Error handlers with a GoTo transfer and loop exit"; Expected = @("1", "0", "1", "NESTED_HANDLER_EXIT_DO_OK") },
    @{ Name = "caller-handler-gosub-call"; File = "../ast-compile-probe/caller-handler-gosub-call.xps"; LegacyCompatible = $false; LegacyNote = "pinned pre-migration compiler emits invalid generated labels for caller On Error GoTo propagation across GoSub"; Expected = @("7101", "1", "CALLER_HANDLER_GOSUB_CALL_OK") },
    @{ Name = "on-error-numbered-gosub-loop"; File = "../ast-compile-probe/on-error-numbered-gosub-loop.xps"; LegacyCompatible = $false; LegacyNote = "pinned pre-migration compiler reports unreachable generated control flow for numbered Resume Next inside a GoSub within For"; Expected = @("AFTER-1", "AFTER-2", "2", "NUMBERED_GOSUB_LOOP_OK") },
    @{ Name = "on-error-numbered-exit-forall"; File = "../ast-compile-probe/on-error-numbered-exit-forall.xps"; LegacyCompatible = $false; LegacyNote = "pinned pre-migration compiler cannot enumerate an array expression as ForAll source; AST tests numbered handler loop exit"; Expected = @("0", "1", "NUMBERED_EXIT_FORALL_OK") },
    @{ Name = "resume-label-loop"; File = "../ast-compile-probe/resume-label-loop.xps"; LegacyCompatible = $false; LegacyNote = "pinned pre-migration compiler does not generate valid control flow for a Resume label inside a loop; AST fixture asserts the documented resume target behavior"; Expected = @("11", "2", "RESUME_LABEL_LOOP_OK") },
    @{ Name = "resume-label-for-loop"; File = "../ast-compile-probe/resume-label-for-loop.xps"; LegacyCompatible = $false; LegacyNote = "pinned pre-migration compiler loop Resume-label control flow is not validated; AST verifies label resume within numeric For"; Expected = @("20", "2", "RESUME_LABEL_FOR_LOOP_OK") },
    @{ Name = "resume-label-forall-loop"; File = "../ast-compile-probe/resume-label-forall-loop.xps"; LegacyCompatible = $false; LegacyNote = "pinned pre-migration compiler loop Resume-label control flow is not validated; AST verifies label resume within ForAll"; Expected = @("11", "12", "2", "RESUME_LABEL_FORALL_LOOP_OK") },
    @{ Name = "static-local-baseline"; File = "../ast-compile-probe/static-local-baseline.xps"; Expected = @("1", "2") },
    @{ Name = "forall-list-alias"; File = "../ast-compile-probe/forall-list-alias.xps"; Expected = @("a", "b", "11", "12", "one:BLUE", "two:GREEN", "a", "a", "b", "b", "12", "13", "5", "1", "2", "2") },
    @{ Name = "list-membership-baseline"; File = "../ast-compile-probe/list-membership-baseline.xps"; Expected = @("True", "False") },
    @{ Name = "list-erase"; File = "../ast-compile-probe/list-erase.xps"; Expected = @("False", "True", "False", "first", "1", "False", "False", "LIST_ERASE_OK") },
    @{ Name = "include-nested-relative-and-bare"; File = "../ast-compile-probe/mcp-include-case/app/sub/main.xps"; PreserveReferenceSourceTree = $true; Expected = @("42") },
    @{ Name = "include-absolute-path"; SourcePath = $absoluteIncludeMain; Expected = @("84") },
    @{ Name = "if-layouts"; File = "../../samples/if-layouts.xps"; Expected = @(
        "SINGLE_VALUE=KALLE", "SINGLE_IF_ELSE=1", "SINGLE_IF_ELSE_FALSE=2", "SINGLE=OK",
        "SINGLE_ELSE=OK", "STRING_ELSE=OK", "INLINE_ERROR=OK", "COMMENTED_BLOCK_THEN=OK",
        "BLOCK=OK", "MULTILINE_ELSEIF=OK", "SPLIT_THEN=OK", "SPLIT_ELSEIF=OK",
        "INLINE_ELSEIF=OK", "DATE_SINGLE=OK"
    ) },
    @{ Name = "type-array-member-index"; File = "../ast-compile-probe/type-array-member-index.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source rejects ReDim on Type-array members; AST adds member access and multidimensional indexing"; Expected = @("42") },
    @{ Name = "type-array-fixed-multidimensional"; File = "../ast-compile-probe/type-array-fixed-multidimensional.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source rejects Type-array member indexing; AST adds fixed and multidimensional member access"; Expected = @("1", "2", "22", "33") },
    @{ Name = "type-array-redim-option-base"; File = "../ast-compile-probe/type-array-redim-option-base.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source rejects ReDim on Type-array members; AST adds this behavior"; Expected = @("1", "3") },
    @{ Name = "type-visibility-fixed-bounds-option-base"; File = "../../samples/type-visibility-fixed-bounds-option-base.xps"; Expected = @("1", "3", "1", "2") },
    @{ Name = "type-value-copy"; File = "../../samples/type-value-copy.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source aliases Type values on assignment, contrary to language-reference.md value-copy contract"; Expected = @("FIRST=Changed:99", "SECOND=Alice:40") },
    @{ Name = "type-nested-value-copy"; File = "../../samples/type-nested-value-copy.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source rejects ReDim on nested Type-array members; AST supports deep value copies across nested arrays"; Expected = @("NAME=Fredrik", "CITY=Linkoping", "CODE=A", "VALUE=10") },
    @{ Name = "module-nested-type-value-copy"; File = "../../samples/module-nested-type-value-copy.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source rejects indexing Type-array members; AST supports module-level deep value copies"; Expected = @("Original", "Stockholm", "11122", "10", "20", "Stockholm") },
    @{ Name = "type-byval-copy"; File = "../../samples/type-byval-copy.xps"; LegacyCompatible = $false; LegacyNote = "pre-migration source passes Type ByVal parameters by reference, contrary to language-reference.md copy semantics"; Expected = @("10") }
)

$missingLegacyNotes = @($tests | Where-Object {
    $_.LegacyCompatible -eq $false -and [string]::IsNullOrWhiteSpace($_.LegacyNote)
})
if ($missingLegacyNotes.Count -gt 0) {
    throw "Every AST-only compatibility fixture must explain its pre-migration exclusion: $($missingLegacyNotes.Name -join ', ')"
}

if (-not [string]::IsNullOrWhiteSpace($OnlyName)) {
    $tests = @($tests | Where-Object { $_.Name -eq $OnlyName })
    if ($tests.Count -ne 1) { throw "Expected one compatibility fixture named '$OnlyName'; found $($tests.Count)." }
}

if ($SectionSize -lt 1) { throw "SectionSize must be positive; received $SectionSize." }
$sectionCount = [int][Math]::Ceiling($tests.Count / [double]$SectionSize)
if ($ListSections) {
    Write-Output "AST_COMPATIBILITY_SECTION_COUNT=$sectionCount"
    return
}
if ($Section -lt 0 -or $Section -gt $sectionCount) {
    throw "Section must be zero (all fixtures) or between 1 and $sectionCount; received $Section."
}
if ($Section -gt 0) {
    $allCount = $tests.Count
    $firstIndex = ($Section - 1) * $SectionSize
    $tests = @($tests | Select-Object -Skip $firstIndex -First $SectionSize)
    Write-Output "BEGIN AST compatibility section $Section/$sectionCount ($($tests.Count) fixtures of $allCount)"
}

New-Item -ItemType Directory -Force -Path $outRoot | Out-Null
$referenceMatchedCount = 0

foreach ($test in $tests) {
    Write-Host "BEGIN AST_COMPATIBILITY_FIXTURE fixture=$($test.Name)"
    $source = if ($test.SourcePath) { [System.IO.Path]::GetFullPath($test.SourcePath) } else { [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot $test.File)) }
    if ($test.Name -in @("file-copy-name", "file-attributes", "inline-kill", "file-delete-open", "file-runtime")) {
        $sourceContext = Join-Path $outRoot "source-context-$($test.Name)"
        New-Item -ItemType Directory -Force -Path $sourceContext | Out-Null
        $isolatedSource = Join-Path $sourceContext (Split-Path -Leaf $source)
        Copy-Item -LiteralPath $source -Destination $isolatedSource -Force
        $source = $isolatedSource
    }
    $expected = @($test.Expected)
    $runtimeArguments = @($test.RuntimeArguments)
    $publishedActual = $null
    if ($publishedCompiler -and $test.LegacyCompatible -ne $false) {
        if ($publishedCompiler.EndsWith(".dll", [StringComparison]::OrdinalIgnoreCase) -and $test.Name -notin @("file-attributes", "inline-kill", "file-delete-open", "file-runtime")) {
            $referenceOutputName = "reference-" + $test.Name
            if ($IsWindows) { $referenceOutputName += ".exe" }
            $referenceOutput = Join-Path $outRoot $referenceOutputName
            $referenceSourceDirectory = Join-Path $outRoot "reference-source-$($test.Name)"
            New-Item -ItemType Directory -Force -Path $referenceSourceDirectory | Out-Null
            $referenceSourceArgument = Split-Path -Leaf $source
            if ($test.PreserveReferenceSourceTree) {
                $referenceTree = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "../ast-compile-probe/mcp-include-case"))
                $referenceSourceArgument = [System.IO.Path]::GetRelativePath($referenceTree, $source)
                if ($referenceSourceArgument.StartsWith("..$([System.IO.Path]::DirectorySeparatorChar)", [StringComparison]::Ordinal) -or [System.IO.Path]::IsPathRooted($referenceSourceArgument)) {
                    throw "Reference source is outside the preserved tree for $($test.Name): $source"
                }
                Copy-Item -Path (Join-Path $referenceTree '*') -Destination $referenceSourceDirectory -Recurse -Force
            } else {
                $referenceSource = Join-Path $referenceSourceDirectory $referenceSourceArgument
                Copy-Item -LiteralPath $source -Destination $referenceSource -Force
            }
            $referenceCompileArguments = @('compile', $referenceSourceArgument, '-o', $referenceOutput)
            $referenceCompile = Invoke-BoundedReferenceCompiler $publishedCompiler $referenceCompileArguments $referenceSourceDirectory 120000
            if ($referenceCompile.ExitCode -ne 0) {
                throw "Reference compiler failed to compile $($test.Name), exit code $($referenceCompile.ExitCode)`n$($referenceCompile.Output)"
            }
            $referenceAssembly = if (Test-Path -LiteralPath $referenceOutput -PathType Leaf) {
                $referenceOutput
            } else {
                Join-Path $referenceOutput 'Generated.dll'
            }
            if (-not (Test-Path -LiteralPath $referenceAssembly)) {
                throw "Reference compiler produced no executable for $($test.Name).`n$($referenceCompile.Output)"
            }
            $referenceWorkingDirectory = if ($test.Name -in @("file-copy-name", "file-attributes", "inline-kill", "file-delete-open", "file-runtime")) {
                $referenceSourceDirectory
            } elseif ($referenceAssembly -eq $referenceOutput) {
                $outRoot
            } else {
                $referenceOutput
            }
            $referenceRun = Invoke-BoundedReferenceCompiler $referenceAssembly $runtimeArguments $referenceWorkingDirectory
        } else {
            $publishedArgs = @('run', $source, '--no-daemon')
            if ($runtimeArguments.Count -gt 0) { $publishedArgs += @('--Args', ($runtimeArguments -join ' ')) }
            $referenceRun = Invoke-BoundedReferenceCompiler $publishedCompiler $publishedArgs $root
        }
        $publishedLines = @($referenceRun.Output -split "`r?`n")
        if ($referenceRun.ExitCode -ne 0) {
            throw "Reference compiler failed: fixture=$($test.Name) source=$source exit code $($referenceRun.ExitCode)`n$($publishedLines -join "`n")"
        }
        $publishedActual = @($publishedLines |
            ForEach-Object { "$_".TrimEnd() } |
            Where-Object { $_ -and $_ -notmatch '^XPScript version ' })
        $legacyExpected = if ($test.LegacyExpected) { @($test.LegacyExpected) } else { $expected }
        $legacyComparedOutput = if ($test.LegacyExpected) { @($publishedActual | Where-Object { $_ -notmatch '^(RND_SEEDED_SEQUENCE|RND_SEEDED_NEXT|RANDOMIZE_EXPLICIT_TIMER_REPLAY)=' }) } else { $publishedActual }
        if (($legacyComparedOutput -join "`n") -cne ($legacyExpected -join "`n")) {
            throw "Reference compiler output mismatch for $($test.Name). Expected [$($legacyExpected -join ', ')] but got [$($legacyComparedOutput -join ', ')]"
        }
        Write-Host "LEGACY_COMPAT=OK fixture=$($test.Name)"
        $referenceMatchedCount++
    } elseif ($publishedCompiler) {
        $reason = if ($test.LegacyNote) { " reason=`"$($test.LegacyNote)`"" } else { "" }
        Write-Host "LEGACY_REFERENCE_NOT_APPLICABLE fixture=$($test.Name)$reason"
    }
    $output = Join-Path $outRoot $test.Name
    if ($IsWindows) { $output += ".exe" }
    $compile = Invoke-BoundedProcess 'dotnet' @($compiler, 'ast-compile', $source, '-o', $output, '--debug') $root 180000 "AST compile fixture=$($test.Name) source=$source"
    if ($compile.ExitCode -ne 0) {
        throw "AST compilation failed: fixture=$($test.Name) source=$source exit=$($compile.ExitCode)`nstdout:`n$($compile.Output)`nstderr:`n$($compile.Error)"
    }
    if ($compile.Output) { Write-Host $compile.Output.TrimEnd() }
    if ($compile.Error) { Write-Host $compile.Error.TrimEnd() }

    $generated = Join-Path $output "Generated.dll"
    if (-not (Test-Path $generated)) { throw "AST compilation produced no executable: fixture=$($test.Name) source=$source expected=$generated" }
    $runtimeWorkingDirectory = if ($test.Name -in @("file-copy-name", "file-attributes", "inline-kill", "file-delete-open", "file-runtime")) {
        Split-Path -Parent $source
    } else {
        $root
    }
    $runtimeFailure = $null
    try {
        $runtime = Invoke-BoundedProcess 'dotnet' (@($generated) + $runtimeArguments) $runtimeWorkingDirectory 60000 "AST runtime fixture=$($test.Name) source=$source"
        if ($runtime.ExitCode -ne 0) {
            $runtimeFailure = "exit code $($runtime.ExitCode)`nstdout:`n$($runtime.Output)`nstderr:`n$($runtime.Error)"
        }
    } catch {
        $runtimeFailure = $_.Exception.Message
    }
    if ($runtimeFailure) {
        $previousRuntimeDebug = $env:XPSCRIPT_RUNTIME_DEBUG
        $env:XPSCRIPT_RUNTIME_DEBUG = '1'
        try {
            $debugRuntime = Invoke-BoundedProcess 'dotnet' (@($generated) + $runtimeArguments) $runtimeWorkingDirectory 60000 "AST debug runtime replay fixture=$($test.Name) source=$source"
            $debugReplay = "exit code $($debugRuntime.ExitCode)`nstdout:`n$($debugRuntime.Output)`nstderr:`n$($debugRuntime.Error)"
        } catch {
            $debugReplay = $_.Exception.Message
        } finally {
            $env:XPSCRIPT_RUNTIME_DEBUG = $previousRuntimeDebug
        }
        throw "AST program failed: fixture=$($test.Name) source=$source`n$runtimeFailure`n--debug runtime replay --`n$debugReplay"
    }
    if ($runtime.Error) { Write-Host $runtime.Error.TrimEnd() }
    $actual = @($runtime.Output -split "`r?`n" | ForEach-Object { "$($_)".TrimEnd() } | Where-Object { $_ -ne '' })
    if (($actual -join "\n") -cne ($expected -join "\n")) {
        throw "Output mismatch: fixture=$($test.Name) source=$source. Expected [$($expected -join ', ')] but got [$($actual -join ', ')]"
    }
    if ($publishedActual) {
        $legacyComparableActual = @($actual | Where-Object { $_ -notmatch '^(TIMER_TYPE|RND_SEEDED_SEQUENCE|RND_SEEDED_NEXT|RANDOMIZE_EXPLICIT_TIMER_REPLAY)=' })
        $legacyComparablePublished = @($publishedActual | Where-Object { $_ -notmatch '^(TIMER_TYPE|RND_SEEDED_SEQUENCE|RND_SEEDED_NEXT|RANDOMIZE_EXPLICIT_TIMER_REPLAY)=' })
        if (($legacyComparableActual -join "`n") -cne ($legacyComparablePublished -join "`n")) {
            throw "Published/AST runtime mismatch: fixture=$($test.Name) source=$source. Published [$($legacyComparablePublished -join ', ')] but AST [$($legacyComparableActual -join ', ')]"
        }
        if ($test.LegacyExpected) { Write-Host "DOCUMENTED_LEGACY_DIFFERENCE=OK fixture=$($test.Name) excluded=TIMER_TYPE,RND_SEQUENCE" }
    }
    Write-Host "END AST_COMPATIBILITY_FIXTURE fixture=$($test.Name) source=$source"
}

$baselineSummary = if ($publishedCompiler) { "; matched $referenceMatchedCount legacy-compatible fixtures to pre-migration compiler $publishedCompiler" } else { " against checked-in output expectations" }
Write-Host "AST compatibility baseline passed: $($tests.Count) deterministic programs compiled and executed through AST$baselineSummary."
if ($Section -gt 0) {
    Write-Output "AST_COMPATIBILITY_SECTION_PASSED=$Section/$sectionCount fixtures=$($tests.Count)"
    Write-Output "END AST compatibility section $Section/$sectionCount"
}
