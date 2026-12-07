// OptiScaler Client - A frontend for managing OptiScaler installations
// Copyright (C) 2026 Agustín Montaña (Agustinm28)
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.

using System;
using System.Collections.Generic;

namespace OptiscalerClient.Helpers;

/// <summary>
/// Pure restore bookkeeping shared by uninstall. The backup store is the ONLY copy of a game's
/// original files: deleting it after a failed restore makes the game unrecoverable, so failures
/// are collected instead of swallowed and gate backup deletion.
/// </summary>
public static class RestoreSafety
{
    /// <summary>Restores every tracked path, recording (rather than rethrowing) each failure so
    /// one locked/corrupt file does not prevent the rest from being recovered. Blank manifest
    /// entries are ignored.</summary>
    public static IReadOnlyList<string> RestoreAll(
        IEnumerable<string> relativePaths,
        Func<string, bool> restore)
    {
        var failures = new List<string>();
        foreach (var relativePath in relativePaths)
        {
            if (string.IsNullOrWhiteSpace(relativePath)) continue;
            try
            {
                if (!restore(relativePath))
                    failures.Add(relativePath);
            }
            catch
            {
                failures.Add(relativePath);
            }
        }
        return failures;
    }

    /// <summary>The backup may only be deleted once every original was restored.</summary>
    public static bool CanDeleteBackup(IReadOnlyCollection<string> failedRestores)
        => failedRestores.Count == 0;
}
