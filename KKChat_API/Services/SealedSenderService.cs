using System.Text;
using System.Text.Json;
using NSec.Cryptography;

namespace KKChat_API.Services;

public sealed record SealedSenderCertificate(
    string PayloadBase64,
    string SignatureBase64,
    string ServerPublicKeyBase64,
    DateTime ExpiresAtUtc);

public interface ISealedSenderService
{
    SealedSenderCertificate IssueCertificate(Guid userId, Guid deviceId);
    bool VerifyCertificate(string payloadBase64, string signatureBase64);
}

/// <summary>
/// Issues & verifies Ed25519 Sealed Sender delivery certificates powered by NSec.Cryptography (libsodium).
/// Allows KKChat clients to deliver encrypted envelopes without the relay server logging sender metadata.
/// </summary>
public sealed class SealedSenderService(TimeProvider timeProvider) : ISealedSenderService
{
    private readonly SignatureAlgorithm _algo = SignatureAlgorithm.Ed25519;
    private readonly Key _serverSigningKey = Key.Create(SignatureAlgorithm.Ed25519);

    public string PublicKeyBase64 =>
        Convert.ToBase64String(_serverSigningKey.PublicKey.Export(KeyBlobFormat.RawPublicKey));

    public SealedSenderCertificate IssueCertificate(Guid userId, Guid deviceId)
    {
        var expires = timeProvider.GetUtcNow().UtcDateTime.AddDays(1);
        var payloadObj = new { userId, deviceId, expiresAtUtc = expires };
        var payloadBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payloadObj));
        var signature = _algo.Sign(_serverSigningKey, payloadBytes);

        return new SealedSenderCertificate(
            Convert.ToBase64String(payloadBytes),
            Convert.ToBase64String(signature),
            PublicKeyBase64,
            expires);
    }

    public bool VerifyCertificate(string payloadBase64, string signatureBase64)
    {
        try
        {
            var payload = Convert.FromBase64String(payloadBase64);
            var sig = Convert.FromBase64String(signatureBase64);
            return _algo.Verify(_serverSigningKey.PublicKey, payload, sig);
        }
        catch
        {
            return false;
        }
    }
}
