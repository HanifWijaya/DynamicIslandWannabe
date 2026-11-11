using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DynamicIsland.Helpers;

namespace DynamicIsland.Services
{
    public class GoogleCalendarAuthService : IGoogleCalendarAuthService
    {
        private const string TokenEndpoint = "https://oauth2.googleapis.com/token";
        private const string AuthEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
        private const string UserInfoEndpoint = "https://www.googleapis.com/oauth2/v2/userinfo";
        private const string RevokeEndpoint = "https://oauth2.googleapis.com/revoke";
        private const string CalendarScope = "https://www.googleapis.com/auth/calendar https://www.googleapis.com/auth/calendar.events https://www.googleapis.com/auth/userinfo.email";

        private readonly ISettingsService _settingsService;
        private readonly HttpClient _httpClient;

        private string? _cachedAccessToken;
        private DateTime _tokenExpiry = DateTime.MinValue;

        public event EventHandler? AuthStateChanged;

        public string? LastAuthError { get; private set; }

        public bool IsConnected
        {
            get
            {
                var settings = _settingsService.Settings;
                return !string.IsNullOrWhiteSpace(settings.GoogleRefreshTokenEncrypted) &&
                       !string.IsNullOrWhiteSpace(settings.GoogleConnectedEmail);
            }
        }

        public string ConnectedEmail => _settingsService.Settings.GoogleConnectedEmail ?? string.Empty;

        public GoogleCalendarAuthService(ISettingsService settingsService, HttpClient? httpClient = null)
        {
            _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
            _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        }

        public async Task<bool> LoginAsync(string? customClientId = null, string? customClientSecret = null, CancellationToken cancellationToken = default)
        {
            LastAuthError = null;

            string clientId = !string.IsNullOrWhiteSpace(customClientId)
                ? customClientId.Trim()
                : _settingsService.Settings.GoogleClientId?.Trim() ?? string.Empty;

            string clientSecret = !string.IsNullOrWhiteSpace(customClientSecret)
                ? customClientSecret.Trim()
                : _settingsService.Settings.GoogleClientSecret?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(clientId))
            {
                LastAuthError = "Google Client ID belum diatur. Masukkan Client ID di pengaturan kalender.";
                return false;
            }

            int loopbackPort = GetRandomUnusedPort();
            string redirectUri = $"http://127.0.0.1:{loopbackPort}/";

            var (codeVerifier, codeChallenge) = OAuthPkceHelper.Generate();

            string authUrl = $"{AuthEndpoint}?" +
                             $"client_id={Uri.EscapeDataString(clientId)}" +
                             $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
                             $"&response_type=code" +
                             $"&scope={Uri.EscapeDataString(CalendarScope)}" +
                             $"&code_challenge={Uri.EscapeDataString(codeChallenge)}" +
                             $"&code_challenge_method={OAuthPkceHelper.CodeChallengeMethod}" +
                             $"&access_type=offline" +
                             $"&prompt=consent";

            using var listener = new HttpListener();
            try
            {
                listener.Prefixes.Add(redirectUri);
                listener.Start();
            }
            catch (Exception ex)
            {
                LastAuthError = $"Gagal membuka listener lokal pada port {loopbackPort}: {ex.Message}";
                return false;
            }

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = authUrl,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                LastAuthError = $"Gagal membuka browser untuk login: {ex.Message}";
                listener.Stop();
                return false;
            }

            string? authCode = null;
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromMinutes(2));

            try
            {
                var contextTask = listener.GetContextAsync();
                var completedTask = await Task.WhenAny(contextTask, Task.Delay(Timeout.Infinite, timeoutCts.Token));

                if (completedTask != contextTask)
                {
                    LastAuthError = "Proses login dibatalkan atau waktu habis (timeout 2 menit).";
                    return false;
                }

                var context = await contextTask;
                var request = context.Request;
                var response = context.Response;

                string? error = request.QueryString["error"];
                if (!string.IsNullOrEmpty(error))
                {
                    LastAuthError = $"Otorisasi ditolak oleh user atau Google: {error}";
                    await SendHtmlResponseAsync(response, "Login Gagal", "Otorisasi dibatalkan atau ditolak. Anda dapat menutup tab ini.", isSuccess: false);
                    return false;
                }

                authCode = request.QueryString["code"];
                if (string.IsNullOrEmpty(authCode))
                {
                    LastAuthError = "Kode otorisasi tidak ditemukan dari callback browser.";
                    await SendHtmlResponseAsync(response, "Login Gagal", "Kode otorisasi tidak valid.", isSuccess: false);
                    return false;
                }

                await SendHtmlResponseAsync(response, "✓ Berhasil Terhubung!", "Dynamic Island berhasil terhubung dengan Google Calendar Anda. Anda dapat menutup tab ini dan kembali ke aplikasi.", isSuccess: true);
            }
            catch (OperationCanceledException)
            {
                LastAuthError = "Login Google dibatalkan.";
                return false;
            }
            catch (Exception ex)
            {
                LastAuthError = $"Terjadi kesalahan saat menunggu konfirmasi login: {ex.Message}";
                return false;
            }
            finally
            {
                try
                {
                    listener.Stop();
                }
                catch { }
            }

            // Exchange Authorization Code for Access & Refresh Token
            bool success = await ExchangeCodeForTokensAsync(clientId, clientSecret, authCode, codeVerifier, redirectUri, cancellationToken);
            if (success)
            {
                _settingsService.Settings.GoogleClientId = clientId;
                if (!string.IsNullOrWhiteSpace(clientSecret))
                {
                    _settingsService.Settings.GoogleClientSecret = clientSecret;
                }
                _settingsService.Settings.IsGoogleCalendarEnabled = true;
                _settingsService.Save(_settingsService.Settings);

                AuthStateChanged?.Invoke(this, EventArgs.Empty);
            }

            return success;
        }

        private async Task<bool> ExchangeCodeForTokensAsync(string clientId, string clientSecret, string code, string codeVerifier, string redirectUri, CancellationToken cancellationToken)
        {
            try
            {
                var postParams = new Dictionary<string, string>
                {
                    ["client_id"] = clientId,
                    ["code"] = code,
                    ["code_verifier"] = codeVerifier,
                    ["grant_type"] = "authorization_code",
                    ["redirect_uri"] = redirectUri
                };

                if (!string.IsNullOrWhiteSpace(clientSecret))
                {
                    postParams["client_secret"] = clientSecret;
                }

                using var requestContent = new FormUrlEncodedContent(postParams);
                using var response = await _httpClient.PostAsync(TokenEndpoint, requestContent, cancellationToken);
                string responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    LastAuthError = $"Gagal menukar token ({response.StatusCode}): {responseBody}";
                    return false;
                }

                using var doc = JsonDocument.Parse(responseBody);
                var root = doc.RootElement;

                string? accessToken = root.TryGetProperty("access_token", out var atProp) ? atProp.GetString() : null;
                string? refreshToken = root.TryGetProperty("refresh_token", out var rtProp) ? rtProp.GetString() : null;
                int expiresIn = root.TryGetProperty("expires_in", out var expProp) ? expProp.GetInt32() : 3600;

                if (string.IsNullOrEmpty(accessToken))
                {
                    LastAuthError = "Access token tidak ditemukan dalam respons Google.";
                    return false;
                }

                _cachedAccessToken = accessToken;
                _tokenExpiry = DateTime.UtcNow.AddSeconds(Math.Max(60, expiresIn - 60));

                if (!string.IsNullOrEmpty(refreshToken))
                {
                    string encrypted = DpapiHelper.Protect(refreshToken);
                    _settingsService.Settings.GoogleRefreshTokenEncrypted = encrypted;
                }

                // Fetch Connected User's Email Address
                string? email = await FetchUserEmailAsync(accessToken, cancellationToken);
                if (!string.IsNullOrEmpty(email))
                {
                    _settingsService.Settings.GoogleConnectedEmail = email;
                }

                return true;
            }
            catch (Exception ex)
            {
                LastAuthError = $"Error saat menukar token: {ex.Message}";
                return false;
            }
        }

        private async Task<string?> FetchUserEmailAsync(string accessToken, CancellationToken cancellationToken)
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, UserInfoEndpoint);
                req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

                using var resp = await _httpClient.SendAsync(req, cancellationToken);
                if (resp.IsSuccessStatusCode)
                {
                    string json = await resp.Content.ReadAsStringAsync(cancellationToken);
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("email", out var emailProp))
                    {
                        return emailProp.GetString();
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GoogleCalendarAuthService] FetchUserEmail error: {ex.Message}");
            }
            return null;
        }

        public async Task<string?> GetValidAccessTokenAsync(CancellationToken cancellationToken = default)
        {
            // Return cached access token if still valid
            if (!string.IsNullOrEmpty(_cachedAccessToken) && DateTime.UtcNow < _tokenExpiry)
            {
                return _cachedAccessToken;
            }

            string encryptedRefresh = _settingsService.Settings.GoogleRefreshTokenEncrypted;
            if (string.IsNullOrWhiteSpace(encryptedRefresh))
            {
                return null;
            }

            string refreshToken = DpapiHelper.Unprotect(encryptedRefresh);
            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                return null;
            }

            string clientId = _settingsService.Settings.GoogleClientId?.Trim() ?? string.Empty;
            string clientSecret = _settingsService.Settings.GoogleClientSecret?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(clientId))
            {
                return null;
            }

            try
            {
                var postParams = new Dictionary<string, string>
                {
                    ["client_id"] = clientId,
                    ["refresh_token"] = refreshToken,
                    ["grant_type"] = "refresh_token"
                };

                if (!string.IsNullOrWhiteSpace(clientSecret))
                {
                    postParams["client_secret"] = clientSecret;
                }

                using var requestContent = new FormUrlEncodedContent(postParams);
                using var response = await _httpClient.PostAsync(TokenEndpoint, requestContent, cancellationToken);
                string responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    Debug.WriteLine($"[GoogleCalendarAuthService] Refresh token failed: {responseBody}");
                    return null;
                }

                using var doc = JsonDocument.Parse(responseBody);
                if (doc.RootElement.TryGetProperty("access_token", out var atProp))
                {
                    string? newAccessToken = atProp.GetString();
                    int expiresIn = doc.RootElement.TryGetProperty("expires_in", out var expProp) ? expProp.GetInt32() : 3600;

                    _cachedAccessToken = newAccessToken;
                    _tokenExpiry = DateTime.UtcNow.AddSeconds(Math.Max(60, expiresIn - 60));
                    return _cachedAccessToken;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GoogleCalendarAuthService] RefreshToken Exception: {ex.Message}");
            }

            return null;
        }

        public async Task DisconnectAsync()
        {
            try
            {
                if (!string.IsNullOrEmpty(_cachedAccessToken))
                {
                    using var content = new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["token"] = _cachedAccessToken
                    });
                    _ = _httpClient.PostAsync(RevokeEndpoint, content);
                }
            }
            catch { }

            _cachedAccessToken = null;
            _tokenExpiry = DateTime.MinValue;

            _settingsService.Settings.GoogleRefreshTokenEncrypted = string.Empty;
            _settingsService.Settings.GoogleConnectedEmail = string.Empty;
            _settingsService.Settings.IsGoogleCalendarEnabled = false;
            _settingsService.Save(_settingsService.Settings);

            AuthStateChanged?.Invoke(this, EventArgs.Empty);
            await Task.CompletedTask;
        }

        private static int GetRandomUnusedPort()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        private static async Task SendHtmlResponseAsync(HttpListenerResponse response, string title, string message, bool isSuccess)
        {
            string statusColor = isSuccess ? "#30D158" : "#FF453A";
            string html = $@"<!DOCTYPE html>
<html>
<head>
  <meta charset=""utf-8"">
  <title>Dynamic Island - Google Calendar</title>
  <style>
    body {{
      font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif;
      background: #0D0E11;
      color: #FFFFFF;
      display: flex;
      align-items: center;
      justify-content: center;
      height: 100vh;
      margin: 0;
    }}
    .card {{
      background: #18191E;
      border: 1px solid #282A33;
      border-radius: 16px;
      padding: 36px 40px;
      text-align: center;
      max-width: 420px;
      box-shadow: 0 24px 48px rgba(0,0,0,0.6);
    }}
    h1 {{
      font-size: 22px;
      margin: 0 0 12px 0;
      color: {statusColor};
      font-weight: 600;
    }}
    p {{
      font-size: 14px;
      color: #8E8E93;
      line-height: 1.5;
      margin: 0 0 20px 0;
    }}
    .badge {{
      display: inline-block;
      background: #24252C;
      color: #A0A0A5;
      font-size: 12px;
      padding: 6px 14px;
      border-radius: 20px;
      font-weight: 500;
    }}
  </style>
</head>
<body>
  <div class=""card"">
    <h1>{title}</h1>
    <p>{message}</p>
    <div class=""badge"">Dynamic Island for Windows</div>
  </div>
</body>
</html>";

            byte[] buffer = Encoding.UTF8.GetBytes(html);
            response.ContentType = "text/html; charset=utf-8";
            response.ContentLength64 = buffer.Length;
            response.StatusCode = isSuccess ? 200 : 400;

            try
            {
                await response.OutputStream.WriteAsync(buffer);
                response.OutputStream.Close();
            }
            catch { }
        }
    }
}
