using KKChat_API.Services;

namespace KKChat_API.Tests;

public sealed class Phase45E2EETests
{
    [Fact]
    public void SealedSenderService_Signs_Valid_Ed25519_Cert_And_Rejects_Tampering()
    {
        var svc = new SealedSenderService(TimeProvider.System);
        var cert = svc.IssueCertificate(Guid.NewGuid(), Guid.NewGuid());

        Assert.True(svc.VerifyCertificate(cert.PayloadBase64, cert.SignatureBase64));

        // Flip a character in the payload — Ed25519 MUST reject!
        var tamperedBytes = Convert.FromBase64String(cert.PayloadBase64);
        tamperedBytes[0] ^= 0xFF;
        Assert.False(svc.VerifyCertificate(Convert.ToBase64String(tamperedBytes), cert.SignatureBase64));
    }
}
