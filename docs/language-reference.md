# XPScript language and built-in command reference

This is the primary reference for XPScript language statements, operators, built-in functions, file/console/process commands, native declarations and compiler CLI options. Runtime objects such as HTTP, JSON, databases, AI, UI and web state are indexed in [Runtime API reference](api-reference.md).

Every row has a command title, syntax, parameter description, short behavior description and a complete `.xps` example that can be copied and compiled.

## Quick navigation

- [Declarations and procedures](#declarations-and-procedures)
- [Source files](#source-files)
- [Control flow and errors](#control-flow-and-errors)
- [Operators](#operators)
- [Arrays and lists](#arrays-and-lists)
- [Conversion and inspection](#conversion-and-inspection)
- [Strings and text](#strings-and-text)
- [Regular expressions and encoding](#regular-expressions-and-encoding)
- [Math and date/time](#math-and-datetime)
- [File and filesystem](#file-and-filesystem)
- [Console, environment and process](#console-environment-and-process)
- [Classes, types and properties](#classes-types-and-properties)
- [Native and managed interop](#native-and-managed-interop)
- [Compiler CLI](#compiler-cli)

## Identifier scopes and reserved names

XPScript resolves identifiers by syntactic scope. Language keywords such as `If`, `Class`, `Function`, and `End` are syntax and cannot be reused where the grammar requires an identifier. Names beginning with `__` are reserved for compiler-generated state. Runtime type names are reserved only for declarations that would collide with generated/runtime types, and runtime value identifiers such as `Application` and `Body` are reserved where they denote the built-in runtime value.

Runtime function names are not globally reserved identifiers. An unqualified call such as `JsonParse(text)`, `SHA256(text)`, or `StrLeftBack(text, 2)` can resolve to the corresponding runtime function, while the same spelling remains legal for a class member when the grammar permits it. The receiver determines which member `item.JsonParse(...)` calls. This also applies when `item.JsonParse()` uses the member's Optional defaults.

A field and a method may share a name in a class. With a declared class receiver, `item.JsonParse` accesses the field and `item.JsonParse(...)` calls the method. Inside that function, assignment to the bare function name still sets its return value. Use `Me.JsonParse` to access the field there.

This distinction also applies to properties, methods, parameters, locals, enum members, and symbols in different classes: sharing a spelling with a runtime API does not by itself reserve that spelling. Only actual syntax keywords and compiler/runtime names with a real declaration-scope collision are restricted. Enum members may use names such as `Application` and `Body`; qualify the enum value with its type, such as `ReservedValueScope.Application`, to select the enum member.

## Source files

Use `Include "path.xps"` on its own line to combine another XPscript source file with the current source. An absolute path is accepted. Otherwise, the path is resolved from the directory containing the file with the `Include` directive: a bare filename means that same directory, and one or more leading `../` segments move up from it. Included files can include other files, and a file is expanded only once per compilation. Prefer relative paths when the same project should build on multiple platforms. `[Compile:folder]` is not supported; use `Include` to compose a multi-file program.

An apostrophe starts a comment outside a string literal. A line-start `Rem` (optionally after whitespace or a statement separator) also starts a comment. `Rem` must be followed by whitespace or the end of the line so it remains distinct from identifiers such as `Remember`. The current AST compiler supports this form. The independent pre-migration 0.9.3 source baseline rejects it; the packaged executable labelled 0.9.3 is AST-routed and is not evidence of legacy support.

## Numeric literals

Integer size literals may use the case-insensitive suffixes `kb`, `mb`, and `gb`. They multiply the preceding integer by 1024, 1024², or 1024³ and produce a `Long`; for example, `100mb` is `104857600`. Decimal values cannot use these suffixes, and a value that overflows `Long` is rejected by the compiler. Integral literals and `Integer`/`Long` values use the AST runtime's 64-bit representation. `TypeName` therefore reports `LONG` for them; `CInt` produces a 32-bit runtime value and reports `INTEGER`.

## Declarations and procedures

| Command | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `Option Declare` | `Option Declare` | none | Requires variables to be declared before use. | [core-language.xps](../samples/core-language.xps) |
| `Option Base` | `Option Base 0` or `Option Base 1` | `0` or `1`: default lower array bound. | Sets the implicit lower bound for arrays. | [type-array-option-base.xps](../samples/type-array-option-base.xps) |
| `Option Charset` | `Option Charset "utf-8"` | A .NET charset name or supported alias. | Selects runtime byte/text-file encoding and source decoding when no BOM is present. Defaults to UTF-8. Common aliases include `latin-1`, `iso-8859-1`, and `windows-1252`; .NET code-page encodings are supported. UTF-8, UTF-16, or UTF-32 BOMs take precedence only for decoding source bytes; an explicit `Option Charset` still controls runtime byte operations. Each included source file is decoded using its own directive or BOM. Invalid bytes are reported as source-encoding diagnostics. | [UTF-8 source fixture](../tests/ast-compile-probe/option-charset-utf8.xps), [Latin-1 source fixture](../tests/ast-compile-probe/option-charset-latin1.xps), [Windows-1252 source fixture](../tests/ast-compile-probe/option-charset-windows1252.xps), [source decoding and BOM probe](../tests/ast-compile-probe/option-charset-source-encoding.ps1) |
| `DefInt` | `DefInt A-Z` | letter range. | Sets the default type for matching local, `Static` and array declarations, function results and native declarations when `As Type` is omitted. Untyped scalar procedure parameters remain Variant-compatible under the default-ByRef calling convention. Explicit `As Type` takes precedence. | [DefType regressions](../tests/ast-compile-probe/deftype-runtime-parity.xps) |
| `Dim` | Inside a procedure: `Dim name As Type [, name As Type ...]`; module scalar: `Dim name As Type [= expression]`; module array: `Dim values() As Type` | variable `name` and optional `Type`. | Declares local variables; each comma-separated variable can have its own type and initializer. At module scope, an unqualified declaration is private. A scalar module initializer runs once in declaration order before the entry procedure, may call a module function, and must produce a value compatible with its declared type. Supported scalar call, name, unary and binary expressions retain typed storage; incompatible function results are diagnosed. Typed Notes module fields retain typed storage when initialized by an explicit `As New NotesSession(notesIniPath)` constructor, or by a factory call or member/property expression whose result exactly matches the declared Notes type, for example `Dim session As New NotesSession("notes.ini")`, `Dim name As NotesName = session.CreateName("CN=Module/OU=AST/O=Example")` or `Dim userName As NotesName = session.UserNameObject`; a mismatched result is diagnosed. Parameterless `As New NotesSession()` remains on the compatibility storage path because runtime autodetection can return the Notes Nothing sentinel. These AST behaviors extend beyond the preserved 0.9.3 compiler. `Dim values() As Long` declares a private dynamic array. | [multiple local declarations](../samples/local-multiple-declarations.xps), [module initializer](../samples/module-initializer-function-call.xps), [Notes module initializer](../tests/ast-compile-probe/notes-session-identity.xps), [module array regression](../tests/ast-compile-probe/module-array-default-private-next.xps) |
| `Static` | `Static name As Type [, name As Type ...]` | local variable name/type. | Declares procedure-local persistent state. The current compiler supports scalar declarations without initializers; see [AST emission](ast-csharp-emitter.md). | [language-extensions.xps](../samples/language-extensions.xps) |
| `Public` | `Public name As Type [= expression]` | module variable name/type. | Declares module-visible state. A scalar initializer runs once in declaration order before the entry procedure and may call a module function; this AST behavior extends beyond the preserved 0.9.3 compiler. | [module initializer](../samples/module-initializer-function-call.xps), [module-object-references.xps](../samples/module-object-references.xps) |
| `Private` | `Private name As Type [= expression]` | module variable name/type. | Declares module-private state. A scalar initializer runs once in declaration order before the entry procedure and may call a module function; this AST behavior extends beyond the preserved 0.9.3 compiler. | [module initializer](../samples/module-initializer-function-call.xps), [xpai.xps](../samples/xpai.xps) |
| `Sub` | `Sub Name(parameters) ... End Sub` | procedure name and parameters. | Declares a procedure with no return value. | [functions.xps](../samples/functions.xps) |
| `Function` | `Function Name(parameters) As Type ... End Function` | name, parameters, return type. | Declares a value-returning procedure. | [functions.xps](../samples/functions.xps) |
| `Call` | `Call Procedure(arguments)` | procedure arguments. | Calls a procedure and discards a return value. | [functions.xps](../samples/functions.xps) |
| `Exit Sub` | `Exit Sub` | none | Returns immediately from the current Sub. | [statement-layout-audit.xps](../samples/statement-layout-audit.xps) |
| `Exit Function` | `Exit Function` | none | Returns immediately from the current Function using its current return value. Assigning to the function name stores that value and continues execution; reaching `End Function` returns it too. | [statement-layout-audit.xps](../samples/statement-layout-audit.xps) |
| `ByRef` | `ByRef name As Type` | parameter name/type. | Passes the parameter by reference. | [functions.xps](../samples/functions.xps) |
| `ByVal` | `ByVal name As Type` | parameter name/type. | Passes the parameter by value/copy semantics. | [byval-copy-semantics.xps](../samples/byval-copy-semantics.xps) |
| `Optional` | `Optional name As Type = value` | parameter and default value. | Declares an optional procedure parameter. | [functions.xps](../samples/functions.xps) |
| line continuation `_` | `expression _` | trailing underscore on a continued physical line. | Continues supported expressions, argument lists and declarations. | [statement-layout-audit.xps](../samples/statement-layout-audit.xps) |

Procedure parameters default to `ByRef`. A writable argument aliases its caller storage; passing the same writable location to multiple parameters preserves that shared alias. An expression argument is evaluated into temporary parameter storage, so assignments to that parameter do not copy back to the expression. Use `ByVal` when value passing is intended. The executable [default-ByRef expression regression](../samples/function-not-byref-regression.xps) covers function calls with literal and array-expression arguments.

Inside a procedure, each comma-separated local is a separate declarator and
can have its own type. For example, `Dim name As String, enabled As Boolean`
declares a String and a Boolean. A local `Dim` declarator may also have an
initializer, including when several variables share the statement.

`Date` is the XPscript date/time value type and can carry both calendar date
and time. `DateTime` is an alias for the same value type. `CDate(...)`,
`Date()`, and `Now()` return this value; `TypeName` reports `DATE`.

## Control flow and errors

| Command | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `If` | `If condition Then ... End If` | Boolean/coercible `condition`. | Executes a conditional branch. | [core-language.xps](../samples/core-language.xps) |
| `ElseIf` | `ElseIf condition Then` | branch condition. | Adds another conditional branch. | [core-language.xps](../samples/core-language.xps) |
| `Else` | `Else` | none | Adds fallback branch. | [core-language.xps](../samples/core-language.xps) |
| `Select Case` | `Select Case value ... End Select` | expression to match. | Multi-branch selection. | [core-language.xps](../samples/core-language.xps) |
| `Case` | `Case value` or `Case Else` | match expression/range or fallback. | Defines one Select Case branch. | [core-language.xps](../samples/core-language.xps) |
| `For` / `Next` | `For i = start To finish [Step step] ... Next` | loop variable, start, finish, optional step. | Numeric loop. `Exit For` exits the nearest enclosing `For`, including from inside a nested loop. | [exit-for.xps](../tests/ast-compile-probe/exit-for.xps) |
| `ForAll` | `ForAll item In collection ... End ForAll` | item variable and supported iterable. | Iterates one-dimensional arrays, Lists and enumerable runtime values, including `XPJsonArray`. Multidimensional arrays yield one row array per first-dimension index; remaining dimensions form columns in row-major order. A non-array Variant is one item. `Exit ForAll` exits the nearest enclosing `ForAll`, including from inside a nested loop. | [exit-forall.xps](../tests/ast-compile-probe/exit-forall.xps) |
| `Do` / `Loop` | `Do ... Loop` | none. | Repeats until exited or its condition form ends. `Exit Do` exits the nearest enclosing `Do` loop, including from inside a nested loop. | [exit-do.xps](../tests/ast-compile-probe/exit-do.xps) |
| `Do While` | `Do While condition ... Loop` | loop condition. | Repeats while condition is true. | [statement-layout-audit.xps](../samples/statement-layout-audit.xps) |
| `Do Until` | `Do Until condition ... Loop` | loop condition. | Repeats until condition becomes true. | [statement-layout-audit.xps](../samples/statement-layout-audit.xps) |
| `While` / `Wend` | `While condition ... Wend` | loop condition. | Legacy-style while loop. | [statement-layout-audit.xps](../samples/statement-layout-audit.xps) |
| `GoTo` | `GoTo label` | label in current procedure. | Jumps to a label. | [core-language.xps](../samples/core-language.xps) |
| `GoSub` | `GoSub label` | label in current procedure. | Calls a label block and returns with `Return`. The AST compiler lowers label blocks to generated local helpers, preserving access to the calling procedure's locals. Prefer a Sub or Function for new code. See [GoSub lowering](ast-gosub-lowering.md). | [core-language.xps](../samples/core-language.xps) |
| `Return` | `Return` | none | Returns from a GoSub label block to the calling statement. | [core-language.xps](../samples/core-language.xps) |
| `On Error GoTo` | `On Error GoTo label` or `On Error number GoTo label` | optional error number and handler label. | Installs a fallback handler or a handler for one error number. A matching numbered handler takes precedence over the fallback. | [core-language.xps](../samples/core-language.xps), [on-error-numbered.xps](../tests/ast-compile-probe/on-error-numbered.xps) |
| `On Error Resume Next` | `On Error Resume Next` | none | Continues at the next statement after runtime errors. | [nested-resume-targets.xps](../samples/nested-resume-targets.xps) |
| `Resume` | `Resume [Next|label]` | optional resume target. | Resumes after a handled error. | [nested-resume-targets.xps](../samples/nested-resume-targets.xps) |
| `Error` | `Error number [, description]` | error number and optional description. | Raises an XPScript runtime error. | [core-language.xps](../samples/core-language.xps) |
| `Err` | `Err` | none | Returns current runtime error number. | [nested-resume-targets.xps](../samples/nested-resume-targets.xps) |
| `Error$` | `Error$` | none | Returns current runtime error description. | [nested-resume-targets.xps](../samples/nested-resume-targets.xps) |
| `Erl` | `Erl` | none | Returns physical source line for the active error context. | [erl-physical-source-line.xps](../samples/erl-physical-source-line.xps) |
| `With` | `With object ... End With` | object/value expression. | Shortens repeated member access. | [language-extensions.xps](../samples/language-extensions.xps) |

## Operators

| Command | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| arithmetic | `+ - * / \ Mod ^` | numeric operands; `Integer` and `Long` arithmetic uses 64-bit values, including native `Int32` values exposed as XPscript `Integer`/`Long`; `^` accepts integer/floating combinations and returns `Double`; `+` also follows XPScript forgiving coercion rules. | Performs arithmetic. | [operators-arrays.xps](../samples/operators-arrays.xps) |
| concatenation `&` | `left & right` | values converted to text. | Concatenates text. | [hello.xps](../demo/console/hello.xps) |
| comparisons | `= <> < <= > >=` | compatible values. | Compares values. | [date-comparisons-valid.xps](../samples/date-comparisons-valid.xps) |
| `Like` | `text Like pattern` | text and wildcard pattern. | Matches `*` (any sequence), `?` (one character), `#` (one digit) and bracket character classes such as `[a-z]` or `[!0-9]`. Matching is case-sensitive by default; `Option Compare NoCase` makes it case-insensitive. | [operators-arrays.xps](../samples/operators-arrays.xps) |
| object identity `Is` | `left Is right` | object references. | Tests reference identity. | [module-object-references.xps](../samples/module-object-references.xps) |
| `And` | `a And b` | Boolean/coercible operands. | Logical AND. | [core-language.xps](../samples/core-language.xps) |
| `Or` | `a Or b` | Boolean/coercible operands. | Logical OR. | [core-language.xps](../samples/core-language.xps) |
| `Not` | `Not value` | Boolean/coercible operand. | Logical negation. | [core-language.xps](../samples/core-language.xps) |
| `Xor` | `a Xor b` | Boolean operands. | Exclusive OR. | [compatibility.xps](../samples/compatibility.xps) |
| `Eqv` | `a Eqv b` | Boolean operands. | Logical equivalence. | [compatibility.xps](../samples/compatibility.xps) |
| `Imp` | `a Imp b` | Boolean operands. | Logical implication. | [compatibility.xps](../samples/compatibility.xps) |

## Arrays and lists

Array-consuming operations normalize an object reference whose value is `Nothing` to a one-element String array containing `""`. `IsArray(Nothing)` remains `False` because the original value is still `Nothing`, not an allocated array.

| Command | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `ReDim` | `ReDim array(bounds)` | dynamic array and bounds. | Allocates/resizes array. The first ReDim sets the rank, which remains fixed after Erase; later ReDim can change bounds but not rank. | [operators-arrays.xps](../samples/operators-arrays.xps), [dynamic-redim-rank-after-erase-error.xps](../tests/ast-compile-probe/dynamic-redim-rank-after-erase-error.xps) |
| `ReDim Preserve` | `ReDim Preserve array(bounds)` | array and new bounds. | Resizes while preserving supported values. | [operators-arrays.xps](../samples/operators-arrays.xps) |
| `Erase` | `Erase array`, `Erase list`, `Erase list(tag)` | array, List, or keyed List element. | Clears/deallocates array storage, clears a List, or removes one tag. Fixed and dynamic declared arrays support Erase across ranks, preserving bounds and element defaults; declared Lists support whole-list and keyed Erase. Multidimensional `ReDim Preserve` supports changing the final dimension while preserving overlapping values. | [operators-arrays.xps](../samples/operators-arrays.xps), [redim-array.xps](../tests/ast-compile-probe/redim-array.xps), [multidimensional-erase-runtime.xps](../tests/ast-compile-probe/multidimensional-erase-runtime.xps), [redim-preserve-multidimensional.xps](../tests/ast-compile-probe/redim-preserve-multidimensional.xps), [lists-classes.xps](../samples/lists-classes.xps) |
| `LBound` | `LBound(array [, dimension])` | array and optional dimension. | Returns lower bound. | [operators-arrays.xps](../samples/operators-arrays.xps) |
| `UBound` | `UBound(array [, dimension])` | array and optional dimension. | Returns upper bound. | [operators-arrays.xps](../samples/operators-arrays.xps) |
| `Array` | `Array(value1, value2, ...)` | values. | Creates Variant array. | [operators-arrays.xps](../samples/operators-arrays.xps) |
| `Join` | `Join(array [, delimiter])` | array and optional delimiter. | Joins array values into text. | [operators-arrays.xps](../samples/operators-arrays.xps) |
| `Implode` | `Implode(array [, delimiter])` | array and optional delimiter. | Alias for Join. | [operators-arrays.xps](../samples/operators-arrays.xps) |
| `Split` | `Split(text [, delimiter [, count [, compMethod]]])` | text, optional delimiter, count, and comparison mode. | Splits text into an array. | [compatibility.xps](../samples/compatibility.xps) |
| `Explode` | `Explode(text [, delimiter])` | text and optional delimiter. | Splits text into array. | [operators-arrays.xps](../samples/operators-arrays.xps) |
| `ArrayAppend` | `ArrayAppend(array, value)` | array and value. | Appends a value using array helper semantics. | [operators-arrays.xps](../samples/operators-arrays.xps) |
| `ArrayGetIndex` | `ArrayGetIndex(array, value)` | array and search value. | Finds matching index. | [operators-arrays.xps](../samples/operators-arrays.xps) |
| `ArrayUnique` | `ArrayUnique(array)` | array. | Returns values without duplicates. | [operators-arrays.xps](../samples/operators-arrays.xps) |
| `ArraySlice` | `ArraySlice(array, start [, count])` | array, start, optional count. | Returns slice. | [operators-arrays.xps](../samples/operators-arrays.xps) |
| `ArraySplice` | `ArraySplice(array, start, count [, replacement])` | array, range, optional replacement. | Removes/replaces range. | [operators-arrays.xps](../samples/operators-arrays.xps) |
| `IsElement` | `IsElement(list(tag))` | keyed list element. | Tests whether a List tag exists without reading its value. Current compiler supports declared Lists; see [AST emission](ast-csharp-emitter.md). | [lists-classes.xps](../samples/lists-classes.xps) |
| `ListTag` | `ListTag(alias)` | ForAll List alias. | Returns the current element's tag. | [lists-classes.xps](../samples/lists-classes.xps) |

## Conversion and inspection

| Command | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `CStr` | `CStr(value)` | value. | Converts to String. An object reference whose value is `Nothing` converts to `""`. | [general-dim-is-nothing.xps](../samples/general-dim-is-nothing.xps) |
| `CByte` | `CByte(value)` | value. | Converts to Byte. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `CInt` | `CInt(value)` | value. | Converts to Integer. | [coercion.xps](../samples/coercion.xps) |
| `CLng` | `CLng(value)` | value. | Converts to Long. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `CSng` | `CSng(value)` | value. | Converts to Single. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `CDbl` | `CDbl(value)` | value. | Converts to Double. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `CCur` | `CCur(value)` | value. | Converts to Currency, rounding to four decimal places and raising an error when the Currency range is exceeded ([LotusScript definition](https://help.hcl-software.com/dom_designer/14.5.0/basic/LSAZ_CCUR_FUNCTION.html)). Currency is a decimal value; integral numeric values can be assigned to it and mixed with it in arithmetic and comparisons. | [ccur-currency-rounding.xps](../samples/ccur-currency-rounding.xps), [currency-integral-interop.xps](../tests/ast-compile-probe/currency-integral-interop.xps) |
| `CBool` | `CBool(value)` | value. | Converts to Boolean. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `CDate` | `CDate(value)` | value. | Converts to Date. | [date-object-enhancements.xps](../samples/date-object-enhancements.xps) |
| `CVDate` | `CVDate(value)` | value. | Converts to Date using reference-runtime compatibility semantics. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `CVar` | `CVar(value)` | value. | Returns Variant value. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `CType` | `CType(value, typeName)` | value and XPScript target type name. | Converts using runtime type name. | [coercion.xps](../samples/coercion.xps) |
| `TypeName` | `TypeName(value)` | value. | Returns runtime type name. Integral literals and `Integer`/`Long` values stored as 64-bit report `LONG`, including `Integer` locals whose type comes from `DefInt`; a 32-bit `CInt` result reports `INTEGER`. | [typename-64bit-runtime.xps](../tests/ast-compile-probe/typename-64bit-runtime.xps) |
| `DataType` | `DataType(value)` | value. | Returns datatype code. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `IsArray` | `IsArray(value)` | value. | Tests array state. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `IsDate` | `IsDate(value)` | value. | Tests date compatibility. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `IsNull` | `IsNull(value)` | value. | Tests Null state. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `IsEmpty` | `IsEmpty(value)` | value. | Tests Empty state. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `IsNumeric` | `IsNumeric(value)` | value. | Tests numeric compatibility. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `IsObject` | `IsObject(value)` | value. | Tests object/reference state. | [language-extensions.xps](../samples/language-extensions.xps) |
| `IsScalar` | `IsScalar(value)` | value. | Tests scalar value state. | [compatibility.xps](../samples/compatibility.xps) |
| `IsList` | `IsList(value)` | value. | Tests keyed-list state. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `IsUnknown` | `IsUnknown(value)` | value. | Tests unknown/unset compatibility state. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |

## Strings and text

Multiline string literals may use `{...}` or `|...|`; doubled closing
delimiters represent a literal `}` or `|`. Line breaks inside either form are
normalized to LF (`Chr(10)`) regardless of the source file's line-ending style.
See [multiline-string-literals.xps](../samples/multiline-string-literals.xps).

| Command | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `Len` | `Len(text)` | text. | Returns character length. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `LenB` | `LenB(text)` | text. | Returns byte-oriented length using runtime byte encoding. | [compatibility.xps](../samples/compatibility.xps) |
| `Left` | `Left(text, count)` | text and character count. | Returns left substring. | [compatibility.xps](../samples/compatibility.xps) |
| `Right` | `Right(text, count)` | text and count. | Returns right substring. | [compatibility.xps](../samples/compatibility.xps) |
| `Mid` | `Mid(text, start [, count])` | text, one-based start, optional count. | Returns substring. | [compatibility.xps](../samples/compatibility.xps) |
| `Instr` | `Instr([start,] text, search [, compare])` | optional start, source text, search text, optional compare. | Finds substring position. | [compatibility.xps](../samples/compatibility.xps) |
| `InstrB` | `InstrB([start,] text, search)` | optional start, source, search. | Byte-oriented substring search. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `LeftB` | `LeftB(text, count)` | text and byte count. | Returns left byte-oriented substring. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `RightB` | `RightB(text, count)` | text and byte count. | Returns right byte-oriented substring. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `MidB` | `MidB(text, start [, count])` | text, one-based byte start, optional byte count. | Returns byte-oriented substring. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `MidBP` | `MidBP(text, start [, count])` | text, one-based byte start, optional byte count. | Returns byte-position substring. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `Replace` | `Replace(text, find, replacement)` | source text, find text, replacement. | Replaces matching text. | [compatibility.xps](../samples/compatibility.xps) |
| `LCase` | `LCase(text)` | text. | Converts to lower case. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `UCase` | `UCase(text)` | text. | Converts to upper case. | [hello.xps](../demo/console/hello.xps) |
| `LTrim` | `LTrim(text)` | text. | Removes leading whitespace. | [reference-runtime-batch2.xps](../samples/reference-runtime-batch2.xps) |
| `RTrim` | `RTrim(text)` | text. | Removes trailing whitespace. | [reference-runtime-batch2.xps](../samples/reference-runtime-batch2.xps) |
| `Trim` | `Trim(text)` | text. | Removes surrounding whitespace. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `StrReverse` | `StrReverse(text)` | text. | Reverses text. | [reference-runtime-batch2.xps](../samples/reference-runtime-batch2.xps) |
| `Space` | `Space(count)` | number of spaces. | Creates repeated spaces. | [compatibility.xps](../samples/compatibility.xps) |
| `String` | `String(count, character)` | repeat count and character/value. | Creates repeated-character string. | [compatibility.xps](../samples/compatibility.xps) |
| `Chr` | `Chr(code)` | character code. | Converts code to character. | [compatibility.xps](../samples/compatibility.xps) |
| `Asc` | `Asc(text)` | text. | Returns the first character code; raises a runtime error for `NULL` or an empty string ([LotusScript reference](https://help.hcl-software.com/dom_designer/14.5.1/basic/LSAZ_ASC_FUNCTION.html)). | [reference-runtime-batch2.xps](../samples/reference-runtime-batch2.xps) |
| `Val` | `Val(text)` | numeric text. | Parses leading numeric content. | [compatibility.xps](../samples/compatibility.xps) |
| `Str` | `Str(number)` | number. | Formats number as text, prefixing nonnegative values with a space. | [reference-runtime-batch2.xps](../samples/reference-runtime-batch2.xps) |
| `StrCompare` | `StrCompare(left, right [, compare])` | two strings and optional comparison mode. | Compares strings using XPScript compatibility semantics. | [strcompare-runtime-next.xps](../tests/ast-compile-probe/strcompare-runtime-next.xps) |
| `StrConv` | `StrConv(text, conversion)` | text; `upper/lower/proper` or numeric 1/2/3. | Applies case conversion. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `StrLeft` | `StrLeft(text, delimiter)` | text and delimiter. | Text before first delimiter. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `StrLeftBack` | `StrLeftBack(text, delimiter)` | text and delimiter. | Text before last delimiter. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `StrRight` | `StrRight(text, delimiter)` | text and delimiter. | Text after first delimiter. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `StrRightBack` | `StrRightBack(text, delimiter)` | text and delimiter. | Text after last delimiter. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `StrToken` | `StrToken(text, delimiter, index)` | text, delimiter, one-based token index. | Returns selected token. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `LSet` | `LSet(value, width)` | value and field width. | Left-aligns/truncates/pads text. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `RSet` | `RSet(value, width)` | value and field width. | Right-aligns/truncates/pads text. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `UChr` | `UChr(codePoint)` | Unicode code point. | Returns Unicode rune as text. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `Uni` | `Uni(text)` | text. | Returns first Unicode rune code point. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |

## Regular expressions and encoding

| Command | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `RegexValidate` | `RegexValidate(text, pattern)` | source text and regex pattern. | Returns whether regex matches; runtime enforces regex limits/timeouts. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `RegexMatch` | `RegexMatch(text, pattern)` | source text and regex pattern. | Returns matching strings as XPScript array. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `Base64Encode` | `Base64Encode(text [, charset])` | text and optional charset. | Base64-encodes text. | [reference-runtime-batch4.xps](../samples/reference-runtime-batch4.xps) |
| `Base64Decode` | `Base64Decode(text [, charset])` | Base64 text and optional charset. | Decodes Base64 to text. | [reference-runtime-batch4.xps](../samples/reference-runtime-batch4.xps) |
| `Base64DecodeBinary` | `Base64DecodeBinary(text)` | Base64 text. | Returns decoded bytes as normal XPScript Byte array. | [base64-binary.xps](../samples/base64-binary.xps) |
| `ToBase64` | `ToBase64(text [, charset])` | text and optional charset. | Compatibility Base64 encoder. | [reference-runtime-batch4.xps](../samples/reference-runtime-batch4.xps) |
| `FromBase64` | `FromBase64(text [, charset])` | Base64 text and optional charset. | Compatibility Base64 decoder. | [reference-runtime-batch4.xps](../samples/reference-runtime-batch4.xps) |
| `UrlEncode` | `UrlEncode(text)` | text. | Percent-encodes URL component text. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `UrlDecode` | `UrlDecode(text)` | encoded text. | Decodes URL component text. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |

## Math and date/time

See [Date and time](date-time.md) for Date object extensions.

| Command | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `Abs` | `Abs(number)` | number. | Absolute value. | [reference-runtime-batch3.xps](../samples/reference-runtime-batch3.xps) |
| `Int` | `Int(number)` | number. | Floors value. | [reference-runtime-batch3.xps](../samples/reference-runtime-batch3.xps) |
| `Fix` | `Fix(number)` | number. | Truncates toward zero. | [reference-runtime-batch2.xps](../samples/reference-runtime-batch2.xps) |
| `Round` | `Round(number [, digits])` | number and optional decimal places. | Returns a Double rounded to the requested decimal places. Fractional `digits` are converted to an integer; negative values round to positions left of the decimal point. Exact midpoint ties round to the nearest even digit. | [reference-runtime-batch3.xps](../samples/reference-runtime-batch3.xps) ([LotusScript reference](https://help.hcl-software.com/dom_designer/9.0.1/appdev/LSAZ_ROUND_FUNCTION.html)) |
| `Sqr` | `Sqr(number)` | non-negative number. | Returns the square root; a negative value raises a runtime error ([LotusScript reference](https://help.hcl-software.com/dom_designer/14.5.1/basic/LSAZ_SQR_FUNCTION.html)). | [sqr-negative-error.xps](../tests/ast-compile-probe/sqr-negative-error.xps) |
| `Sgn` | `Sgn(number)` | number. | Returns sign. | [compatibility.xps](../samples/compatibility.xps) |
| `Sin` | `Sin(radians)` | radians. | Sine. | [compatibility.xps](../samples/compatibility.xps) |
| `Cos` | `Cos(radians)` | radians. | Cosine. | [compatibility.xps](../samples/compatibility.xps) |
| `Tan` | `Tan(radians)` | radians. | Tangent. | [compatibility.xps](../samples/compatibility.xps) |
| `Rnd` | `Rnd([number])` | optional number. | Returns a pseudo-random `Single` greater than 0 and less than 1. Zero repeats the most recent value; a negative argument reseeds the generator and returns the first value for that seed. | [reference-runtime-batch5.xps](../samples/reference-runtime-batch5.xps) ([LotusScript reference](https://help.hcl-software.com/dom_designer/14.5.1/basic/LSAZ_RND_FUNCTION.html)) |
| `Randomize` | `Randomize [seed]` | optional seed. | Seeds the random generator; the same explicit seed produces the same sequence on the same platform. Without a seed, it uses `Timer` (seconds since midnight). | [reference-runtime-batch5.xps](../samples/reference-runtime-batch5.xps) ([LotusScript reference](https://help.hcl-software.com/dom_designer/14.5.1/basic/LSAZ_RANDOMIZE_STATEMENT.html)) |
| `Timer` | `Timer` or `Timer()` | none. | Returns a `Single` with seconds elapsed since midnight, rounded to the nearest hundredth. | [reference-runtime-batch5.xps](../samples/reference-runtime-batch5.xps) ([LotusScript reference](https://help.hcl-software.com/dom_designer/14.5.0/basic/LSAZ_TIMER_FUNCTION.html)) |
| `Hex` | `Hex(number)` | integer value. | Formats value as hexadecimal text. | [compatibility.xps](../samples/compatibility.xps) |
| `Bin` | `Bin(number)` | integer value. | Formats value as binary text. | [compatibility.xps](../samples/compatibility.xps) |
| `Date` | `Date()` | none | Current local date. | [date-object-enhancements.xps](../samples/date-object-enhancements.xps) |
| `Now` | `Now()` | none | Current local date/time. | [reference-runtime-batch2.xps](../samples/reference-runtime-batch2.xps) |
| `DateNumber` | `DateNumber(year, month, day)` | year, month, day. | Creates Date. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `TimeNumber` | `TimeNumber(hour, minute, second)` | hour, minute, second. | Creates time value. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `DateAdd` | `DateAdd(interval, number, date)` | interval, signed amount, source Date. | Adds date interval. | [compatibility.xps](../samples/compatibility.xps) |
| `DateDiff` | `DateDiff(interval, date1, date2)` | interval and two dates. | Returns date difference. | [reference-runtime-batch1.xps](../samples/reference-runtime-batch1.xps) |
| `Weekday` | `Weekday(date [, firstDay])` | Date and optional first day (1=Sunday through 7=Saturday). | Returns 1–7 relative to `firstDay` (default 1); `Weekday(Null)` returns `Null`. | [date-parts-next.xps](../tests/ast-compile-probe/date-parts-next.xps) ([LotusScript reference](https://help.hcl-software.com/dom_designer/14.5.0/basic/LSAZ_WEEKDAY_FUNCTION.html)) |
| `Year` | `Year(date)` | Date. | Returns year. | [date-object-enhancements.xps](../samples/date-object-enhancements.xps) |
| `Month` | `Month(date)` | Date. | Returns month. | [date-object-enhancements.xps](../samples/date-object-enhancements.xps) |
| `Day` | `Day(date)` | Date. | Returns day. | [date-object-enhancements.xps](../samples/date-object-enhancements.xps) |
| `Date.Adjust` | `date.Adjust(years, months, days, hours, minutes, seconds)` | six signed integer components. | Returns adjusted Date. | [date-object-enhancements.xps](../samples/date-object-enhancements.xps) |
| `Date.Difference` | `date.Difference(otherDate)` | other Date. | Returns signed total seconds (`other-current`). | [date-object-enhancements.xps](../samples/date-object-enhancements.xps) |
| `Date.OSDateFormatting` | `Date.OSDateFormatting` | none | Current OS/culture short-date format mask. | [date-object-enhancements.xps](../samples/date-object-enhancements.xps) |
| `Date.OSTimeFormatting` | `Date.OSTimeFormatting` | none | Current OS/culture long-time format mask. | [date-object-enhancements.xps](../samples/date-object-enhancements.xps) |

## File and filesystem

| Command | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `FreeFile` | `FreeFile()` | none | Returns available file number. | [file-io-extensions.xps](../samples/file-io-extensions.xps) |
| `Open` | `Open path For mode As #number` | file path, mode, file number. | Opens sequential/random/binary file according to mode. | [file-io-portability.xps](../samples/file-io-portability.xps) |
| `Close` | `Close [#number]` | optional file number. | Closes one/all open files. | [file-io-extensions.xps](../samples/file-io-extensions.xps) |
| `Print #` | `Print #number, value` | file number and value. | Writes text to file. | [textio-console.xps](../samples/textio-console.xps) |
| `Line Input #` | `Line Input #number, variable` | file number and target variable. | Reads one text line. | [textio-console.xps](../samples/textio-console.xps) |
| `Input$` | `Input$(count, #number)` | character/byte count and file number. | Reads requested content from file, distinct from interactive Input. | [file-io-extensions.xps](../samples/file-io-extensions.xps) |
| `Put` | `Put #number, position, value` | file number, position/record, value. | Writes binary/random data. | [file-io-extensions.xps](../samples/file-io-extensions.xps) |
| `Get` | `Get #number, position, variable` | file number, position/record, target. | Reads binary/random data. | [file-io-extensions.xps](../samples/file-io-extensions.xps) |
| `Lock` | `Lock #number [, start [, end]]` | file number and optional range. | Acquires OS-backed file/range lock according to file mode. | [file-io-extensions.xps](../samples/file-io-extensions.xps) |
| `Unlock` | `Unlock #number [, start [, end]]` | file number and optional range. | Releases file/range lock. | [file-io-extensions.xps](../samples/file-io-extensions.xps) |
| `Kill` | `Kill path` | file path. | Deletes file. | [filesystem-portability-semantics.xps](../samples/filesystem-portability-semantics.xps) |
| `FileCopy` | `FileCopy source, destination` | source and destination paths. | Copies file. | [file-io-portability.xps](../samples/file-io-portability.xps) |
| `MkDir` | `MkDir path` | directory path. | Creates directory. | [filesystem-portability-semantics.xps](../samples/filesystem-portability-semantics.xps) |
| `RmDir` | `RmDir path` | directory path. | Removes empty directory. | [filesystem-portability-semantics.xps](../samples/filesystem-portability-semantics.xps) |
| `Dir` | `Dir([pattern])` | optional path/pattern. | Enumerates directory entries. | [filesystem-portability-semantics.xps](../samples/filesystem-portability-semantics.xps) |
| `ChDrive` | `ChDrive drive` | Windows drive specifier. | Changes current drive on Windows; unsupported platforms report explicit behavior. | [file-io-portability.xps](../samples/file-io-portability.xps) |

## Console, environment and process

| Command | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `Print` | `Print value` | value. | Writes standard output. An object reference whose value is `Nothing` is written as `Variable is Nothing`; `Null` is written as `Variable is null`. | [general-dim-is-nothing.xps](../samples/general-dim-is-nothing.xps), [null-empty-inspection-helpers.xps](../samples/null-empty-inspection-helpers.xps) |
| `Input` | `Input [prompt,] variable` | optional prompt and target variable. | Reads interactive console input. | [textio-console.xps](../samples/textio-console.xps) |
| `InputBox` | `InputBox(prompt [, title [, default]])` | prompt and optional UI text/default. | Reads interactive text input. | [hello.xps](../samples/hello.xps) |
| `ShowToast` | `ShowToast(message [, kind [, position [, durationSeconds]]])` | message, optional `Normal`/`Warning`, corner (`TopLeft`, `TopRight`, `BottomLeft`, `BottomRight`), and lifetime in seconds (1–30). | Shows a nonblocking toast with a close button. WebUI, Browser-WASM, and Android place it over the current form; desktop opens a separate borderless window at the selected corner. | [ui-toast-notifications.xps](../samples/ui-toast-notifications.xps) |
| `Pause` | `Pause [prompt]` | optional prompt. | Waits for console input. | [textio-console.xps](../samples/textio-console.xps) |
| `Environ` | `Environ(name)` | environment variable name. | Reads environment variable. | [http-client.xps](../demo/http/http-client.xps) |
| `Sleep` | `Sleep milliseconds` | milliseconds. | Suspends execution. | [native-xml-regression.xps](../samples/native-xml-regression.xps) |
| `Platform` | `Platform()` | none | Returns stable platform name. | [platform-shell.xps](../samples/platform-shell.xps) |
| `Shell` | `Shell(command [, windowStyle])` | command and optional style. | Starts external process using platform-safe argument handling. | [platform-shell.xps](../samples/platform-shell.xps) |
| `ShellId` | `ShellId(program [, windowStyle])` | program and optional style. | Starts a program and returns its task identifier. | [platform-shell.xps](../samples/platform-shell.xps) |
| `ShellArgs` | `ShellArgs(executable, arguments [, windowStyle])` | executable, one-dimensional argument array/list, optional style. | Starts an external process without waiting. Structured arguments are passed without command-string re-parsing where possible. | [shell-structured-arguments.xps](../samples/shell-structured-arguments.xps) |
| `ShellExecute` | `ShellExecute(executable, arguments [, timeoutMilliseconds])` | executable, one-dimensional argument array/list, optional non-negative timeout in milliseconds; `0` means wait indefinitely. | Waits for completion and returns `XPShellResult`. `ExitCode` is the child exit code, `Output`/`Error` capture stdout/stderr, and `TimedOut` reports timeout. A timeout kills the process tree and returns `ExitCode=-1`; process-start failures remain runtime errors. `ShellExecute` has no external cancellation parameter; use `timeoutMilliseconds` when bounded execution is required. | [shellexecute-basic.xps](../samples/shellexecute-basic.xps) |
| `Format` | `Format(value [, format])` | value and optional format mask. | Formats value. | [reference-runtime-batch3.xps](../samples/reference-runtime-batch3.xps) |

## Classes, types and properties

Class fields may be preceded by `[JsonName("property-name")]` to choose the
property name used when an instance is serialized by `JsonStringify` or read
back with `XPJsonDocument.ToObject`. The attribute applies to the next class
field; comments and blank lines may separate them. For example,
`samples/native-json-regression.xps` maps `ApiKey` to `api-key` and `End_2` to
`end`, and verifies both serialization and deserialization.

Current compiler constructor parameters may be declared `ByVal values List As Long` or `ByRef values List As Box`, including trailing Optional Lists. ByVal shares the List but replacing its parameter does not replace the caller's variable. ByRef aliases the actual exact-type slot, including duplicate aliases and changes made before an error. List element types are invariant. Omitted List references start as Nothing; omitted ByRef slots are fresh and factories/dependent defaults use the existing conversion rules. Lists borrow their elements, including images; only owned typed image fields are cleaned on failure/Delete. See [typed List constructors](ast-csharp-emitter.md#typed-list-constructor-parameters) and `class-constructor-list.xps`/`image-constructor-list.xps`.

The compiler supports ranked whole-array parameters such as `values()` and `values(,)` in procedures, class methods and constructors. Ranks 1–8 are supported with typed storage, bounds and ByRef behavior preserved. Ranks above eight and combined array/List parameters are rejected. See [array parameter behavior](ast-csharp-emitter.md#array-parameter-signatures) and the executable array parameter regressions in `tests/ast-compile-probe`.

AST fixed array bounds may be signed constants, for example `Dim values(-3 To -1) As Long`. Sharing through Variant preserves the actual bounds and underlying storage. Assigning a matching array from Variant changes the target's runtime bounds; LBound/UBound and indexing use those bounds, not its original declaration. Element type and rank must match; a failed conversion leaves the old target unchanged. String arrays start empty and Erase clears them without changing fixed bounds. This storage support does not enable whole-array constructor parameters.

Current compiler constructors support Variant, XPImage, arrays and shared JSON/XML/CSV/spreadsheet/HTTP parameters in the tested required and Optional ByVal/ByRef forms. ByVal preserves a reference snapshot; ByRef requires exact-type writable storage and preserves caller writes on errors. Omitted native references are Nothing, omitted Variant values Empty unless an explicit default is supplied. An explicit `Nothing` default is valid for Variant parameters. Omitted ByRef storage is fresh. Native references and Variant-held images remain borrowed, with explicit HTTP Dispose; only the instance's owned typed image fields are cleaned on failure/Delete. See [constructor reference contracts](ast-csharp-emitter.md#variant-and-shared-native-constructor-references) and the constructor regression fixtures.

Current compiler procedures and class methods accept writable scalar and indexed Get/Let properties as ByRef arguments. The receiver and each index are evaluated once in argument order; the accessor value is copied back after a successful call, and a call that raises an error leaves the property unchanged. Side-effecting receivers are supported. Read-only properties are rejected, and duplicate stable property locations share one ByRef alias. Named Variant-backed slots use typed temporaries and copy back even when a call raises an error. `Archive` and `ArchiveEntry` exercise differing generated CLR representations. See [class-method ByRef lowering](ast-csharp-emitter.md#instance-class-method-increment), `class-method-archive-next.xps`, `byref-property-next.xps` and `byref-indexed-property-next.xps`.

Current compiler also supports `Optional ByRef value As Box = New Box()` and `Optional value As Object`: omitted references get fresh exact-type storage, with Nothing as the implicit default. Supplied references may be typed locals/parameters/fields, initializer-free typed Object/user-class module variables, matching array/List elements or List ForAll aliases. Arrays retain declared element types and bounds. Replacement/clearing and duplicate aliases remain live through New/Parent.New and errors; ByVal stays a snapshot. Constructor ByRef still requires writable storage; do not pass accessor results, incompatible elements, or initialized compatibility module variables. Input/default user objects retain their own image ownership. See [reference storage](ast-csharp-emitter.md#optional-byref-references-and-typed-reference-storage).

Current compiler supports trailing `Optional ByVal value As Object` and concrete user-class constructor parameters, for example `Sub New(Optional ByVal value As Box = New Box())`. Omitting the initializer means Nothing; New defaults create a fresh object per call. Defaults run once in order before bodies and may read earlier parameters/module routines, not instance state or later parameters. New/Parent.New and implicit all-Optional bases use the same rules. Reference mutations are shared; replacing the ByVal parameter stays local. Default-created user objects are borrowed, not recursively owned: retain them for explicit cleanup of their image fields. Optional ByRef Object/user-class parameters are also supported as described above. See [Optional reference constructors](ast-csharp-emitter.md#optional-byval-object-and-user-class-constructor-parameters).

Current compiler accepts required `ByRef value As Object` or a concrete user-class constructor parameter, including unmodified ByRef. Pass an exactly typed local, parameter or real user-class field: `New Record(value)` and `Call Parent.New(value)` can replace/clear the caller's reference. Duplicate arguments share one live slot, including updates from defaults and failures. Subclass-to-base and class-to-Object ByRef conversions are not allowed; use an exactly declared variable or ByVal instead. Required references may precede scalar Optional parameters; initialized compatibility module storage remains deferred. Replacing an image-owning user object does not Delete it or its fields; keep an alias for explicit cleanup. See [ByRef reference constructors](ast-csharp-emitter.md#required-byref-object-and-user-class-constructor-parameters), `class-constructor-reference-byref.xps` and its image regression. This AST extension is not part of the preserved 0.9.3 baseline; existing ByVal parity is tested separately.

Current compiler accepts required `ByVal` constructor parameters declared `As Object` or as a concrete user class, for example `Sub New(ByVal value As Box)` with `New Record(box)` / `Call Parent.New(box)`. Mutations share the referenced object; `Set value = Nothing` changes only the parameter snapshot. Existing Nothing, user-class upcasts and Variant conversions apply; unrelated classes/downcasts and statically scalar Object arguments are rejected. Required references may precede Optional scalar parameters, whose defaults can read earlier reference members. Argument objects are borrowed, even when they contain XPImage fields: constructor failure must not Delete or clear their fields. See [ByVal reference constructors](ast-csharp-emitter.md#required-byval-object-and-user-class-constructor-parameters), `class-constructor-reference.xps` and `image-constructor-reference.xps`.

Current compiler supports scalar `Optional ByRef` constructor parameters, including implicit ByRef (`Optional value As Long = 1`). `New Record()` gets fresh omitted storage on every call; `New Record(value)` shares the caller's exact-type writable location. Later defaults may read/change earlier omitted or supplied references. Mixed ByRef/ByVal signatures, Parent.New and implicit all-Optional bases use the same rules. Defaults run once before bodies and failures preserve old assignment targets. See [Optional ByRef constructor details](ast-csharp-emitter.md#optional-byref-constructor-parameters) and `class-constructor-optional-byref.xps`.

For mixed signatures, write `Sub New(ByRef seed As Long, Optional ByVal extra As Long = NextValue(seed))` and call `New Record(seed)` or `Call Parent.New(seed)`. Defaults run once and can mutate earlier required references without breaking aliases. Supplied ByVal values remain snapshots. See [mixed AST constructor details](ast-csharp-emitter.md#mixed-required-byref-and-optional-byval-constructors) and `class-constructor-mixed.xps` / `image-constructor-mixed.xps`. Optional ByRef, including an Optional declaration without explicit ByVal, is also supported with fresh omitted storage.

Current compiler supports required scalar `ByRef` constructor parameters followed by trailing `Optional ByVal` parameters, for example `Sub New(ByRef seed As Long)` and `Dim item As New Record(seed)`. Unmodified required parameters are also ByRef. Pass exact-type writable locals/parameters, user-class fields, initializer-free typed module scalars or typed array/List elements/ForAll aliases. New and Parent.New preserve shared aliases and updates through errors; they do not use a separate copy-back step. Failed construction keeps an old assignment target and cleans owned image fields without user Delete. ByVal parameters remain snapshots. Accessor-backed references remain unsupported. This AST extension is not part of the preserved 0.9.3 baseline. See [ByRef constructor details](ast-csharp-emitter.md#required-scalar-byref-constructor-parameters), `class-constructor-byref.xps` and `image-constructor-byref.xps`.

Current compiler also accepts trailing scalar `Optional ByVal` constructor parameters, for example `Sub New(ByVal seed As Long, Optional ByVal label As String = "default")`. Omit a trailing suffix in `New Record(4)` or `Call Parent.New(4)`. Defaults run once in order before bodies, after supplied arguments; they may use earlier parameters/module routines, not the instance or later parameters. With no explicit default, scalars use zero/False/empty String. Errors before body entry propagate to the caller, preserving an old assignment target. Explicit empty slots remain unsupported. See [Optional constructor details](ast-csharp-emitter.md#optional-byval-constructor-parameters) and `class-constructor-optional.xps`.

The current compiler supports root-class constructors such as `Sub New(ByVal value As Long)` (or a parameterless New), with required or trailing Optional scalar ByRef/ByVal arguments. Use `Dim item As New ClassName(...)` or `Set item = New ClassName(...)`; a plain typed Dim starts as Nothing. Bodies support Me, private helpers, Exit Sub and On Error. Failed construction cleans typed image fields without invoking user Delete and preserves an existing assignment target. Unsupported parameter shapes report XPS3001. See [the AST constructor contract](ast-csharp-emitter.md#root-class-constructors) and executable `tests/ast-compile-probe/class-constructor.xps`. Derived constructors use a first-statement `Call Parent.New(...)` or an accessible parameterless base; arguments see parameters/module routines but not the instance.

For derived AST classes, `Delete item` invokes destructor bodies from most-derived to root. After each body its own typed image fields are cleared, then the base chain runs automatically in finally, including after Exit Sub or errors. Do not add explicit Parent.Delete forwarding. A body's guard is per class and instance, preventing re-entry/repeated aliases from rerunning it. Derived bodies can use own private fields and inherited public fields/properties/helpers, including Me/With and matching scalar ByRef storage; base-private members remain inaccessible. Ordinary derived method/accessor bodies are still deferred. If several destructors throw, the later ancestor error wins by standard finally precedence, while remaining ancestors and caller-reference cleanup still run. See `class-destructor-derived.xps`, `class-destructor-derived-parity.xps` and `image-destructor-derived.xps`; advanced constructor signatures and GC/scope-exit cleanup remain separate work.

Current compiler supports one parameterless `Sub Delete()` per class. Use `Delete objectVariable` to invoke it, including through a derived instance; do not call a GC finalizer or depend on leaving scope. The body runs at most once per instance, even through surviving aliases or after a failed call. It may use private helpers, Me, Exit Sub and ordinary On Error handling. The named caller variable is cleared even if the body throws, while the error propagates normally and typed image fields are recycled. Other AST aliases still refer to the object; they do not become Nothing automatically. Ordinary methods and accessors authored in derived classes remain unsupported with XPS3001; parameters, duplicate destructors and Function/Property Delete forms are invalid. Advanced constructor signatures and full lifecycle migration remain separate work. See `class-destructor.xps`, `class-destructor-parity.xps` and `image-destructor.xps`.

Current compiler `Delete owner` clears and recycles typed XPImage fields through the virtual deletion chain, including private and inherited storage. It clears the named caller variable; other object aliases retain the object with empty image fields. Original source images and borrowed Variant fields remain untouched. Repeated deletion is safe. This is explicit Delete cleanup, not GC finalization, scope-exit cleanup or constructor forwarding. See `image-field-delete.xps` and [image ownership](xpimage/index.md).

| Command | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `Enum` | `Enum Name ... End Enum` | enum name and members. | Declares enum. | [language-extensions.xps](../samples/language-extensions.xps) |
| `Type` | `Type Name ... End Type` | type name and fields. | Declares a value-copy type; assignment and `ByVal` copy its fields and array storage. | [type-value-copy.xps](../samples/type-value-copy.xps), [type-nested-value-copy.xps](../samples/type-nested-value-copy.xps), [module-nested-type-value-copy.xps](../samples/module-nested-type-value-copy.xps), [type-byval-copy.xps](../samples/type-byval-copy.xps) |
| `Class` | `Class Name ... End Class` | class name and members. | Declares class/reference type. | [lists-classes.xps](../samples/lists-classes.xps) |
| `New` | `New ClassName(arguments)` | constructor arguments. | Creates object. | [lists-classes.xps](../samples/lists-classes.xps) |
| `Set` | `Set target = expression` | object target and expression. | Assigns object reference. | [module-object-references.xps](../samples/module-object-references.xps) |
| `Delete` | `Delete objectVariable` | object variable. | Applies XPScript object deletion/destructor semantics. | [lists-classes.xps](../samples/lists-classes.xps) |
| `Nothing` | `Nothing` | none | Represents no object reference. | [module-object-references.xps](../samples/module-object-references.xps) |
| `Me` | `Me` | none | Refers to current class instance. | [class-method-overloads.xps](../samples/class-method-overloads.xps) |
| `Property Get` | `Property Get Name(...) As Type` | property name, optional indexes, return type. | Declares readable property. | [indexed-properties.xps](../samples/indexed-properties.xps) |
| `Property Let` | `Property Let Name(...)` | property/index parameters and scalar value. | Declares scalar property assignment. | [indexed-properties.xps](../samples/indexed-properties.xps) |
| `Property Set` | `Property Set Name(...)` | property/index parameters and object value. | Declares object-reference property assignment. | [indexed-object-properties.xps](../samples/indexed-object-properties.xps) |

Experimental `ast-compile` supports trailing Optional scalar indexes in Get/Let, for example `Property Get Item(Optional ByVal index As Long = 4) As Long` and `Property Let Item(Optional ByVal index As Long = 4, ByVal incoming As Long)`. Call `box.Item()` or assign `box.Item() = 10` to omit every Optional index. The setter value is always required. Paired accessors must agree on index types, modes and Optional positions. Each accessor evaluates its own defaults once, in order, after the supplied arguments (and setter RHS); defaults can reference instance members and earlier indexes. Omitted ByRef defaults have fresh storage; supplied ByRef arguments retain aliases. Explicit empty slots remain unsupported in AST. See [AST emitter contract](ast-csharp-emitter.md) and [executable Optional-index regression](../tests/ast-compile-probe/indexed-optional-runtime.xps).

Current compiler also supports indexed and non-indexed Object/user-class Get/Set. Use `Set store.Item(index) = objectValue` for a Property Set and ordinary assignment for Property Let; the binder diagnoses the opposite mode and scalar/incompatible class values. A typed getter preserves the declared class, so `store.Item(index).Value` is supported. Reference getter results start as Nothing and share object identity with stored references. The setter receives the assigned reference value; changing its incoming parameter does not reassign the source variable. Scalar ByRef indexes preserve aliases, including with Optional indexes and handled errors. See [indexed object sample](../samples/indexed-object-properties.xps) and [executable reference regression](../tests/ast-compile-probe/indexed-object-runtime.xps). Typed JSON/XML/CSV/spreadsheet/HTTP reference accessors are supported; other native families and derived accessor bodies remain migration work.

Current compiler accepts a reference to a derived user class wherever a compatible base reference is required by a supported value assignment, initializer, property or ByVal call. For example, with `Class Leaf Extend Root`, `Set store.Current = leaf` works when Current is declared As Root, and preserves the same object. Transitive ancestry is supported. Passing a value to a property setter is a reference snapshot even if the accessor's incoming parameter is ByRef; this does not allow a Leaf variable to alias an ordinary ByRef Root parameter. ByRef storage, arrays and Lists remain invariant. Implicit downcasts and sibling conversions are rejected; Variant casts retain their existing runtime checks. Unknown base classes and inheritance cycles are diagnosed before inherited members are traversed. Ordinary method/accessor bodies authored in derived classes and complete constructor/lifecycle dispatch remain migration work. See [reference inheritance regression](../tests/ast-compile-probe/inherited-reference-runtime.xps).

## Native and managed interop

XPImage Set uses snapshot-owned typed class fields, unlike shared JSON/XML/CSV/spreadsheet/HTTP references. Field assignment clones before recycling the previous value; Nothing clears the field and a failed clone preserves it. ByVal setter values clone at entry; ByRef values are borrowed reference snapshots whose reassignment cannot replace or recycle the source variable. Mutations and explicit Recycle through borrowed references remain shared. Release typed image fields explicitly or Delete their owner; no GC/scope-exit cleanup is supplied. Variant fields do not acquire image ownership. See [the storage contract](xpimage/index.md) and `image-property-set.xps`.

Current compiler also supports XPImage Property Get factories, including scalar Optional/ByRef indexes. Capture the result in a typed XPImage local so normal caller-scope cleanup owns it. Returned images survive the getter; other locals, replaced results and results in a throwing getter are recycled. A missing result is Nothing. This is the image-function ownership contract, not shared-reference Get/Set: no automatic getter clone is introduced. Clone explicitly when exposing an image that must remain owned by another scope, and do not discard an owning result in a member chain. Image Set uses the snapshot-storage contract above. See [XPImage accessor regression](../tests/ast-compile-probe/image-property-get.xps) and [image lifetime guidance](xpimage/index.md).

Current compiler Get/Set properties may declare any native HTTP client/request/response/part/file/collection reference type, including scalar Optional/ByRef indexes. Getter member chains stay typed; setters snapshot the incoming reference and preserve shared mutation. Unassigned results are Nothing. Client disposal remains explicit and affects all aliases; properties do not clone or automatically own clients. All HTTP security and read-only-member checks still apply. Object-valued indexes and automatic class destruction remain unsupported. See [HTTP accessor runtime regression](../tests/ast-compile-probe/http-reference-properties.xps) and [HTTP reference contract](http-client.md).

Current compiler user properties also accept XPCsvDocument and CSV header/row/column collection/item references, plus XPSpreadsheet, XPWorksheet, XPCell and XPRange. Get results and Set incoming values retain their native types, identity and shared mutations. Scalar Optional/ByRef indexes and Nothing follow the same accessor rules. FromBytes is restricted to a writable document variable; read a property into a local and explicitly Set the replacement back. See [tabular accessor runtime regression](../tests/ast-compile-probe/tabular-reference-properties.xps) and [complete tabular signature coverage](../tests/ast-compile-probe/tabular-reference-signatures.xps).

Current compiler Get/Set properties can also declare XPJsonDocument, XPJsonObject, XPJsonArray, XPJsonElement or XPXml reference types, including node/attribute collections and validation results/errors. Use Set for assignment. Values share native references; XML element-to-node value conversion is supported. Scalar Optional/ByRef indexes follow the same rules as user-reference properties. Unassigned getters return Nothing. Other native Get/Set families remain unsupported; XPImage follows its separate owning-result and snapshot-storage contract. See [native accessor runtime regression](../tests/ast-compile-probe/native-reference-properties.xps) and [signature coverage](../tests/ast-compile-probe/native-reference-signatures.xps).

| Command | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `Declare Function` | `Declare Function Name Lib "library" [Unicode] [Alias "entry"] (...) As Type` | native library and entry signature; native parameters explicitly `ByVal`. `Unicode` and `Alias` may appear in either order. | Declares native function. | [native-unicode-declaration.xps](../samples/native-unicode-declaration.xps) |
| `Declare Sub` | `Declare Sub Name Lib "library" [Unicode] [Alias "entry"] (...)` | native library and signature; `Unicode` and `Alias` may appear in either order. | Declares native procedure. | [platform-native-library.xps](../samples/platform-native-library.xps) |
| `WindowsLib` | `WindowsLib "library"` | Windows native library. | Selects Windows native library for declaration. | [platform-native-library.xps](../samples/platform-native-library.xps) |
| `LinuxLib` | `LinuxLib "library"` | Linux native library. | Selects Linux native library for declaration. | [platform-native-library.xps](../samples/platform-native-library.xps) |
| `MacOSLib` | `MacOSLib "library"` | macOS native library. | Selects macOS native library for declaration. | [platform-native-library.xps](../samples/platform-native-library.xps) |
| architecture library selectors | `WindowsX64Lib`, `WindowsArm64Lib`, `LinuxX64Lib`, `LinuxArm64Lib`, `MacOSX64Lib`, `MacOSArm64Lib` | architecture-specific library path/name. | Overrides native asset for exact OS/architecture target. | [native-architecture-assets.xps](../samples/native-architecture-assets.xps) |
| `WindowsAlias` | `WindowsAlias "name"` | Windows entry-point name. | Selects Windows native alias. | [platform-native-library.xps](../samples/platform-native-library.xps) |
| `LinuxAlias` | `LinuxAlias "name"` | Linux entry-point name. | Selects Linux native alias. | [platform-native-library.xps](../samples/platform-native-library.xps) |
| `MacOSAlias` | `MacOSAlias "name"` | macOS entry-point name. | Selects macOS native alias. | [platform-native-library.xps](../samples/platform-native-library.xps) |
| `Reference` | `Reference "path.dll"` | application-local managed assembly path. | Stages/references managed .NET assembly. | [managed-reference.xps](../samples/managed-reference.xps) |
| `ReferenceNative` | `ReferenceNative "path" Runtime "rid"` | native dependency path and target RID. | Packages target-specific native dependency for managed reference/runtime. | [managed-reference-native.xps](../samples/managed-reference-native.xps) |

## Compiler CLI

See [Getting started](getting-started.md) for hosting commands and deployment packaging.

| Command/option | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| compile source | `xpscriptc source.xps -o output` | source file and output path. | Compiles XPScript. | [hello.xps](../demo/console/hello.xps) |
| run source | `xpscript run source.xps [--Args "arg1 arg2 ..."]` | source plus optional script arguments. | Compiles in isolated temp output and runs immediately. | [hello.xps](../demo/console/hello.xps) |
| `-o` | `-o path` | output path. | Selects compiler output. | [hello.xps](../demo/console/hello.xps) |
| `--platform` / `--rid` | `--platform RID` or `--rid RID` | runtime identifier such as `win-x64`, `linux-x64`, `osx-arm64`. | Selects target runtime. | [platform-shell.xps](../samples/platform-shell.xps) |
| `--runtime=false` | `--runtime=false` | none | Produces framework-dependent output. | [hello.xps](../demo/console/hello.xps) |
| `--result-format` | `--result-format text|json|xml` | result serialization format. | Selects compiler diagnostics/result format. | [compiler-errors.xps](../samples/compiler-errors.xps) |
| `--` | `-- scriptArg1 ...` | remaining values passed to script. | Ends compiler option parsing. | [application-runtime.xps](../samples/application-runtime.xps) |
| XPScript WebServer `web` | `xpscript web --root PATH [options]` | web root plus host options. | Starts XPScript WebServer web host. | [index.xps](../demo/kestrel/index.xps) |
| FastCGI | `xpscript fastcgi --root PATH --listen ADDRESS:PORT` | web root and private FastCGI endpoint. | Starts persistent FastCGI host. | [index.xps](../demo/fastcgi/index.xps) |
| WebIIS target | `xpscript compile source.xps --target webiis` | source route and `webiis` target. | Creates direct IIS deployment package/target output. | [main.xps](../demo/webiis/main.xps) |

### Byte arrays

XPScript supports an explicit `Byte[]` variable for binary data returned by APIs such as image, file, HTTP, archive, and encoding operations.

```xpscript
Dim bytes As Byte[]
bytes = img.ToBytes("png")
Print Len(bytes)
```

`Byte[]` is a binary byte array. `Len(bytes)` returns the number of bytes in the array. `LenB(bytes)` also returns the number of bytes. A newly declared `Byte[]` is an empty array, so its length is zero. Use `Variant` when code intentionally needs a dynamically typed value instead of an explicitly typed byte array.

An explicitly declared `Variant` may receive dynamic member calls such as
`parsed.Stringify()`, including with `Option Declare`. This applies only to
member calls on that declared Variant; it does not allow undeclared variable
names. `json-reference.xps` covers the CLI and MCP validation and runtime path.

