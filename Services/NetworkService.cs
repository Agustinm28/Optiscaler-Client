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
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using OptiscalerClient.Models;
using OptiscalerClient.Views;

namespace OptiscalerClient.Services
{
    /// <summary>
    /// Centralized HTTP client factory that respects proxy configuration.
    /// All services should obtain their HttpClient from here so that proxy
    /// settings are applied consistently across the application.
    /// </summary>
    public static class NetworkService
    {
        private static readonly object _lock = new();
        private static volatile HttpClient _httpClient = BuildClient(null);
        private static NetworkConfig? _currentConfig;

        /// <summary>Returns the shared <see cref="HttpClient"/> configured with the current proxy settings.</summary>
        public static HttpClient GetHttpClient()
        {
            lock (_lock)
            {
                return _httpClient;
            }
        }

        /// <summary>
        /// Reconfigures the shared <see cref="HttpClient"/> with the provided <paramref name="config"/>.
        /// Repeated calls with identical settings are no-ops (services read config in many places).
        /// The replaced client is disposed on a delay so in-flight requests — including long
        /// streamed downloads — can finish against the old proxy instead of being aborted.
        /// </summary>
        public static void Configure(NetworkConfig config)
        {
            lock (_lock)
            {
                if (_currentConfig != null && IsSameConfig(_currentConfig, config))
                    return;

                var previousClient = _httpClient;
                _httpClient = BuildClient(config);
                RetireClient(previousClient);
                _currentConfig = new NetworkConfig
                {
                    UseSystemProxy = config.UseSystemProxy,
                    ProxyType = config.ProxyType,
                    ProxyHost = config.ProxyHost,
                    ProxyPort = config.ProxyPort,
                    ProxyRequiresAuth = config.ProxyRequiresAuth,
                    ProxyUsername = config.ProxyUsername,
                    ProxyPassword = config.ProxyPassword
                };
            }
        }

        /// <summary>
        /// HttpClient.Timeout is 30s for headers, but downloads use ResponseHeadersRead and can
        /// stream much longer. Ten minutes is enough of a grace period to avoid disposing a client
        /// that still has an active download, while still releasing its handler and connection pool.
        /// </summary>
        private static void RetireClient(HttpClient client) => _ = DisposeAfterDelayAsync(client);

        private static async Task DisposeAfterDelayAsync(HttpClient client)
        {
            await Task.Delay(TimeSpan.FromMinutes(10)).ConfigureAwait(false);
            try { client.Dispose(); } catch { }
        }

        private static bool IsSameConfig(NetworkConfig a, NetworkConfig b) =>
            a.UseSystemProxy == b.UseSystemProxy &&
            a.ProxyPort == b.ProxyPort &&
            a.ProxyRequiresAuth == b.ProxyRequiresAuth &&
            string.Equals(a.ProxyType, b.ProxyType, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(a.ProxyHost, b.ProxyHost, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(a.ProxyUsername, b.ProxyUsername, StringComparison.Ordinal) &&
            string.Equals(a.ProxyPassword, b.ProxyPassword, StringComparison.Ordinal);

        private static HttpClient BuildClient(NetworkConfig? config)
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };

            if (config != null
                && !config.UseSystemProxy
                && !string.IsNullOrWhiteSpace(config.ProxyHost)
                && config.ProxyPort.HasValue)
            {
                var scheme = string.Equals(config.ProxyType, "SOCKS5", StringComparison.OrdinalIgnoreCase)
                    ? "socks5"
                    : "http";
                try
                {
                    var proxyUri = new Uri($"{scheme}://{config.ProxyHost}:{config.ProxyPort}");
                    var proxy = new WebProxy(proxyUri);
                    if (config.ProxyRequiresAuth && !string.IsNullOrEmpty(config.ProxyUsername))
                    {
                        proxy.Credentials = new NetworkCredential(
                            config.ProxyUsername,
                            config.ProxyPassword ?? string.Empty);
                    }
                    handler.Proxy = proxy;
                    handler.UseProxy = true;
                }
                catch (Exception ex)
                {
                    // Invalid proxy settings — tell the user via the diagnostic log instead of
                    // silently ignoring a setting they explicitly configured.
                    DebugWindow.Log($"[Network] Invalid proxy configuration ({scheme}://{config.ProxyHost}:{config.ProxyPort}): {ex.Message}. Falling back to system proxy.");
                    handler.UseProxy = true;
                }
            }
            else
            {
                // Honor system proxy or HTTP_PROXY / HTTPS_PROXY env vars.
                handler.UseProxy = true;
            }

            var client = new HttpClient(handler, disposeHandler: true);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("OptiscalerClient/1.0");
            client.Timeout = TimeSpan.FromSeconds(30);
            return client;
        }
    }
}
