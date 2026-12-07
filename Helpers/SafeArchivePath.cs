// OptiScaler Client - A frontend for managing OptiScaler installations
// Copyright (C) 2026 Agustín Montaña (Agustinm28)
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.

using System;
using System.IO;

namespace OptiscalerClient.Helpers;

/// <summary>
/// Single guard for every archive entry extracted into a cache/game directory (zip-slip
/// prevention). Kept BCL-only so it can be unit tested without Avalonia or the download stack.
/// </summary>
public static class SafeArchivePath
{
    public static string Resolve(string destinationDir, string entryPath)
    {
        var normalized = Normalize(entryPath);

        if (Path.IsPathRooted(normalized))
            throw new InvalidOperationException($"Archive entry '{entryPath}' is an absolute path.");

        // Keep the trailing separator on filesystem roots: trimming "C:\" to "C:" would make
        // Path.Combine produce "C:file.dll", a drive-relative path outside the intended root.
        var root = Path.GetFullPath(destinationDir);
        var fullDest = Path.GetFullPath(Path.Combine(root, normalized));

        // NTFS is case-insensitive; Linux filesystems are not. Using OrdinalIgnoreCase on Linux
        // would accept a sibling such as <cache>/OPTISCALER/evil.dll as being inside <cache>/OptiScaler/.
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        var rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar) ||
                                root.EndsWith(Path.AltDirectorySeparatorChar)
            ? root
            : root + Path.DirectorySeparatorChar;
        if (fullDest.Equals(root, comparison) ||
            !fullDest.StartsWith(rootWithSeparator, comparison))
            throw new InvalidOperationException(
                $"Archive entry '{entryPath}' would extract outside destination directory.");

        return fullDest;
    }

    /// <summary>
    /// Same guard as <see cref="Resolve"/> for archives whose files live under a common top-level
    /// folder: the prefix is stripped first, then the remaining entry is validated as a relative
    /// path inside <paramref name="destinationDir"/>. Custom-version imports previously did this
    /// with an unconditional OrdinalIgnoreCase containment check, which on Linux accepted a
    /// case-variant sibling directory ("../OPTISCALER/...") as being inside the cache folder.
    /// </summary>
    public static string ResolveWithCommonPrefix(
        string destinationDir, string entryPath, string commonPrefix)
    {
        var normalized = Normalize(entryPath);
        if (!string.IsNullOrEmpty(commonPrefix))
        {
            var prefix = Normalize(commonPrefix);
            if (normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                normalized = normalized[prefix.Length..];
        }

        if (string.IsNullOrEmpty(normalized))
            throw new InvalidOperationException("Archive entry has an empty path.");

        return Resolve(destinationDir, normalized);
    }

    private static string Normalize(string entryPath)
    {
        if (string.IsNullOrWhiteSpace(entryPath))
            throw new InvalidOperationException("Archive entry has an empty path.");

        // Archives built on Windows use '\' separators. Normalize them so a Windows-style
        // traversal entry can't become a literal (but still unwanted) '..\evil.dll' file on Linux.
        return OperatingSystem.IsWindows()
            ? entryPath.Replace('/', '\\')
            : entryPath.Replace('\\', '/');
    }
}
