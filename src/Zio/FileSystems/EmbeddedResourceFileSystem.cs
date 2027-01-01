// Copyright (c) Alexandre Mutel. All rights reserved.
// This file is licensed under the BSD-Clause 2 license.
// See the license.txt file in the project root for more information.

using System.IO;
using System.Reflection;

namespace Zio.FileSystems;

/// <summary>
/// Provides a read-only <see cref="IFileSystem"/> over the manifest resources
/// embedded in an <see cref="Assembly"/>.
/// </summary>
/// <remarks>
/// Resource names containing a directory separator (for example a
/// <c>LogicalName</c> of <c>/templates/index.html</c>) are used as paths as-is.
/// Dotted resource names (for example <c>MyApp.Assets.Templates.index.html</c>)
/// are mapped by treating every dot except the one before the file extension
/// as a directory separator, giving <c>/MyApp/Assets/Templates/index.html</c>.
/// Pass <c>rootNamespace</c> to strip a common prefix from dotted names.
/// Directories are implicit and take precedence over files. When multiple
/// resources map to one file, the first resource name in ordinal order wins.
/// The filesystem is read-only; mutating operations throw
/// <see cref="IOException"/>.
/// </remarks>
public class EmbeddedResourceFileSystem : FileSystem
{
    private const string FileSystemIsReadOnly = "This filesystem is read-only";

    private readonly Assembly _assembly;
    private readonly string? _rootNamespace;
    private readonly StringComparison _comparison;
    private readonly Dictionary<UPath, string> _files;
    private readonly HashSet<UPath> _directories;
    private readonly DateTime _creationTime;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmbeddedResourceFileSystem"/> class.
    /// </summary>
    /// <param name="assembly">The assembly whose manifest resources are exposed.</param>
    /// <param name="rootNamespace">
    /// Optional prefix stripped from dotted resource names before mapping them
    /// to paths, for example the assembly root namespace.
    /// </param>
    /// <param name="isCaseSensitive">Whether lookup and enumeration distinguish case. Defaults to false.</param>
    /// <exception cref="ArgumentNullException"><paramref name="assembly"/> is null.</exception>
    public EmbeddedResourceFileSystem(Assembly assembly, string? rootNamespace = null, bool isCaseSensitive = false)
    {
        _assembly = assembly ?? throw new ArgumentNullException(nameof(assembly));
        _rootNamespace = rootNamespace;
        _comparison = isCaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        _creationTime = DateTime.Now;

        var comparer = isCaseSensitive ? UPathComparer.Ordinal : UPathComparer.OrdinalIgnoreCase;
        _files = new Dictionary<UPath, string>(comparer);
        _directories = new HashSet<UPath>(comparer) { UPath.Root };

        var names = assembly.GetManifestResourceNames();
        Array.Sort(names, StringComparer.Ordinal);
        foreach (var resourceName in names)
        {
            var path = ConvertResourceNameToPath(resourceName, _rootNamespace);
            if (path.IsNull || _directories.Contains(path) || _files.ContainsKey(path))
            {
                continue;
            }

            _files.Add(path, resourceName);
            // Keep every child reachable even if a resource also names its parent.
            for (var dir = path.GetDirectory(); _directories.Add(dir); dir = dir.GetDirectory())
            {
                _files.Remove(dir);
            }
        }
    }

    /// <summary>
    /// Gets the assembly whose manifest resources are exposed.
    /// </summary>
    public Assembly Assembly => _assembly;

    internal static UPath ConvertResourceNameToPath(string resourceName, string? rootNamespace)
    {
        if (string.IsNullOrEmpty(resourceName))
        {
            return UPath.Null;
        }

        // LogicalName-style names already look like paths.
        if (resourceName.IndexOf('/') >= 0 || resourceName.IndexOf('\\') >= 0)
        {
            return new UPath(resourceName.Replace('\\', '/')).ToAbsolute();
        }

        var name = resourceName;
        if (!string.IsNullOrEmpty(rootNamespace) &&
            name.StartsWith(rootNamespace + ".", StringComparison.Ordinal))
        {
            name = name.Substring(rootNamespace!.Length + 1);
        }

        // Dotted name: dots are directory separators, except the dot before
        // the extension of the last segment.
        var lastDot = name.LastIndexOf('.');
        if (lastDot <= 0)
        {
            return new UPath("/" + name);
        }

        var directoryPart = name.Substring(0, lastDot);
        var extension = name.Substring(lastDot);
        var segments = directoryPart.Split('.');
        if (segments.Length == 1)
        {
            return new UPath("/" + name);
        }

        var fileName = segments[segments.Length - 1] + extension;
        var directory = string.Join("/", segments, 0, segments.Length - 1);
        return new UPath("/" + directory + "/" + fileName);
    }

    /// <inheritdoc />
    protected override UPath ConvertPathFromInternalImpl(string innerPath)
    {
        return ConvertResourceNameToPath(innerPath, _rootNamespace);
    }

    /// <inheritdoc />
    protected override string ConvertPathToInternalImpl(UPath path)
    {
        return _files.TryGetValue(path, out var resourceName) ? resourceName : path.FullName;
    }

    /// <inheritdoc />
    protected override bool DirectoryExistsImpl(UPath path)
    {
        return _directories.Contains(path);
    }

    /// <inheritdoc />
    protected override bool FileExistsImpl(UPath path)
    {
        return _files.ContainsKey(path);
    }

    /// <inheritdoc />
    protected override long GetFileLengthImpl(UPath path)
    {
        using var stream = OpenFileImpl(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return stream.Length;
    }

    /// <inheritdoc />
    protected override Stream OpenFileImpl(UPath path, FileMode mode, FileAccess access, FileShare share)
    {
        if (mode != FileMode.Open || (access & FileAccess.Write) != 0)
        {
            throw new IOException(FileSystemIsReadOnly);
        }

        if (_directories.Contains(path))
        {
            throw new UnauthorizedAccessException(path.FullName + " is a directory.");
        }

        if (!_files.TryGetValue(path, out var resourceName))
        {
            if (!_directories.Contains(path.GetDirectory()))
            {
                throw FileSystemExceptionHelper.NewDirectoryNotFoundException(path.GetDirectory());
            }

            throw FileSystemExceptionHelper.NewFileNotFoundException(path);
        }

        var stream = _assembly.GetManifestResourceStream(resourceName);
        if (stream == null)
        {
            throw FileSystemExceptionHelper.NewFileNotFoundException(path);
        }

        // Ordinary manifest streams are already read-only and seekable.
        if (stream.CanSeek && !stream.CanWrite)
        {
            return stream;
        }

        // Custom assemblies may supply a writable or non-seekable stream.
        using (stream)
        using (var copy = new MemoryStream())
        {
            stream.CopyTo(copy);
            return new MemoryStream(copy.GetBuffer(), 0, (int)copy.Length, writable: false);
        }
    }

    /// <inheritdoc />
    protected override IEnumerable<UPath> EnumeratePathsImpl(UPath path, string searchPattern, SearchOption searchOption, SearchTarget searchTarget)
    {
        // SearchPattern is case-sensitive. Fold both sides only for nontrivial filters.
        var foldCase = _comparison == StringComparison.OrdinalIgnoreCase && searchPattern != "*";
        if (foldCase)
        {
            searchPattern = searchPattern.ToUpperInvariant();
        }
        var search = SearchPattern.Parse(ref path, ref searchPattern);

        if (!_directories.Contains(path))
        {
            throw FileSystemExceptionHelper.NewDirectoryNotFoundException(path);
        }

        bool Matches(UPath candidate)
        {
            if (!candidate.IsInDirectory(path, searchOption == SearchOption.AllDirectories, _comparison))
            {
                return false;
            }

            if (searchPattern == "*")
            {
                return true;
            }

            var name = candidate.GetName();
            return search.Match(foldCase ? name.ToUpperInvariant() : name);
        }

        var results = new List<UPath>();

        if (searchTarget != SearchTarget.File)
        {
            foreach (var dir in _directories)
            {
                if (!_directories.Comparer.Equals(dir, path) && Matches(dir))
                {
                    results.Add(dir);
                }
            }
        }

        if (searchTarget != SearchTarget.Directory)
        {
            foreach (var file in _files.Keys)
            {
                if (Matches(file))
                {
                    results.Add(file);
                }
            }
        }

        results.Sort(_comparison == StringComparison.Ordinal ? UPathComparer.Ordinal : UPathComparer.OrdinalIgnoreCase);
        return results;
    }

    /// <inheritdoc />
    protected override IEnumerable<FileSystemItem> EnumerateItemsImpl(UPath path, SearchOption searchOption, SearchPredicate? searchPredicate)
    {
        foreach (var entryPath in EnumeratePathsImpl(path, "*", searchOption, SearchTarget.Both))
        {
            var attributes = GetAttributesImpl(entryPath);
            var item = new FileSystemItem
            {
                FileSystem = this,
                AbsolutePath = entryPath,
                Path = entryPath,
                Attributes = attributes,
                Length = (attributes & FileAttributes.Directory) != 0 ? 0 : GetFileLengthImpl(entryPath),
                CreationTime = _creationTime,
                LastAccessTime = _creationTime,
                LastWriteTime = _creationTime,
            };
            if (searchPredicate == null || searchPredicate(ref item))
            {
                yield return item;
            }
        }
    }

    /// <inheritdoc />
    protected override FileAttributes GetAttributesImpl(UPath path)
    {
        if (_files.ContainsKey(path))
        {
            return FileAttributes.ReadOnly;
        }

        if (_directories.Contains(path))
        {
            return FileAttributes.Directory | FileAttributes.ReadOnly;
        }

        throw FileSystemExceptionHelper.NewFileNotFoundException(path);
    }

    /// <inheritdoc />
    protected override DateTime GetCreationTimeImpl(UPath path)
    {
        return FileExistsImpl(path) || DirectoryExistsImpl(path) ? _creationTime : DefaultFileTime;
    }

    /// <inheritdoc />
    protected override DateTime GetLastAccessTimeImpl(UPath path)
    {
        return GetCreationTimeImpl(path);
    }

    /// <inheritdoc />
    protected override DateTime GetLastWriteTimeImpl(UPath path)
    {
        return GetCreationTimeImpl(path);
    }

    /// <inheritdoc />
    protected override bool TryResolveLinkTargetImpl(UPath linkPath, out UPath resolvedPath)
    {
        resolvedPath = UPath.Empty;
        return false;
    }

    /// <inheritdoc />
    protected override bool CanWatchImpl(UPath path)
    {
        return false;
    }

    /// <inheritdoc />
    protected override IFileSystemWatcher WatchImpl(UPath path)
    {
        throw new NotSupportedException("Watching is not supported by EmbeddedResourceFileSystem");
    }

    // Read-only mutations

    /// <inheritdoc />
    protected override void CreateDirectoryImpl(UPath path) => throw new IOException(FileSystemIsReadOnly);

    /// <inheritdoc />
    protected override void MoveDirectoryImpl(UPath srcPath, UPath destPath) => throw new IOException(FileSystemIsReadOnly);

    /// <inheritdoc />
    protected override void DeleteDirectoryImpl(UPath path, bool isRecursive) => throw new IOException(FileSystemIsReadOnly);

    /// <inheritdoc />
    protected override void CopyFileImpl(UPath srcPath, UPath destPath, bool overwrite) => throw new IOException(FileSystemIsReadOnly);

    /// <inheritdoc />
    protected override void ReplaceFileImpl(UPath srcPath, UPath destPath, UPath destBackupPath, bool ignoreMetadataErrors) => throw new IOException(FileSystemIsReadOnly);

    /// <inheritdoc />
    protected override void MoveFileImpl(UPath srcPath, UPath destPath) => throw new IOException(FileSystemIsReadOnly);

    /// <inheritdoc />
    protected override void DeleteFileImpl(UPath path) => throw new IOException(FileSystemIsReadOnly);

    /// <inheritdoc />
    protected override void SetAttributesImpl(UPath path, FileAttributes attributes) => throw new IOException(FileSystemIsReadOnly);

    /// <inheritdoc />
    protected override void SetCreationTimeImpl(UPath path, DateTime time) => throw new IOException(FileSystemIsReadOnly);

    /// <inheritdoc />
    protected override void SetLastAccessTimeImpl(UPath path, DateTime time) => throw new IOException(FileSystemIsReadOnly);

    /// <inheritdoc />
    protected override void SetLastWriteTimeImpl(UPath path, DateTime time) => throw new IOException(FileSystemIsReadOnly);

    /// <inheritdoc />
    protected override void CreateSymbolicLinkImpl(UPath path, UPath pathToTarget) => throw new IOException(FileSystemIsReadOnly);
}
