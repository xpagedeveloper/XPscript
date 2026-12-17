# ForAll iteration

`ForAll` is XPscript's first-class collection iteration statement. The language uses one iteration model across supported collection/runtime types instead of introducing a separate loop form for each API.

```xpscript
ForAll item In collection
    Print item
End ForAll
```

## Supported iterable values

`ForAll` supports:

- one-dimensional XPscript arrays,
- XPscript Lists,
- JSON array/runtime values that expose enumerable semantics,
- database row/result collections that expose enumerable semantics,
- filesystem arrays returned by functions such as `Files()`, `Directories()`, and `ReadLines()`,
- other runtime values that expose the common enumerable contract,
- XPscript class instances that provide a public parameterless `Iterator()` function.

The compiler/runtime routes these through the same `ForAll` enumeration path. APIs should expose enumerable values rather than invent API-specific loop statements.

In web routes, pass `Request.Files()` or `Request.Files(name)` directly to `ForAll` to visit uploaded files. The direct calls are typed as enumerable collections for iteration. If assigned to a `Variant` first, the non-array Variant rule applies and that Variant is one item.

## XPscript classes

A user class becomes iterable by exposing:

```xpscript
Public Function Iterator() As Variant
```

`Iterator()` must return another supported iterable value. It must not return the object itself.

Example:

```xpscript
Class Words
    Public Function Iterator() As Variant
        Iterator = Array("one", "two", "three")
    End Function
End Class

Sub Main()
    Dim words As Words
    Set words = New Words()

    ForAll word In words
        Print word
    End ForAll
End Sub
```

Class construction still follows the normal XPscript rule: class instances are created with `New`.

## Lists

Lists participate in the common iteration model while retaining XPscript's existing List alias semantics. A `ForAll` alias over a List still supports list-specific behavior such as `ListTag(alias)` and assignment through the alias where supported.

Experimental AST compilation uses the shared List runtime for declared Lists: alias reads/writes, `ListTag`, nested loops with separate aliases and snapshot iteration are covered by `tests/ast-compile-probe/forall-list-alias.xps`. New entries added during an active iteration are visited on a subsequent iteration. ByRef alias copy-back, initialized List declarations and the complete List API are still migration work; see [AST emission](ast-csharp-emitter.md).

`Erase list(tag)` removes a tag; `Erase list` clears all entries. Snapshot iteration skips tags removed before they are visited. Experimental AST verifies these declared-List forms with `tests/ast-compile-probe/list-erase.xps`.

## Arrays

One-dimensional arrays yield one scalar item per element.

```xpscript
Dim values(2) As Integer
ForAll value In values
    Print value
End ForAll
```

A multidimensional array is treated like a spreadsheet: each iteration yields
one row as an array, and the remaining dimensions are flattened into that
row's columns in row-major order. Use a `Variant` loop variable to receive each
row.

```xpscript
Dim matrix(1, 1) As Integer

ForAll row In matrix
    Print row(0), row(1)
End ForAll
```

For higher-rank arrays, the first dimension selects the row and all remaining
dimensions form that row's columns in row-major order.

## Variant values

When the collection expression has type `Variant`, `ForAll` checks its runtime
value. A one-dimensional array is iterated element by element, regardless of
its element type. A multidimensional array yields row arrays as described
above. Any non-array value is treated as one item, including strings and
`Nothing`. JSON array objects held in a Variant are also enumerated as arrays.
The regression `tests/ast-compile-probe/variant-forall-array.xps` covers
Integer, String, Boolean, Double, Byte and Variant-element arrays, JSON arrays,
scalar/string/`Nothing` values, and two- and three-dimensional row iteration.

## Filesystem collections

Modern filesystem functions return XPscript arrays and therefore use normal `ForAll` syntax:

```xpscript
files = Files("src", "*.xps", True)

ForAll file In files
    Print file
End ForAll
```

No filesystem-specific iteration construct is required.

## Runtime design rule

New collection-like runtime APIs should integrate with the common iterable contract whenever practical. Do not add a new XPscript loop model merely because a backend or runtime type has its own native iterator abstraction.
