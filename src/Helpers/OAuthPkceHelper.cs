using System;
using System.Security.Cryptography;
using System.Text;

namespace DynamicIsland.Helpers
{
    /// <summary>
    /// Helper for RFC 7636 (Proof Key for Code Exchange by OAuth Public Clients).
    /// Prevents authorization code interception attacks on Desktop apps.
    /// </summary>
    public static class OAuthPkceHelper
    {
        public const string CodeChallengeMethod = "S256";

        /// <summary>
        /// Generates a cryptographically random code_verifier (Base64URL encoded)
        /// and its corresponding SHA-256 code_challenge.
        /// </summary>
        public static (string CodeVerifier, string CodeChallenge) Generate()
        {
            // 64 random bytes produces an 86-character Base64URL string (RFC 7636 requires between 43 and 128 characters)
            byte[] verifierBytes = new byte[64];
            RandomNumberGenerator.Fill(verifierBytes);
            string codeVerifier = Base64UrlEncode(verifierBytes);

            byte[] challengeBytes = SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier));
            string codeChallenge = Base64UrlEncode(challengeBytes);

            return (codeVerifier, codeChallenge);
        }

        /// <summary>
        /// Encodes bytes to Base64URL without padding ('+' -> '-', '/' -> '_', remove '=').
        /// </summary>
        public static string Base64UrlEncode(byte[] input)
        {
            if (input == null || input.Length == 0)
                return string.Empty;

            return Convert.ToBase64String(input)
                .Replace("+", "-")
                .Replace("/", "_")
                .TrimEnd('=');
        }
    }
}
