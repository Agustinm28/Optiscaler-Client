// OptiScaler Client - A frontend for managing OptiScaler installations
// Copyright (C) 2026 Agustín Montaña (Agustinm28)
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.

using System;
using System.IO;
using System.Text;

namespace OptiscalerClient.Helpers;

/// <summary>
/// Guards paths that come from user-editable manifests or remote metadata. Every relative path
/// is resolved against an explicit root and rejected if it is rooted or escapes that root
/// (e.g. "..\..\evil.dll", "/etc/passwd", "C:\Windows\..." on Windows).
/// </summary>
public static class SafePath
{
    /// <summary>Resolves <paramref name="relativePath"/> under <paramref name="root"/> and throws
    /// <see cref="ArgumentException"/> if it would point at or outside the root.</summary>
    public static string ResolveUnderRoot(string root, string relativePath, string paramName = "relativePath")
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            throw new ArgumentException("A non-empty relative path is required.", paramName);
        if (Path.IsPathRooted(relativePath) || !string.IsNullOrEmpty(Path.GetPathRoot(relativePath)))
            throw new ArgumentException("A non-rooted relative path is required.", paramName);

        var rootFull = GetRootFull(root);
        var resolved = Path.GetFullPath(Path.Combine(rootFull, relativePath));

        var comparison = GetComparison();

        if (!resolved.Equals(rootFull, comparison) &&
            !resolved.StartsWith(GetContainmentPrefix(rootFull), comparison))
        {
            throw new ArgumentException("The path escapes the root directory.", paramName);
        }

        return resolved;
    }

    /// <summary>Non-throwing variant for callers that only need to skip bad entries.</summary>
    public static bool TryResolveUnderRoot(string root, string relativePath, out string? resolved)
    {
        try
        {
            resolved = ResolveUnderRoot(root, relativePath);
            return true;
        }
        catch (ArgumentException)
        {
            resolved = null;
            return false;
        }
    }

    /// <summary>Returns true when <paramref name="fullPath"/> is <paramref name="root"/> itself or
    /// is contained by it, using the platform's path comparison rules.</summary>
    public static bool IsUnderRoot(string root, string fullPath)
    {
        var rootFull = GetRootFull(root);
        var pathFull = Path.GetFullPath(fullPath);
        var comparison = GetComparison();

        return pathFull.Equals(rootFull, comparison) ||
               pathFull.StartsWith(GetContainmentPrefix(rootFull), comparison);
    }

    /// <summary>
    /// Pure (filesystem-free) check used for paths read from installation manifests: rooted paths,
    /// <c>..</c> segments and platform-specific traversal are all rejected even when the manifest
    /// was produced on a different OS (Windows-style <c>..\</c> on Linux is rejected too).
    /// </summary>
    public static bool IsSafeRelativePath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            return false;
        if (relativePath.Contains("../", StringComparison.Ordinal) ||
            relativePath.Contains("..\\", StringComparison.Ordinal))
            return false;

        return TryResolveUnderRoot(
            Path.Combine(Path.GetTempPath(), "optic-relative-path-probe"), relativePath, out _);
    }

    /// <summary>
    /// Turns untrusted remote metadata (release tags, cache keys, asset names) into a single safe
    /// path segment. Both separators are replaced so "release/../evil" can never become a parent
    /// directory reference, and "." / ".." / blank values collapse to "unknown".
    /// </summary>
    public static string SanitizeSegment(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "unknown";

        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(value.Length);
        foreach (var c in value)
            sb.Append(c == '/' || c == '\\' || Array.IndexOf(invalid, c) >= 0 ? '_' : c);

        var sanitized = sb.ToString();
        return sanitized is "." or ".." ? "unknown" : sanitized;
    }

    /// <summary>
    /// Like <see cref="TryResolveUnderRoot"/>, but also rejects a path that crosses a symbolic link
    /// below the root. Backup/restore targets can be planted as links by another mod; a lexical
    /// check alone would happily copy an original game file over the link's target outside the
    /// game directory (or import an arbitrary file from outside the backup store).
    /// The root itself is trusted (a Steam library may legitimately be a link).
    /// </summary>
    public static bool TryResolveUnderRootWithoutLinks(
        string root, string relativePath, out string? resolved)
    {
        if (!TryResolveUnderRoot(root, relativePath, out resolved) || resolved == null)
            return false;

        var rootFull = GetRootFull(root);
        var relative = Path.GetRelativePath(rootFull, resolved);
        if (relative == ".")
            return true;

        var current = rootFull;
        foreach (var segment in relative.Split(Path.DirectorySeparatorChar,
                     Path.AltDirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            try
            {
                // LinkTarget also reports dangling links, which File.Exists/Directory.Exists do not.
                if (new FileInfo(current).LinkTarget != null)
                {
                    resolved = null;
                    return false;
                }
            }
            catch
            {
                resolved = null;
                return false;
            }
        }

        return true;
    }

    // TrimEnd would turn "C:\" into "C:" (a drive-relative path) and "/" into an empty
    // string, both of which resolve relative paths against the wrong base. Path's own
    // helper keeps the root separator, which is what both Combine and the prefix check
    // below need.
    private static string GetRootFull(string root) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));

    private static string GetContainmentPrefix(string rootFull) =>
        rootFull.EndsWith(Path.DirectorySeparatorChar) ||
        rootFull.EndsWith(Path.AltDirectorySeparatorChar)
            ? rootFull
            : rootFull + Path.DirectorySeparatorChar;

    private static StringComparison GetComparison() =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
}
