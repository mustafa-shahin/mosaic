using System.Security.Cryptography;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Utilities;
using Org.BouncyCastle.Security;

namespace Mosaic.Api.Ssh;

// makes the SSH keys that Mosaic logs in to servers with. A key has two halves: the public half is one line
// of text that a server keeps in its authorized_keys file, and the private half never leaves Mosaic and
// proves at each login that the key is Mosaic's
internal static class SshKeys
{
    // the first part of every fingerprint; it names the hash that made the rest
    private const string FingerprintPrefix = "SHA256:";

    // SSH's name for a key of the kind Ed25519, and the first word of every public line
    public const string SshKeyType = "ssh-ed25519";

    // SSH calls the last part of a public line its comment and ignores it. Mosaic writes mosaic: and the
    // key's id there, so grep mosaic: on a server finds the keys that Mosaic made
    private const string CommentPrefix = "mosaic:";

    // the words in the first and the last line of a key file, as in -----BEGIN OPENSSH PRIVATE KEY-----.
    // u8 makes the compiler store them as UTF-8 bytes in the DLL, the form TryWriteUtf8 takes;
    // a span can be neither a const nor a field, so it is a property
    private static ReadOnlySpan<byte> PrivateKeyLabel => "OPENSSH PRIVATE KEY"u8;

    public static SshKeyPair GenerateKeyPair(Guid sshKeyId)
    {
        // a new pair of the kind Ed25519: pair.Private is the secret half, pair.Public the half for servers.
        // SecureRandom supplies the random bytes of the secret half; the ordinary Random gives numbers
        // that can be guessed
        var generator = new Ed25519KeyPairGenerator();
        generator.Init(new Ed25519KeyGenerationParameters(new SecureRandom()));
        var pair = generator.GenerateKeyPair();

        // the public half in the form that SSH sends and stores, 51 bytes: EncodePublicKey takes the
        // 32 key bytes out of pair.Public, puts the name ssh-ed25519 in front of them, and writes the
        // length before each of the two parts; it gives back a new byte[], and pair.Public does not change
        var blob = OpenSshPublicKeyUtilities.EncodePublicKey(pair.Public);

        // the public line, as a server keeps it in authorized_keys: the type, the 51 bytes as base64, and
        // the comment. base64 writes bytes with letters, digits, + and /, so they can stand in a text file
        var key = Convert.ToBase64String(blob);
        var line = $"{SshKeyType} {key} {CommentPrefix}{sshKeyId}";

        // the private half in the form of OpenSSH's key files, 234 bytes: EncodePrivateKey writes the text
        // openssh-key-v1, "none" twice because no password locks the key, the public half (the same
        // 51 bytes as blob), and a private part with the 32 secret bytes, two equal check numbers and padding;
        // it gives back a new byte[], and pair.Private does not change
        var privateBlob = OpenSshPrivateKeyUtilities.EncodePrivateKey(pair.Private);

        // the text of a key file as bytes: a byte[] can be overwritten with zeros after use, a string cannot
        byte[] privateKey;
        try
        {
            // how long that text is: the BEGIN line, the 234 bytes as base64 in lines of 64 characters,
            // and the END line; 386 bytes, with no line break after the END line
            var size = PemEncoding.GetEncodedSize(PrivateKeyLabel.Length, privateBlob.Length);

            // one byte more for that last line break, because OpenSSH refuses a key file without it
            privateKey = new byte[size + 1];

            // writes the text into the first 386 bytes. TryWriteUtf8 answers false only when the array is
            // too short, and this array is one byte longer than GetEncodedSize said, so the answer is not read;
            // out _ drops the second answer, the number of bytes written
            PemEncoding.TryWriteUtf8(PrivateKeyLabel, privateBlob, privateKey, out _);

            // a new array is full of zeros, so the last byte is still 0; here it becomes the line break
            privateKey[^1] = (byte)'\n';
        }
        finally
        {
            // privateBlob holds the secret bytes in the clear and is not needed once the text is written.
            // finally also runs when a line above throws, so the bytes are overwritten with zeros either way
            CryptographicOperations.ZeroMemory(privateBlob);
        }

        return new SshKeyPair(line, Fingerprint(blob), privateKey);
    }

    // a short text that stands for a public key, so a person can compare two keys by eye; the same text
    // that ssh-keygen -lf prints, such as SHA256:mwQ6ne/bR/v8Q9ObUczJWKnUBLfHohMJrFsW9VekGks
    public static string Fingerprint(byte[] publicKey)
    {
        // SHA-256 turns bytes of any length into 32 bytes, always the same 32 for the same key
        var hash = SHA256.HashData(publicKey);

        // the 32 bytes as base64 text: 44 characters, the last one a = that only fills the last group
        var fingerprint = Convert.ToBase64String(hash);

        // OpenSSH prints the text without that =, and with the hash's name in front
        fingerprint = FingerprintPrefix + fingerprint.TrimEnd('=');
        return fingerprint;
    }
}

// the three parts of a new key; only PrivateKey is secret, so it is bytes,
// and the caller overwrites them with zeros after use
internal sealed record SshKeyPair(string PublicLine, string Fingerprint, byte[] PrivateKey);
