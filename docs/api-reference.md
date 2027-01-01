# XPScript runtime API reference

This is the searchable runtime-object reference for XPScript. Use [commands.md](commands.md) for language statements, operators, built-in scalar functions and compiler CLI options. Use this page for runtime objects such as HTTP, JSON, databases, AI, UI and web state.

Every row contains the member title, accepted syntax, parameters and their purpose, a short behavior description, and a complete `.xps` example that can be copied and compiled. The linked topical pages provide longer explanations and security guidance.

For native CSV documents and header/row/column collections, see [native-csv.md](native-csv.md). Normal and AST compilation share the same runtime; unused CSV code is omitted and CSV-only programs add no external packages. Native spreadsheet objects and CSV interoperability also compile through AST; see [xpspreadsheet.md](xpspreadsheet.md).

For the native XML document/DOM/DTD API, see [native-xml.md](native-xml.md). AST and normal compilation use the same secure XML runtime, included only on actual use without external addons.

## Process execution

Use `Shell` for compatibility command-string process startup and `ShellArgs` when a process should be started with structured arguments without waiting. Use `ShellExecute` when the caller needs completion, captured output, or the child exit code.

```xpscript
Dim args(3) As String
Dim result As Variant

args(0) = "-NoLogo"
args(1) = "-NoProfile"
args(2) = "-Command"
args(3) = "[Console]::Out.Write('hello')"

Set result = ShellExecute("pwsh", args)

Print result.ExitCode
Print result.Output
Print result.Error
Print result.TimedOut
```

`ShellExecute(executable, arguments [, timeoutMilliseconds])` accepts a one-dimensional array/list of arguments. A String containing a combined argument command line is rejected. This is intentional: callers should keep executable and argument values separate rather than concatenate untrusted values into shell syntax.

The default timeout is `0`, meaning wait indefinitely. A positive timeout is measured in milliseconds. When it expires, XPScript kills the process tree, waits for termination, captures the remaining stdout/stderr, and returns `TimedOut=True` with `ExitCode=-1`. A normal non-zero child exit code is returned in `ExitCode`; it is not converted into an XPScript runtime error. Failure to locate or start the executable remains an XPScript runtime error.

`XPShellResult` exposes:

| Member | Type | Meaning |
|---|---|---|
| `ExitCode` | Integer | Child exit code, or `-1` after timeout. |
| `Output` | String | Captured standard output. |
| `Error` | String | Captured standard error. |
| `TimedOut` | Boolean | True when the configured timeout expired. |

Stdout and stderr are drained concurrently to avoid pipe-buffer deadlocks. `ShellExecute` uses the same executable resolution and platform-specific script handling as the existing process APIs on Windows, Linux and macOS. Process execution is not available in browser/WASM environments.

## Quick navigation

- [Application runtime](#application-runtime)
- [Native HTTP client](#native-http-client)
- [HTTP response](#http-response)
- [Native JSON](#native-json)
- [Native Notes/Domino](#native-notesdomino)
- [SQLite](#sqlite)
- [SQL Server](#sql-server)
- [Supabase HTTP database](#supabase-http-database)
- [Domino REST database](#domino-rest-database)
- [XPAi](#xpai)
- [XPAITool](#xpaitool)
- [UIForm](#uiform)
- [UIListView](#uilistview)
- [REST routes and binding](#rest-routes-and-binding)
- [Response](#response)
- [Session](#session)
- [Web Application state](#web-application-state)
- [RequestScope](#requestscope)

## Application runtime

Normal and AST compilation share Application runtime, state and services. For typed AST behavior, Args snapshots, conditional inclusion, platform/host guards and executable metadata, see [application-reference.md](application-reference.md).

| Member | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `Application.ArgCount` | `Application.ArgCount` | none | Returns the number of program command-line arguments. | [application-runtime.xps](../samples/application-runtime.xps) |
| `Application.Args` | `Application.Args(index)` | `index`: zero-based argument index. | Returns one program argument. | [application-runtime.xps](../samples/application-runtime.xps) |
| `Application.CommandLine` | `Application.CommandLine` | none | Returns the convenience command-line string. | [application-runtime.xps](../samples/application-runtime.xps) |
| `Application.ExecutablePath` | `Application.ExecutablePath` | none | Returns the full executable path. | [application-runtime.xps](../samples/application-runtime.xps) |
| `Application.ExecutableDirectory` | `Application.ExecutableDirectory` | none | Returns the executable directory. | [application-runtime.xps](../samples/application-runtime.xps) |
| `Application.TempPath` | `Application.TempPath` | none | Returns the operating-system temporary directory. | [application-runtime.xps](../samples/application-runtime.xps) |

## Native HTTP client

See [HTTP client](http-client.md) for request limits, UIForm helpers and security details.

| Member | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `XPHttpClient` | `Dim http As New XPHttpClient` | none | Creates an outgoing HTTP client. | [http-client.xps](../demo/http/http-client.xps) |
| `XPHttpClient.Get` | `http.Get(url)` | `url`: absolute HTTP/HTTPS URL. | Sends a GET request and returns `XPHttpResponse`. | [http-client.xps](../demo/http/http-client.xps) |
| `XPHttpClient.Post` | `http.Post(url, body [, contentType])` | `url`, request `body`, optional MIME `contentType`. | Sends a POST request. | [native-http-json.xps](../samples/native-http-json.xps) |
| `XPHttpClient.Put` | `http.Put(url, body [, contentType])` | `url`, `body`, optional `contentType`. | Sends a PUT request. | [native-http-regression.xps](../samples/native-http-regression.xps) |
| `XPHttpClient.Patch` | `http.Patch(url, body [, contentType])` | `url`, `body`, optional `contentType`. | Sends a PATCH request. | [native-http-regression.xps](../samples/native-http-regression.xps) |
| `XPHttpClient.Delete` | `http.Delete(url)` | `url`: absolute URL. | Sends a DELETE request. | [native-http-regression.xps](../samples/native-http-regression.xps) |
| `XPHttpClient.GetJson` | `http.GetJson(url)` | `url`: absolute URL. | Sends GET, requires success and returns `XPJsonDocument`. | [native-http-uiform-data.xps](../samples/native-http-uiform-data.xps) |
| `XPHttpClient.PostJson` | `http.PostJson(url, data)` | `url`, JSON-compatible `data`. | Sends JSON with POST. | [native-http-uiform-data.xps](../samples/native-http-uiform-data.xps) |
| `XPHttpClient.PutJson` | `http.PutJson(url, data)` | `url`, JSON-compatible `data`. | Sends JSON with PUT. | [native-http-uiform-data.xps](../samples/native-http-uiform-data.xps) |
| `XPHttpClient.PatchJson` | `http.PatchJson(url, data)` | `url`, JSON-compatible `data`. | Sends JSON with PATCH. | [native-http-uiform-data.xps](../samples/native-http-uiform-data.xps) |
| `XPHttpClient.AddQuery` | `http.AddQuery(url, name, value)` | base `url`, query `name`, query `value`. | URL-encodes and appends one query parameter. | [native-http-uiform-data.xps](../samples/native-http-uiform-data.xps) |
| `XPHttpClient.PostForm` | `http.PostForm(url, data)` | `url`, scalar `XPJsonObject` form `data`. | Sends `application/x-www-form-urlencoded`. | [native-http-uiform-data.xps](../samples/native-http-uiform-data.xps) |
| `XPHttpClient.LoadForm` | `http.LoadForm(form, url)` | `form`: `UIForm`; `url`: JSON-object endpoint. | GETs JSON and binds it to a form. | [native-http-uiform-data.xps](../samples/native-http-uiform-data.xps) |
| `XPHttpClient.SaveForm` | `http.SaveForm(form, url)` | `form`, destination `url`. | POSTs `form.Data` as JSON. | [native-http-uiform-data.xps](../samples/native-http-uiform-data.xps) |
| `XPHttpClient.PutForm` | `http.PutForm(form, url)` | `form`, destination `url`. | PUTs `form.Data` as JSON. | [native-http-uiform-data.xps](../samples/native-http-uiform-data.xps) |
| `XPHttpClient.SetHeader` | `http.SetHeader(name, value)` | header `name`, header `value`. | Adds or replaces a validated request header. | [http-client.xps](../demo/http/http-client.xps) |
| `XPHttpClient.RemoveHeader` | `http.RemoveHeader(name)` | header `name`. | Removes one caller-defined header. | [native-http-regression.xps](../samples/native-http-regression.xps) |
| `XPHttpClient.ClearHeaders` | `http.ClearHeaders()` | none | Clears caller-defined headers. | [native-http-regression.xps](../samples/native-http-regression.xps) |
| `XPHttpClient.Timeout` | `http.Timeout = seconds` | `seconds`: request timeout. | Gets or sets total request timeout. | [http-client.xps](../demo/http/http-client.xps) |
| `XPHttpClient.Dispose` | `http.Dispose()` | none | Cancels/releases client resources. | [http-client.xps](../demo/http/http-client.xps) |

## HTTP response

| Member | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `XPHttpResponse.StatusCode` | `response.StatusCode` | none | HTTP status code. | [http-client.xps](../demo/http/http-client.xps) |
| `XPHttpResponse.StatusText` | `response.StatusText` | none | HTTP reason/status text. | [native-http-json.xps](../samples/native-http-json.xps) |
| `XPHttpResponse.Body` | `response.Body` | none | Response body as text. | [http-client.xps](../demo/http/http-client.xps) |
| `XPHttpResponse.BodyLength` | `response.BodyLength` | none | Response-body byte length. | [native-http-regression.xps](../samples/native-http-regression.xps) |
| `XPHttpResponse.ContentType` | `response.ContentType` | none | Response content type. | [http-client.xps](../demo/http/http-client.xps) |
| `XPHttpResponse.Headers` | `response.Headers` | none | Response headers as the runtime header object. | [native-http-regression.xps](../samples/native-http-regression.xps) |
| `XPHttpResponse.IsSuccess` | `response.IsSuccess` | none | `True` for an HTTP success status. | [http-client.xps](../demo/http/http-client.xps) |
| `XPHttpResponse.Json` | `response.Json()` | none | Parses the body and returns `XPJsonDocument`. | [native-http-uiform-data.xps](../samples/native-http-uiform-data.xps) |
| `XPHttpResponse.SaveBodyToFile` | `response.SaveBodyToFile(path)` | destination `path`. | Saves the response body using runtime file-boundary rules. | [native-http-regression.xps](../samples/native-http-regression.xps) |

## Native JSON

See the runnable [native HTTP/JSON sample](../samples/native-http-json.xps).

Experimental AST compilation uses the same native JSON runtime for `XPJsonDocument`, `XPJsonObject`, `XPJsonArray` and `XPJsonElement`. `New`, `Dim ... As New`, typed parameters (including ByRef replacement), `Root.AsObject()`/`Root.AsArray()`, mutation, serialization and JSON-array `ForAll` are covered by the executable `tests/ast-compile-probe/json-runtime.xps` and `json-reference.xps` regressions. JSON-array `ForAll` is an AST-supported extension; the pre-migration compiler rejects it. Parsing is limited to 8 MiB of UTF-8 input; values are limited to 64 levels and 100000 JSON nodes. There is no separate payload-size limit for JSON values or serialized output; available memory and the other structural limits still apply. `Size` reports item counts. Use `SizeBytes()` to measure serialized UTF-8 bytes.

| Member | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `XPJsonDocument.Parse` | `XPJsonDocument.Parse(text)` | JSON `text`. | Parses JSON into a `XPJsonDocument`. | [native-http-json.xps](../samples/native-http-json.xps) |
| `XPJsonDocument.Stringify` | `document.Stringify()` | none | Serializes the document. | [native-http-json.xps](../samples/native-http-json.xps) |
| `XPJsonDocument.Size` | `document.Size` | none | Number of root object properties or array elements; a scalar root has size 1 and a null root has size 0. |
| `XPJsonDocument.SizeBytes` | `document.SizeBytes()` | none | Returns serialized JSON size in UTF-8 bytes, including JSON escaping. |
| `XPJsonDocument.Root` | `document.Root` | none | Returns the root as `XPJsonElement`. | [json-reference.xps](../tests/ast-compile-probe/json-reference.xps) |
| `XPJsonElement.AsObject` | `element.AsObject()` | none | Returns an object wrapper, or Nothing for a non-object element. | [json-reference.xps](../tests/ast-compile-probe/json-reference.xps) |
| `XPJsonElement.AsArray` | `element.AsArray()` | none | Returns an array wrapper, or Nothing for a non-array element. | [json-reference.xps](../tests/ast-compile-probe/json-reference.xps) |
| `XPJsonObject.Get` | `obj.Get(name)` | property `name`. | Returns a property value or runtime null. | [native-http-json.xps](../samples/native-http-json.xps) |
| `XPJsonObject.Set` | `obj.Set(name, value)` | property `name`, JSON-compatible `value`. | Adds or replaces a property. | [native-http-json.xps](../samples/native-http-json.xps) |
| `XPJsonObject.Remove` | `obj.Remove(name)` | property `name`. | Removes a property. | [native-http-json.xps](../samples/native-http-json.xps) |
| `XPJsonObject.Contains` | `obj.Contains(name)` | property `name`. | Tests whether the property exists. | [native-http-json.xps](../samples/native-http-json.xps) |
| `XPJsonObject.Count` | `obj.Count` | none | Number of properties. | [native-http-json.xps](../samples/native-http-json.xps) |
| `XPJsonObject.Size` | `obj.Size` | none | Number of properties. |
| `XPJsonObject.SizeBytes` | `obj.SizeBytes()` | none | Returns serialized JSON size in UTF-8 bytes, including JSON escaping. |
| `XPJsonArray.Add` | `arr.Add(value)` | JSON-compatible `value`. | Appends a value. | [native-http-json.xps](../samples/native-http-json.xps) |
| `XPJsonArray.Get` | `arr.Get(index)` | zero-based `index`. | Returns one array value. | [native-http-json.xps](../samples/native-http-json.xps) |
| `XPJsonArray.Set` | `arr.Set(index, value)` | `index`, replacement `value`. | Replaces one array element. | [native-http-json.xps](../samples/native-http-json.xps) |
| `XPJsonArray.RemoveAt` | `arr.RemoveAt(index)` | zero-based `index`. | Removes one array element. | [native-http-json.xps](../samples/native-http-json.xps) |
| `XPJsonArray.Count` | `arr.Count` | none | Number of array elements. | [native-http-json.xps](../samples/native-http-json.xps) |
| `XPJsonArray.Size` | `arr.Size` | none | Number of array elements. |
| `XPJsonArray.SizeBytes` | `arr.SizeBytes()` | none | Returns serialized JSON size in UTF-8 bytes, including JSON escaping. |
| `XPJsonElement.Type` | `element.Type` | none | Returns the JSON element type name. | [native-json-regression.xps](../samples/native-json-regression.xps) |
| `XPJsonElement.Value` | `element.Value` | none | Returns the scalar runtime value where applicable. | [native-json-regression.xps](../samples/native-json-regression.xps) |
| `XPJsonElement.Size` | `element.Size` | none | Number of properties or array elements represented by this element; a scalar has size 1 and null has size 0. |
| `XPJsonElement.SizeBytes` | `element.SizeBytes()` | none | Returns this element's serialized JSON size in UTF-8 bytes, including JSON escaping. |
| `XPJsonNavigator.Size` | `navigator.Size` | none | Number of root object properties or array elements; a scalar root has size 1 and a null root has size 0. |
| `XPJsonNavigator.SizeBytes` | `navigator.SizeBytes()` | none | Returns serialized JSON size in UTF-8 bytes, including JSON escaping. |
| `JsonParse` | `JsonParse(text)` | JSON `text`. | Parses JSON. | [native-http-json.xps](../samples/native-http-json.xps) |
| `JsonStringify` | `JsonStringify(value)` | JSON-compatible `value`. | Serializes a value as JSON. | [native-http-json.xps](../samples/native-http-json.xps) |
| `JsonEncode` | `JsonEncode(value)` | JSON-compatible `value`. | Serializes with native JSON conversion rules. | [native-http-json.xps](../samples/native-http-json.xps) |
| `JsonDecode` | `JsonDecode(text)` | JSON `text`. | Parses JSON and returns `XPJsonDocument`. | [native-http-json.xps](../samples/native-http-json.xps) |

## Native Notes/Domino

See [Native Notes C API runtime](notes-c-api.md) for the complete Notes object model and [NotesMIMEEntity](notes-mime-entity.md) for MIME-specific behavior, lifecycle and attachment handling.

| Member | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `NotesSession` | `New NotesSession(notesIniPath [, idPassword])` | Path to `notes.ini`; optional Notes ID password. | Initializes the Notes session from that INI, using its `NotesProgram` entry to locate the native runtime. | [notes-session-password-local-open-runtime-test.xps](../samples/notes-session-password-local-open-runtime-test.xps) |
| `NotesSession.PingServer` | `session.PingServer(serverName)` | Domino server name. | Returns `True` when the server responds to the native `NSPingServer` call, including busy or restricted servers; otherwise returns `False`. | [notes-ping-server-runtime-test.xps](../samples/notes-ping-server-runtime-test.xps) |
| `NotesSession.OpenDatabase` | `session.OpenDatabase(server, filePath)` | Notes server and NSF path. | Opens a native Notes/Domino database. Use an empty server for a local NSF. | [notes-c-api-v1.xps](../samples/notes-c-api-v1.xps) |
| `NotesAgent.RunOnServer()` | `agent.RunOnServer()` | none | Runs the agent on the computer containing its database using the native Notes client server-run API; local databases follow LotusScript behavior and run locally. The no-argument call passes an empty string, equivalent to `agent.RunOnServer("")`. Returns the native status code. | [notes-agent-runtime-test.xps](../samples/notes-agent-runtime-test.xps) |
| `NotesAgent.RunOnServer` | `agent.RunOnServer(noteId)` | Empty string or non-zero hexadecimal parameter Note ID. | Runs the agent on the computer containing its database with the parameter Note ID; empty string means no parameter Note ID. Local databases run locally. Returns the native status code. | [notes-agent-runtime-test.xps](../samples/notes-agent-runtime-test.xps) |
| `NotesAgent.Run` | `agent.Run()` | none | Runs the agent locally without a parameter Note ID. The no-argument call passes an empty string, equivalent to `agent.Run("")`, which maps to the native empty Note ID. | [notes-agent-runtime-test.xps](../samples/notes-agent-runtime-test.xps) |
| `NotesAgent.Run` | `agent.Run(noteId)` | Empty string or non-zero hexadecimal parameter Note ID. | Runs the agent locally with the supplied parameter Note ID; empty string means no parameter Note ID. | [notes-agent-runtime-test.xps](../samples/notes-agent-runtime-test.xps) |
| `NotesView.GetDocumentByKey` | `view.GetDocumentByKey(key [, exactMatch])` | Scalar key or one-dimensional key array; optional exact/partial mode. | Scalar text keys search the first sorted column. Array keys match successive sorted columns. Arrays containing numeric or `NotesDateTime` keys use native `NIFFindByKey`; text-only arrays use the managed comparison path. | [notes-view-native-multikey-dxl.xps](../samples/notes-view-native-multikey-dxl.xps) |
| `NotesView.GetAllDocumentsByKey` | `view.GetAllDocumentsByKey(key [, exactMatch])` | Same key forms as above. | Returns all documents matching the supplied scalar or multi-column key. | [notes-view-native-multikey-dxl.xps](../samples/notes-view-native-multikey-dxl.xps) |
| `NotesDocument.Save` | `doc.Save()` | none | Saves through the normal native update path and raises native failures as XPscript runtime errors. | [notes-c-api-v1.xps](../samples/notes-c-api-v1.xps) |
| `NotesDocument.Save` | `doc.Save(force [, createResponse [, markRead]])` | Boolean-compatible flags. | Boolean overloads apply force-update semantics and optionally mark the saved document read. `createResponse` is currently accepted for call-shape compatibility but does not create a conflict response document. | [notes-view-native-multikey-dxl.xps](../samples/notes-view-native-multikey-dxl.xps) |
| `NotesSession.CreateName` | `session.CreateName(value)` | Notes hierarchical or Internet/RFC822-style name. | Returns `NotesName` with canonical/abbreviated forms, hierarchical components, RFC821/RFC822 address parts and comments. | [notes-c-api-v1.xps](../samples/notes-c-api-v1.xps) |
| `NotesDateTime.TimeDifference` | `value.TimeDifference(other)` | another `NotesDateTime`. | Returns this value minus the other value in seconds. Wildcard values are rejected. | [notes-c-api-v1.xps](../samples/notes-c-api-v1.xps) |
| `NotesDateTime.ConvertToZone` | `value.ConvertToZone(zone)` | Domino zone integer. | Reinterprets the local date/time in the supplied Domino zone and stores the resulting GMT value. | [notes-c-api-v1.xps](../samples/notes-c-api-v1.xps) |
| `NotesDocument.GetMIMEEntity` | `doc.GetMIMEEntity("Body")` | MIME item name. | Opens the native MIME root. The document-level implementation currently supports the `Body` item. | [notes-mime-entity-surface.xps](../samples/notes-mime-entity-surface.xps) |
| `NotesMIMEEntity.CreateChildEntity` | `entity.CreateChildEntity([nextSibling])` | optional sibling entity. | Creates direct or nested multipart children within the currently supported MIME tree mutation surface. | [notes-mime-entity-surface.xps](../samples/notes-mime-entity-surface.xps) |
| `NotesMIMEEntity.GetNthHeader` | `entity.GetNthHeader(name [, occurrence])` | header name and one-based occurrence. | Finds standard or arbitrary MIME headers on root/direct/nested entities using native and serialized entity state. | [notes-mime-entity-surface.xps](../samples/notes-mime-entity-surface.xps) |
| `NotesMIMEHeader.GetParamVal` | `header.GetParamVal(name)` | MIME parameter name. | Reads parameters such as `charset`, `name` and `filename`. | [notes-mime-entity-surface.xps](../samples/notes-mime-entity-surface.xps) |
| `NotesMIMEHeader.SetParamVal` | `header.SetParamVal(name, value)` | parameter name and value. | Replaces or adds a MIME header parameter on the supported entity mutation path. | [notes-mime-entity-surface.xps](../samples/notes-mime-entity-surface.xps) |

## SQLite

See [SQLite database](sqlite.md) for path/security rules.

| Member | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `XPDBSQLite` | `New XPDBSQLite(path [, readOnly])` | relative database `path`; optional `readOnly`. | Opens SQLite immediately. | [sqlite-demo.xps](../demo/sqlite/sqlite-demo.xps) |
| `XPDBSQLite.Open` | `db.Open()` | none | Reopens a closed connection. | [xpdb-sqlite.xps](../samples/xpdb-sqlite.xps) |
| `XPDBSQLite.Close` | `db.Close()` | none | Rolls back an active transaction and closes. | [sqlite-demo.xps](../demo/sqlite/sqlite-demo.xps) |
| `XPDBSQLite.Execute` | `db.Execute(sql [, parameters])` | SQL text; optional `XPJsonObject` parameters. | Executes non-query SQL and returns affected rows. | [sqlite-demo.xps](../demo/sqlite/sqlite-demo.xps) |
| `XPDBSQLite.Query` | `db.Query(sql [, parameters])` | SQL text; optional parameters. | Returns rows as JSON array document. | [sqlite-demo.xps](../demo/sqlite/sqlite-demo.xps) |
| `XPDBSQLite.Scalar` | `db.Scalar(sql [, parameters])` | SQL text; optional parameters. | Returns the first value or null. | [xpdb-sqlite.xps](../samples/xpdb-sqlite.xps) |
| `XPDBSQLite.BeginTransaction` | `db.BeginTransaction()` | none | Starts one transaction. | [xpdb-sqlite.xps](../samples/xpdb-sqlite.xps) |
| `XPDBSQLite.Commit` | `db.Commit()` | none | Commits the transaction. | [xpdb-sqlite.xps](../samples/xpdb-sqlite.xps) |
| `XPDBSQLite.Rollback` | `db.Rollback()` | none | Rolls back the transaction. | [xpdb-sqlite.xps](../samples/xpdb-sqlite.xps) |
| `XPDBSQLite.Dispose` | `db.Dispose()` | none | Closes the database and releases its connection resources. | [xpdb-sqlite.xps](../samples/xpdb-sqlite.xps) |
| `XPDBSQLite.LastInsertRowId` | `db.LastInsertRowId` | none | Returns SQLite `last_insert_rowid()` for this connection. | [xpdb-sqlite.xps](../samples/xpdb-sqlite.xps) |
| `XPDBSQLite.DatabasePath` | `db.DatabasePath` | none | Returns resolved file path or `:memory:`. | [xpdb-sqlite.xps](../samples/xpdb-sqlite.xps) |
| `XPDBSQLite.ReadOnly` | `db.ReadOnly` | none | Reports read-only mode. | [xpdb-sqlite.xps](../samples/xpdb-sqlite.xps) |
| `XPDBSQLite.IsOpen` | `db.IsOpen` | none | Reports whether connection is open. | [xpdb-sqlite.xps](../samples/xpdb-sqlite.xps) |
| `XPDBSQLite.InTransaction` | `db.InTransaction` | none | Reports active transaction state. | [xpdb-sqlite.xps](../samples/xpdb-sqlite.xps) |
| `XPDBSQLite.Timeout` | `db.Timeout = seconds` | `seconds`: 0.1 through 300. | Sets command timeout. | [xpdb-sqlite.xps](../samples/xpdb-sqlite.xps) |
| `XPDBSQLite.MaxRows` | `db.MaxRows = count` | `count`: 1 through 50000. | Bounds rows returned by `Query`. | [xpdb-sqlite.xps](../samples/xpdb-sqlite.xps) |

SQLite query and scalar outputs are limited to 16 MiB of JSON payload and 100000 JSON nodes. This is a runtime result safeguard; it does not cap general XPJson values.

## SQL Server

See [SQL Server database](mssql.md).

| Member | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `XPDbMsSql` | `New XPDbMsSql(connectionString)` | SQL Server `connectionString`. | Validates and opens the connection. | [mssql-demo.xps](../demo/mssql/mssql-demo.xps) |
| `XPDbMsSql.Open` | `db.Open()` | none | Reopens a closed connection. | [xpdb-mssql.xps](../samples/xpdb-mssql.xps) |
| `XPDbMsSql.Close` | `db.Close()` | none | Rolls back active transaction and closes. | [mssql-demo.xps](../demo/mssql/mssql-demo.xps) |
| `XPDbMsSql.Execute` | `db.Execute(sql [, parameters])` | SQL; optional `XPJsonObject` parameters. | Executes non-query SQL. | [mssql-demo.xps](../demo/mssql/mssql-demo.xps) |
| `XPDbMsSql.Query` | `db.Query(sql [, parameters])` | SQL; optional parameters. | Returns rows as JSON array document. | [mssql-demo.xps](../demo/mssql/mssql-demo.xps) |
| `XPDbMsSql.Scalar` | `db.Scalar(sql [, parameters])` | SQL; optional parameters. | Returns first value or null. | [xpdb-mssql.xps](../samples/xpdb-mssql.xps) |
| `XPDbMsSql.BeginTransaction` | `db.BeginTransaction()` | none | Starts one transaction. | [xpdb-mssql.xps](../samples/xpdb-mssql.xps) |
| `XPDbMsSql.Commit` | `db.Commit()` | none | Commits active transaction. | [xpdb-mssql.xps](../samples/xpdb-mssql.xps) |
| `XPDbMsSql.Rollback` | `db.Rollback()` | none | Rolls back active transaction. | [xpdb-mssql.xps](../samples/xpdb-mssql.xps) |
| `XPDbMsSql.Dispose` | `db.Dispose()` | none | Closes the connection and releases its resources. | [xpdb-mssql.xps](../samples/xpdb-mssql.xps) |
| `XPDbMsSql.DataSource` | `db.DataSource` | none | Returns connected server name while open. | [xpdb-mssql.xps](../samples/xpdb-mssql.xps) |
| `XPDbMsSql.Database` | `db.Database` | none | Returns connected database name while open. | [xpdb-mssql.xps](../samples/xpdb-mssql.xps) |
| `XPDbMsSql.IsOpen` | `db.IsOpen` | none | Reports open state. | [xpdb-mssql.xps](../samples/xpdb-mssql.xps) |
| `XPDbMsSql.InTransaction` | `db.InTransaction` | none | Reports transaction state. | [xpdb-mssql.xps](../samples/xpdb-mssql.xps) |
| `XPDbMsSql.Timeout` | `db.Timeout = seconds` | `seconds`: 0.1 through 300. | Sets command timeout. | [xpdb-mssql.xps](../samples/xpdb-mssql.xps) |
| `XPDbMsSql.MaxRows` | `db.MaxRows = count` | `count`: 1 through 50000. | Bounds query row count. | [xpdb-mssql.xps](../samples/xpdb-mssql.xps) |

MySQL and SQL Server query results are limited by this runtime to 16 MiB of estimated JSON payload and 100000 JSON nodes. Scalar string and binary outputs are limited by this runtime to 16 MiB. These are result conversion safeguards, not server/provider request limits. `MaxRows` independently limits row count.

## Supabase HTTP database

See [HTTP database clients](httpdb.md).

| Member | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `XPHttpDbSupabase` | `New XPHttpDbSupabase(baseUrl, apiKey)` | Supabase `baseUrl`, API `apiKey`. | Creates a Cloud or self-hosted PostgREST client. | [httpdb-supabase.xps](../samples/httpdb-supabase.xps) |
| `SetBearerToken` | `db.SetBearerToken(token)` | user/service bearer `token`. | Sets Authorization bearer context. | [httpdb-supabase.xps](../samples/httpdb-supabase.xps) |
| `SetSchema` | `db.SetSchema(schema)` | PostgREST `schema`. | Selects Accept/Content profile schema. | [httpdb-supabase.xps](../samples/httpdb-supabase.xps) |
| `Select` | `db.Select(table [, query])` | table; optional PostgREST query. | Reads table rows. | [httpdb-supabase.xps](../samples/httpdb-supabase.xps) |
| `Eq` | `db.Eq(column, value)` | column and scalar value. | Creates an encoded equality filter. | [httpdb-supabase.xps](../samples/httpdb-supabase.xps) |
| `Insert` | `db.Insert(table, data)` | table and JSON data. | Inserts and returns representation. | [httpdb-supabase.xps](../samples/httpdb-supabase.xps) |
| `Update` | `db.Update(table, filter, data)` | table, required filter, JSON data. | Updates matching rows. | [httpdb-supabase.xps](../samples/httpdb-supabase.xps) |
| `Upsert` | `db.Upsert(table, data)` | table and JSON data. | Performs merge-duplicate upsert. | [httpdb-supabase.xps](../samples/httpdb-supabase.xps) |
| `Delete` | `db.Delete(table, filter)` | table and mandatory filter. | Deletes matching rows. | [httpdb-supabase.xps](../samples/httpdb-supabase.xps) |
| `Rpc` | `db.Rpc(name, arguments)` | RPC function `name`, JSON `arguments`. | Calls PostgREST RPC. | [httpdb-supabase.xps](../samples/httpdb-supabase.xps) |
| `ConfigureCloudManagement` | `db.ConfigureCloudManagement(projectRef, token)` | project reference and management token. | Enables Supabase Cloud SQL administration. | [httpdb-supabase.xps](../samples/httpdb-supabase.xps) |
| `ConfigureSqlEndpoint` | `db.ConfigureSqlEndpoint(url, token)` | admin SQL endpoint and bearer token. | Configures a self-hosted SQL administration endpoint. | [httpdb-supabase.xps](../samples/httpdb-supabase.xps) |
| `ExecuteSql` | `db.ExecuteSql(sql)` | privileged SQL text. | Executes SQL through configured administration path. | [httpdb-supabase.xps](../samples/httpdb-supabase.xps) |
| `CreateTable` | `db.CreateTable(sql)` | CREATE TABLE SQL. | Convenience alias for privileged SQL execution. | [httpdb-supabase.xps](../samples/httpdb-supabase.xps) |
| `AlterTable` | `db.AlterTable(sql)` | ALTER TABLE SQL. | Convenience SQL administration alias. | [httpdb-supabase.xps](../samples/httpdb-supabase.xps) |
| `CreateView` | `db.CreateView(sql)` | CREATE VIEW SQL. | Convenience SQL administration alias. | [httpdb-supabase.xps](../samples/httpdb-supabase.xps) |
| `AlterView` | `db.AlterView(sql)` | CREATE OR REPLACE/ALTER view SQL. | Convenience SQL administration alias. | [httpdb-supabase.xps](../samples/httpdb-supabase.xps) |

Supabase HTTP JSON responses (PostgREST data, RPC, and configured SQL endpoint) are limited to 16 MiB by this runtime. Direct `XPDbSupabase` query results are limited to 16 MiB of estimated JSON payload, 100000 nodes, 64 levels and the configured `MaxRows`. These runtime safeguards are distinct from any service plan, proxy, or deployment limits.

## Domino REST database

| Member | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `XPHttpDbDominoRest` | `New XPHttpDbDominoRest(baseUrl, bearerToken, dataSource)` | server URL, optional retained bearer token, REST API data source. | Creates an HCL Domino REST API client. | [httpdb-domino.xps](../samples/httpdb-domino.xps) |
| `Login` | `domino.Login(user, password)` | Domino user name and password. | Authenticates and retains returned bearer token. | [httpdb-domino.xps](../samples/httpdb-domino.xps) |
| `SetBearerToken` | `domino.SetBearerToken(token)` | bearer token. | Replaces retained token. | [httpdb-domino.xps](../samples/httpdb-domino.xps) |
| `SetDataSource` | `domino.SetDataSource(name)` | configured REST API data source. | Changes active data source. | [httpdb-domino.xps](../samples/httpdb-domino.xps) |
| `CreateDocument` | `domino.CreateDocument(data)` | document `XPJsonObject`. | Creates a Domino document. | [httpdb-domino.xps](../samples/httpdb-domino.xps) |
| `GetDocument` | `domino.GetDocument(unid)` | 32-hex-character UNID. | Retrieves one document. | [httpdb-domino.xps](../samples/httpdb-domino.xps) |
| `UpdateDocument` | `domino.UpdateDocument(unid, data)` | UNID and full document data. | Replaces/updates a document with PUT. | [httpdb-domino.xps](../samples/httpdb-domino.xps) |
| `PatchDocument` | `domino.PatchDocument(unid, changes)` | UNID and partial JSON changes. | Partially updates a document. | [httpdb-domino.xps](../samples/httpdb-domino.xps) |
| `DeleteDocument` | `domino.DeleteDocument(unid)` | document UNID. | Deletes a document. | [httpdb-domino.xps](../samples/httpdb-domino.xps) |
| `ListViews` | `domino.ListViews()` | none | Lists configured views. | [httpdb-domino.xps](../samples/httpdb-domino.xps) |
| `GetView` | `domino.GetView(view [, query])` | view name; optional query string. | Reads view entries. | [httpdb-domino.xps](../samples/httpdb-domino.xps) |
| `Query` | `domino.Query(query)` | Domino query string or JSON payload. | Executes Domino query API. | [httpdb-domino.xps](../samples/httpdb-domino.xps) |
| `ListForms` | `domino.ListForms()` | none | Lists configured forms through setup API. | [httpdb-domino.xps](../samples/httpdb-domino.xps) |
| `Logout` | `domino.Logout()` | none | Logs out and clears retained bearer token. | [httpdb-domino.xps](../samples/httpdb-domino.xps) |

## XPAi

See [XPAi client](ai.md) and [tools/session memory](ai-tools-sessions.md).

| Member | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `XPAi` | `New XPAi(endpoint [, apiKey])` | absolute endpoint; optional API key. | Creates a custom OpenAI-compatible client. | [ai-tool-demo.xps](../demo/ai/ai-tool-demo.xps) |
| `XPAi preset` | `New XPAi(preset, apiKey [, providerConfiguration])` | provider preset, key, optional provider config. | Creates OpenAI, Claude, OpenRouter or Azure client. | [xpai.xps](../samples/xpai.xps) |
| `Endpoint` | `ai.Endpoint` | none | Returns the resolved request URL, including `EndpointPath` when set. | [xpai-structured-output.xps](../samples/xpai-structured-output.xps) |
| `EndpointPath` | `ai.EndpointPath = path` | origin-relative request `path`. | Replaces path without changing configured origin. | [xpai.xps](../samples/xpai.xps) |
| `Model` | `ai.Model = model` | provider model identifier. | Sets default model. | [ai-tool-demo.xps](../demo/ai/ai-tool-demo.xps) |
| `Temperature` | `ai.Temperature = value` | number from 0 through 2. | Sets sampling temperature. | [xpai.xps](../samples/xpai.xps) |
| `MaxOutputTokens` | `ai.MaxOutputTokens = count` | token count. | Sets output token limit. | [xpai.xps](../samples/xpai.xps) |
| `ResponseJsonSchema` | `ai.ResponseJsonSchema` | none | Gets a cloned configured schema or sets a raw schema. | [xpai-structured-output.xps](../samples/xpai-structured-output.xps) |
| `Timeout` | `ai.Timeout = seconds` | seconds from 0.1 through 3600. | Sets total request timeout. | [xpai.xps](../samples/xpai.xps) |
| `AddMessage` | `ai.AddMessage(role, content)` | role and message content. | Adds system/user/assistant message. | [ai-tool-demo.xps](../demo/ai/ai-tool-demo.xps) |
| `GetMessages` | `ai.GetMessages()` | none | Returns cloned message array document. | [xpai.xps](../samples/xpai.xps) |
| `ClearMessages` | `ai.ClearMessages()` | none | Clears stored messages. | [xpai.xps](../samples/xpai.xps) |
| `SetOption` | `ai.SetOption(name, value)` | request JSON property and value. | Adds/replaces optional provider request property. | [xpai.xps](../samples/xpai.xps) |
| `RemoveOption` | `ai.RemoveOption(name)` | option name. | Removes one request option. | [xpai.xps](../samples/xpai.xps) |
| `ClearOptions` | `ai.ClearOptions()` | none | Clears extra request options. | [xpai.xps](../samples/xpai.xps) |
| `SetHeader` | `ai.SetHeader(name, value)` | validated header name/value. | Adds/replaces provider header. | [xpai.xps](../samples/xpai.xps) |
| `RemoveHeader` | `ai.RemoveHeader(name)` | header name. | Removes one caller-defined header. | [xpai.xps](../samples/xpai.xps) |
| `ClearHeaders` | `ai.ClearHeaders()` | none | Clears caller-defined headers. | [xpai.xps](../samples/xpai.xps) |
| `Complete` | `ai.Complete([messages [, model]])` | optional messages and one-request model. | Sends non-streaming request and can execute registered tools. | [ai-tool-demo.xps](../demo/ai/ai-tool-demo.xps) |
| `Stream` | `ai.Stream([messages,] callback [, model])` | callback; optional messages/model. | Streams SSE text chunks to callback. | [xpai.xps](../samples/xpai.xps) |
| `StreamCallback` | `ai.StreamCallback(callback, context...)` | callback name plus zero or more context values. | Streams chunks to a module callback whose first parameter is the chunk, followed by the supplied context values. | [xpai.xps](../samples/xpai.xps) |
| `Cancel` | `ai.Cancel()` | none | Cancels active request/stream. | [xpai.xps](../samples/xpai.xps) |
| `Dispose` | `ai.Dispose()` | none | Cancels active work and releases resources. | [xpai.xps](../samples/xpai.xps) |
| `AutoExecuteTools` | `ai.AutoExecuteTools = value` | Boolean. | Enables/disables automatic non-streaming tool execution. | [ai-tool-demo.xps](../demo/ai/ai-tool-demo.xps) |
| `MaxToolIterations` | `ai.MaxToolIterations = count` | 1 through 32. | Bounds automatic tool/model continuation. | [ai-tool-demo.xps](../demo/ai/ai-tool-demo.xps) |
| `AddTool` | `ai.AddTool(tool)` | registered `XPAITool`. | Adds a tool to this client. | [ai-tool-demo.xps](../demo/ai/ai-tool-demo.xps) |
| `RemoveTool` | `ai.RemoveTool(name)` | tool name. | Removes a tool and returns whether it existed. | [xpai.xps](../samples/xpai.xps) |
| `ClearTools` | `ai.ClearTools()` | none | Removes all registered tools. | [xpai.xps](../samples/xpai.xps) |
| `HasTool` | `ai.HasTool(name)` | tool name. | Tests tool registration. | [xpai.xps](../samples/xpai.xps) |
| `GetTool` | `ai.GetTool(name)` | tool name. | Returns a registered tool. | [xpai.xps](../samples/xpai.xps) |
| `GetToolNames` | `ai.GetToolNames()` | none | Returns deterministic tool names. | [xpai.xps](../samples/xpai.xps) |
| `ToolCount` | `ai.ToolCount()` | none | Returns registered tool count. | [xpai.xps](../samples/xpai.xps) |
| `SessionId` | `ai.SessionId` | none | Returns captured provider session identifier. | [xpai.xps](../samples/xpai.xps) |
| `HasSession` | `ai.HasSession` | none | Reports whether a session ID is stored. | [xpai.xps](../samples/xpai.xps) |
| `SessionRequestProperty` | `ai.SessionRequestProperty = name` | provider continuation property name. | Selects JSON field used to send stored session ID. | [xpai.xps](../samples/xpai.xps) |
| `ResetSession` | `ai.ResetSession()` | none | Clears stored session ID only. | [xpai.xps](../samples/xpai.xps) |
| `NewRequest` | `ai.NewRequest()` | none | Clears messages/session while preserving client config/tools. | [xpai.xps](../samples/xpai.xps) |

## XPAITool

| Member | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `XPAITool` | `New XPAITool(name)` | logical tool name. | Creates an AI tool container. | [ai-tool-demo.xps](../demo/ai/ai-tool-demo.xps) |
| `Description` | `tool.Description = text` | provider-visible description. | Sets tool description. | [ai-tool-demo.xps](../demo/ai/ai-tool-demo.xps) |
| `Timeout` | `tool.Timeout = seconds` | 0.1 through 3600 seconds. | Sets tool timeout metadata. | [xpai.xps](../samples/xpai.xps) |
| `AddFunction` | `tool.AddFunction(name, description, callback [, context...])` | AI name, description, module callback, optional fixed context. | Registers allowed AI function to callback mapping. | [ai-tool-demo.xps](../demo/ai/ai-tool-demo.xps) |
| `AddParameter` | `tool.AddParameter(functionName, name, type, description, required)` | target function; parameter name/type/description/required flag. | Adds JSON-schema function parameter. | [ai-tool-demo.xps](../demo/ai/ai-tool-demo.xps) |
| `RemoveFunction` | `tool.RemoveFunction(name)` | function name. | Removes function. | [xpai.xps](../samples/xpai.xps) |
| `HasFunction` | `tool.HasFunction(name)` | function name. | Tests function registration. | [xpai.xps](../samples/xpai.xps) |
| `GetFunction` | `tool.GetFunction(name)` | function name. | Returns registered function object. | [xpai.xps](../samples/xpai.xps) |
| `GetFunctionNames` | `tool.GetFunctionNames()` | none | Returns registered function names. | [xpai.xps](../samples/xpai.xps) |
| `FunctionCount` | `tool.FunctionCount()` | none | Returns number of functions. | [ai-tool-demo.xps](../demo/ai/ai-tool-demo.xps) |
| `SetRequestProperty` | `tool.SetRequestProperty(name, value)` | context property and JSON-compatible value. | Adds/replaces isolated tool request context. | [xpai.xps](../samples/xpai.xps) |
| `RemoveRequestProperty` | `tool.RemoveRequestProperty(name)` | context property name. | Removes context property. | [xpai.xps](../samples/xpai.xps) |
| `ClearRequestProperties` | `tool.ClearRequestProperties()` | none | Clears context properties. | [xpai.xps](../samples/xpai.xps) |
| `GetRequestContext` | `tool.GetRequestContext()` | none | Returns defensive JSON context copy. | [xpai.xps](../samples/xpai.xps) |
| `ToJsonObject` | `tool.ToJsonObject()` | none | Returns tool metadata as `XPJsonObject`. | [xpai.xps](../samples/xpai.xps) |
| `ToJson` | `tool.ToJson()` | none | Serializes tool metadata. | [xpai.xps](../samples/xpai.xps) |
| `XPAIToolFunction.AddParameter` | `fn.AddParameter(name, type, description, required)` | parameter schema fields. | Adds parameter directly to function object. | [xpai.xps](../samples/xpai.xps) |
| `XPAIToolFunction.RemoveParameter` | `fn.RemoveParameter(name)` | parameter name. | Removes parameter. | [xpai.xps](../samples/xpai.xps) |
| `XPAIToolFunction.HasParameter` | `fn.HasParameter(name)` | parameter name. | Tests parameter registration. | [xpai.xps](../samples/xpai.xps) |
| `XPAIToolFunction.ParameterCount` | `fn.ParameterCount()` | none | Returns parameter count. | [xpai.xps](../samples/xpai.xps) |

`XPAIToolCall` passed to callbacks exposes `ToolName`, `FunctionName`, `CallId`, `Arguments` and `SessionId`. The compiler verifies static `AddFunction` callback names and arity.

## Notifications

`ShowToast` displays a temporary, nonblocking notification. Its default lifetime is five seconds. WebUI, Browser-WASM,
and Android overlay it on the current form; desktop uses a separate borderless
window. All hosts support the four screen corners, automatic expiry, and an
accessible close button. New notifications appear at the selected corner. Top
stacks grow downward as older items move down; bottom stacks grow upward as
older items move up.

| Member | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `ShowToast` | `ShowToast(message [, kind [, position [, durationSeconds]]])` | message; optional `Normal` or `Warning`; corner; 1–30 seconds. | Displays a nonblocking toast. Warning text is highlighted. | [ui-toast-notifications.xps](../samples/ui-toast-notifications.xps) |

## UIForm

See [UIForm](uiform.md) and [extended fields](uiform-fields.md).

| Member | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `UIForm` | `New UIForm(title)` | form title. | Creates shared desktop/web/browser form. | [customer-form.xps](../demo/desktop-ui/customer-form.xps) |
| `UIForm.OnRightClick` | `form.OnRightClick = Handler` | Sub or Function name with zero parameters or one `UIEventObject` parameter. | Receives right-clicks from form fields and components, including embedded WebView/DocumentViewer controls. A component handler also runs when configured. | [ui-event-type-normalization.xps](../tests/ast-compile-probe/ui-event-type-normalization.xps) |
| `UIForm.AddTabContainer` / `UITabContainer` | `Set tabs = form.AddTabContainer(name)`; `tabs.VisibleTab`; `tabs.SetVisibleTab(name)` | container name and tab name. | Creates a tab container and reads/selects its active tab. `TabPlacement` configures the container. | [ui-container-layout-properties.xps](../samples/ui-container-layout-properties.xps) |
| `UIScrollView.Add` | `scroll.Add(component)` | UI component. | Adds or moves a component into the scroll container; returns Boolean success. | [android-scrollview-api.xps](../samples/android-scrollview-api.xps) |
| `UIScrollView.Insert` | `scroll.Insert(existingId, component)` | Child ID and UI component. | Inserts after the matching child; returns False if the ID is missing. | [android-scrollview-api.xps](../samples/android-scrollview-api.xps) |
| `UITabContainer.AddTab` / `UIFormTab` | `Set tab = tabs.AddTab(name, label)` | tab ID and label. | Adds a tab; its appearance properties configure normal and selected header appearance. | [ui-container-layout-properties.xps](../samples/ui-container-layout-properties.xps) |
| `UICarousel.Source` | `slides.Source = Array(cover, detail)` | One-dimensional XPImage array. | Replaces the images and resets the index to zero. | [android-carousel-api.xps](../samples/android-carousel-api.xps) |
| `UICarousel.OnChange` | `slides.OnChange = SlideChanged` | Sub or Function name, with zero parameters or one `UIEventObject` parameter. | Runs after the current slide changes; `EventValue` and `CarouselIndex` contain the zero-based slide index. | [ui-event-type-normalization.xps](../tests/ast-compile-probe/ui-event-type-normalization.xps) |
| `UIImage.Source` | `image.Source = picture` | `XPImage` or supported media source string. | Uses the image snapshot as the component source. | [uiform-media.md](uiform-media.md) |
| `UIDocumentViewer.Source` | `viewer.Source = ReadBytes("assets/report.pdf")` | URL/path string or PDF `Byte()` up to 2 MiB. | Loads a PDF in the component's WebView; byte arrays are embedded as a PDF data URL. | [uiform.md](uiform.md) |
| `UIDocumentViewer.Html` | `viewer.Html = "<html>...</html>"` | UTF-8 HTML string. | Displays HTML directly in the component's WebView. | [uiform.md](uiform.md) |
| `UIDocumentViewer.ShowPrintUI` / `PrintToPdf` | `viewer.ShowPrintUI()` / `viewer.PrintToPdf("out/report.pdf")` | `PrintToPdf` takes an output path. | Opens the native print UI or writes the currently loaded document to a PDF file on supported desktop hosts. | [uiform-webview.md](uiform-webview.md) |
| `BindData` | `form.BindData(data)` | `XPJsonObject` or object-root `XPJsonDocument`. | Binds form values to JSON data. | [ui-form-core.xps](../samples/ui-form-core.xps) |
| `SetValidationSchema` | `form.SetValidationSchema(schema)` | `XPJsonSchema` or `Nothing`. | Sets or clears JSON Schema validation for the bound form data. Without a schema, form JSON data is valid by default. | [ui-form-core.xps](../samples/ui-form-core.xps) |
| `HasValidationSchema` | `form.HasValidationSchema` | none. | True when an `XPJsonSchema` is attached to the form. | [ui-form-core.xps](../samples/ui-form-core.xps) |
| `ValidateData` | `form.ValidateData()` | none. | Returns `XPJsonValidationResult` for the bound JSON data. Returns a valid result when no schema is attached. | [ui-form-core.xps](../samples/ui-form-core.xps) |
| `IsDataValid` | `form.IsDataValid` | none. | Boolean convenience property for form JSON Schema validation; True when no schema is attached. | [ui-form-core.xps](../samples/ui-form-core.xps) |
| `Add` | `form.Add(component)` | A concrete UI component object. | Attaches the component to the form's default grid. Construct controls with types such as `UIText`, `UIEmail`, `UIDate`, `UIAudio`, or `UIImage`. | [ui-component-construct-add.xps](../samples/ui-component-construct-add.xps) |
| `GetField` | `form.GetField(name)` | field binding name. | Compatibility lookup for an existing field component. Construct and configure controls with their concrete types such as `UIText`, `UIEmail`, and `UIDate`. | [ui-form-actions.xps](../samples/ui-form-actions.xps) |
| `GetButton` | `form.GetButton(name)` | button name. | Returns the button component so its own properties can be configured. | [ui-form-actions.xps](../samples/ui-form-actions.xps) |
| `UITabContainer.VisibleTab` / `SetVisibleTab` | `tabs.VisibleTab`; `tabs.SetVisibleTab(name)` | tab name. | Reads or selects the active tab on that tab container. | [ui-container-layout-properties.xps](../samples/ui-container-layout-properties.xps) |
| `UIComponent.Enabled` / `Visible` | `component.Enabled = False`; `component.Visible = False` | Boolean. | Shared read/write component properties. Disabled controls stay visible. A disabled grid disables its descendants in the rendered UI; their own `Enabled` settings are preserved when the grid is re-enabled. | [ui-component-construct-add.xps](../samples/ui-component-construct-add.xps) |
| `UIComponent.Width` / `Height` | `component.Width = 320`; `component.Height = 48` | Positive numeric pixel dimensions; omit a value to use the host default. | Shared optional sizing properties on all constructible UI components. Desktop, Android, server-web and Browser-WASM receive the same dimensions. | [ui-component-sizing.xps](../samples/ui-component-sizing.xps) |
| `UIGrid.Padding` / `Background` | `grid.Padding = 8`; `grid.Background = "#E8F0FF"` | Uniform padding in pixels and a color string. | Shared component surface properties; MAUI Windows forwards both during initial grid construction and background during reactive state updates. | [maui-windows-uiform-text.xps](../samples/maui-windows-uiform-text.xps) |
| `UIGrid.Font` / `FontSize` | `grid.Font = "Arial"`; `grid.FontSize = 14` | Font family and positive numeric pixel size. | Optional grid typography serialized with the shared grid payload. Host rendering parity is tracked in the UI migration checklist. | [ui-component-sizing.xps](../samples/ui-component-sizing.xps) |
| Field component `ReadOnly` / `Placeholder` / `Tooltip` | `field.ReadOnly = True`; `field.Placeholder = text`; `field.Tooltip = text` | Component property values. | Configure a field directly. | [ui-form-controls-next.xps](../tests/ast-compile-probe/ui-form-controls-next.xps) |
| Field component `Position` | `field.Position.Row = row` (also `Column`, `ColumnSpan`, `RowSpan`) | Positive grid coordinates/spans; zero row and column request automatic placement. | Positions a field using the shared component layout model. Media playback uses `PlaybackPosition`. | [ui-form-actions.xps](../samples/ui-form-actions.xps) |
| `UIButton.Style` / `Icon` / `Image` | `button.Style = "Primary"` | Component property values. | Configure a button directly. | [ui-form-actions.xps](../samples/ui-form-actions.xps) |
| `UIButton.Position` | `button.Position.Row = row` (also `Column`, `ColumnSpan`, `RowSpan`) | Positive grid coordinates/spans. | Positions a button directly. | [ui-form-actions.xps](../samples/ui-form-actions.xps) |
| `UIComponent.TabIndex` | `button.TabIndex = 20` | Integer priority; values need not be consecutive. | Fields and buttons share one keyboard order: lower eligible values are visited first; equal values retain component order, including insertion order among tied items. Disabled, hidden, non-focusable and non-tab-stop controls are skipped. | [uiform-accessibility.md](uiform-accessibility.md) |
| `UIButton.HotKey` | `button.HotKey = "Ctrl+S"` | `+`-separated modifier chord and key name. | Activates the button through its normal click action on desktop apps, including MAUI Windows. MAUI Windows supports Ctrl/Control, Alt and Shift modifiers with Windows virtual-key names; Meta/Cmd/Win are not currently supported there. This is a button shortcut, distinct from the single-key `AccessKey`. | [uiform-accessibility.md](uiform-accessibility.md) |
| `AddOption` | `field.AddOption(text)` or `field.AddOption(text, value)` | Display text and optional stored value. | Adds a choice to that component; when value is omitted, text is stored. An existing value is ignored and keeps its original display text. | [ui-form-password-select.xps](../samples/ui-form-password-select.xps) |
| `SetOptions` | `field.SetOptions(values)` or `field.Options = values` | XPJson array or XPscript array/list of strings and `{tag, value}` objects. | Replaces the component's available choices. | [ui-list-view-event-dispatch.xps](../tests/ast-compile-probe/ui-list-view-event-dispatch.xps) |
| `GetOptionsList` / `GetOptionsJson` | `field.GetOptionsList()` / `field.GetOptionsJson()` | none. | Returns configured values, or `{text, value}` option objects. | [ui-list-view-event-dispatch.xps](../tests/ast-compile-probe/ui-list-view-event-dispatch.xps) |
| `ClearOptions` | `field.ClearOptions()` | none. | Removes configured choices and clears the component's selected value. | [ui-list-view-event-dispatch.xps](../tests/ast-compile-probe/ui-list-view-event-dispatch.xps) |
| `SelectedValue` / `SelectedValues` / `Values` / `SetSelectedValues` | `field.SelectedValue = value`; `field.Values = values`; `field.SetSelectedValues(values)` | One value or an array/XPJson array of values. | Reads or restores the current selection. `Values` aliases `SelectedValues`; multi-select controls accept an array of values. | [ui-form-listboxes.xps](../samples/ui-form-listboxes.xps) |
| `GetFieldValues` | `form.GetFieldValues(field)` | field name. | Returns selected values as `XPJsonArray`. | [ui-form-listboxes.xps](../samples/ui-form-listboxes.xps) |
| Field component `Required` | `field.Required = True` | Component and Boolean. | Marks that field as mandatory. | [customer-form.xps](../demo/desktop-ui/customer-form.xps) |
| Text component `RegexPattern` | `field.RegexPattern = pattern` | text component and regex pattern. | Validates and assigns the component's regex rule. An empty string clears the rule. | [ui-form-core.xps](../samples/ui-form-core.xps) |
| Text component `MinLength` / `MaxLength` | `field.MinLength = min`; `field.MaxLength = max` | Non-negative integer bounds; assign `Nothing` to clear one bound. | Configures text length validation on text, email, URL, telephone and rich-text components. Values must remain in ascending order. | [ui-form-additional-fields.xps](../samples/ui-form-additional-fields.xps) |
| Numeric component `SetNumberRange` | `field.SetNumberRange(min, max)` | component and numeric bounds. | Configures limits on number, range, decimal and currency components. | [ui-form-additional-fields.xps](../samples/ui-form-additional-fields.xps) |
| `UIFile.SetFiles` | `file.SetFiles(files)` | XPscript array or `XPJsonArray` of objects with `fileName`, `contentType` and `base64`. | Validates Base64, Accept, MaxFileBytes and Multiple, then stores the web upload JSON shape; `length` comes from decoded bytes. | [ui-file-set-files.xps](../tests/ast-compile-probe/ui-file-set-files.xps) |
| Field component `Placeholder` | `field.Placeholder = text` | component and hint text. | Sets/clears placeholder. | [ui-form-controls-next.xps](../tests/ast-compile-probe/ui-form-controls-next.xps) |
| Field component `Tooltip` | `field.Tooltip = text` | component and tooltip text. | Sets/clears tooltip. | [ui-form-controls-next.xps](../tests/ast-compile-probe/ui-form-controls-next.xps) |
| Date component `SetDateRange` | `field.SetDateRange(minDate, maxDate)` | date component and XPscript `Date` values. | Configures typed date bounds on that component. | [ui-form-core.xps](../samples/ui-form-core.xps) |
| Time component `SetTimeRange` | `field.SetTimeRange(min, max)` | time component and XPscript `Date`/`DateTime` values. | Configures typed time-of-day bounds on that component. | [ui-form-datetime-range.xps](../samples/ui-form-datetime-range.xps) |
| DateTime component `SetDateTimeRange` | `field.SetDateTimeRange(min, max)` | datetime component and XPscript `Date`/`DateTime` values. | Configures typed datetime bounds on that component. | [ui-form-datetime-range.xps](../samples/ui-form-datetime-range.xps) |
| Month component `SetMonthRange` | `field.SetMonthRange(min, max)` | month component and XPscript `Date`/`DateTime` values. | Configures typed month bounds on that component. | [ui-form-datetime-range.xps](../samples/ui-form-datetime-range.xps) |
| Field component `SetValidationError` | `field.SetValidationError(message)` | component and message. | Sets that component's manual validation error. | [uiform-accessibility.md](uiform-accessibility.md) |
| Field component `ClearValidationError` | `field.ClearValidationError()` | component. | Clears that component's manual validation error. | [uiform-accessibility.md](uiform-accessibility.md) |
| `AddGridColumns` | `form.AddGridColumns(columns)` | total grid column count. | Creates shared layout grid. | [customer-form.xps](../demo/browser-wasm/customer-form.xps) |
| Form factories | `form.AddTextField(...)`, `form.AddImage(...)` | — | Retired from the AST API. Construct a concrete UI component and attach it with `form.Add(component)` or `grid.Add(component)`. | [ui-component-construct-add.xps](../samples/ui-component-construct-add.xps) |
| `UIComponent.Add` / `Insert` / `Position` | `panel.Add(child)`; `panel.Insert("title", child)`; `child.Position.ColumnSpan = 6` | component instance, anchor component ID and row/column/span values. | All component containers return `True` on successful `Add`/`Insert`, and `False` when attachment or anchor lookup fails. | [ui-component-construct-add.xps](../samples/ui-component-construct-add.xps) |
| `ShowDialog` | `form.ShowDialog()` | none | Renders/shows the active UI backend and returns its state/result. | [customer-form.xps](../demo/desktop-ui/customer-form.xps) |
| `IsDirty` | `form.IsDirty` | none | Reports whether bound field data differs from clean baseline. | [ui-form-additional-fields.xps](../samples/ui-form-additional-fields.xps) |
| `DirtyFields` | `form.DirtyFields` | none | Returns names of currently dirty fields. | [ui-form-additional-fields.xps](../samples/ui-form-additional-fields.xps) |

## UIListView

`UIListView` currently has one strict AST usage route: construct it as a UIForm
component and attach it with `form.Add(list)` or `grid.Add(list)`. Configure
events with direct procedure assignment to `OnClick`, `OnDoubleClick`,
`OnRightClick`, `OnFocus`, `OnBlur`, `OnKeyDown` and `OnKeyUp`; the form owns rendering and lifecycle. The legacy runtime has a
standalone `ShowDialog()` path, but it is not exposed by the current strict AST
surface and its old callback API is not supported there.

| Member | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `UIListView` component | `New UIListView(name)` | component name. | Creates a form/grid list component. Configure supported pointer, focus and keyboard events with direct procedure assignment, then attach it with `form.Add(list)` or `grid.Add(list)`. | [ui-list-view-events.xps](../samples/ui-list-view-events.xps) |
| `BindData` | `list.BindData(rows)` | `XPJsonArray` rows. | Binds list data. | [ui-list-view-web.xps](../samples/ui-list-view-web.xps) |
| `AddColumn` | `list.AddColumn(name, label)` | row property name and display label. | Adds visible column. | [ui-list-view-web.xps](../samples/ui-list-view-web.xps) |
| `SetColumnWidth` | `list.SetColumnWidth(name, width)` | column name and pixel width. | Configures column width. | [ui-list-view-web.xps](../samples/ui-list-view-web.xps) |
| `SetColumnLabel` | `list.SetColumnLabel(name, label)` | column name and new label. | Changes label, including from callbacks. | [ui-list-view-web.xps](../samples/ui-list-view-web.xps) |
| `KeyField` | `list.KeyField = "id"` | row property used as key. | Configures the key returned by `GetSelectedKey()`. | [ui-list-view-web.xps](../samples/ui-list-view-web.xps) |
| `SetSortable` | `list.SetSortable(value)` | Boolean. | Enables/disables sorting. | [ui-list-view-web.xps](../samples/ui-list-view-web.xps) |
| `SetFilterEnabled` | `list.SetFilterEnabled(value)` | Boolean. | Enables/disables filtering UI. | [ui-list-view-web.xps](../samples/ui-list-view-web.xps) |
| Component pointer, focus and keyboard events | `list.OnKeyDown = ListKeyPressed` | module `Sub`/`Function` with no parameter or one `UIEventObject` parameter. | `OnClick`, `OnDoubleClick`, and `OnRightClick` receive the clicked row in `EventValue` plus current selected rows; focus and keyboard events report the list component ID, and keyboard `EventValue` carries key, physical code and modifier flags. `form.OnRightClick` receives all right-clicks and component handlers also run when set. | [ui-list-view-events.xps](../samples/ui-list-view-events.xps) |
| `MultiSelect`, `GetSelectedRows`, `GetSelectedValues` | `list.MultiSelect = True` | Boolean; optional field name for values. | Enables multiple selection and reads all selected rows or values. | [ui-list-view-web.xps](../samples/ui-list-view-web.xps) |
| `GetSelectedRow` | `list.GetSelectedRow()` | none | Returns selected row object. | [ui-list-view-web.xps](../samples/ui-list-view-web.xps) |
| `GetSelectedKey` | `list.GetSelectedKey()` | none | Returns selected row key. | [ui-list-view-web.xps](../samples/ui-list-view-web.xps) |

## REST routes and binding

See [REST API development](rest-api.md). The complete runnable demo is [`demo/rest-api/users.xps`](../demo/rest-api/users.xps).

| Rule/member | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `Anonymous` | `[Anonymous]` | none | Allows unauthenticated route access. | [users.xps](../demo/rest-api/users.xps) |
| `Authenticated` | `[Authenticated]` | none | Requires authenticated request/session. | [web-rest-api.xps](../samples/web-rest-api.xps) |
| `Get` | `[Get]` | none | Allows HTTP GET. | [users.xps](../demo/rest-api/users.xps) |
| `Post` | `[Post]` | none | Allows HTTP POST. | [users.xps](../demo/rest-api/users.xps) |
| `Route` | `[Route:/api/items/{id}]` | explicit path template and optional `{parameter}` segments. | Creates filename-independent REST route. | [users.xps](../demo/rest-api/users.xps) |
| `Role` | `[Role:admin;user]` | semicolon-separated allowed/forbidden roles; prefix forbidden role with `!`. | Applies route role authorization. | [web-rest-api.xps](../samples/web-rest-api.xps) |
| `FromRoute` | `[FromRoute] id As Integer` | procedure parameter. | Binds route segment. | [users.xps](../demo/rest-api/users.xps) |
| `FromQuery` | `[FromQuery] q As String` | procedure parameter. | Binds query-string value. | [web-rest-api.xps](../samples/web-rest-api.xps) |
| `FromHeader` | `[FromHeader] value As String` | parameter; optional explicit header name form. | Binds request header. | [web-rest-api.xps](../samples/web-rest-api.xps) |
| `FromCookie` | `[FromCookie] value As String` | parameter; optional explicit cookie name form. | Binds request cookie. | [web-rest-api.xps](../samples/web-rest-api.xps) |
| `FromBody` | `[FromBody] payload As Model` | typed request model parameter. | Binds JSON request body. | [users.xps](../demo/rest-api/users.xps) |
| `Required` | `[Required]` | model field. | Requires a REST model field. | [users.xps](../demo/rest-api/users.xps) |
| `MaxLength` | `[MaxLength:n]` | maximum character count. | Validates REST model text length. | [web-rest-api.xps](../samples/web-rest-api.xps) |
| `Email` | `[Email]` | model field. | Validates email-shaped input. | [users.xps](../demo/rest-api/users.xps) |
| `Range` | `[Range:min;max]` | numeric minimum and maximum. | Validates numeric range. | [web-rest-api.xps](../samples/web-rest-api.xps) |
| `Cors` | `[Cors]`, `[Cors:*]` or `[Cors:origin;origin]` | optional allowed origins. | Enables route CORS and preflight handling. | [web-rest-api.xps](../samples/web-rest-api.xps) |
| `RateLimit` | `[RateLimit:requests;window]` | request count and `s/m/h/d` window. | Applies fixed-window route rate limit. | [web-rest-api.xps](../samples/web-rest-api.xps) |
| `PreCompile` | `[PreCompile:file.xps]` | target route file. | Warms another route compilation. | [web-precompile.xps](../samples/web-precompile.xps) |
| `Platform:browser-wasm` | `[Platform:browser-wasm]` | none | Marks a web-served UI application for browser-WASM compilation. | [customer-form.xps](../demo/browser-wasm/customer-form.xps) |

## Response

| Member | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `StatusCode` | `Response.StatusCode = code` | HTTP status code. | Gets/sets response status. | [web-response-runtime.xps](../samples/web-response-runtime.xps) |
| `ContentType` | `Response.ContentType = value` | MIME type. | Gets/sets response content type. | [index.xps](../demo/web/index.xps) |
| `SetHeader` | `Response.SetHeader(name, value)` | header name/value. | Adds/replaces response header. | [web-response-runtime.xps](../samples/web-response-runtime.xps) |
| `AppendHeader` | `Response.AppendHeader(name, value)` | header name/value. | Appends response header value. | [web-response-runtime.xps](../samples/web-response-runtime.xps) |
| `RemoveHeader` | `Response.RemoveHeader(name)` | header name. | Removes response header. | [web-response-runtime.xps](../samples/web-response-runtime.xps) |
| `SetCookie` | `Response.SetCookie(name, value, options)` | cookie name/value/options. | Writes validated cookie. | [web-response-runtime.xps](../samples/web-response-runtime.xps) |
| `DeleteCookie` | `Response.DeleteCookie(name, path, secure, sameSite, domain)` | cookie name and deletion attributes. | Expires cookie. | [web-response-runtime.xps](../samples/web-response-runtime.xps) |
| `Write` | `Response.Write(value)` | value to append. | Writes response text. | [index.xps](../demo/web/index.xps) |
| `WriteBinary` | `Response.WriteBinary(value)` | binary-compatible value. | Writes binary response bytes. | [web-response-runtime.xps](../samples/web-response-runtime.xps) |
| `SendFile` | `Response.SendFile(...)` | file path/options. | Sends allowed file response. | [web-response-runtime.xps](../samples/web-response-runtime.xps) |
| `Clear` | `Response.Clear()` | none | Clears response body/state that can be reset. | [web-response-runtime.xps](../samples/web-response-runtime.xps) |
| `Redirect` | `Response.Redirect(url, statusCode)` | target URL and redirect status. | Produces redirect response. | [web-response-runtime.xps](../samples/web-response-runtime.xps) |
| `Complete` | `Response.Complete()` | none | Marks response completed. | [web-response-runtime.xps](../samples/web-response-runtime.xps) |
| `Json` | `Response.Json(data)` | JSON-compatible data. | Returns HTTP 200 JSON. | [web-rest-api.xps](../samples/web-rest-api.xps) |
| `OK` | `Response.OK(data)` | JSON-compatible data. | Returns HTTP 200 JSON. | [users.xps](../demo/rest-api/users.xps) |
| `Created` | `Response.Created(location, data)` | resource location and data. | Returns HTTP 201 plus `Location`. | [users.xps](../demo/rest-api/users.xps) |
| `NoContent` | `Response.NoContent()` | none | Returns HTTP 204. | [web-rest-api.xps](../samples/web-rest-api.xps) |
| `BadRequest` | `Response.BadRequest(detail)` | problem detail. | Returns HTTP 400 Problem Details. | [web-rest-api.xps](../samples/web-rest-api.xps) |
| `NotFound` | `Response.NotFound(detail)` | problem detail. | Returns HTTP 404 Problem Details. | [web-rest-api.xps](../samples/web-rest-api.xps) |
| `Unauthorized` | `Response.Unauthorized([detail])` | optional problem detail. | Returns HTTP 401. | [web-rest-api.xps](../samples/web-rest-api.xps) |
| `Forbidden` | `Response.Forbidden([detail])` | optional problem detail. | Returns HTTP 403. | [web-rest-api.xps](../samples/web-rest-api.xps) |
| `Conflict` | `Response.Conflict(detail)` | problem detail. | Returns HTTP 409. | [web-rest-api.xps](../samples/web-rest-api.xps) |
| `Problem` | `Response.Problem(status, title, detail)` | Integer/Long HTTP error status (400–599), title, detail. | Returns RFC Problem Details; lowercase `problem` is also supported. | [web-rest-api.xps](../samples/web-rest-api.xps) |

## Session

Host sessions must be enabled. See [REST API development](rest-api.md).

| Member | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `Session.Start` | `Session.Start()` | none | Starts/ensures current session. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.Add` | `Session.Add(name, value)` | state key/value. | Adds or overwrites session value atomically. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.Set` | `Session.Set(name, value)` | state key/value. | Writes session value. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.Get` | `Session.Get(name)` | state key. | Returns value or Null. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.Exists` | `Session.Exists(name)` | state key. | Tests key existence. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.Remove` | `Session.Remove(name)` | state key. | Removes key and returns whether it existed. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.Unset` | `Session.Unset(name)` | state key. | Removes key using compatibility alias. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.Clear` | `Session.Clear()` | none | Clears state values. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.Authenticate` | `Session.Authenticate(userId, userName, rules)` | identity fields and authorization rules. | Marks session authenticated. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.SignOut` | `Session.SignOut()` | none | Clears authenticated identity. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.RotateId` | `Session.RotateId()` | none | Rotates session identifier. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.RegenerateId` | `Session.RegenerateId()` | none | Regenerates session ID. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.Abandon` | `Session.Abandon()` | none | Abandons current session. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.Destroy` | `Session.Destroy()` | none | Destroys session. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.SetRole` | `Session.SetRole(role)` | role name. | Adds role. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.GetRoles` | `Session.GetRoles()` | none | Returns role collection. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.HasRole` | `Session.HasRole(role)` | role name. | Tests role membership. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.RemoveRole` | `Session.RemoveRole(role)` | role name. | Removes role. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.HasRule` | `Session.HasRule(rule)` | rule name. | Tests authorization rule. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.Id` | `Session.Id` | none | Current session identifier. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.Count` | `Session.Count` | none | Number of state entries. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.Keys` | `Session.Keys` | none | Current state keys. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.IsAuthenticated` | `Session.IsAuthenticated` | none | Authentication state. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.UserId` | `Session.UserId` | none | Current authenticated user ID. | [web-session-api.xps](../samples/web-session-api.xps) |
| `Session.UserName` | `Session.UserName` | none | Current authenticated user name. | [web-session-api.xps](../samples/web-session-api.xps) |

## Web Application state

| Member | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `Application.Add` | `Application.Add(name, value)` | shared key/value. | Adds or overwrites process/application state. | [web-application-api.xps](../samples/web-application-api.xps) |
| `Application.Set` | `Application.Set(name, value)` | shared key/value. | Writes application state. | [web-application-api.xps](../samples/web-application-api.xps) |
| `Application.Get` | `Application.Get(name)` | shared key. | Returns value or Null. | [web-application-api.xps](../samples/web-application-api.xps) |
| `Application.Remove` | `Application.Remove(name)` | shared key. | Removes and reports whether key existed. | [web-application-api.xps](../samples/web-application-api.xps) |
| `Application.Clear` | `Application.Clear()` | none | Clears application state. | [web-application-api.xps](../samples/web-application-api.xps) |

## RequestScope

| Member | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `RequestScope.Add` | `RequestScope.Add(name, value)` | request-local key/value. | Adds or overwrites request state. | [web-request-scope-api.xps](../samples/web-request-scope-api.xps) |
| `RequestScope.Set` | `RequestScope.Set(name, value)` | key/value. | Writes request state. | [web-request-scope-api.xps](../samples/web-request-scope-api.xps) |
| `RequestScope.Get` | `RequestScope.Get(name)` | key. | Returns value or Null. | [web-request-scope-api.xps](../samples/web-request-scope-api.xps) |
| `RequestScope.Exists` | `RequestScope.Exists(name)` | key. | Tests key existence. | [web-request-scope-api.xps](../samples/web-request-scope-api.xps) |
| `RequestScope.Remove` | `RequestScope.Remove(name)` | key. | Removes and reports whether key existed. | [web-request-scope-api.xps](../samples/web-request-scope-api.xps) |
| `RequestScope.Unset` | `RequestScope.Unset(name)` | key. | Removes key using compatibility alias. | [web-request-scope-api.xps](../samples/web-request-scope-api.xps) |
| `RequestScope.Clear` | `RequestScope.Clear()` | none | Clears request-local state. | [web-request-scope-api.xps](../samples/web-request-scope-api.xps) |
| `RequestScope.Count` | `RequestScope.Count` | none | Number of request-state entries. | [web-request-scope-api.xps](../samples/web-request-scope-api.xps) |
| `RequestScope.Keys` | `RequestScope.Keys` | none | Request-state keys. | [web-request-scope-api.xps](../samples/web-request-scope-api.xps) |


## Application structured web logging

| Member | Syntax | Parameters | Behavior | Example |
|---|---|---|---|---|
| `Application.Log.Trace` | `Application.Log.Trace(eventName, message [, attributes])` | Stable event name, message and optional `XPJsonObject`. | Writes a TRACE event to the application JSONL stream. | [application-web-logging.xps](../samples/application-web-logging.xps) |
| `Application.Log.Debug` | `Application.Log.Debug(eventName, message [, attributes])` | Stable event name, message and optional `XPJsonObject`. | Writes a DEBUG event to the application JSONL stream. | [application-web-logging.xps](../samples/application-web-logging.xps) |
| `Application.Log.Info` | `Application.Log.Info(eventName, message [, attributes])` | Stable event name, message and optional `XPJsonObject`. | Writes an INFO event to the application JSONL stream. | [application-web-logging.xps](../samples/application-web-logging.xps) |
| `Application.Log.Warning` | `Application.Log.Warning(eventName, message [, attributes])` | Stable event name, message and optional `XPJsonObject`. | Writes a WARN event to the application JSONL stream. | [application-web-logging.xps](../samples/application-web-logging.xps) |
| `Application.Log.Error` | `Application.Log.Error(eventName, message [, attributes])` | Stable event name, message and optional `XPJsonObject`. | Writes an ERROR event to the application JSONL stream. | [application-web-logging.xps](../samples/application-web-logging.xps) |
| `Application.Log.Critical` | `Application.Log.Critical(eventName, message [, attributes])` | Stable event name, message and optional `XPJsonObject`. | Writes a FATAL event to the application JSONL stream. | [application-web-logging.xps](../samples/application-web-logging.xps) |
| `Application.Audit.Write` | `Application.Audit.Write(eventName, message [, attributes])` | Stable event name, message and optional `XPJsonObject`. | Writes an immutable-intent audit event to the security JSONL stream. | [application-web-logging.xps](../samples/application-web-logging.xps) |


## XPImage

XPImage is the cross-platform raster image runtime backed internally by Magick.NET. Magick.NET types are not exposed to XPscript. The complete processing guide is in [XPImage](xpimage/index.md).

AST compilation binds this same runtime directly, including constructors, loaders, read-only properties and overloaded methods. Magick.NET/native assets and third-party notices are selected on image use, not for image-free programs. See the guide for ByVal/ByRef, local ownership, return and Static behavior.

| Member | Syntax | Parameters | Description | Example |
|---|---|---|---|---|
| `XPImage` | `New XPImage(width, height [, background])` | Pixel dimensions and optional color. | Creates a bounded raster image. | [xpimage-runtime.xps](../samples/xpimage-runtime.xps) |
| `XPImage.ChangeGamma` | `image.ChangeGamma(value)` | Positive gamma correction value, at most 10. | Applies gamma correction to the image pixels. | [xpimage-runtime.xps](../samples/xpimage-runtime.xps) |
| `XPImage.Compare` | `image.Compare(other)` | Another XPImage. | Returns normalized RMS image difference from 0 (identical) through 100 (maximum difference). | [xpimage-runtime.xps](../samples/xpimage-runtime.xps) |
| `XPImage.Difference` | `image.Difference(other)` | Another XPImage. | Returns a new XPImage containing ImageMagick's visual difference image. | [xpimage-runtime.xps](../samples/xpimage-runtime.xps) |
| `XPImage.Statistics` | `image.Statistics()` | none | Returns an XPJsonObject with dimensions, pixel count and per-channel minimum, maximum, mean and standard deviation. | [xpimage-runtime.xps](../samples/xpimage-runtime.xps) |
| `XPImage.Histogram` | `image.Histogram([maxColors])` | Optional maximum number of colors, 1 through 4096; default 20. | Returns an XPJsonArray of the most frequent colors with count and percentage. | [xpimage-runtime.xps](../samples/xpimage-runtime.xps) |
| `XPImage.HasAlpha` | `image.HasAlpha` | none | Reports whether the image has an alpha channel. | [xpimage-runtime.xps](../samples/xpimage-runtime.xps) |
| `XPImage.ColorSpace` | `image.ColorSpace` | none | Returns the current color-space name. | [xpimage-runtime.xps](../samples/xpimage-runtime.xps) |
| `XPImage.ColorType` | `image.ColorType` | none | Returns the current ImageMagick color-type name. | [xpimage-runtime.xps](../samples/xpimage-runtime.xps) |
| `XPImage.Gamma` | `image.Gamma` | none | Returns the image gamma value. Use ChangeGamma to modify pixels. | [xpimage-runtime.xps](../samples/xpimage-runtime.xps) |
| `XPImage.Depth` | `image.Depth` | none | Returns the image bit depth reported by ImageMagick. | [xpimage-runtime.xps](../samples/xpimage-runtime.xps) |
| `XPImage.Quality` | `image.Quality` | none | Returns the current encoder/image quality value. | [xpimage-runtime.xps](../samples/xpimage-runtime.xps) |
| `XPImage.Orientation` | `image.Orientation` | none | Returns the current orientation name. | [xpimage-runtime.xps](../samples/xpimage-runtime.xps) |
| `XPImage.PixelCount` | `image.PixelCount` | none | Returns Width multiplied by Height as a 64-bit count. | [xpimage-runtime.xps](../samples/xpimage-runtime.xps) |
