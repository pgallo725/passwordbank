using PasswordBank.Cryptography;
using PasswordBank.Foundation;
using System.Security.Cryptography;

namespace PasswordBank.DataModel
{
    internal record PlaintextCredential : IDisposable
    {
        public required string       Name         { get; set; }
        public required string?      EmailAddress { get; set; }
        public required string?      Username     { get; set; }
        public required SecretString Password     { get; set; }

        public EncryptedCredential Encrypt(ReadOnlySpan<byte> key)
        {
            byte[] nonce = Cryptography.Random.GenerateBytes(AES256.NonceSize);
            (byte[] ciphertext, byte[] tag) = AES256.Encrypt(Password.GetData(), key, nonce);

            return new EncryptedCredential()
            {
                Name = Name,
                EmailAddress = EmailAddress,
                Username = Username,
                EncryptionNonce = nonce,
                EncryptedPassword = ciphertext,
                EncryptionTag = tag
            };
        }

        public EncryptedCredential Encrypt(KeyGenerator keygen, SecretString password)
        {
            Span<byte> key = stackalloc byte[AES256.KeySize];
            try
            {
                // Generate encryption key from the master password
                keygen.GetKey(password.GetData(), key);

                byte[] nonce = Cryptography.Random.GenerateBytes(AES256.NonceSize);
                (byte[] ciphertext, byte[] tag) = AES256.Encrypt(Password.GetData(), key, nonce);

                return new EncryptedCredential()
                {
                    Name = Name,
                    EmailAddress = EmailAddress,
                    Username = Username,
                    EncryptionNonce = nonce,
                    EncryptedPassword = ciphertext,
                    EncryptionTag = tag
                };
            }
            finally
            {
                // Clear memory to avoid leaking the encryption key
                CryptographicOperations.ZeroMemory(key);
            }
        }

        public void Dispose()
        {
            // Wipe the plaintext password from memory
            Password.Zeroise();
        }
    }


    internal record EncryptedCredential
    {
        public required string  Name              { get; set; }
        public required string? EmailAddress      { get; set; }
        public required string? Username          { get; set; }
        public required byte[]  EncryptionNonce   { get; set; }
        public required byte[]  EncryptedPassword { get; set; }
        public required byte[]  EncryptionTag     { get; set; }

        public bool Set(EncryptedCredential other)
        {
            this.Name = other.Name;
            this.EmailAddress = other.EmailAddress;
            this.Username = other.Username;
            this.EncryptionNonce = other.EncryptionNonce;
            this.EncryptedPassword = other.EncryptedPassword;
            this.EncryptionTag = other.EncryptionTag;

            return true;
        }

        public PlaintextCredential Decrypt(ReadOnlySpan<byte> key)
        {
            return new PlaintextCredential()
            {
                Name = Name,
                EmailAddress = EmailAddress,
                Username = Username,
                Password = new(AES256.Decrypt(EncryptedPassword, key, EncryptionNonce, EncryptionTag)),
            };
        }

        /// Legacy decryption of AES-256-GCM payloads without padding, required for
        /// migrating older databases to the new fixed-size (padded) encryption scheme.
        public PlaintextCredential DecryptLegacy_v1(ReadOnlySpan<byte> key)
        {
            return new PlaintextCredential()
            {
                Name = Name,
                EmailAddress = EmailAddress,
                Username = Username,
                Password = new(AES256.DecryptLegacy_v1(EncryptedPassword, key, EncryptionNonce, EncryptionTag)),
            };
        }

        public PlaintextCredential Decrypt(KeyGenerator keygen, SecretString password)
        {
            Span<byte> key = stackalloc byte[AES256.KeySize];
            try
            {
                // Generate decryption key from the master password
                keygen.GetKey(password.GetData(), key);

                return new PlaintextCredential()
                {
                    Name = Name,
                    EmailAddress = EmailAddress,
                    Username = Username,
                    Password = new(AES256.Decrypt(EncryptedPassword, key, EncryptionNonce, EncryptionTag)),
                };
            }
            finally
            {
                // Clear memory to avoid leaking the encryption key
                CryptographicOperations.ZeroMemory(key);
            }
        }
    }
}
