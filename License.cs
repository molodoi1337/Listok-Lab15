using System;
using System.IO;
using System.Text.Json;
using System.Security.Cryptography;

namespace Listok;

public record Activation(string Key, string HardwareId);
public record License(Guid Id, string Product, string HardwareId, string Edition,
    DateTimeOffset IssuedAt, DateTimeOffset? ExpiresAt);
public record SignedLicense(string Payload, string Signature)
{
    public const string Url = "http://127.0.0.1:5187";
    public static readonly string Root = Environment.GetEnvironmentVariable("LISTOK_DATA") ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ListokLab15");
    public static readonly string PublicKey = Path.Combine(Root, "public.pem");
    public static readonly string FileName = Path.Combine(Root, "license.json");

    public bool Valid(string hardware)
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(File.ReadAllText(PublicKey));
        var data = Convert.FromBase64String(Payload);
        if (!rsa.VerifyData(data, Convert.FromBase64String(Signature),
            HashAlgorithmName.SHA256, RSASignaturePadding.Pss)) return false;
        var license = JsonSerializer.Deserialize<License>(data);
        return license is { Product: "Listok", Edition: "Professional" }
            && license.HardwareId == hardware && license.IssuedAt <= DateTimeOffset.UtcNow
            && (license.ExpiresAt == null || license.ExpiresAt > DateTimeOffset.UtcNow);
    }
}

