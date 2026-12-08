namespace XPScript.Compiler;

internal static class NotesRuntimeCoreSource
{
    public const string Code = """
internal static class XPScriptNotes
{
    public static XPScriptNotesSession CreateSession(object? runtimeDirectory)
    {
        var firstArgument = XPScriptRuntime.CStr(runtimeDirectory).Trim();
        return IsNotesIniArgument(firstArgument)
            ? CreateSessionFromIni(firstArgument, null)
            : new XPScriptNotesSession(firstArgument, null, null);
    }

    public static XPScriptNotesSession CreateSession(object? runtimeDirectory, object? notesIni)
    {
        var firstArgument = XPScriptRuntime.CStr(runtimeDirectory).Trim();
        var secondArgument = XPScriptRuntime.CStr(notesIni);
        return IsNotesIniArgument(firstArgument)
            ? CreateSessionFromIni(firstArgument, secondArgument)
            : new XPScriptNotesSession(firstArgument, secondArgument, null);
    }

    public static XPScriptNotesSession CreateSession(object? runtimeDirectory, object? notesIni, object? idPassword) =>
        new(XPScriptRuntime.CStr(runtimeDirectory), XPScriptRuntime.CStr(notesIni), XPScriptRuntime.CStr(idPassword));

    private static bool IsNotesIniArgument(string value) =>
        string.Equals(Path.GetFileName(value), "notes.ini", StringComparison.OrdinalIgnoreCase);

    private static XPScriptNotesSession CreateSessionFromIni(string notesIni, string? idPassword)
    {
        var iniPath = Path.GetFullPath(notesIni);
        if (!File.Exists(iniPath))
            throw new XPScriptRuntimeException(53, "NotesSession notes.ini file was not found: " + iniPath);

        var runtimeDirectory = ResolveProgramDirectoryFromNotesIni(iniPath);
        return new XPScriptNotesSession(runtimeDirectory, iniPath, idPassword);
    }

    private static string ResolveProgramDirectoryFromNotesIni(string notesIni)
    {
        foreach (var rawLine in File.ReadLines(notesIni))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#')) continue;
            var separator = line.IndexOf('=');
            if (separator <= 0 || !string.Equals(line[..separator].Trim(), "NotesProgram", StringComparison.OrdinalIgnoreCase)) continue;

            var value = Environment.ExpandEnvironmentVariables(line[(separator + 1)..].Trim().Trim('"'));
            if (value.Length == 0)
                throw new XPScriptRuntimeException(5, "NotesSession found an empty NotesProgram entry in " + notesIni);
            if (!Path.IsPathRooted(value))
                value = Path.Combine(Path.GetDirectoryName(notesIni) ?? Environment.CurrentDirectory, value);
            return Path.GetFullPath(value);
        }

        throw new XPScriptRuntimeException(5, "NotesSession requires a NotesProgram entry when constructed from notes.ini: " + notesIni);
    }

    public static void SetConvertMIME(object? sessionValue, object? value)
    {
        if (sessionValue is not XPScriptNotesSession session)
            throw new XPScriptRuntimeException(13, "ConvertMIME requires a NotesSession.");
        session.ConvertMIME = XPScriptRuntime.CBool(value);
    }

    public static bool IsNothing(object? value) => value is ILSObjectReference reference ? reference.IsNothing : value is null;
    public static bool IsNotNothing(object? value) => !IsNothing(value);

    public static void RecycleValue(object? value)
    {
        if (value is null) return;
        if (value is XPScriptNotesObject notesObject) { notesObject.Recycle(); return; }
        if (value is XPScriptNotesSession session) session.Recycle();
    }

    public static void RecycleForReplacement(object? current, object? replacement)
    {
        if (current is null || ReferenceEquals(current, replacement)) return;
        RecycleValue(current);
    }
}

internal abstract class XPScriptNotesObject : IDisposable
{
    private bool _recycled;

    protected XPScriptNotesObject(XPScriptNotesSession session)
    {
        Session = session;
        session.Register(this);
    }

    protected XPScriptNotesSession Session { get; }
    public bool IsRecycled => _recycled;

    public void Recycle()
    {
        if (_recycled) return;
        _recycled = true;
        try { ReleaseNative(); }
        finally { Session.Unregister(this); }
        GC.SuppressFinalize(this);
    }

    public void Dispose() => Recycle();

    protected void EnsureAlive()
    {
        if (_recycled)
            throw new XPScriptRuntimeException(91, GetType().Name.Replace("XPScript", "", StringComparison.Ordinal) + " has been recycled.");
        Session.EnsureAlive();
    }

    protected abstract void ReleaseNative();
}

internal sealed class XPScriptNotesSession : IDisposable
{
    private static readonly object SessionGate = new();
    private static XPScriptNotesSession? ActiveSession;

    static XPScriptNotesSession()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => RecycleActiveSessionAtProcessExit();
    }

    private readonly object _childrenGate = new();
    private readonly List<XPScriptNotesObject> _children = [];
    private bool _recycled;
    private bool _recycling;

    internal XPScriptNotesSession(string runtimeDirectory, string? notesIni, string? idPassword)
    {
        runtimeDirectory = runtimeDirectory.Trim();
        if (runtimeDirectory.Length == 0)
            throw new XPScriptRuntimeException(5, "NotesSession requires the Notes/Domino runtime directory.");

        var resolvedRuntimeDirectory = Path.GetFullPath(runtimeDirectory);
        if (!Directory.Exists(resolvedRuntimeDirectory))
            throw new XPScriptRuntimeException(5, "Notes Directory " + resolvedRuntimeDirectory + " does not exists.");

        lock (SessionGate)
        {
            if (ActiveSession is not null && !ActiveSession._recycled)
                throw new XPScriptRuntimeException(5, "Only one NotesSession may be active in a process at a time.");

            RuntimeDirectory = resolvedRuntimeDirectory;
            NotesIni = string.IsNullOrWhiteSpace(notesIni) ? "" : Path.GetFullPath(notesIni);
            Api = new XPScriptNotesNativeApi(RuntimeDirectory);
            try
            {
                var userId = ResolveUserIdFile();
                if (userId.Length > 0)
                    Environment.SetEnvironmentVariable("KeyFileName", userId);
                if (string.IsNullOrEmpty(idPassword))
                    Api.Initialize(NotesIni.Length == 0 ? null : NotesIni);
                else
                    Api.Initialize(NotesIni.Length == 0 ? null : NotesIni, idPassword);
                if (userId.Length > 0)
                    Api.SetEnvironmentVariable("KeyFileName", userId);
                Username = Api.GetUserName();
                CommonUsername = ExtractCommonUsername(Api.CanonicalizeName(Username));
                NotesVersion = ResolveNotesVersion(RuntimeDirectory, NotesIni);
                NotesBuildVersion = ResolveNotesBuildVersion(RuntimeDirectory);
                Platform = ResolvePlatform();
                ActiveSession = this;
            }
            catch
            {
                try { Api.ReleasePasswordHook(); }
                finally { Api.Dispose(); }
                throw;
            }
        }
    }

    internal XPScriptNotesNativeApi Api { get; }
    public string RuntimeDirectory { get; }
    public string NotesIni { get; }
    public string Username { get; }
    public string UserName => Username;
    public string EffectiveUserName => Username;
    public string CommonUsername { get; }
    public string CommonUserName => CommonUsername;
    public XPScriptNotesName UserNameObject => CreateName(Username);
    public string NotesVersion { get; }
    public long NotesBuildVersion { get; }
    public string Platform { get; }
    public bool ConvertMIME { get; set; } = true;
    public bool IsRecycled => _recycled;

    public bool PingServer(object? serverName)
    {
        EnsureAlive();
        return Api.PingServer(XPScriptRuntime.CStr(serverName));
    }

    private static void RecycleActiveSessionAtProcessExit()
    {
        XPScriptNotesSession? session;
        lock (SessionGate) session = ActiveSession;
        if (session is null || session._recycled) return;

        try
        {
            var unrecycled = session.GetUnrecycledObjectDescriptions();
            if (unrecycled.Count > 0)
                Console.Error.WriteLine("Warning: unrecycled Notes objects at process exit: " + string.Join(", ", unrecycled) + ". Recycling them automatically.");
            else
                Console.Error.WriteLine("Warning: NotesSession was not recycled before process exit. Recycling it automatically.");
        }
        catch { }

        try { session.Recycle(); }
        catch (Exception ex)
        {
            try { Console.Error.WriteLine("Warning: failed to recycle NotesSession during process exit: " + ex.Message); }
            catch { }
        }
    }

    private List<string> GetUnrecycledObjectDescriptions()
    {
        lock (_childrenGate)
        {
            return _children
                .Where(value => !value.IsRecycled)
                .GroupBy(value => value.GetType().Name.Replace("XPScript", "", StringComparison.Ordinal))
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => group.Key + " x" + group.Count().ToString(System.Globalization.CultureInfo.InvariantCulture))
                .ToList();
        }
    }

    private string ResolveUserIdFile()
    {
        var candidates = new[]
        {
            Path.Combine(DataDir, "user.id"),
            Path.Combine(RuntimeDirectory, "Data", "user.id"),
            Path.Combine(RuntimeDirectory, "user.id")
        };
        return candidates.FirstOrDefault(File.Exists) ?? "";
    }

    private static string ExtractCommonUsername(string canonical)
    {
        foreach (var part in canonical.Split('/'))
        {
            var text = part.Trim();
            if (text.StartsWith("CN=", StringComparison.OrdinalIgnoreCase)) return text[3..];
        }
        return canonical;
    }

    private static string ResolvePlatform()
    {
        if (OperatingSystem.IsWindows())
            return Environment.Is64BitProcess ? "Windows/64" : "Windows/32";
        if (OperatingSystem.IsLinux())
            return Environment.Is64BitProcess ? "Linux/64" : "UNIX";
        if (OperatingSystem.IsMacOS())
            return Environment.Is64BitProcess ? "Macintosh/64" : "Macintosh";
        return "UNIX";
    }

    private static string ResolveNotesVersion(string runtimeDirectory, string notesIni)
    {
        var iniPath = notesIni.Length > 0 ? notesIni : Path.Combine(runtimeDirectory, "notes.ini");
        try
        {
            if (File.Exists(iniPath))
            {
                foreach (var line in File.ReadLines(iniPath))
                {
                    const string key = "FaultRecovery_Build=";
                    if (!line.StartsWith(key, StringComparison.OrdinalIgnoreCase)) continue;
                    var value = line[key.Length..].Trim();
                    if (value.StartsWith("Release ", StringComparison.OrdinalIgnoreCase)) value = value[8..].Trim();
                    if (value.Length > 0) return value;
                }
            }
        }
        catch { }

        var path = RuntimeLibraryPath(runtimeDirectory);
        try
        {
            var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
            var value = info.ProductVersion;
            if (string.IsNullOrWhiteSpace(value)) value = info.FileVersion;
            return value?.Trim() ?? "";
        }
        catch { return ""; }
    }

    private static long ResolveNotesBuildVersion(string runtimeDirectory)
    {
        var path = RuntimeLibraryPath(runtimeDirectory);
        try
        {
            var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
            return info.FileBuildPart;
        }
        catch { return 0; }
    }

    private static string RuntimeLibraryPath(string runtimeDirectory)
    {
        var candidates = OperatingSystem.IsWindows()
            ? new[] { "nnotes.dll" }
            : OperatingSystem.IsMacOS()
                ? new[] { "libnotes.dylib", "libnotes64.dylib" }
                : new[] { "libnotes.so", "libnotes64.so" };
        foreach (var candidate in candidates)
        {
            var path = Path.Combine(runtimeDirectory, candidate);
            if (File.Exists(path)) return path;
        }
        return Path.Combine(runtimeDirectory, candidates[0]);
    }

    internal void Register(XPScriptNotesObject value)
    {
        EnsureAlive();
        lock (_childrenGate) _children.Add(value);
    }

    internal void Unregister(XPScriptNotesObject value)
    {
        lock (_childrenGate) _children.Remove(value);
    }

    internal void EnsureAlive()
    {
        if (_recycled || (_recycling && !ReferenceEquals(ActiveSession, this)))
            throw new XPScriptRuntimeException(91, "NotesSession has been recycled.");
    }

    public XPScriptNotesDatabase OpenDatabase(object? serverValue, object? fileValue)
    {
        EnsureAlive();
        var server = XPScriptRuntime.CStr(serverValue).Trim();
        var file = XPScriptRuntime.CStr(fileValue).Trim();
        if (file.Length == 0)
            return new XPScriptNotesDatabase(this, 0, server, file);

        try
        {
            var apiFile = server.Length == 0 && !Path.IsPathRooted(file) && DataDir.Length > 0
                ? Path.Combine(DataDir, file)
                : file;
            return new XPScriptNotesDatabase(this, Api.OpenDatabase(server, apiFile), server, file);
        }
        catch (XPScriptRuntimeException ex)
        {
            var result = new XPScriptNotesDatabase(this, 0, server, file);
            result.SetOpenError(ex.Message);
            return result;
        }
    }

    public XPScriptNotesDatabase OpenByReplicaID(object? serverValue, object? replicaIdValue)
    {
        EnsureAlive();
        var server = XPScriptRuntime.CStr(serverValue).Trim();
        var replicaId = XPScriptRuntime.CStr(replicaIdValue).Trim();
        var file = "";
        try
        {
            file = Api.LocateDatabaseByReplicaId(server, replicaId);
            if (file.Length == 0)
                return new XPScriptNotesDatabase(this, 0, server, file);
            return new XPScriptNotesDatabase(this, Api.OpenDatabase(server, file), server, file);
        }
        catch (XPScriptRuntimeException ex)
        {
            XPScriptRuntimeDebugTrace.WriteLine("DEBUG OpenByReplicaID failed server=" + server + " replicaId=" + replicaId + " file=" + file);
            var result = new XPScriptNotesDatabase(this, 0, server, file);
            result.SetOpenError(ex.Message);
            return result;
        }
    }

    public XPScriptNotesName CreateName(object? nameValue)
    {
        EnsureAlive();
        return new XPScriptNotesName(this, XPScriptRuntime.CStr(nameValue));
    }

    public XPScriptNotesDateTime CreateDateTime(object? value)
    {
        EnsureAlive();
        return new XPScriptNotesDateTime(this, XPScriptRuntime.CStr(value));
    }

    public XPScriptNotesDateTime CreateDateTimeNow()
    {
        EnsureAlive();
        return XPScriptNotesDateTime.CreateNow(this);
    }

    public void Recycle()
    {
        lock (SessionGate)
        {
            if (_recycled || _recycling) return;
            _recycling = true;
            try
            {
                while (true)
                {
                    XPScriptNotesObject? child;
                    lock (_childrenGate)
                        child = _children.Count == 0 ? null : _children[^1];
                    if (child is null) break;
                    try { child.Recycle(); }
                    catch { Unregister(child); }
                }

                try { Api.ReleasePasswordHook(); }
                finally { Api.Terminate(); }
                _recycled = true;
            }
            finally
            {
                Api.Dispose();
                _recycling = false;
                if (ReferenceEquals(ActiveSession, this)) ActiveSession = null;
            }
            GC.SuppressFinalize(this);
        }
    }

    public void Dispose() => Recycle();
}
""";
}
