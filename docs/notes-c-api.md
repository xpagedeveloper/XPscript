# HCL Notes/Domino C API wrapper

XPscript exposes a native HCL Notes/Domino object model backed by the Notes/Domino C API. The implementation does not use the Domino Java APIs, JNI, JNA, or JNX.

Notes objects require the native Notes runtime and are server-side capabilities. They
must not be executed directly in browser WebAssembly. Use them only in procedures
marked `[ServerSide]`; the server companion executes those procedures. A core-only
`NotesSession` declaration can compile without activating MIME or rich-text
dependencies, but it does not make Notes execution available in the browser.

The supported XPscript Notes classes are:

- `NotesSession`
- `NotesDatabase`
- `NotesDBDirectory`
- `NotesViewColumn`
- `NotesView`
- `NotesDocumentCollection`
- `NotesNoteCollection`
- `NotesDocument`
- `NotesItem`
- `NotesRichTextItem`
- `NotesName`
- `NotesDateTime`
- `NotesAgent`

Except for `NotesSession`, objects are created from another Notes object rather than with `New`. Every Notes object supports `Recycle()`, and every wrapper exposes `IsRecycled` while it is alive. Explicitly recycling a typed Notes variable sets that XPscript variable to `Nothing`, except for `NotesSession`; the session reference remains available so `session.IsRecycled` can be checked after recycling.

Numeric Notes properties exposed as 32-bit integers accept XPscript numeric values through Variant references, including case-insensitive member names. Conversion is checked before invoking the setter, so overflow leaves the previous value intact. See `samples/notes-richtext-numeric-setters-runtime-test.xps`.

`NotesStream.Open` resolves relative filenames against the application working directory captured before loading Notes, so Notes changing the process working directory does not redirect stream files into the Notes installation. Absolute filenames remain supported. See `samples/notes-stream-runtime-test.xps`.

## NotesSession

DXL importer/exporter `Log` reads a native result-log copy using the MEMHANDLE memory API and releases that copy after conversion to a string. Reading `Log` repeatedly does not recycle the importer/exporter. DXL importer handles remain 32-bit MEMHANDLE values, including on 64-bit Windows. Declare factory results as `NotesDXLImporter` and `NotesDXLExporter` for AST-checked properties, methods, and recycle handling; see `samples/notes-dxl-import-export-surface.xps`.

`database.GetModifiedDocuments(since, NotesConst.All)` selects all supported note classes (`32767`). Use `NotesConst.Data` for data documents, or omit the class argument for the data-document default. Zero is not a valid note-class mask. The executable regression is `samples/notes-modified-documents-runtime-test.xps`.

Exactly one `NotesSession` may be active in a process. The first constructor argument can be the directory containing the Notes/Domino native runtime, or a path to `notes.ini`. When it is a `notes.ini` path, XPscript reads its `NotesProgram` entry to locate the native runtime and uses that INI for session initialization. In that form, the optional second argument is the ID password. When the first argument is a runtime directory, the second argument remains an optional explicit `notes.ini`, and the third optional argument is the ID password.

`New NotesSession()` performs platform autodetection. On Windows it checks the HCL Notes installer key and then the HCL Domino installer key for `PROGDIR`. If registry access is unavailable, it also checks the standard `Program Files\HCL\Notes` and `Program Files\HCL\Domino` directories. A candidate is accepted only when `nnotes.dll` exists and `notes.ini` exists either beside it or in its `Data` subdirectory. The shared runtime then resolves `notes.ini` from an explicit value, `NOTESINI`, the program/current directory, or the registry `DATADIR`; its `Directory=` entry supplies `DataDir`. If no valid installation is found, the constructor returns `Nothing` rather than guessing a runtime path. Native Notes initialization still requires a usable local ID file and matching Notes configuration.

```xpscript
Dim session As NotesSession
Set session = New NotesSession("C:\Program Files\HCL\Notes")

Dim sessionWithIni As NotesSession
Set sessionWithIni = New NotesSession("C:\Program Files\HCL\Notes", "C:\NotesData\notes.ini")

Dim sessionFromIni As NotesSession
Set sessionFromIni = New NotesSession("C:\Program Files\HCL\Notes\notes.ini")

Dim sessionFromIniWithPassword As NotesSession
Set sessionFromIniWithPassword = New NotesSession("C:\Program Files\HCL\Notes\notes.ini", Environ("NOTES_ID_PASSWORD"))
```

The INI-based form requires a non-empty `NotesProgram` entry. It also honors the INI's `Directory` and `KeyFileName` entries for the Notes data directory and ID file.

### Properties

| Property | Type | Access | Description |
| --- | --- | --- | --- |
| `RuntimeDirectory` | String | read-only | Resolved Notes/Domino runtime directory. |
| `NotesIni` | String | read-only | Resolved `notes.ini` path, or an empty string when the default configuration is used. |
| `Username` | String | read-only | Current Notes user name. |
| `UserName` | String | read-only | Alias of `Username`. |
| `EffectiveUserName` | String | read-only | Effective Notes user name for the active session; currently the native session user name. |
| `CommonUsername` | String | read-only | Common-name form derived from the current Notes user name. |
| `CommonUserName` | String | read-only | Alias of `CommonUsername`. |
| `UserNameObject` | NotesName | read-only | A NotesName wrapper created from the active session user name. Recycle it when no longer needed. |
| `NotesVersion` | String | read-only | Notes/Domino runtime version text. |
| `NotesBuildVersion` | Long | read-only | Runtime build number. |
| `IsRecycled` | Boolean | read-only | `True` after the session has been recycled. |

### Functions and methods

| Member | Return type | Description |
| --- | --- | --- |
| `PingServer(serverName)` | Boolean | Uses the native `NSPingServer` call to determine whether a Domino server is reachable. Returns `True` for reachable, busy, or restricted servers, and `False` for empty names, unresolved/unreachable servers, or other ping errors. |
| `OpenDatabase(server, filePath)` | `NotesDatabase` | Opens a local or server NSF. An empty server selects a local database. If the database cannot be opened, a `NotesDatabase` object is still returned with `IsOpen = False`. |
| `OpenByReplicaID(server, replicaId)` | `NotesDatabase` | Locates and opens a database by replica ID. Returns a closed `NotesDatabase` wrapper if the database cannot be located or opened. |
| `CreateName(value)` | `NotesName` | Creates and parses a Notes name. |
| `CreateDateTime(value)` | `NotesDateTime` | Parses a Notes date/time value. |
| `CreateDateTimeNow()` | `NotesDateTime` | Creates a Notes date/time representing the current time. |
| `Recycle()` | Void | Recycles child objects, terminates the Notes runtime, releases the password hook if used, and unloads the native runtime. |

## NotesDBDirectory

Obtain a directory with `session.GetDbDirectory(server)`. Its `Name` and
`Parent` identify the selected directory; `GetFirstDatabase(type)` and
`GetNextDatabase()` enumerate database wrappers without opening each database.
Use `OpenDatabase(filePath)` when you want to open one explicitly. Keep the
result typed as `NotesDBDirectory` for checked member access and recycle
handling. See `samples/notes-dbdirectory-runtime-test.xps`.

## NotesDatabase

Create a database from `NotesSession`.

```xpscript
Dim db As NotesDatabase
Set db = session.OpenDatabase("", "names.nsf")

Dim serverDb As NotesDatabase
Set serverDb = session.OpenDatabase("CN=Domino01/O=Example", "apps\customers.nsf")
```

### Properties

| Property | Type | Access | Description |
| --- | --- | --- | --- |
| `Parent` | `NotesSession` | read-only | Owning session. |
| `Server` | String | read-only | Server supplied when the database was opened. Empty for local databases. |
| `FilePath` | String | read-only | NSF path supplied or resolved when opening the database. |
| `FileName` | String | read-only | Final path component of `FilePath`. |
| `IsOpen` | Boolean | read-only | `True` when the native database handle is open. |
| `OpenError` | String | read-only | Error text from the most recent failed database open, or an empty string when no error was recorded. |
| `Title` | String | read/write | Database title. Setting the property updates the NSF title when the database is open. |
| `Categories` | String | read/write | Database categories. |
| `TemplateName` | String | read-only | Template name stored by the database. |
| `DesignTemplateName` | String | read-only | Design template name stored by the database. |
| `ReplicaID` | String | read-only | Database replica ID. |
| `Size` | Long | read-only | Database storage bytes returned by the C API. Kept for LotusScript compatibility; `SizeBytes` is the explicit byte-count name. |
| `SizeBytes` | Long | read-only | Database space usage in bytes returned by the C API. |
| `PercentUsed` | Double | read-only | Percentage of allocated database space currently used. |
| `CurrentAccessLevel` | Integer | read-only | Current user's numeric Notes database access level. |
| `IsRecycled` | Boolean | read-only | `True` after the wrapper has been recycled. |
| `Agents` | NotesAgent array | read-only | All agent design elements in the database. Agent wrappers retain their Note IDs and open native agent handles only when needed. |
| `Forms` | NotesForm array | read-only | All form design elements in the database. Form wrappers retain their Note IDs and open design documents only when needed. |
| `Views` | NotesView array | read-only | All view and folder design elements in the database. |

### Functions and methods

| Member | Return type | Description |
| --- | --- | --- |
| `OpenView(name)` | `NotesView` or `Nothing` | Opens a view by name. Returns `Nothing` when the database is closed. Empty view names raise runtime error 5. |
| `GetDocumentByNoteId(noteId)` | `NotesDocument` or `Nothing` | Opens a document by numeric or hexadecimal Note ID. |
| `OpenDocumentByNoteId(noteId)` | `NotesDocument` or `Nothing` | Alias of `GetDocumentByNoteId`. |
| `GetDocumentByUNID(unid)` | `NotesDocument` or `Nothing` | Opens a document by Universal ID. |
| `OpenDocumentByUNID(unid)` | `NotesDocument` or `Nothing` | Alias of `GetDocumentByUNID`. |
| `Search(formula)` | `NotesDocumentCollection` or `Nothing` | Executes a formula search with no explicit result limit. |
| `Search(formula, maxResults)` | `NotesDocumentCollection` or `Nothing` | Executes a formula search and limits results when `maxResults > 0`. |
| `FTSearch(query)` | `NotesDocumentCollection` or `Nothing` | Runs a full-text search against the database. |
| `FTSearch(query, maxResults)` | `NotesDocumentCollection` or `Nothing` | Runs a full-text search with a result limit. The database must have the required FT index for the query. |
| `GetAgent(name)` | `NotesAgent` or `Nothing` | Obtains an agent; use `Run()`, `RunWithDocumentContext(document)`, or `RunOnServer()` to execute it. |
| `Recycle()` | Void | Recycles owned views, documents, collections, agent results, and then closes the native database handle. |

`FullTextSearch` was an earlier internal/public name. The supported XPscript API is `FTSearch`.

## NotesView

Create a view from an open `NotesDatabase`.

```xpscript
Dim view As NotesView
Set view = db.OpenView("People")
```

`view.Columns` returns typed `NotesViewColumn` objects. Each column exposes
its position, item name, title/formula, width, font and number/date formatting,
sort/display flags, and Domino query classification. Recycle a column when
finished. The compile-only `samples/notes-view-extended-surface.xps` covers
all exposed column members; `samples/notes-view-columnnames-domino-runtime-test.xps`
covers live view metadata.

`NotesViewEntry.IsConflict` is `True` when the underlying document contains the native `$Conflict` marker. Category and total entries return `False`; the AST runtime reads the marker through the native Notes API.

Declare navigation results with their Notes types: `CreateViewNav()` returns
`NotesViewNavigator`, `CreateViewEntryCollection()` returns
`NotesViewEntryCollection`, and entry retrieval methods return
`NotesViewEntry`. These types receive AST member checking and typed recycle
handling. See `samples/notes-view-navigator-entry-extended-surface.xps` for
the supported navigation calls.

### Properties

| Property | Type | Access | Description |
| --- | --- | --- | --- |
| `Name` | String | read-only | View name used when opening the collection. |
| `AutoUpdate` | Boolean | read/write | Controls whether document navigation refreshes the native collection before locating the next document. Defaults to `True`. |
| `IsRecycled` | Boolean | read-only | `True` after the wrapper has been recycled. |

### Functions and methods

| Member | Return type | Description |
| --- | --- | --- |
| `GetDocumentByKey(key)` | `NotesDocument` or `Nothing` | Finds the first matching document using a partial text-key match. A scalar key targets the first sorted text column. |
| `GetDocumentByKey(key, exactMatch)` | `NotesDocument` or `Nothing` | Finds the first document by text key and controls exact versus partial matching. |
| `GetDocumentByKey(keys, exactMatch)` | `NotesDocument` or `Nothing` | When `keys` is an XPScript array, matches the supplied keys against successive sorted view columns. Arrays containing numeric or `NotesDateTime` values use native `NIFFindByKey`; text-only arrays use the managed comparison path. |
| `GetAllDocumentsByKey(key)` | `NotesDocumentCollection` | Returns all exact text-key matches. |
| `GetAllDocumentsByKey(key, exactMatch)` | `NotesDocumentCollection` | Returns text-key matches and controls exact versus partial matching. |
| `GetAllDocumentsByKey(keys, exactMatch)` | `NotesDocumentCollection` | When `keys` is an XPScript array, returns documents matching all supplied keys across successive sorted view columns. Arrays containing numeric or `NotesDateTime` values use native `NIFFindByKey`; text-only arrays use the managed comparison path. |
| `FTSearch(query)` | `NotesDocumentCollection` | Runs a full-text search scoped to the view. |
| `FTSearch(query, maxResults)` | `NotesDocumentCollection` | Runs a view full-text search with a result limit. |
| `GetFirstDocument()` | `NotesDocument` or `Nothing` | Starts navigation from the beginning of the view and returns the first document. |
| `GetNextDocument(document)` | `NotesDocument` or `Nothing` | Locates `document` in the current view state and returns the immediate next document. Returns `Nothing` if the supplied document is no longer present or is the last document. |
| `Refresh()` | Void | Calls the native collection update and rebuilds the view navigation snapshot. |
| `Recycle()` | Void | Closes the native NIF collection handle. |

### AutoUpdate navigation semantics

Each `NotesView` instance has independent navigation state, even when two objects point to the same underlying view design.

With `AutoUpdate = True`, `GetFirstDocument()` and `GetNextDocument(doc)` update the collection and read the current view order before returning a document. `GetNextDocument` finds the supplied document by Note ID in that current order.

With `AutoUpdate = False`, switching the property to `False` updates the collection once and captures the current Note ID order. `GetFirstDocument()` and `GetNextDocument(doc)` then use that frozen order. `Refresh()` explicitly refreshes that particular view object even while `AutoUpdate` is `False`.

```xpscript
Dim liveView As NotesView
Dim frozenView As NotesView

Set liveView = db.OpenView("($VIMGroups)")
Set frozenView = db.OpenView("($VIMGroups)")

liveView.AutoUpdate = True
frozenView.AutoUpdate = False
```

## NotesDocumentCollection

Searches and view lookups return copied Note IDs. The collection does not keep all matching notes open.

### Properties

| Property | Type | Access | Description |
| --- | --- | --- | --- |
| `Count` | Integer | read-only | Number of Note IDs in the collection. |
| `FirstNoteId` | String or `Nothing` | read-only | First Note ID as an 8-digit hexadecimal string, or `Nothing` for an empty collection. |
| `IsRecycled` | Boolean | read-only | `True` after the wrapper has been recycled. |

### Functions, indexing, and bounds

| Member | Return type | Description |
| --- | --- | --- |
| `GetNoteIdString(index)` | String | Returns the Note ID at a zero-based index as an 8-digit hexadecimal string. |
| `Get(index)` | String | Alias of `GetNoteIdString(index)`. |
| `collection(index)` | String | XPscript index syntax. The compiler rewrites this to `GetNoteIdString(index)`. |
| `LBound(collection)` | Integer | Returns `0`. |
| `UBound(collection)` | Integer | Returns `Count - 1`. |
| `Recycle()` | Void | Releases the managed Note ID snapshot. |

To open a returned document, pass the Note ID to the owning database:

```xpscript
Dim docs As NotesDocumentCollection
Dim doc As NotesDocument
Dim noteId As String

Set docs = db.Search("@All", 10)
If docs.Count > 0 Then
    noteId = docs(0)
    Set doc = db.GetDocumentByNoteId(noteId)
End If
```

## NotesNoteCollection

Create a design-note collection from an open database, select note classes or
design elements, and call `BuildCollection()` before iterating Note IDs. Keep
the result typed as `NotesNoteCollection` for checked access to members such as
`Count`, `GetFirstNoteID()`, and `GetNextNoteID(noteId)`. See
`samples/notes-note-collection-surface.xps`.

## NotesDocument

A `NotesDocument` owns an open native note handle and is created from a database, view navigation, or another Notes API returning a document.

### Properties

| Property | Type | Access | Description |
| --- | --- | --- | --- |
| `NoteId` | Long-compatible numeric value | read-only to XPscript | Native Note ID value. |
| `NoteIdHex` | String | read-only | Note ID formatted as 8 hexadecimal digits. |
| `UniversalId` | String | read-only | Document Universal ID. |
| `Size` | Long | read-only | Document storage bytes returned by the C API. Kept for LotusScript compatibility; `SizeBytes` is the explicit byte-count name. |
| `SizeBytes` | Long | read-only | Document storage size in bytes returned by the C API. |
| `Items` | String array | read-only | Array containing the name of every item in native item order. Duplicate item names are preserved. No `NotesItem` wrappers are allocated by this property. |
| `IsRecycled` | Boolean | read-only | `True` after the wrapper has been recycled. |

### Functions and methods

| Member | Return type | Description |
| --- | --- | --- |
| `GetFirstItem(itemName)` | `NotesItem`, `NotesRichTextItem`, or `Nothing` | Returns the first matching item. Composite items are returned as `NotesRichTextItem`. |
| `CreateNotesItem(itemName)` | `NotesItem` | Creates an empty text item and returns its wrapper. Item name cannot be empty. |
| `ReplaceItemValue(itemName, value)` | `NotesItem` | Creates the item if necessary, replaces its value, and returns the resulting item wrapper. |
| `HasItem(itemName)` | Boolean | Tests whether an item exists. |
| `GetValue(itemName)` | Variant | Returns the native item value through the basic V1 value conversion. |
| `NotesDocument.GetItemValue` | Variant array | XPscript indexed-value surface. Returns all values as a one-dimensional array. |
| `NotesDocument.GetItemValue(indexed)` | Variant | Returns one zero-based value from a text, number, time, or corresponding list/range item. Out-of-range access raises runtime error 9. |
| `GetString(itemName)` | String | Returns a text value. |
| `GetNumber(itemName)` | Double | Returns a numeric value. |
| `GetDateTime(itemName)` | `NotesDateTime` | Returns a Notes time/date item as a new `NotesDateTime` wrapper. |
| `SetValue(itemName, value)` | Void | Writes a value using the generic native item setter. |
| `SetString(itemName, value)` | Void | Writes a text item. |
| `SetNumber(itemName, value)` | Void | Writes a numeric item. |
| `SetDateTime(itemName, value)` | Void | Writes a `NotesDateTime`. Other value types raise runtime error 13. |
| `RemoveItem(itemName)` | Void | Removes an item by name. |
| `SaveAttachment(attachmentName, path)` | Boolean | Extracts an attachment from the document to `path`. Returns `False` when it cannot be saved. |
| `Save()` | Void | Saves the note with the normal native update path and refreshes its Note ID. Native update errors are raised as XPscript runtime errors. |
| `Save(force)` | Boolean | Saves with optional native force/update-conflict overwrite semantics. Returns `False` for a non-forced update conflict that the runtime can identify; other native errors are raised. |
| `Save(force, createResponse)` | Boolean | Signature-compatible overload. `force` is applied. `createResponse` is currently accepted for compatibility but does not yet create a conflict response document. |
| `Save(force, createResponse, markRead)` | Boolean | Same as the two-argument overload; when `markRead` is `True`, the saved document is marked read for the current Notes user after a successful save. |
| `Recycle()` | Void | Closes the native note handle. |

### Save overload semantics

The Boolean overloads mirror the LotusScript call shape, but not every LotusScript conflict-handling side effect is implemented yet. `force` maps to the native force-update flag. `markRead=True` clears the unread mark for the current user after a successful update. `createResponse` is accepted so existing call sites compile, but XPscript currently does not synthesize a conflict response document from that argument. Do not rely on `createResponse=True` for response-document creation until that behavior is explicitly implemented and covered by a runtime regression.

```xpscript
If Not doc.Save(True, False, True) Then
    Error 5, "Document was not saved"
End If
```

### Item-name rules

Item names used for creation and replacement cannot be empty. Indexed `GetItemValue` access also rejects `Nothing` and empty item names with runtime error 5. Values themselves may be empty.

### Generic item values

`ReplaceItemValue` and `NotesItem.Values` currently support scalar values and one-dimensional arrays of homogeneous text, numeric, or `NotesDateTime` values. Both AST CLR arrays and legacy LSArray values use this contract, including nonzero lower bounds. Mixed arrays and unsupported value kinds raise runtime error 13. An empty or unallocated array writes an empty text value. See `samples/notes-item-array-runtime-test.xps` for executable coverage.

Current numeric handling accepts XPscript/.NET numeric scalar types and writes list values as Notes number lists. Arrays passed to the setter must be one-dimensional.

## NotesItem

`NotesItem` is a wrapper over an item in a `NotesDocument`. It does not own a separate native note handle. Recycling an item wrapper invalidates that wrapper but does not recycle its parent document.

### Properties

| Property | Type | Access | Description |
| --- | --- | --- | --- |
| `Parent` | `NotesDocument` | read-only | Parent document. |
| `Name` | String | read-only | Actual item name. |
| `DateTimeValue` | `NotesDateTime` or `Nothing` | read/write | Returns a date/time wrapper when the item type is a Notes time value. Setting requires a `NotesDateTime`. |
| `IsAuthors` | Boolean | read/write | Authors-item flag state. Enabling it also enables the names and summary flags and clears readers. |
| `IsEncrypted` | Boolean | read/write | Sealed/encrypted item flag. |
| `IsNames` | Boolean | read/write | Names-item flag. Enabling also enables summary. Disabling clears names, readers, and authors flags. |
| `IsProtected` | Boolean | read/write | Protected item flag. |
| `IsReaders` | Boolean | read/write | Readers-item flag state. Enabling also enables names and summary and clears authors. |
| `IsSigned` | Boolean | read/write | Signed item flag. |
| `IsSummary` | Boolean | read/write | Summary item flag. |
| `LastModified` | `NotesDateTime` | read-only | Item modified time as a new `NotesDateTime` wrapper. |
| `Text` | String | read-only | Item converted to text through the Notes C API. |
| `Type` | Integer | read-only | LotusScript-compatible item type code where the runtime has a mapping. |
| `ValueLength` | Long | read-only | Native item value length. |
| `Values` | Variant array | read/write | All item values. Reading returns a one-dimensional XPscript array. Writing accepts the homogeneous V1 value types described above. |
| `IsRecycled` | Boolean | read-only | `True` after the wrapper has been recycled. |

`Values(index)` is supported for a typed `NotesItem`/`NotesRichTextItem` variable. It returns the zero-based indexed value directly without first materializing the full value array.

When an item has the Notes names flag, `Values` and indexed `Values(index)` convert text values to `NotesName` wrappers.

### Type values

The current `Type` mapping includes common Notes/LotusScript-compatible values such as:

| Value | Meaning |
| ---: | --- |
| `1` | Rich text/composite |
| `768` | Number or number range |
| `1024` | Date/time or time range |
| `1074` | Names |
| `1075` | Readers |
| `1076` | Authors |
| `1085` | Object |
| `1280` | Text or text list |
| `1282` | RFC822 text |
| `1536` | Formula |
| `1792` | User ID |

Other native Notes item types are mapped when the runtime recognizes them; unknown types return `0`.

### Functions and methods

| Member | Return type | Description |
| --- | --- | --- |
| `Remove()` | Void | Removes the represented item from its parent document. Subsequent use of that wrapper raises runtime error 91. |
| `CopyToDocument(document)` | `NotesItem` | Copies the item to another document using the same item name. |
| `CopyToDocument(document, newName)` | `NotesItem` | Copies the item and optionally changes its name. An empty `newName` keeps the original name. |
| `Recycle()` | Void | Invalidates the wrapper. |

## NotesRichTextItem

`NotesRichTextItem` is returned by `GetFirstItem` when the native item type is composite/rich text. It inherits all `NotesItem` properties and methods.

### Additional functions and methods

| Member | Return type | Description |
| --- | --- | --- |
| `GetUnformattedText()` | String | Converts the rich-text item to unformatted text through the native C API. |
| `SaveAttachment(attachmentName, path)` | Boolean | Extracts an attachment associated with this rich-text item to `path`. |
| `GetEmbeddedObject(name)` | `NotesEmbeddedObject` or Nothing | Returns a typed wrapper for the named rich-text attachment when it exists. |

```xpscript
Dim item As NotesItem
Dim richText As NotesRichTextItem

Set item = doc.GetFirstItem("Body")
If item <> Nothing Then
    If item.Type = 1 Then
        Set richText = item
        Print richText.GetUnformattedText()
    End If
End If
```

## NotesEmbeddedObject

`NotesEmbeddedObject` is returned by `NotesRichTextItem.GetEmbeddedObject` or
rich-text navigator element access. The wrapper exposes attachment metadata and
can extract the file or return its bytes.

| Member | Return type | Description |
| --- | --- | --- |
| `FileCreated` | `NotesDateTime` | Attachment creation timestamp. |
| `FileEncoding` | Long | Native Notes attachment encoding value. |
| `FileModified` | `NotesDateTime` | Attachment modification timestamp. |
| `FileSize` | Long | Attachment size in bytes. |
| `Name` | String | Attachment name. |
| `Parent` | `NotesRichTextItem` | Owning rich-text item. |
| `Source` | String | Attachment source path. |
| `Type` | Long | Native Notes embedded-object type. |
| `ExtractFile(path)` | Void | Extracts the attachment to `path`. |
| `ToByteArray()` | Byte array | Returns the attachment contents as a zero-based byte array. |

Recycle the wrapper when finished. The returned wrapper depends on its owning
rich-text item remaining alive.

## NotesRichTextSection

`NotesRichTextSection` is returned by rich-text navigator element access. It
exposes the section title and expanded state, plus its bar color and title
style:

| Property | Type | Description |
| --- | --- | --- |
| `Title` | String | Section title text. |
| `IsExpanded` | Boolean | Whether the section is expanded. |
| `BarColor` | NotesColorObject | Section bar color. |
| `TitleStyle` | NotesRichTextStyle | Section title text style. |

`NotesColorObject.NotesColor` and `NotesRichTextStyle` properties can be read
or assigned on these typed objects.

Recycle the wrapper when finished. Its owning rich-text item must remain alive.

## NotesRichTextTable

`NotesRichTextTable` is returned by rich-text navigator element access. The
table exposes its dimensions, direction and style:

| Property | Type | Description |
| --- | --- | --- |
| `RowCount` | Long | Number of rows. |
| `ColumnCount` | Long | Number of columns. |
| `RightToLeft` | Boolean | Whether the table uses right-to-left layout. |
| `Style` | Long | Table style flags. |

Recycle the table when finished;
it depends on its owning rich-text item remaining alive.

## NotesRichTextNavigator

`NotesRichTextNavigator` is returned by `NotesRichTextItem.CreateNavigator()`.
It supports typed search and position operations, including `FindFirstElement`,
`FindNextElement`, `FindFirstString`, `FindNextString`, and `SetCharOffset`.
`Clone()` returns another `NotesRichTextNavigator`. The `RTELEM_TYPE_*` and
`RT_FIND_*` properties expose the element and search-option constants.

Recycle each navigator when finished; it depends on its owning rich-text item.

## NotesRichTextRange

`NotesRichTextRange` is returned by `NotesRichTextItem.CreateRange()`. Use
`SetBegin()` and `SetEnd()` with a `NotesRichTextNavigator` to select a range.
The range exposes its type and text, a `Navigator` and `Style`, and can be
cloned or reset. Recycle the range and any returned navigator/style wrappers
when finished.

## NotesRichTextParagraphStyle

Create a paragraph style with `NotesSession.CreateRichTextParagraphStyle()`.
It exposes alignment, margins, pagination, spacing and tab operations. `SetTab()`
returns a `NotesRichTextTab`; use `ClearAllTabs()` to remove its current tabs.
Recycle the style and any returned tab wrappers when finished.

## NotesName

Create a name from `NotesSession.CreateName`.

```xpscript
Dim name As NotesName
Set name = session.CreateName("CN=Ada Lovelace/O=Example")
```

Factory-initialized locals can use a typed declaration directly:

```xpscript
Dim name As NotesName = session.CreateName("CN=Ada Lovelace/O=Example")
```

### Properties

| Property | Type | Access | Description |
| --- | --- | --- | --- |
| `Parent` | `NotesSession` | read-only | Owning session. |
| `Source` | String | read-only | Original trimmed input text. |
| `Canonical` | String | read-only | Native canonical Notes name. |
| `Abbreviated` | String | read-only | Native abbreviated Notes name. |
| `IsHierarchical` | Boolean | read-only | `True` when the canonical representation is hierarchical. |
| `Common` | String | read-only | `CN` component. |
| `Country` | String | read-only | `C` component. |
| `Organization` | String | read-only | `O` component. |
| `OrgUnit1` | String | read-only | First `OU` component. |
| `OrgUnit2` | String | read-only | Second `OU` component. |
| `OrgUnit3` | String | read-only | Third `OU` component. |
| `OrgUnit4` | String | read-only | Fourth `OU` component. |
| `ADMD` | String | read-only | `A` component. |
| `PRMD` | String | read-only | `P` component. |
| `Addr821` | String | read-only | Parsed Internet/RFC821-style address when present. |
| `Addr822LocalPart` | String | read-only | Parsed local part of an Internet address. |
| `Addr822Phrase` | String | read-only | Parsed display phrase from an Internet address. |
| `Addr822Comment1` | String | read-only | First parenthesized RFC 822 comment. |
| `Addr822Comment2` | String | read-only | Second parenthesized RFC 822 comment. |
| `Addr822Comment3` | String | read-only | Third parenthesized RFC 822 comment. |
| `Generation` | String | read-only | Parsed generation component. |
| `Given` | String | read-only | Parsed given-name component. |
| `Initials` | String | read-only | Parsed initials component. |
| `Surname` | String | read-only | Parsed surname component. |
| `Keyword` | String | read-only | Parsed name metadata keyword when supplied by Domino. |
| `Language` | String | read-only | Parsed name language metadata when supplied by Domino. |
| `IsRecycled` | Boolean | read-only | `True` after the wrapper has been recycled. |

### Methods

| Member | Return type | Description |
| --- | --- | --- |
| `Recycle()` | Void | Invalidates the `NotesName` wrapper. |

## NotesDateTime

`NotesDateTime` stores the native C API `TIMEDATE` representation.

An empty value creates the native wildcard date and time. `SetAnyDate` preserves the time while making the date match any date. `SetAnyTime` preserves the date while making the time match any time. These operations use the Domino `TIMEDATE_WILDCARD` representation.

```xpscript
Dim value As NotesDateTime
Set value = session.CreateDateTime("2026-08-25 12:00:00")
Call value.AdjustDay(1)
Print value.LocalTime
```

### Properties

| Property | Type | Access | Description |
| --- | --- | --- | --- |
| `Parent` | `NotesSession` | read-only | Owning session. |
| `IsValidDate` | Boolean | read-only | Currently returns `True` for a successfully constructed Notes date/time. |
| `IsDST` | Boolean | read-only | Daylight-saving indicator returned by native time expansion. |
| `TimeZone` | Integer | read-only | Notes time-zone value returned by native time expansion. |
| `LocalTime` | String | read-only | Native-formatted local date/time. |
| `GMTTime` | String | read-only | Native-expanded GMT date/time. |
| `ZoneTime` | String | read-only | Native-expanded date/time including the current Notes zone interpretation. |
| `DateOnly` | String | read-only | `YYYY-MM-DD` from the expanded local time. |
| `TimeOnly` | String | read-only | `HH:MM:SS` from the expanded local time. |
| `IsRecycled` | Boolean | read-only | `True` after the wrapper has been recycled. |

### Functions and methods

| Member | Return type | Description |
| --- | --- | --- |
| `SetAnyDate()` | Void | Sets the date component to the Domino wildcard date. |
| `SetAnyTime()` | Void | Sets the time component to the Domino wildcard time. |
| `AdjustSecond(amount)` | Void | Adds or subtracts seconds. |
| `AdjustMinute(amount)` | Void | Adds or subtracts minutes. |
| `AdjustHour(amount)` | Void | Adds or subtracts hours. |
| `AdjustDay(amount)` | Void | Adds or subtracts days. |
| `AdjustMonth(amount)` | Void | Adds or subtracts months. |
| `AdjustYear(amount)` | Void | Adds or subtracts years. |
| `SetNow()` | Void | Replaces the value with the current native Notes time/date. |
| `TimeDifference(other)` | Double | Returns this value minus another `NotesDateTime` in seconds. |
| `TimeDifferenceDouble(other)` | Double | Alias returning the time difference in seconds as a double. |
| `ConvertToZone(zone)` | Void | Reinterprets the local date/time in the supplied Domino zone and stores the resulting GMT value. |
| `Recycle()` | Void | Invalidates the wrapper. |

## NotesAgent

Represents an agent design element returned by `NotesDatabase.GetAgent` or `NotesDatabase.Agents`.

### Properties

| Property | Type | Access | Description |
| --- | --- | --- | --- |
| `Parent` | `NotesDatabase` | read-only | Owning database. |
| `Name` | String | read-only | Agent design name. |
| `Owner` | String | read-only | Raw agent owner name. |
| `CommonOwner` | String | read-only | Common-name form of the owner when available. |
| `Comment` | String | read-only | Agent design comment. |
| `Query` | String | read-only | Agent query text. |
| `ServerName` | String | read/write | Agent server name. Changes are persisted by `Save()`. |
| `ParameterDocID` | String | read-only | Hex Note ID passed to the most recent parameterized run, or an empty string. |
| `IsNotesAgent` | Boolean | read-only | Always `True` for this wrapper. |
| `IsPublic` | Boolean | read-only | Indicates whether the agent is public. |
| `HasRunSinceModified` | Boolean | read-only | Indicates whether the agent has run since its design was modified. |
| `IsEnabled` | Boolean | read/write | Agent enabled state. Changes are persisted by `Save()`. |
| `Trigger` | Integer | read-only | Numeric trigger value from the agent design. |
| `NotesURL` | String | read-only | Notes URL for the agent design note. |
| `OnBehalfOf` | String | read-only | On-behalf-of value from the agent design. |
| `ReturnMessage` | String | read-only | Captured output from the most recent agent run. |

### Methods

| Member | Return type | Description |
| --- | --- | --- |
| `Run()` | Integer | Runs the agent without document context or parameter note. The no-argument call forwards an empty string, equivalent to `Run("")`; an empty Note ID maps to zero for the native API. Returns 0 on success. |
| `Run(noteId)` | Integer | Runs the agent with a non-zero hexadecimal parameter Note ID, passed to the native API as that Note ID. Empty string means no parameter Note ID. |
| `RunWithDocumentContext(document)` | Integer | Runs the agent with an open `NotesDocument` as document context. |
| `RunWithDocumentContext(document, noteId)` | Integer | Runs with document context and a non-zero hexadecimal parameter Note ID; empty string means no parameter Note ID. |
| `RunOnServer()` | Integer | Runs the agent on the computer containing the database using `ClientRunServerAgent`; the no-argument call forwards an empty string, equivalent to `RunOnServer("")`, which maps to zero (the empty Note ID). Local databases use the local run path. Returns the native status code. |
| `RunOnServer(noteId)` | Integer | Runs the agent on the computer containing the database with a non-zero hexadecimal parameter Note ID; empty string means no parameter Note ID. Local databases use the local run path. Returns the native status code. |
| `Save()` | Void | Persists pending enabled/server-name changes or saves the current agent design state. |
| `Remove()` | Void | Permanently deletes the agent design note when permitted. |

## Object creation rules

Only `NotesSession` is constructed with `New`.

These classes must be obtained from the owning Notes object:

- `NotesDatabase` from `NotesSession.OpenDatabase` or `OpenByReplicaID`
- `NotesView` from `NotesDatabase.OpenView`
- `NotesDocumentCollection` from searches or view lookups
- `NotesDocument` from `NotesDatabase`, `NotesView`, or a Note ID returned by a collection
- `NotesItem` and `NotesRichTextItem` from `NotesDocument`
- `NotesName` from `NotesSession.CreateName`
- `NotesDateTime` from `NotesSession.CreateDateTime`, `CreateDateTimeNow`, document/item time access, or item metadata
- `NotesAgent` from `NotesDatabase.GetAgent`; use `RunOnServer([noteId])` for remote server execution. On a local database it runs locally, matching LotusScript. It returns the native status code; agent output is written to the Domino log for remote runs, while `ReturnMessage` captures output only from local C API runs.

Attempting to use `New` with the other Notes classes is rejected by the compiler.

## Recycling and ownership

`Recycle()` is idempotent. A session tracks its live children and recycles them before calling `NotesTerm` and unloading the native library. A database similarly recycles its owned views, documents, result collections, and agent result objects before `NSFDbClose`.

Native resource ownership remains inside the generated runtime:

- database handles are closed with `NSFDbClose`;
- note handles are closed with `NSFNoteClose`;
- NIF collection handles are closed with `NIFCloseCollection`;
- formula, full-text, and other movable Notes memory handles are released through the matching native memory functions;
- movable Notes memory is accessed only while locked;
- pointers obtained from locked Notes memory are not stored in public wrapper objects;
- view/search result Note IDs are copied into managed arrays before native result memory is released;
- `NotesDocument.Items` copies item names to an XPscript string array and leaves note-owned item blocks under Notes ownership;
- agent stdout is copied while its native memory is valid.

When a typed Notes variable is reassigned with `Set`, XPscript evaluates the replacement first and then recycles the previous wrapper unless both references are the same object. This allows patterns such as:

```xpscript
Set doc = view.GetNextDocument(doc)
```

The next document is resolved before the previous `doc` wrapper is recycled.

## Error handling

Notes wrapper validation and native C API failures are surfaced as `XPScriptRuntimeException` values and therefore participate in normal XPscript error handling.

```xpscript
On Error GoTo Handler

Set doc = db.GetDocumentByUNID("0123456789ABCDEF0123456789ABCDEF")
Exit Sub

Handler:
Print "Error " & CStr(Err) & ": " & Error$
```

Common wrapper-generated errors include runtime error 5 for invalid or empty arguments, runtime error 9 for indexed value access outside its valid range, runtime error 13 for type mismatches, and runtime error 91 for recycled or removed Notes wrappers.

## Validation samples

The repository includes:

- [`notes-c-api-v1.xps`](../samples/notes-c-api-v1.xps), a manual runtime validation program for a machine with Notes/Domino installed.
- [`notes-c-api-surface.xps`](../samples/notes-c-api-surface.xps), a compile-only surface probe whose `Main` routine does not initialize Notes.
- [`notes-database-properties-console.xps`](../samples/notes-database-properties-console.xps), a focused database property sample.
- [`notes-view-autoupdate-console.xps`](../samples/notes-view-autoupdate-console.xps), a focused view navigation and `AutoUpdate` sample.
