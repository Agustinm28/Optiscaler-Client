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

        var rootFull = Path.GetFullPath(root)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var resolved = Path.GetFullPath(Path.Combine(rootFull, relativePath));

        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        if (!resolved.Equals(rootFull, comparison) &&
            !resolved.StartsWith(rootFull + Path.DirectorySeparatorChar, comparison))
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
        var rootFull = Path.GetFullPath(root)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var pathFull = Path.GetFullPath(fullPath);
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        return pathFull.Equals(rootFull, comparison) ||
               pathFull.StartsWith(rootFull + Path.DirectorySeparatorChar, comparison);
    }
}
