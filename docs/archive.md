# Archive

`Archive` provides ZIP support by default and optional extended archive support when the constructor's second argument is the literal `True`.

```xpscript
Dim zip As New Archive("backup.zip")
Dim extended As New Archive("backup.7z", True)
```

The `True`/`False` argument must be a compile-time literal so XPScript can include only the dependencies required by the application.

## Iterating entries

Existing collection APIs remain available:

```xpscript
ForAll entry In archive.Entries
    Print entry.FullName
End ForAll

ForAll entry In archive.Files()
    Print entry.FullName
End ForAll

ForAll entry In archive.Folders()
    Print entry.FullName
End ForAll
```

An iterator-style API is also available:

```xpscript
Dim entry As ArchiveEntry
Set entry = archive.GetFirstEntry()

While entry Is Not Nothing
    If entry.IsFile Then
        Print "File: " & entry.FullName
    ElseIf entry.IsFolder Then
        Print "Folder: " & entry.FullName
    End If

    Set entry = archive.GetNextEntry(entry)
Wend
```

`IsFile` and `IsFolder` are mutually exclusive. Every `ArchiveEntry` is one or the other. `IsDirectory` is not part of the public XPScript API.

| Member | Syntax | Parameters | Description |
| --- | --- | --- | --- |
| `Archive.GetFirstEntry` | `archive.GetFirstEntry()` | none | Returns the first archive entry, or `Nothing` when the archive is empty. |
| `Archive.GetNextEntry` | `archive.GetNextEntry(previousEntry)` | `previousEntry`: the current `ArchiveEntry`. | Returns the next archive entry, or `Nothing` at the end. |
| `MemoryArchive.GetFirstEntry` | `archive.GetFirstEntry()` | none | Returns the first in-memory archive entry, or `Nothing` when empty. |
| `MemoryArchive.GetNextEntry` | `archive.GetNextEntry(previousEntry)` | `previousEntry`: the current `ArchiveEntry`. | Returns the next in-memory archive entry, or `Nothing` at the end. |
| `ArchiveEntry.IsFolder` | `entry.IsFolder` | none | True when the entry represents a folder. |

## ArchiveEntry properties

The public entry surface includes:

- `Name`
- `FullName`
- `Extension`
- `Size`
- `CompressedSize`
- `CompressionRatio`
- `Created`
- `Modified`
- `CRC`
- `IsFile`
- `IsFolder`
- `IsEncrypted`

## Format capability matrix

| Format | Default Archive | `Archive(..., True)` read | `Archive(..., True)` write | Notes |
| --- | --- | --- | --- | --- |
| ZIP | Read/write | Read/write | Read/write | Password-protected ZIP read requires `True`; encrypted ZIP writing is not supported. |
| 7z | No | Yes | Yes | Existing archives can be rebuilt when modified. |
| TAR | No | Yes | Yes | Existing archives can be rebuilt when modified. |
| GZip | No | Yes | Yes | Single-entry format. |
| TAR.GZip / TGZ | No | Yes | Yes | Multi-entry compressed TAR. |
| TAR.BZip2 | No | Yes | Yes | Multi-entry compressed TAR. |
| TAR.LZip | No | Yes | Yes | Multi-entry compressed TAR. |
| RAR | No | Yes | No | Read/extract only. |
| BZip2 | No | Yes | No | Raw single-stream write is not exposed. |
| LZip | No | Yes | No | Raw single-stream write is not exposed. |
| XZ | No | Yes | No | Read-only. |
| Zstandard | No | Yes | No | Read-only. |
| ARC / ARJ / ACE / LZW and other supported legacy readers | No | Where supported | No | Read-only. |

When the compiler can determine that a requested operation is unsupported, it reports that at compile time instead of deferring the failure to runtime.

## Passwords

`Password` is currently a read/decryption capability.

```xpscript
Dim archive As New Archive("secure.zip", True)
archive.Password = "secret"
archive.Open()
```

Creating or modifying a password-protected ZIP is not supported. XPScript reports this at compile time when it can determine the invalid write sequence.

## In-memory archives

ZIP can be created entirely in memory without extended support:

```xpscript
Dim archive As New Archive()
archive.Create("zip")
archive.AddText("manifest.txt", "hello")

Dim data As Variant
data = archive.ToBytes()
```

Extended in-memory archives are opened with `True`. TAR, 7z and supported compressed-TAR formats can also be created and rebuilt in memory.

```xpscript
Dim seed() As Byte
Dim archive As New Archive(seed, True)
archive.Create("7z")
archive.AddText("manifest.txt", "hello")

Dim data As Variant
data = archive.ToBytes()
```

## Platform status

Core ZIP, in-memory ZIP and iterator regression tests are configured for Windows, Linux and macOS. Extended archive regressions run in the Archive test coverage. In browser/WASM applications, Archive is a server-side-only API and is validated through the normal [ServerSide] boundary. Android and iOS still require separate runtime/AOT/trimming validation.


## Server-side archive handling

Filesystem archive operations run through the normal XPScript filesystem boundary. Source paths and extraction targets are resolved by the runtime before archive access, and archive entry names are treated as untrusted input. Extraction rejects absolute paths, traversal, symbolic links and reparse-point escapes. For web applications, keep archive files and extraction directories outside static-file roots unless the extracted content is intentionally public.

For browser applications that need server filesystem access, perform the archive operation through the normal XPScript server-side execution model instead of attempting to expose a client filesystem path.

## Browser/WASM

`Archive` is server-side only in a `[Platform:browser-wasm]` application. Create and use Archive objects inside module-level `[ServerSide]` Functions or Subs. Archive use in browser-side procedures, class methods or module-level browser state is rejected with the normal execution-context diagnostic.

SharpCompress and the archive runtime stay in the server companion and are never packaged into the client WebAssembly bundle. Server-side archive code may use filesystem paths or in-memory Byte arrays. An in-memory archive can be returned as a browser download with `SendToBrowser(downloadName)`:

```xpscript
[Anonymous]
[ServerSide]
Sub DownloadArchive()
    Dim archive As New Archive()
    archive.Create("zip")
    archive.AddText("payload.txt", "server")
    Call archive.SendToBrowser("archive.zip")
End Sub
```

The Browser-WASM bridge transports the server response and creates the browser download without moving SharpCompress or archive processing into WebAssembly. Apply the normal route authorization attributes to the server-side procedure; `[Anonymous]` above is only appropriate when the download is intentionally public.

Arbitrary client filesystem extraction, client-side archive listing and client-side archive creation are intentionally not part of the Browser-WASM Archive API.

## Android and iOS

Use application-sandbox paths supplied by the platform and prefer Byte-array workflows when archives originate from HTTP, MIME or database content. Do not assume desktop filesystem paths are portable to Android or iOS.

The archive runtime has not yet completed Android/iOS target, trimming, AOT and larger-archive memory-pressure validation. Those platforms therefore remain validation targets rather than declared fully supported archive platforms.
