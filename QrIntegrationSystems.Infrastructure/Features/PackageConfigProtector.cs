using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using QrIntegrationSystems.Application.Features;
using QrIntegrationSystems.Infrastructure.Configuration;

namespace QrIntegrationSystems.Infrastructure.Features
{
    // Paket ayarlarındaki "secret" tipindeki alanları (örn. Groq API Key) AES-256-GCM ile şifreler/çözer.
    public sealed class PackageConfigProtector
    {
        private const string Prefix = "enc:v1:";
        private const int NonceSize = 12;
        private const int TagSize = 16;

        private static readonly JsonSerializerOptions SchemaJsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly byte[] _key;

        public PackageConfigProtector(IOptions<JwtOptions> jwtOptions)
        {
            string seed = jwtOptions.Value.SecretKey;
            if (string.IsNullOrWhiteSpace(seed) == true)
            {
                seed = "okutye-fallback-isolated-test-key";
            }

            _key = SHA256.HashData(Encoding.UTF8.GetBytes("okutye:pkg-config:v1:" + seed));
        }

        public string Protect(string plainText)
        {
            if (string.IsNullOrEmpty(plainText) == true)
            {
                return "";
            }

            if (plainText.StartsWith(Prefix, StringComparison.Ordinal) == true)
            {
                return plainText;
            }

            byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);
            byte[] nonce = RandomNumberGenerator.GetBytes(NonceSize);
            byte[] cipherBytes = new byte[plainBytes.Length];
            byte[] tag = new byte[TagSize];

            using var aes = new AesGcm(_key, TagSize);
            aes.Encrypt(nonce, plainBytes, cipherBytes, tag);

            byte[] combined = new byte[NonceSize + TagSize + cipherBytes.Length];
            Buffer.BlockCopy(nonce, 0, combined, 0, NonceSize);
            Buffer.BlockCopy(tag, 0, combined, NonceSize, TagSize);
            Buffer.BlockCopy(cipherBytes, 0, combined, NonceSize + TagSize, cipherBytes.Length);

            return Prefix + Convert.ToBase64String(combined);
        }

        public string Unprotect(string storedValue)
        {
            if (string.IsNullOrWhiteSpace(storedValue) == true)
            {
                return "";
            }

            if (storedValue.StartsWith(Prefix, StringComparison.Ordinal) == false)
            {
                return storedValue;
            }

            try
            {
                byte[] combined = Convert.FromBase64String(storedValue.Substring(Prefix.Length));
                if (combined.Length < NonceSize + TagSize)
                {
                    return "";
                }

                byte[] nonce = new byte[NonceSize];
                byte[] tag = new byte[TagSize];
                byte[] cipherBytes = new byte[combined.Length - NonceSize - TagSize];

                Buffer.BlockCopy(combined, 0, nonce, 0, NonceSize);
                Buffer.BlockCopy(combined, NonceSize, tag, 0, TagSize);
                Buffer.BlockCopy(combined, NonceSize + TagSize, cipherBytes, 0, cipherBytes.Length);

                byte[] plainBytes = new byte[cipherBytes.Length];
                using var aes = new AesGcm(_key, TagSize);
                aes.Decrypt(nonce, cipherBytes, tag, plainBytes);

                return Encoding.UTF8.GetString(plainBytes);
            }
            catch
            {
                return "";
            }
        }

        public static string MaskSecret(string plainValue)
        {
            if (string.IsNullOrWhiteSpace(plainValue) == true)
            {
                return "";
            }

            string trimmed = plainValue.Trim();
            if (trimmed.Length <= 8)
            {
                return "••••••••";
            }

            return trimmed.Substring(0, 4) + "…" + trimmed.Substring(trimmed.Length - 4);
        }

        public static List<PackageConfigFieldDto> ParseSchema(string? schemaJson)
        {
            if (string.IsNullOrWhiteSpace(schemaJson) == true)
            {
                return new List<PackageConfigFieldDto>();
            }

            try
            {
                return JsonSerializer.Deserialize<List<PackageConfigFieldDto>>(schemaJson, SchemaJsonOptions)
                    ?? new List<PackageConfigFieldDto>();
            }
            catch
            {
                return new List<PackageConfigFieldDto>();
            }
        }

        public static Dictionary<string, string> ParseRawConfig(string? configJson)
        {
            if (string.IsNullOrWhiteSpace(configJson) == true)
            {
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }

            try
            {
                var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(configJson);
                if (parsed == null)
                {
                    return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }
                return new Dictionary<string, string>(parsed, StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
        }
    }
}
