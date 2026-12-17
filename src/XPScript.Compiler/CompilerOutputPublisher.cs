namespace XPScript.Compiler;

internal static class CompilerOutputPublisher
{
    private sealed record Dependency(string SourcePath, string FileName);

    public static void Publish(
        string generatedExecutable,
        string outputPath,
        string sourcePath,
        IReadOnlyList<NativeDependencyPackager.Dependency> nativeDependencies,
        IReadOnlyList<AstDependencyDirectiveCollector.NativeReference> managedNativeDependencies,
        bool makeExecutable)
    {
        var sourceFullPath = Path.GetFullPath(sourcePath);
        var outputFullPath = Path.GetFullPath(outputPath);
        if (PathsEqual(sourceFullPath, outputFullPath))
            throw new CompilerException("Compiler output path may not overwrite the XPScript source file.");
        RejectProtectedCompilerTarget(outputFullPath);

        var sourceDirectory = Path.GetFullPath(Path.GetDirectoryName(sourceFullPath) ?? Environment.CurrentDirectory);
        var dependencies = new List<Dependency>();

        foreach (var dependency in nativeDependencies)
        {
            dependencies.Add(new Dependency(
                CompilerPathSecurity.ResolveApplicationLocalNativeFile(sourceDirectory, dependency.DeclaredPath),
                dependency.LoadName));
        }

        foreach (var dependency in managedNativeDependencies)
        {
            var sourceFile = CompilerPathSecurity.ResolveProjectLocalFile(sourceDirectory, dependency.DeclaredPath, "ReferenceNative");
            dependencies.Add(new Dependency(sourceFile, Path.GetFileName(sourceFile)));
        }

        var sourceText = XPScriptSourceText.ReadFile(sourceFullPath);
        if (sourceText.Contains("NotesMIMEEntity", StringComparison.OrdinalIgnoreCase))
        {
            var mimeKit = Path.Combine(Path.GetDirectoryName(typeof(CompilerOutputPublisher).Assembly.Location) ?? "", "MimeKit.dll");
            if (File.Exists(mimeKit))
                dependencies.Add(new Dependency(mimeKit, "MimeKit.dll"));
        }

        PublishStaged(generatedExecutable, outputFullPath, dependencies, makeExecutable);
    }

    public static void PublishDirectory(
        string publishDirectory,
        string generatedExecutable,
        string outputPath,
        string sourcePath,
        IReadOnlyList<NativeDependencyPackager.Dependency> nativeDependencies,
        IReadOnlyList<AstDependencyDirectiveCollector.NativeReference> managedNativeDependencies,
        bool makeExecutable)
    {
        var sourceFullPath = Path.GetFullPath(sourcePath);
        var outputFullPath = Path.GetFullPath(outputPath);
        if (PathsEqual(sourceFullPath, outputFullPath))
            throw new CompilerException("Compiler output path may not overwrite the XPScript source file.");
        RejectProtectedCompilerTarget(outputFullPath);

        var publishFullPath = Path.GetFullPath(publishDirectory);
        var generatedExecutableFullPath = Path.GetFullPath(generatedExecutable);
        if (!Directory.Exists(publishFullPath) || !File.Exists(generatedExecutableFullPath))
            throw new CompilerException("Compiler publish output is incomplete.");
        if (!generatedExecutableFullPath.StartsWith(publishFullPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new CompilerException("Generated executable is outside the compiler publish directory.");

        var outputDirectory = Path.GetDirectoryName(outputFullPath) ?? Environment.CurrentDirectory;
        EnsureOutputDirectoryCanBeCreated(outputDirectory);
        try { Directory.CreateDirectory(outputDirectory); }
        catch (UnauthorizedAccessException exception) { throw WithPath(exception, outputDirectory); }
        catch (IOException exception) { throw WithPath(exception, outputDirectory); }
        RejectLinkedDestinationPath(outputDirectory);
        RejectLinkedTarget(outputFullPath);

        var stageDirectory = Path.Combine(outputDirectory, ".xpscript-publish-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stageDirectory);
        CompilerPathSecurity.HardenTemporaryDirectory(stageDirectory);

        try
        {
            var outputExecutableName = Path.GetFileName(outputFullPath);
            if (string.IsNullOrWhiteSpace(outputExecutableName))
                throw new CompilerException("Compiler output path must end with a file name.");

            var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
            var seenNames = new HashSet<string>(comparer);
            var operations = new List<(string Stage, string Target)>();
            (string Stage, string Target)? executableOperation = null;

            foreach (var publishedFile in Directory.EnumerateFiles(publishFullPath, "*", SearchOption.TopDirectoryOnly))
            {
                if (IsUnneededNativeDebugSymbol(publishedFile)) continue;

                var isExecutable = PathsEqual(publishedFile, generatedExecutableFullPath);
                var fileName = isExecutable ? outputExecutableName : Path.GetFileName(publishedFile);
                if (string.IsNullOrWhiteSpace(fileName) || !seenNames.Add(fileName))
                    throw new CompilerException("Multiple compiler outputs would use the same file name: " + fileName);

                var target = isExecutable ? outputFullPath : Path.Combine(outputDirectory, fileName);
                RejectProtectedCompilerTarget(target);
                RejectLinkedTarget(target);

                var staged = Path.Combine(stageDirectory, fileName);
                File.Copy(publishedFile, staged, overwrite: false);
                CompilerPathSecurity.HardenTemporaryFile(staged);

                if (isExecutable && makeExecutable && !OperatingSystem.IsWindows())
                {
                    try
                    {
                        var mode = File.GetUnixFileMode(staged);
                        File.SetUnixFileMode(staged, mode | UnixFileMode.UserExecute);
                    }
                    catch (PlatformNotSupportedException) { }
                }

                if (isExecutable) executableOperation = (staged, target);
                else operations.Add((staged, target));
            }

            if (executableOperation is null)
                throw new CompilerException("Compiler publish output did not contain the generated executable.");

            var sourceDirectory = Path.GetFullPath(Path.GetDirectoryName(sourceFullPath) ?? Environment.CurrentDirectory);
            foreach (var dependency in nativeDependencies)
            {
                StageAdditionalDependency(
                    CompilerPathSecurity.ResolveApplicationLocalNativeFile(sourceDirectory, dependency.DeclaredPath),
                    dependency.LoadName,
                    outputDirectory,
                    stageDirectory,
                    seenNames,
                    operations);
            }
            foreach (var dependency in managedNativeDependencies)
            {
                var sourceFile = CompilerPathSecurity.ResolveProjectLocalFile(sourceDirectory, dependency.DeclaredPath, "ReferenceNative");
                StageAdditionalDependency(
                    sourceFile,
                    Path.GetFileName(sourceFile),
                    outputDirectory,
                    stageDirectory,
                    seenNames,
                    operations);
            }

            // The executable is committed last so an interrupted publication never exposes a new
            // apphost before its managed/runtime closure has been installed.
            operations.Add(executableOperation.Value);
            CommitBatch(stageDirectory, operations);
        }
        finally
        {
            try { DeleteStageDirectory(stageDirectory); } catch { }
        }
    }

    private static bool IsUnneededNativeDebugSymbol(string path)
    {
        var fileName = Path.GetFileName(path);
        return fileName.Equals("libSkiaSharp.pdb", StringComparison.OrdinalIgnoreCase) ||
               fileName.Equals("libHarfBuzzSharp.pdb", StringComparison.OrdinalIgnoreCase);
    }

    private static void StageAdditionalDependency(
        string sourcePath,
        string fileName,
        string outputDirectory,
        string stageDirectory,
        HashSet<string> seenNames,
        List<(string Stage, string Target)> operations)
    {
        fileName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(fileName))
            throw new CompilerException("Dependency output name must be a file name.");
        if (!seenNames.Add(fileName))
            throw new CompilerException("Multiple compiler outputs would use the same file name: " + fileName);

        var target = Path.Combine(outputDirectory, fileName);
        RejectProtectedCompilerTarget(target);
        RejectLinkedTarget(target);
        if (PathsEqual(sourcePath, target)) return;

        var staged = Path.Combine(stageDirectory, fileName);
        CompilerSecureFileCopy.CopyValidatedRegularFile(sourcePath, staged, "Native dependency");
        CompilerPathSecurity.HardenTemporaryFile(staged);
        operations.Add((staged, target));
    }

    private static void PublishStaged(
        string generatedExecutable,
        string outputPath,
        IReadOnlyList<Dependency> dependencies,
        bool makeExecutable)
    {
        var outputFullPath = Path.GetFullPath(outputPath);
        RejectProtectedCompilerTarget(outputFullPath);
        if (Directory.Exists(outputFullPath))
        {
            var exception = new IOException($"Compiler output path identifies a directory; a file path is required: '{outputFullPath}'");
            exception.Data["Path"] = outputFullPath;
            exception.Data["Operation"] = "validate-output-path";
            throw exception;
        }

        var outputDirectory = Path.GetDirectoryName(outputFullPath) ?? Environment.CurrentDirectory;
        EnsureOutputDirectoryCanBeCreated(outputDirectory);
        try { Directory.CreateDirectory(outputDirectory); }
        catch (UnauthorizedAccessException exception) { throw WithPath(exception, outputDirectory); }
        catch (IOException exception) { throw WithPath(exception, outputDirectory); }
        RejectLinkedDestinationPath(outputDirectory);
        RejectLinkedTarget(outputFullPath);

        var stageDirectory = Path.Combine(outputDirectory, ".xpscript-publish-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stageDirectory);
        CompilerPathSecurity.HardenTemporaryDirectory(stageDirectory);

        try
        {
            var executableName = Path.GetFileName(outputFullPath);
            if (string.IsNullOrWhiteSpace(executableName))
                throw new CompilerException("Compiler output path must end with a file name.");

            var stagedExecutable = Path.Combine(stageDirectory, executableName);
            File.Copy(generatedExecutable, stagedExecutable, overwrite: false);
            CompilerPathSecurity.HardenTemporaryFile(stagedExecutable);

            if (makeExecutable && !OperatingSystem.IsWindows())
            {
                try
                {
                    var mode = File.GetUnixFileMode(stagedExecutable);
                    File.SetUnixFileMode(stagedExecutable, mode | UnixFileMode.UserExecute);
                }
                catch (PlatformNotSupportedException) { }
            }

            var seenNames = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal)
            {
                executableName
            };
            var operations = new List<(string Stage, string Target)>();

            foreach (var dependency in dependencies)
            {
                var fileName = Path.GetFileName(dependency.FileName);
                if (string.IsNullOrWhiteSpace(fileName) || fileName != dependency.FileName)
                    throw new CompilerException("Dependency output name must be a file name only: " + dependency.FileName);
                if (!seenNames.Add(fileName))
                    throw new CompilerException("Multiple compiler outputs would use the same file name: " + fileName);

                var target = Path.Combine(outputDirectory, fileName);
                RejectProtectedCompilerTarget(target);
                RejectLinkedTarget(target);

                // A project may keep a native dependency beside both the .xps source and the
                // requested executable. If source and target are already the same regular file,
                // leave it in place instead of moving/backing-up its own source.
                if (PathsEqual(dependency.SourcePath, target))
                    continue;

                var staged = Path.Combine(stageDirectory, fileName);
                CompilerSecureFileCopy.CopyValidatedRegularFile(
                    dependency.SourcePath,
                    staged,
                    "Native dependency");
                CompilerPathSecurity.HardenTemporaryFile(staged);
                operations.Add((staged, target));
            }

            // Dependencies are committed first. The executable is committed last.
            operations.Add((stagedExecutable, outputFullPath));
            CommitBatch(stageDirectory, operations);
        }
        finally
        {
            try { DeleteStageDirectory(stageDirectory); } catch { }
        }
    }

    private static void CommitBatch(string stageDirectory, IReadOnlyList<(string Stage, string Target)> operations)
    {
        var backupDirectory = Path.Combine(stageDirectory, "backup");
        Directory.CreateDirectory(backupDirectory);
        CompilerPathSecurity.HardenTemporaryDirectory(backupDirectory);

        var backups = new List<(string Backup, string Target)>();
        var installed = new List<string>();

        try
        {
            for (var i = 0; i < operations.Count; i++)
            {
                var operation = operations[i];
                RejectProtectedCompilerTarget(operation.Target);
                RejectLinkedTarget(operation.Target);

                if (Directory.Exists(operation.Target))
                    throw new CompilerException("Compiler output target identifies an existing directory: " + operation.Target);

                if (File.Exists(operation.Target))
                {
                    var backup = Path.Combine(backupDirectory, i.ToString("D4") + "-" + Path.GetFileName(operation.Target));
                    File.Move(operation.Target, backup);
                    backups.Add((backup, operation.Target));
                }

                File.Move(operation.Stage, operation.Target);
                installed.Add(operation.Target);
            }
        }
        catch
        {
            for (var i = installed.Count - 1; i >= 0; i--)
            {
                try { if (File.Exists(installed[i])) File.Delete(installed[i]); } catch { }
            }

            for (var i = backups.Count - 1; i >= 0; i--)
            {
                try
                {
                    if (File.Exists(backups[i].Backup))
                        File.Move(backups[i].Backup, backups[i].Target);
                }
                catch { }
            }
            throw;
        }
    }

    private static void RejectProtectedCompilerTarget(string target)
    {
        var fullTarget = Path.GetFullPath(target);
        var protectedPaths = new List<string>();

        if (!string.IsNullOrWhiteSpace(Environment.ProcessPath))
            protectedPaths.Add(Path.GetFullPath(Environment.ProcessPath));

        var compilerAssembly = typeof(CompilerOutputPublisher).Assembly.Location;
        if (!string.IsNullOrWhiteSpace(compilerAssembly))
            protectedPaths.Add(Path.GetFullPath(compilerAssembly));

        if (protectedPaths.Any(path => PathsEqual(path, fullTarget)))
            throw new CompilerException("Compiler output may not replace a running XPScript compiler/runtime binary.");
    }

    private static void RejectLinkedDestinationPath(string directory)
    {
        var full = Path.GetFullPath(directory);
        var root = Path.GetPathRoot(full);
        if (string.IsNullOrWhiteSpace(root))
            throw new CompilerException("Unable to determine the output path root.");

        var relative = Path.GetRelativePath(root, full);
        var current = root;
        foreach (var segment in relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            if (IsLinkOrReparsePoint(current))
                throw new CompilerException("Compiler output directory path may not traverse a symbolic link or reparse point: " + directory);
        }
    }

    private static void RejectLinkedTarget(string target)
    {
        if (IsLinkOrReparsePoint(target))
            throw new CompilerException("Compiler output may not replace a symbolic link or reparse-point target: " + target);
    }

    private static bool IsLinkOrReparsePoint(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (file.LinkTarget is not null) return true;
            if (file.Exists && (file.Attributes & FileAttributes.ReparsePoint) != 0) return true;

            var directory = new DirectoryInfo(path);
            if (directory.LinkTarget is not null) return true;
            return directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new CompilerException("Unable to safely inspect compiler output path metadata: " + path);
        }
    }

    private static bool PathsEqual(string left, string right) =>
        Path.GetFullPath(left).Equals(
            Path.GetFullPath(right),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static void EnsureOutputDirectoryCanBeCreated(string directory)
    {
        for (var current = directory; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
        {
            if (File.Exists(current))
            {
                var exception = new IOException($"Cannot create output file because a required directory path is a file: '{current}'");
                exception.Data["Path"] = current;
                exception.Data["Operation"] = "create-output-directory";
                throw exception;
            }
        }
    }

    private static IOException WithPath(IOException exception, string path)
    {
        exception.Data["Path"] = path;
        exception.Data["Operation"] = "create-output-directory";
        return exception;
    }

    private static UnauthorizedAccessException WithPath(UnauthorizedAccessException exception, string path)
    {
        exception.Data["Path"] = path;
        exception.Data["Operation"] = "create-output-directory";
        return exception;
    }

    private static void DeleteStageDirectory(string stageDirectory)
    {
        if (!Directory.Exists(stageDirectory)) return;
        var root = new DirectoryInfo(stageDirectory);
        if (root.LinkTarget is not null || (root.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new CompilerException("Refusing to recursively delete a linked compiler publication staging directory.");

        foreach (var entry in root.EnumerateFileSystemInfos())
        {
            if (entry.LinkTarget is not null || (entry.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                if (entry is DirectoryInfo linkedDirectory) linkedDirectory.Delete(false);
                else entry.Delete();
                continue;
            }

            if (entry is DirectoryInfo childDirectory)
                DeleteStageDirectory(childDirectory.FullName);
            else
                entry.Delete();
        }
        root.Delete(false);
    }
}
