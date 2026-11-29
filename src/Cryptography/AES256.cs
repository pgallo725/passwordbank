using PasswordBank.Foundation;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace PasswordBank.Cryptography
{
    /// <summary>
    /// A static utility class that provides functions to encrypt and decrypt data using the AES-256-GCM cryptographic algorithm.
    /// </summary>
    internal static class AES256
    {
        public const int KeySize = 32; /* 256 bits */
        public const int NonceSize = 12; /* 96 bits */
        public const int TagSize = 16; /* 128 bits */

        // To hide encrypted passwords length, the plaintext is always padded
        // to atleast 128 chars and prefixed with the actual plaintext length (in bytes)
        private const int PrefixBytes = sizeof(int);
        private const int MinPlaintextBytes = 128 * sizeof(char);

        public static (byte[], byte[]) Encrypt(ReadOnlySpan<char> plaintext, ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce)
        {
            if (key.Length != KeySize)
                throw new ArgumentException($"An AES-256 key must be exactly {KeySize} bytes long.");

            if (nonce.Length != NonceSize)
                throw new ArgumentException($"An AES-256-GCM nonce must be exactly {NonceSize} bytes long.");

            int nPlaintextBytes = Encoding.Unicode.GetByteCount(plaintext);
            int nTotalBytes = PrefixBytes + int.Max(nPlaintextBytes, MinPlaintextBytes);
            byte[] bytes = GC.AllocateUninitializedArray<byte>(nTotalBytes);
            byte[] authenticationTag = GC.AllocateUninitializedArray<byte>(TagSize);
            try
            {
                // Write the plaintext prefixed by its length (in bytes)
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0, sizeof(int)), nPlaintextBytes);
                Encoding.Unicode.GetBytes(plaintext, bytes.AsSpan(PrefixBytes, nPlaintextBytes));

                // Add randomized padding to reach minimum size
                if (nPlaintextBytes < MinPlaintextBytes)
                    Random.Fill(bytes.AsSpan(PrefixBytes + nPlaintextBytes));

                using var aes256gcm = new AesGcm(key, TagSize);
                aes256gcm.Encrypt(nonce, bytes, bytes, authenticationTag);  // use the same buffer as input and output

                return (bytes /* ciphertext */, authenticationTag);
            }
            catch
            {
                CryptographicOperations.ZeroMemory(bytes);
                CryptographicOperations.ZeroMemory(authenticationTag);
                throw;
            }
        }

        public static char[] Decrypt(ReadOnlySpan<byte> ciphertext, ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> tag)
        {
            if (key.Length != KeySize)
                throw new ArgumentException($"An AES-256 key must be exactly {KeySize} bytes long.");

            if (nonce.Length != NonceSize)
                throw new ArgumentException($"An AES-256-GCM nonce must be exactly {NonceSize} bytes long.");

            if (tag.Length != TagSize)
                throw new ArgumentException($"An AES-256-GCM tag must be exactly {TagSize} bytes long.");

            if (ciphertext.Length < PrefixBytes + MinPlaintextBytes)
                throw new CryptographicException("The ciphertext has an invalid padded length.");

            // Allocate decryption buffer from a pool, since it's temporary
            using PooledArray<byte> buffer = new(ciphertext.Length);

            using var aes256gcm = new AesGcm(key, TagSize);
            aes256gcm.Decrypt(nonce, ciphertext, tag, buffer.GetData_W());

            // Read the actual plaintext size (in bytes)
            int nBytes = BinaryPrimitives.ReadInt32LittleEndian(buffer.GetData()[..sizeof(int)]);
            if (nBytes < 0 || nBytes > (buffer.Length - PrefixBytes))
                throw new CryptographicException("The ciphertext contains invalid data.");

            int nChars = Encoding.Unicode.GetCharCount(buffer.GetData().Slice(PrefixBytes, nBytes));
            char[] plaintext = GC.AllocateUninitializedArray<char>(nChars);
            Encoding.Unicode.GetChars(buffer.GetData().Slice(PrefixBytes, nBytes), plaintext);

            return plaintext;
        }

        public static char[] DecryptLegacy_v1(ReadOnlySpan<byte> ciphertext, ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> tag)
        {
            if (key.Length != KeySize)
                throw new ArgumentException($"An AES-256 key must be exactly {KeySize} bytes long.");

            if (nonce.Length != NonceSize)
                throw new ArgumentException($"An AES-256-GCM nonce must be exactly {NonceSize} bytes long.");

            if (tag.Length != TagSize)
                throw new ArgumentException($"An AES-256-GCM tag must be exactly {TagSize} bytes long.");

            // Allocate decryption buffer from a pool, since it's temporary
            using PooledArray<byte> buffer = new(ciphertext.Length);

            using var aes256gcm = new AesGcm(key, TagSize);
            aes256gcm.Decrypt(nonce, ciphertext, tag, buffer.GetData_W());

            int nChars = Encoding.Unicode.GetCharCount(buffer.GetData());
            char[] plaintext = GC.AllocateUninitializedArray<char>(nChars);
            Encoding.Unicode.GetChars(buffer.GetData(), plaintext);

            return plaintext;
        }
    }
}
