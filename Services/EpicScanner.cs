using OptiscalerClient.Models;
using System.IO;
using System.Text.Json;

namespace OptiscalerClient.Services;

public class EpicScanner : IGameScanner
{
    private const string MANIFESTS_REL_PATH = @"Epic\EpicGamesLauncher\Data\Manifests";
    // New Epic Games Launcher (Early Preview, "eglv2") keeps its installs here instead of the .item manifests.
    private const string EGLV2_DIR_NAME = "com.epicgames.eglv2";

    private readonly string? _overrideProgramData;
    private readonly string? _overrideEglv2Dir;

    public EpicScanner() { }

    internal EpicScanner(string programData, string eglv2Dir)
    {
        _overrideProgramData = programData;
        _overrideEglv2Dir = eglv2Dir;
    }

    public Task<List<Game>> ScanAsync(CancellationToken cancellationToken = default)
    => Task.Run(() => Scan(cancellationToken), cancellationToken);

    private List<Game> Scan(CancellationToken cancellationToken = default)
    {
        var games = ScanLegacyManifests();

        // A game can be known to both launchers; the legacy manifest wins (it carries the DLC filter).
        var knownPaths = new HashSet<string>(games.Select(g => NormalizePath(g.InstallPath)), StringComparer.OrdinalIgnoreCase);
        foreach (var game in ScanEglv2())
        {
            if (knownPaths.Add(NormalizePath(game.InstallPath)))
                games.Add(game);
        }

        return games;
    }

    private List<Game> ScanLegacyManifests()
    {
        var games = new List<Game>();
        var programData = _overrideProgramData ?? Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var manifestsPath = Path.Combine(programData, MANIFESTS_REL_PATH);

        if (!Directory.Exists(manifestsPath))
            return games;

        var itemFiles = Directory.GetFiles(manifestsPath, "*.item");

        foreach (var file in itemFiles)
        {
            try
            {
                var json = File.ReadAllText(file);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                // Check categories
                bool isGame = false;
                if (root.TryGetProperty("AppCategories", out var categoriesElement))
                {
                    foreach (var category in categoriesElement.EnumerateArray())
                    {
                        if (category.GetString() == "games")
                        {
                            isGame = true;
                            break;
                        }
                    }
                }

                if (!isGame) continue;

                // Check if main game app (not DLC)
                var appName = root.GetProperty("AppName").GetString();
                var mainGameAppName = root.GetProperty("MainGameAppName").GetString();

                if (appName != mainGameAppName) continue;

                var displayName = root.GetProperty("DisplayName").GetString();
                var installLocation = root.GetProperty("InstallLocation").GetString();
                var catalogItemId = root.GetProperty("CatalogItemId").GetString();

                if (string.IsNullOrEmpty(displayName) || string.IsNullOrEmpty(installLocation)) continue;

                if (Directory.Exists(installLocation))
                {
                    games.Add(new Game
                    {
                        Name = displayName,
                        InstallPath = installLocation,
                        Platform = GamePlatform.Epic,
                        AppId = catalogItemId ?? "Unknown"
                    });
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Epic] Error parsing manifest '{file}': {ex.Message}");
            }
        }

        return games;
    }

    /// <summary>
    /// Reads the new launcher's installations.jsonl: an append-only log (header line, then one line per
    /// state change of an install). The last line of each installationId is its current state. The game's
    /// title is not in that file; it comes from the launcher's library/catalog caches, keyed by itemId.
    /// Preview format, so every field is optional and anything unreadable is skipped.
    /// </summary>
    private List<Game> ScanEglv2()
    {
        var games = new List<Game>();
        var dataDir = _overrideEglv2Dir ?? GetEglv2DataDir();
        var installationsFile = Path.Combine(dataDir, "installations.jsonl");
        if (!File.Exists(installationsFile))
            return games;

        var latest = new Dictionary<string, (string Dir, string? ItemId, string? AppName, bool Complete)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var stream = new FileStream(installationsFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var root = doc.RootElement;
                    var id = GetString(root, "installationId");
                    var dir = GetString(root, "dir");
                    if (id == null || dir == null) continue; // header line or unknown record

                    bool complete = root.TryGetProperty("complete", out var c) && c.ValueKind == JsonValueKind.True;
                    latest[id] = (dir, GetString(root, "itemId"), GetString(root, "artifactId"), complete);
                }
                catch (JsonException) { }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Epic] Error reading '{installationsFile}': {ex.Message}");
            return games;
        }

        Dictionary<string, string>? titles = null;
        foreach (var (dir, itemId, appName, complete) in latest.Values)
        {
            if (!complete || !Directory.Exists(dir)) continue;

            titles ??= LoadEglv2Titles(dataDir);
            string? title = null;
            if (itemId != null) titles.TryGetValue(itemId, out title);

            games.Add(new Game
            {
                Name = !string.IsNullOrWhiteSpace(title) ? title : Path.GetFileName(dir.TrimEnd('\\', '/')),
                InstallPath = dir,
                Platform = GamePlatform.Epic,
                AppId = itemId ?? appName ?? "Unknown"
            });
        }

        return games;
    }

    /// <summary>itemId → title from the per-account library cache, then the catalog cache.</summary>
    private static Dictionary<string, string> LoadEglv2Titles(string dataDir)
    {
        var titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var cacheDir = Path.Combine(dataDir, "cache", "prod");

        try
        {
            var accountDir = Path.Combine(cacheDir, "account");
            if (Directory.Exists(accountDir))
            {
                foreach (var file in Directory.EnumerateFiles(accountDir, "library-cache.json", SearchOption.AllDirectories))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file));
                    if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) continue;
                    foreach (var item in items.EnumerateArray())
                    {
                        var title = GetString(item, "title");
                        if (title != null && item.TryGetProperty("appId", out var appId) && GetString(appId, "itemId") is { } itemId)
                            titles.TryAdd(itemId, title);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Epic] Error reading library cache: {ex.Message}");
        }

        try
        {
            var catalogFile = Path.Combine(cacheDir, "catalog-cache.json");
            if (File.Exists(catalogFile))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(catalogFile));
                if (doc.RootElement.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Object)
                {
                    foreach (var entry in items.EnumerateObject())
                    {
                        if (entry.Value.TryGetProperty("item", out var item) && GetString(item, "title") is { } title)
                            titles.TryAdd(entry.Name, title);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Epic] Error reading catalog cache: {ex.Message}");
        }

        return titles;
    }

    internal static string GetEglv2DataDir() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), EGLV2_DIR_NAME);

    private static string? GetString(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string NormalizePath(string path) => path.TrimEnd('\\', '/');
}
