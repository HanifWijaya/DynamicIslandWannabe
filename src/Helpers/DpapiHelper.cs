using System;
using System.Runtime.InteropServices;
using System.Text;

namespace DynamicIsland.Helpers
{
    /// <summary>
    /// Helper for securing sensitive tokens (such as OAuth Refresh Tokens) using native Windows Data Protection API (DPAPI).
    /// CryptProtectData and CryptUnprotectData encrypt data bound to the current Windows user account without requiring any external packages.
    /// </summary>
    public static class DpapiHelper
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct DATA_BLOB
        {
            public int cbData;
            public IntPtr pbData;
        }

        private const int CRYPTPROTECT_UI_FORBIDDEN = 0x1;

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool CryptProtectData(
            ref DATA_BLOB pDataIn,
            string szDataDescr,
            IntPtr pOptionalEntropy,
            IntPtr pvReserved,
            IntPtr pPromptStruct,
            int dwFlags,
            ref DATA_BLOB pDataOut);

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool CryptUnprotectData(
            ref DATA_BLOB pDataIn,
            IntPtr ppszDataDescr,
            IntPtr pOptionalEntropy,
            IntPtr pvReserved,
            IntPtr pPromptStruct,
            int dwFlags,
            ref DATA_BLOB pDataOut);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr hMem);

        /// <summary>
        /// Encrypts a plain text string using the current Windows user's DPAPI credentials.
        /// Returns a Base64-encoded ciphertext string.
        /// </summary>
        public static string Protect(string plainText, string description = "DynamicIslandGoogleToken")
        {
            if (string.IsNullOrEmpty(plainText))
                return string.Empty;

            byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);
            var inBlob = new DATA_BLOB();
            var outBlob = new DATA_BLOB();

            inBlob.cbData = plainBytes.Length;
            inBlob.pbData = Marshal.AllocHGlobal(plainBytes.Length);

            try
            {
                Marshal.Copy(plainBytes, 0, inBlob.pbData, plainBytes.Length);

                if (!CryptProtectData(ref inBlob, description, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, ref outBlob))
                {
                    int err = Marshal.GetLastWin32Error();
                    throw new InvalidOperationException($"CryptProtectData failed with error code {err}");
                }

                byte[] outBytes = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, outBytes, 0, outBlob.cbData);
                return Convert.ToBase64String(outBytes);
            }
            finally
            {
                if (inBlob.pbData != IntPtr.Zero)
                    Marshal.FreeHGlobal(inBlob.pbData);

                if (outBlob.pbData != IntPtr.Zero)
                    LocalFree(outBlob.pbData);
            }
        }

        /// <summary>
        /// Decrypts a Base64-encoded ciphertext string using the current Windows user's DPAPI credentials.
        /// </summary>
        public static string Unprotect(string cipherBase64)
        {
            if (string.IsNullOrEmpty(cipherBase64))
                return string.Empty;

            byte[] cipherBytes;
            try
            {
                cipherBytes = Convert.FromBase64String(cipherBase64);
            }
            catch
            {
                return string.Empty;
            }

            var inBlob = new DATA_BLOB();
            var outBlob = new DATA_BLOB();

            inBlob.cbData = cipherBytes.Length;
            inBlob.pbData = Marshal.AllocHGlobal(cipherBytes.Length);

            try
            {
                Marshal.Copy(cipherBytes, 0, inBlob.pbData, cipherBytes.Length);

                if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, ref outBlob))
                {
                    int err = Marshal.GetLastWin32Error();
                    System.Diagnostics.Debug.WriteLine($"[DpapiHelper] CryptUnprotectData failed with error code {err}");
                    return string.Empty;
                }

                byte[] outBytes = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, outBytes, 0, outBlob.cbData);
                return Encoding.UTF8.GetString(outBytes);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DpapiHelper] Unprotect exception: {ex.Message}");
                return string.Empty;
            }
            finally
            {
                if (inBlob.pbData != IntPtr.Zero)
                    Marshal.FreeHGlobal(inBlob.pbData);

                if (outBlob.pbData != IntPtr.Zero)
                    LocalFree(outBlob.pbData);
            }
        }
    }
}
