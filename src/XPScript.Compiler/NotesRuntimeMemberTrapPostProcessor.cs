namespace XPScript.Compiler;

internal static class NotesRuntimeMemberTrapPostProcessor
{
    public static string ApplyBuiltSurface(string source)
    {
        ArgumentNullException.ThrowIfNull(source);

        // LotusScript exposes NotesDocument.UniversalID with this exact spelling.
        // Preserve that CLR spelling while keeping XPScript member lookup case-insensitive.
        source = source.Replace("public string UniversalId", "public string UniversalID", StringComparison.Ordinal);
        source = source.Replace(".UniversalId", ".UniversalID", StringComparison.Ordinal);

        source = ReplaceRequired(
            source,
            "    public static XPScriptNotesSession CreateSession(object? runtimeDirectory)\n    {\n        var firstArgument = XPScriptRuntime.CStr(runtimeDirectory).Trim();\n        return IsNotesIniArgument(firstArgument)\n            ? CreateSessionFromIni(firstArgument, null)\n            : new XPScriptNotesSession(firstArgument, null, null);\n    }",
            """
    public static object CreateSession()
    {
        var runtimeDirectory = TryResolveDefaultRuntimeDirectory();
        return runtimeDirectory is null
            ? NothingValue
            : new XPScriptNotesSession(runtimeDirectory, null, null);
    }

    private static string? TryResolveDefaultRuntimeDirectory()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var notesPath = TryResolveWindowsRuntimeDirectory(@"Software\HCL\Notes\Installer");
                if (notesPath is not null) return notesPath;
                var dominoPath = TryResolveWindowsRuntimeDirectory(@"Software\HCL\Domino\Installer");
                if (dominoPath is not null) return dominoPath;
                return TryResolveWindowsStandardRuntimeDirectory();
            }

            if (OperatingSystem.IsMacOS())
            {
                const string path = "/Applications/HCL Notes.app/Contents/MacOS";
                if (!Directory.Exists(path)) return null;
                if (!File.Exists(Path.Combine(path, "libnotes.dylib")) &&
                    !File.Exists(Path.Combine(path, "libnotes64.dylib"))) return null;
                return path;
            }

            return null;
        }
        catch
        {
            return null;
        }
    }

    private static string? TryResolveWindowsRuntimeDirectory(string registryPath)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(registryPath);
            var raw = key?.GetValue("PROGDIR") as string;
            if (string.IsNullOrWhiteSpace(raw)) return null;

            var expanded = Environment.ExpandEnvironmentVariables(raw.Trim().Trim('\"'));
            var path = Path.GetFullPath(expanded);
            if (!Directory.Exists(path)) return null;
            if (!File.Exists(Path.Combine(path, "nnotes.dll")) || !HasNotesIni(path)) return null;
            return path;
        }
        catch
        {
            return null;
        }
    }

    private static bool HasNotesIni(string programDirectory)
    {
        return File.Exists(Path.Combine(programDirectory, "notes.ini")) ||
               File.Exists(Path.Combine(programDirectory, "Data", "notes.ini"));
    }

    private static string? TryResolveWindowsStandardRuntimeDirectory()
    {
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
        };
        foreach (var root in roots.Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var relative in new[] { Path.Combine("HCL", "Notes"), Path.Combine("HCL", "Domino") })
            {
                var path = Path.Combine(root, relative);
                if (Directory.Exists(path) &&
                    File.Exists(Path.Combine(path, "nnotes.dll")) &&
                    HasNotesIni(path)) return path;
            }
        }
        return null;
    }

    public static XPScriptNotesSession CreateSession(object? runtimeDirectory) =>
        new(XPScriptRuntime.CStr(runtimeDirectory), null, null);
""",
            "parameterless-session-autodetect");

        source = ReplaceRequired(
            source,
            "internal abstract class XPScriptNotesObject : IDisposable",
            "internal abstract class XPScriptNotesObject : System.Dynamic.DynamicObject, IDisposable",
            "notes-object-dynamic-base");

        source = ReplaceRequired(
            source,
            "    protected abstract void ReleaseNative();",
            """
    public override bool TryGetMember(System.Dynamic.GetMemberBinder binder, out object? result)
    {
        if (HasExactPublicProperty(binder.Name, requireSetter: false))
        {
            result = null;
            return false;
        }

        var property = FindPublicPropertyIgnoreCase(binder.Name, requireSetter: false);
        if (property is not null)
        {
            result = property.GetValue(this);
            return true;
        }

        result = null;
        throw UnknownMember(binder.Name);
    }

    public override bool TrySetMember(System.Dynamic.SetMemberBinder binder, object? value)
    {
        var property = FindPublicPropertyIgnoreCase(binder.Name, requireSetter: true);
        if (property is not null)
        {
            var converted = property.PropertyType == typeof(int)
                ? checked((int)XPScriptRuntime.CLng(value))
                : value;
            try { property.SetValue(this, converted); }
            catch (System.Reflection.TargetInvocationException exception) when (exception.InnerException is not null)
            {
                throw exception.InnerException;
            }
            return true;
        }

        throw UnknownMember(binder.Name);
    }

    public override bool TryInvokeMember(System.Dynamic.InvokeMemberBinder binder, object?[]? args, out object? result)
    {
        if (HasExactPublicMethod(binder.Name))
        {
            result = null;
            return false;
        }

        var values = args ?? Array.Empty<object?>();
        if (values.Length == 0)
        {
            var property = FindPublicPropertyIgnoreCase(binder.Name, requireSetter: false);
            if (property is not null)
            {
                result = property.GetValue(this);
                return true;
            }
        }

        if (HasPublicMethodIgnoreCase(binder.Name))
        {
            try
            {
                result = GetType().InvokeMember(
                    binder.Name,
                    System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.IgnoreCase |
                    System.Reflection.BindingFlags.InvokeMethod,
                    null,
                    this,
                    values);
                return true;
            }
            catch (System.Reflection.TargetInvocationException exception) when (exception.InnerException is not null)
            {
                throw exception.InnerException;
            }
        }

        result = null;
        throw UnknownMember(binder.Name);
    }

    private bool HasExactPublicProperty(string name, bool requireSetter)
    {
        var property = GetType().GetProperty(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
        return property is not null && (!requireSetter || property.SetMethod is not null);
    }

    private System.Reflection.PropertyInfo? FindPublicPropertyIgnoreCase(string name, bool requireSetter) =>
        GetType().GetProperties(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public)
            .FirstOrDefault(property =>
                string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase) &&
                (!requireSetter || property.SetMethod is not null));

    private bool HasExactPublicMethod(string name) =>
        GetType().GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public)
            .Any(method => string.Equals(method.Name, name, StringComparison.Ordinal));

    private bool HasPublicMethodIgnoreCase(string name) =>
        GetType().GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public)
            .Any(method => string.Equals(method.Name, name, StringComparison.OrdinalIgnoreCase));

    private XPScriptRuntimeException UnknownMember(string name) =>
        new(438, "Unknown property or method '" + name + "' of " +
            GetType().Name.Replace("XPScript", "", StringComparison.Ordinal) + ".");

    protected abstract void ReleaseNative();
""",
            "notes-object-member-trap");

        source = ReplaceRequired(
            source,
            "internal sealed class XPScriptNotesSession : IDisposable",
            "internal sealed class XPScriptNotesSession : System.Dynamic.DynamicObject, IDisposable",
            "notes-session-dynamic-base");

        source = ReplaceRequired(
            source,
            "    private static void RecycleActiveSessionAtProcessExit()",
            """
    public override bool TryGetMember(System.Dynamic.GetMemberBinder binder, out object? result)
    {
        if (HasExactPublicProperty(binder.Name, requireSetter: false))
        {
            result = null;
            return false;
        }

        var property = FindPublicPropertyIgnoreCase(binder.Name, requireSetter: false);
        if (property is not null)
        {
            result = property.GetValue(this);
            return true;
        }

        result = null;
        throw UnknownMember(binder.Name);
    }

    public override bool TrySetMember(System.Dynamic.SetMemberBinder binder, object? value)
    {
        if (HasExactPublicProperty(binder.Name, requireSetter: true)) return false;

        var property = FindPublicPropertyIgnoreCase(binder.Name, requireSetter: true);
        if (property is not null)
        {
            property.SetValue(this, value);
            return true;
        }

        throw UnknownMember(binder.Name);
    }

    public override bool TryInvokeMember(System.Dynamic.InvokeMemberBinder binder, object?[]? args, out object? result)
    {
        if (HasExactPublicMethod(binder.Name))
        {
            result = null;
            return false;
        }

        var values = args ?? Array.Empty<object?>();
        if (values.Length == 0)
        {
            var property = FindPublicPropertyIgnoreCase(binder.Name, requireSetter: false);
            if (property is not null)
            {
                result = property.GetValue(this);
                return true;
            }
        }

        if (HasPublicMethodIgnoreCase(binder.Name))
        {
            try
            {
                result = GetType().InvokeMember(
                    binder.Name,
                    System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.IgnoreCase |
                    System.Reflection.BindingFlags.InvokeMethod,
                    null,
                    this,
                    values);
                return true;
            }
            catch (System.Reflection.TargetInvocationException exception) when (exception.InnerException is not null)
            {
                throw exception.InnerException;
            }
        }

        result = null;
        throw UnknownMember(binder.Name);
    }

    private bool HasExactPublicProperty(string name, bool requireSetter)
    {
        var property = GetType().GetProperty(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
        return property is not null && (!requireSetter || property.SetMethod is not null);
    }

    private System.Reflection.PropertyInfo? FindPublicPropertyIgnoreCase(string name, bool requireSetter) =>
        GetType().GetProperties(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public)
            .FirstOrDefault(property =>
                string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase) &&
                (!requireSetter || property.SetMethod is not null));

    private bool HasExactPublicMethod(string name) =>
        GetType().GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public)
            .Any(method => string.Equals(method.Name, name, StringComparison.Ordinal));

    private bool HasPublicMethodIgnoreCase(string name) =>
        GetType().GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public)
            .Any(method => string.Equals(method.Name, name, StringComparison.OrdinalIgnoreCase));

    private XPScriptRuntimeException UnknownMember(string name) =>
        new(438, "Unknown property or method '" + name + "' of NotesSession.");

    private static void RecycleActiveSessionAtProcessExit()
""",
            "notes-session-member-trap");

        return source;
    }

    private static string ReplaceRequired(string source, string oldValue, string newValue, string stage)
    {
        if (!source.Contains(oldValue, StringComparison.Ordinal))
            throw new CompilerException("Unable to apply Notes runtime member trap (" + stage + ").");
        return source.Replace(oldValue, newValue, StringComparison.Ordinal);
    }
}
