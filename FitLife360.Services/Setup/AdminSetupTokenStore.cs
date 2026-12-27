using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace FitLife360.Services.Setup
{
    /// <summary>
    /// One-time initial-admin setup token, kept in a server-side file (App_Data, never served by IIS).
    ///
    /// Whoever can read the file on the server proves they operate it, so no password or secret
    /// is ever stored in source code or configuration. The token is random (256 bits), expires,
    /// is compared in constant time, and is deleted once setup completes; a completion marker
    /// then keeps setup permanently disabled.
    /// </summary>
    public class AdminSetupTokenStore
    {
        public const string TokenFileName = "admin-setup-token.txt";
        public const string CompletedFileName = "admin-setup.completed";

        public static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(24);

        private static readonly object Sync = new object();

        private readonly string _directory;
        private readonly Func<DateTime> _utcNow;

        public AdminSetupTokenStore(string directory)
            : this(directory, () => DateTime.UtcNow)
        {
        }

        public AdminSetupTokenStore(string directory, Func<DateTime> utcNow)
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                throw new ArgumentException("A directory is required.", nameof(directory));
            }

            _directory = directory;
            _utcNow = utcNow ?? throw new ArgumentNullException(nameof(utcNow));
        }

        public string TokenFilePath => Path.Combine(_directory, TokenFileName);

        public string CompletedFilePath => Path.Combine(_directory, CompletedFileName);

        public bool IsCompleted => File.Exists(CompletedFilePath);

        /// <summary>Creates a token file if none exists or the existing one has expired.</summary>
        public void EnsureToken()
        {
            lock (Sync)
            {
                if (IsCompleted)
                {
                    return;
                }

                if (File.Exists(TokenFilePath) && !IsExpired(File.GetLastWriteTimeUtc(TokenFilePath)))
                {
                    return;
                }

                Directory.CreateDirectory(_directory);
                File.WriteAllText(TokenFilePath, GenerateToken() + Environment.NewLine, Encoding.ASCII);
            }
        }

        public bool Validate(string suppliedToken)
        {
            if (string.IsNullOrWhiteSpace(suppliedToken))
            {
                return false;
            }

            lock (Sync)
            {
                if (IsCompleted || !File.Exists(TokenFilePath))
                {
                    return false;
                }

                if (IsExpired(File.GetLastWriteTimeUtc(TokenFilePath)))
                {
                    return false;
                }

                var expected = File.ReadAllText(TokenFilePath, Encoding.ASCII).Trim();
                return expected.Length > 0 && FixedTimeEquals(expected, suppliedToken.Trim());
            }
        }

        /// <summary>Permanently closes setup: writes the completion marker and deletes the token.</summary>
        public void Complete()
        {
            lock (Sync)
            {
                Directory.CreateDirectory(_directory);
                File.WriteAllText(
                    CompletedFilePath,
                    "Initial admin setup completed at " + _utcNow().ToString("o") + " (UTC)." + Environment.NewLine,
                    Encoding.ASCII);

                if (File.Exists(TokenFilePath))
                {
                    File.Delete(TokenFilePath);
                }
            }
        }

        private bool IsExpired(DateTime createdUtc)
        {
            return _utcNow() - createdUtc > TokenLifetime;
        }

        private static string GenerateToken()
        {
            var bytes = new byte[32];
            using (var rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(bytes);
            }

            // URL-safe Base64 without padding: 43 characters, easy to copy.
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static bool FixedTimeEquals(string expected, string actual)
        {
            var a = Encoding.UTF8.GetBytes(expected);
            var b = Encoding.UTF8.GetBytes(actual);
            var diff = a.Length ^ b.Length;
            for (var i = 0; i < a.Length; i++)
            {
                diff |= a[i] ^ (i < b.Length ? b[i] : 0);
            }

            return diff == 0;
        }
    }
}
