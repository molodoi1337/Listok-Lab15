using Listok;
using Microsoft.Data.Sqlite;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
var root = Directory.CreateDirectory(Path.Combine(SignedLicense.Root, "Server")).FullName;
var secret = Path.Combine(root, "private.pem");
using var rsa = RSA.Create(3072);
if (File.Exists(secret)) rsa.ImportFromPem(File.ReadAllText(secret));
else File.WriteAllText(secret, rsa.ExportPkcs8PrivateKeyPem());
File.WriteAllText(SignedLicense.PublicKey, rsa.ExportSubjectPublicKeyInfoPem());

var connection = new SqliteConnectionStringBuilder { DataSource = Path.Combine(root, "keys.db") }.ToString();
using (var db = new SqliteConnection(connection))
{
    db.Open();
    using var cmd = db.CreateCommand();
    cmd.CommandText = "CREATE TABLE IF NOT EXISTS KeysList (Code TEXT PRIMARY KEY, Hardware TEXT, License TEXT)";
    cmd.ExecuteNonQuery();
    cmd.CommandText = "SELECT COUNT(*) FROM KeysList WHERE Hardware IS NULL";
    var count = (long)cmd.ExecuteScalar()!;
    cmd.CommandText = "INSERT INTO KeysList(Code) VALUES ($key)";
    var param = cmd.Parameters.Add("$key", SqliteType.Text);
    for (; count < 10; count++)
    {
        param.Value = ProductKeys.Generate();
        cmd.ExecuteNonQuery();
    }
    cmd.CommandText = "SELECT Code FROM KeysList WHERE Hardware IS NULL LIMIT 10";
    using var rows = cmd.ExecuteReader();
    Console.WriteLine("Свободные ключи Listok Pro:");
    while (rows.Read()) Console.WriteLine(rows.GetString(0));
}

app.MapGet("/health", () => "Listok15");
app.MapPost("/activate", IResult (Activation request) =>
{
    if (!Regex.IsMatch(request.Key ?? "", @"\A[A-Z0-9]{4}(-[A-Z0-9]{4}){2}\z") ||
        !Regex.IsMatch(request.HardwareId ?? "", @"\A[A-F0-9]{64}\z"))
        return Results.BadRequest();

    using var db = new SqliteConnection(connection);
    db.Open();
    // Acquire the write lock before reading so two devices cannot claim one key.
    using var tx = db.BeginTransaction(deferred: false);
    using var cmd = db.CreateCommand();
    cmd.Transaction = tx;
    cmd.CommandText = "SELECT Hardware, License FROM KeysList WHERE Code=$key";
    cmd.Parameters.AddWithValue("$key", request.Key);
    using (var row = cmd.ExecuteReader())
    {
        if (!row.Read()) return Results.NotFound();
        if (!row.IsDBNull(0))
            return row.GetString(0) == request.HardwareId
                ? Results.Text(row.GetString(1), "application/json") : Results.Conflict();
    }
    var license = new License(Guid.NewGuid(), "Listok", request.HardwareId!, "Professional",
        DateTimeOffset.UtcNow, null);
    var bytes = JsonSerializer.SerializeToUtf8Bytes(license);
    var signature = rsa.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
    var signed = new SignedLicense(Convert.ToBase64String(bytes), Convert.ToBase64String(signature));
    var json = JsonSerializer.Serialize(signed);
    cmd.CommandText = "UPDATE KeysList SET Hardware=$hw, License=$json WHERE Code=$key";
    cmd.Parameters.AddWithValue("$hw", request.HardwareId);
    cmd.Parameters.AddWithValue("$json", json);
    cmd.ExecuteNonQuery();
    tx.Commit();
    return Results.Text(json, "application/json");
});
app.Run(SignedLicense.Url);

static class ProductKeys
{
    public static string Generate()
    {
        string Block() => RandomNumberGenerator.GetString("ABCDEFGHJKLMNPQRSTUVWXYZ23456789", 4);
        return $"{Block()}-{Block()}-{Block()}";
    }
}
