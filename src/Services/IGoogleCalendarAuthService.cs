using System;
using System.Threading;
using System.Threading.Tasks;

namespace DynamicIsland.Services
{
    public interface IGoogleCalendarAuthService
    {
        bool IsConnected { get; }
        string ConnectedEmail { get; }
        string? LastAuthError { get; }

        event EventHandler? AuthStateChanged;

        /// <summary>
        /// Initiates the OAuth 2.0 PKCE login flow using the default browser and a local loopback listener.
        /// </summary>
        Task<bool> LoginAsync(string? customClientId = null, string? customClientSecret = null, CancellationToken cancellationToken = default);

        /// <summary>
        /// Retrieves a valid access token. If the cached access token is expired or about to expire,
        /// automatically refreshes it using the DPAPI-encrypted refresh token.
        /// </summary>
        Task<string?> GetValidAccessTokenAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Disconnects the Google account, revokes tokens (if possible), and removes stored credentials.
        /// </summary>
        Task DisconnectAsync();
    }
}
