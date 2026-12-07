using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public class AntiCheatHelperTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "optic-anticheat-tests-" + Guid.NewGuid().ToString("N"));

    public AntiCheatHelperTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Theory]
    [InlineData("start_protected_game.exe")]
    [InlineData("EasyAntiCheat_EOS.exe")]
    [InlineData("EasyAntiCheat_x64.dll")]
    [InlineData("BEService.exe")]
    [InlineData("BEService_x64.exe")]
    [InlineData("BEClient_x64.dll")]
    [InlineData("AntiCheatInstaller.exe")]
    [InlineData("Elytra-Setup.msi")]
    [InlineData("EASYANTICHEAT_EOS.EXE")]
    public void IsAntiCheatFile_RecognizesKnownVendorsIgnoringCase(string fileName)
        => Assert.True(AntiCheatHelper.IsAntiCheatFile(fileName));

    [Theory]
    [InlineData("game.exe")]
    [InlineData("EasyAntiCheat_EOS.exe.bak")]
    [InlineData("")]
    public void IsAntiCheatFile_RejectsUnrelatedNames(string fileName)
        => Assert.False(AntiCheatHelper.IsAntiCheatFile(fileName));

    [Fact]
    public void DeclaredInSteamScript_DetectsAntiCheatInstallInstructions()
    {
        File.WriteAllText(Path.Combine(_root, "installscript.vdf"),
            "\"Install Denuvo Anti-Cheat\"\n{\n}");

        Assert.True(AntiCheatHelper.DeclaredInSteamScript(_root));
    }

    [Fact]
    public void DeclaredInSteamScript_IgnoresUnrelatedScriptsAndMissingFolder()
    {
        File.WriteAllText(Path.Combine(_root, "installscript.vdf"),
            "\"Install Steamworks Common Redistributables\"\n{\n}");

        Assert.False(AntiCheatHelper.DeclaredInSteamScript(_root));
        Assert.False(AntiCheatHelper.DeclaredInSteamScript(Path.Combine(_root, "missing")));
    }

    [Fact]
    public void DeclaredInSteamScript_DetectsHiddenScript()
    {
        // Dot-prefixed on Unix and Hidden-attributed on Windows: both are skipped by
        // EnumerationOptions' default AttributesToSkip, which used to bypass the gate.
        File.WriteAllText(Path.Combine(_root, ".hidden_installscript.vdf"),
            "\"Install Easy Anti-Cheat\"");

        Assert.True(AntiCheatHelper.DeclaredInSteamScript(_root));
        Assert.True(AntiCheatHelper.IsPresent(_root));
    }

    [Fact]
    public void DeclaredInSteamScript_DetectsNestedUpperCaseVdf()
    {
        var nested = Path.Combine(_root, "bin", "win64");
        Directory.CreateDirectory(nested);
        File.WriteAllText(Path.Combine(nested, "INSTALL_SCRIPT.VDF"),
            "\"Install BattlEye Anti-Cheat\"\n{\n}");

        Assert.True(AntiCheatHelper.DeclaredInSteamScript(_root));
        Assert.True(AntiCheatHelper.IsPresent(_root));
    }

    [Fact]
    public void IsPresent_FindsAntiCheatFilesInSubdirectories()
    {
        var nested = Path.Combine(_root, "EasyAntiCheat");
        Directory.CreateDirectory(nested);
        File.WriteAllText(Path.Combine(nested, "EasyAntiCheat_EOS.exe"), "");

        Assert.True(AntiCheatHelper.IsPresent(_root));
    }

    [Fact]
    public void IsPresent_ReturnsFalseForCleanOrInvalidGameFolders()
    {
        File.WriteAllText(Path.Combine(_root, "game.exe"), "");

        Assert.False(AntiCheatHelper.IsPresent(_root));
        Assert.False(AntiCheatHelper.IsPresent(null));
        Assert.False(AntiCheatHelper.IsPresent(string.Empty));
        Assert.False(AntiCheatHelper.IsPresent(Path.Combine(_root, "missing")));
    }
}
