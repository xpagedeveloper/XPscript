# Parser responsibility map

The production AST path owns lexical tokenization, declaration parsing, statement parsing, expression parsing and syntax diagnostics. `DeclarationParser` selects procedure, class, Type, and native `Declare` declarations; `StatementParser` owns block structure and statement spans; expression parsing owns precedence and call/member/index syntax. String tokens consume backslash-escaped and doubled quotes, multiline `{...}`/`|...|` literals, and embedded newlines directly in the lexer; XPS1001 unescaped-quote and XPS1012 unterminated-multiline diagnostics retain token spans and metadata. XPAITool callback validation reads module procedures from the compilation unit and `.AddFunction` call arguments from lexer tokens, ignoring occurrences inside comments and string literals. Labels and control-flow forms such as `GoTo`, `GoSub`/`Return`, supported error-handler flow, and lexical `With` scopes have AST syntax/binding/emission paths and focused executable coverage.

## Syntax family ownership index

This index maps the documented syntax areas to their primary parser/owner and
the compatibility matrix that records current evidence. It is a navigation
map, not a completion claim: a row remains open until documented forms,
diagnostics, CLI/MCP evidence, and independent reference differences are
classified in the linked matrix.

| Syntax family | Primary syntax/owner | Evidence and open-work index |
| --- | --- | --- |
| Identifiers, names, scopes and reserved words | `SyntaxLexer`, `DeclarationParser`, parsed declaration/local/parameter nodes, `ReservedIdentifierPreprocessor` | [Identifier scopes and reserved names](ast-supported-syntax-compatibility-matrix.md#identifier-scopes-and-reserved-names) |
| Numeric, string, Boolean, date, Nothing/Null/Empty and size literals | `SyntaxLexer`, `LiteralExpressionSyntax`, expression binder and `DefTypeMap` | [Numeric literals](ast-supported-syntax-compatibility-matrix.md#numeric-literals); [DefType](ast-supported-syntax-compatibility-matrix.md#deftype-default-typing-and-ranges); [expressions, operators and built-ins](ast-supported-syntax-compatibility-matrix.md#expressions-operators-precedence-conversion-strings-and-built-ins) |
| Module/class/procedure/Type/Enum declarations and attributes | `DeclarationParser`, `SymbolTable`, declaration binders and `AstTypeDeclarationLowering` | [Declarations, scopes, procedures and parameters](ast-supported-syntax-compatibility-matrix.md#declarations-scopes-procedures-parameters-and-return-behavior) |
| Comments, separators, line continuation, multiline strings and Include/Use | `SyntaxLexer`, `DeclarationParser`, `StatementParser`, `IncludeSourcePreprocessor` | [Source structure, comments, continuation and Include](ast-supported-syntax-compatibility-matrix.md#source-structure-comments-continuation-include) |
| Assignment, calls, member/index access, operators, precedence and conversions | expression parser, `ExpressionBinder`, bound expression/emitter pipeline | [Expressions, operators and built-ins](ast-supported-syntax-compatibility-matrix.md#expressions-operators-precedence-conversion-strings-and-built-ins) |
| If/ElseIf/Else, Select, loops, labels, GoTo/GoSub/Return and On Error/Resume | `StatementParser`, `StatementBinder`, `BoundStatementEmitter`, `BoundErrorFlowEmitter` | [Branching, loops, labels and error flow](ast-supported-syntax-compatibility-matrix.md#branching-loops-labels-and-error-flow), including its transfer × handler/resume interaction table |
| Arrays, Lists, For/ForAll, ReDim, Preserve and Erase | statement/expression binders, array/List storage lowering and runtime providers | [Arrays, Lists and iteration](ast-supported-syntax-compatibility-matrix.md#arrays-lists-and-iteration) |
| Classes, inheritance, constructors/destructors, methods, properties and events | declaration/member binders, object support registry, lifecycle and property emitters | [Classes and lifecycle](ast-supported-syntax-compatibility-matrix.md#classes-inheritance-constructors-destructors-and-properties) |
| Runtime statements, file I/O, native declarations and host APIs | statement binders, `CompilerDriver`, runtime providers and platform adapters | [Runtime statements and host APIs](ast-supported-syntax-compatibility-matrix.md#runtime-statements-and-host-apis-console-files-process-dates-xmljson-databases-images-ui); [compiler commands and target/runtime options](ast-supported-syntax-compatibility-matrix.md#compiler-commands-target-selection-and-runtime-options) |
| Notes declarations, object construction and member calls | `AstNotesRuntimeSurfaceSupport`, Notes binders, `AstModuleFieldSupport` and bound emitters | [Notes object construction and runtime APIs](ast-supported-syntax-compatibility-matrix.md#notes-object-construction-and-runtime-apis); [Notes AST migration evidence and compatibility gaps](ast-preprocessor-inventory.md#notes-ast-migration-evidence-and-remaining-compatibility-gaps) |
| Web REST route parameters and binding annotations | `ParameterAttributeSyntax`, web endpoint compilation and host request binder | [Web REST parameter binding annotations](ast-supported-syntax-compatibility-matrix.md#web-rest-parameter-binding-annotations) |

The row index is derived from the documented syntax and construct headings in
the language reference. Keep it synchronized when that reference adds or
renames a syntax family. A successful parse or compile is not runtime
compatibility evidence; the linked matrix records those levels separately.
See [ast-test-coverage-map.md](ast-test-coverage-map.md) for permanent fixture
destinations and [ast-preprocessor-inventory.md](ast-preprocessor-inventory.md)
for source rewrites that remain around or before the syntax-tree boundary.

The former `XPScriptTranspiler` shim, legacy CLI aliases, and `AdvancedXPScriptTranspiler` expression oracle have been removed. Pre-parse normalization and generated-source transforms still exist for host integration and language/runtime behavior; their current responsibilities are listed in [ast-preprocessor-inventory.md](ast-preprocessor-inventory.md) and [ast-regex-rewrite-inventory.md](ast-regex-rewrite-inventory.md). The open migration work is to map every documented syntax/runtime form to AST implementation and permanent compatibility evidence.
