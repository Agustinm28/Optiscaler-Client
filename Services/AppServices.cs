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

namespace OptiscalerClient.Services;

/// <summary>
/// Composition root: every accessor hands out the same lazily created instance for the whole
/// process. Before this existed, windows constructed these services on demand (37 times for
/// ComponentManagementService alone), reloading ten caches per construction and risking races
/// with in-flight installs. Construction stays lazy so Program.cs can read the config before
/// Avalonia starts, and no UI type is referenced here. GameMetadataService deliberately stays
/// per-window (fresh cover-cache state); only its network client and diagnostic sink are shared.
/// Call sites in Views files outside this phase still construct their own services and keep their
/// original fresh-instance lifetime.
/// </summary>
public static class AppServices
{
    private static readonly Lazy<ComponentManagementService> _components =
        new(() => new ComponentManagementService());
    private static readonly Lazy<GameInstallationService> _installations =
        new(() => new GameInstallationService());
    private static readonly Lazy<FrameGenerationConfigurationService> _frameGeneration =
        new(() => new FrameGenerationConfigurationService());
    private static readonly Lazy<INetworkClientFactory> _networkClientFactory =
        new(() => OptiscalerClient.Services.NetworkService.ClientFactory);

    private static IDiagnosticSink _diagnostics = NullDiagnosticSink.Instance;

    /// <summary>Current diagnostic sink. Null until the app wires its debug-window adapter.</summary>
    public static IDiagnosticSink Diagnostics => _diagnostics;

    /// <summary>Wires the UI adapter once at startup and forwards it to the static network seam.</summary>
    public static void UseDiagnostics(IDiagnosticSink sink)
    {
        _diagnostics = sink ?? NullDiagnosticSink.Instance;
        OptiscalerClient.Services.NetworkService.SetDiagnosticSink(_diagnostics);
    }

    public static ComponentManagementService Components => _components.Value;

    public static GameInstallationService Installations => _installations.Value;

    public static FrameGenerationConfigurationService FrameGeneration => _frameGeneration.Value;

    public static INetworkClientFactory NetworkClientFactory => _networkClientFactory.Value;

    /// <summary>
    /// NetworkService itself is a static API used by many untouched call sites; this alias is its
    /// injectable, singleton factory seam for new code.
    /// </summary>
    public static INetworkClientFactory NetworkService => NetworkClientFactory;
}
