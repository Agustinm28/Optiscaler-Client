// OptiScaler Client - A frontend for managing OptiScaler installations
// Copyright (C) 2026 Agustín Montaña (Agustinm28)
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.

using System;
using System.IO;
using System.Security.Cryptography;

namespace OptiscalerClient.Helpers;

public enum IntegrityFailure
{
    None,
    SizeMismatch,
    HashMismatch,
    ReadError
}

public readonly record struct IntegrityCheckResult(
    IntegrityFailure Failure,
    long ActualSize,
    string? ErrorMessage = null)
{
    public bool IsValid => Failure == IntegrityFailure.None;
}

/// <summary>
/// Pinned size/SHA-256 verification shared by downloads and cached artifacts. Kept BCL-only so
/// the security gate can be tested on every platform (including Linux, where Authenticode checks
/// don't apply). Callers remain responsible for deleting a rejected file.
/// </summary>
public static class DownloadIntegrity
{
    public static string ComputeSha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    public static IntegrityCheckResult VerifySizeAndHash(string path, long expectedSize, string expectedHash)
    {
        try
        {
            var length = new FileInfo(path).Length;
            if (length != expectedSize)
                return new(IntegrityFailure.SizeMismatch, length);

            var hash = ComputeSha256(path);
            if (!string.Equals(hash, expectedHash, StringComparison.OrdinalIgnoreCase))
                return new(IntegrityFailure.HashMismatch, length);

            return new(IntegrityFailure.None, length);
        }
        catch (Exception ex)
        {
            return new(IntegrityFailure.ReadError, 0, ex.Message);
        }
    }
}
