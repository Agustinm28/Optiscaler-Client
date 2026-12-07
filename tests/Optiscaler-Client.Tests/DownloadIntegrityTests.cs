using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public sealed class DownloadIntegrityTests : IDisposable
{
    // SHA-256("abc")
    private const string AbcHash = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    private readonly string _dir = Path.Combine(
        Path.GetTempPath(), "optic-integrity-" + Guid.NewGuid().ToString("N"));
    private readonly string _file;

    public DownloadIntegrityTests()
    {
        Directory.CreateDirectory(_dir);
        _file = Path.Combine(_dir, "payload.dll");
        File.WriteAllText(_file, "abc");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    [Fact]
    public void VerifySizeAndHash_AcceptsMatchingPinnedValuesIgnoringHashCase()
    {
        var result = DownloadIntegrity.VerifySizeAndHash(_file, 3, AbcHash.ToUpperInvariant());

        Assert.True(result.IsValid);
        Assert.Equal(IntegrityFailure.None, result.Failure);
        Assert.Equal(3, result.ActualSize);
        Assert.Equal(AbcHash.ToUpperInvariant(), DownloadIntegrity.ComputeSha256(_file));
    }

    [Fact]
    public void VerifySizeAndHash_RejectsSizeMismatchWithoutReadingHash()
    {
        var result = DownloadIntegrity.VerifySizeAndHash(_file, 4, AbcHash);

        Assert.Equal(IntegrityFailure.SizeMismatch, result.Failure);
        Assert.Equal(3, result.ActualSize);
    }

    [Fact]
    public void VerifySizeAndHash_RejectsHashMismatchAtSameSize()
    {
        var result = DownloadIntegrity.VerifySizeAndHash(_file, 3, new string('0', 64));

        Assert.Equal(IntegrityFailure.HashMismatch, result.Failure);
    }

    [Fact]
    public void VerifySizeAndHash_ReportsUnreadableFileAsReadError()
    {
        var result = DownloadIntegrity.VerifySizeAndHash(Path.Combine(_dir, "missing.dll"), 3, AbcHash);

        Assert.Equal(IntegrityFailure.ReadError, result.Failure);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }
}
