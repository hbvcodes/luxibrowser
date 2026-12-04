using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace Luxi;

internal static class ChromeStorePackage
{
    internal const string BrowsecId = "omghfjlpggmjjaagoclmmobgdodcjboh";
    internal const string ChatGptBrowserControlId = "hehggadaopoacecdllhhajmbjkdcmajg";
    internal const string StoreAddress = "https://chromewebstore.google.com/category/extensions";
    private const int MaxPackageSize = 32 * 1024 * 1024;
    private static readonly HttpClient Client = new() { MaxResponseContentBufferSize = MaxPackageSize, Timeout = TimeSpan.FromSeconds(45) };
    // Chromium's production Chrome Web Store signer, not its test signer.
    private static readonly byte[] StoreKeyHash = Convert.FromHexString("61F7F2A6BFCF74CD0BC1FE2497CC9B04254C658F79F2145392867EA8366367CF");

    internal static string? ParseListing(string input)
    {
        input = input.Trim();
        if (IsExtensionId(input)) return input;
        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !uri.IsDefaultPort || uri.UserInfo.Length != 0) return null;
        string[] path = uri.AbsolutePath.Trim('/').Split('/');
        string? id = (uri.IdnHost, path) switch
        {
            ("chromewebstore.google.com", ["detail", var last]) => last,
            ("chromewebstore.google.com", ["detail", _, var last]) => last,
            ("chrome.google.com", ["webstore", "detail", _, var last]) => last,
            _ => null
        };
        return id is not null && IsExtensionId(id) ? id : null;
    }

    private static bool IsExtensionId(string id) => id.Length == 32 && id.All(c => c is >= 'a' and <= 'p');

    internal static async Task DownloadAndExtract(string id, string runtimeVersion, string folder)
    {
        if (!IsExtensionId(id)) throw new ArgumentException("The Chrome Web Store extension ID is invalid.");
        string version = runtimeVersion.Split(' ')[0];
        if (!Version.TryParse(version, out _)) throw new InvalidOperationException("Could not determine the WebView2 version.");
        string request = "https://clients2.google.com/service/update2/crx?response=redirect&prodversion=" + version +
            "&acceptformat=crx3&x=" + Uri.EscapeDataString("id=" + id + "&uc");
        byte[] package = await Client.GetByteArrayAsync(request);
        await Task.Run(() => ExtractVerified(id, package, folder));
    }

    internal static void ExtractVerified(string id, byte[] package, string folder)
    {
        if (package.Length < 12 || package.Length > MaxPackageSize || !package.AsSpan(0, 4).SequenceEqual("Cr24"u8) ||
            BinaryPrimitives.ReadUInt32LittleEndian(package.AsSpan(4)) != 3)
            throw new InvalidDataException("The Chrome Web Store response is not a CRX3 package.");
        int headerLength = BinaryPrimitives.ReadInt32LittleEndian(package.AsSpan(8));
        if (headerLength <= 0 || headerLength > 1024 * 1024 || headerLength >= package.Length - 12)
            throw new InvalidDataException("The extension package header is invalid.");

        var fields = ReadFields(package.AsMemory(12, headerLength)).ToArray();
        var signedHeader = fields.SingleOrDefault(field => field.Number == 10000).Data;
        var signedId = ReadFields(signedHeader).SingleOrDefault(field => field.Number == 1).Data;
        if (ExtensionId(signedId.Span) != id)
            throw new InvalidDataException("The package declares a different extension ID.");
        int archiveOffset = 12 + headerLength;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData("CRX3 SignedData\0"u8);
        Span<byte> size = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(size, signedHeader.Length);
        hash.AppendData(size);
        hash.AppendData(signedHeader.Span);
        hash.AppendData(package.AsSpan(archiveOffset));
        byte[] digest = hash.GetHashAndReset();

        byte[]? developerKey = null;
        bool storeSignature = false;
        foreach (var field in fields.Where(field => field.Number is 2 or 3))
        {
            var proof = ReadFields(field.Data).ToArray();
            var key = proof.SingleOrDefault(item => item.Number == 1).Data;
            var signature = proof.SingleOrDefault(item => item.Number == 2).Data;
            if (key.IsEmpty || signature.IsEmpty) continue;
            byte[] keyHash = SHA256.HashData(key.Span);
            bool developer = ExtensionId(keyHash.AsSpan(0, 16)) == id;
            bool store = keyHash.AsSpan().SequenceEqual(StoreKeyHash);
            if ((!developer && !store) || !VerifySignature(field.Number, key.Span, digest, signature.Span)) continue;
            if (developer) developerKey = key.ToArray();
            if (store) storeSignature = true;
        }
        if (developerKey is null || !storeSignature)
            throw new InvalidDataException("The extension developer and Chrome Web Store signatures could not be verified.");

        using var archiveStream = new MemoryStream(package, archiveOffset, package.Length - archiveOffset);
        using var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read);
        if (archive.Entries.Count > 4096 || archive.Entries.Sum(entry => (decimal)entry.Length) > 128 * 1024 * 1024)
            throw new InvalidDataException("The extension archive exceeds the extraction limit.");
        archive.ExtractToDirectory(folder);
        string metadata = Path.Combine(folder, "_metadata");
        if (Directory.Exists(metadata)) Directory.Delete(metadata, recursive: true);
        string manifestPath = Path.Combine(folder, "manifest.json");
        if (new FileInfo(manifestPath).Length > 1024 * 1024)
            throw new InvalidDataException("The extension manifest exceeds 1 MiB.");
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))?.AsObject()
            ?? throw new InvalidDataException("The extension manifest is empty.");
        manifest["key"] = Convert.ToBase64String(developerKey);
        File.WriteAllText(manifestPath, manifest.ToJsonString());
    }

    private static string ExtensionId(ReadOnlySpan<byte> value)
    {
        if (value.Length != 16) return "";
        Span<char> result = stackalloc char[32];
        for (int i = 0; i < value.Length; i++)
        {
            result[2 * i] = (char)('a' + (value[i] >> 4));
            result[2 * i + 1] = (char)('a' + (value[i] & 15));
        }
        return new string(result);
    }

    private static bool VerifySignature(int algorithm, ReadOnlySpan<byte> key, byte[] hash, ReadOnlySpan<byte> signature)
    {
        if (algorithm == 2)
        {
            using var rsa = RSA.Create();
            rsa.ImportSubjectPublicKeyInfo(key, out int read);
            return read == key.Length && rsa.VerifyHash(hash, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }
        using var ecdsa = ECDsa.Create();
        ecdsa.ImportSubjectPublicKeyInfo(key, out int keyBytes);
        return keyBytes == key.Length && ecdsa.VerifyHash(hash, signature, DSASignatureFormat.Rfc3279DerSequence);
    }

    // CRX3 headers and proofs use length-delimited Protobuf fields.
    private static IEnumerable<(int Number, ReadOnlyMemory<byte> Data)> ReadFields(ReadOnlyMemory<byte> input)
    {
        int offset = 0;
        while (offset < input.Length)
        {
            int tag = ReadVarint(input.Span, ref offset);
            if ((tag & 7) != 2 || tag >> 3 == 0)
                throw new InvalidDataException("The extension contains an invalid CRX3 field.");
            int size = ReadVarint(input.Span, ref offset);
            if (size > input.Length - offset)
                throw new InvalidDataException("The extension contains an incomplete CRX3 field.");
            yield return (tag >> 3, input.Slice(offset, size));
            offset += size;
        }
    }

    private static int ReadVarint(ReadOnlySpan<byte> input, ref int offset)
    {
        int result = 0;
        for (int shift = 0; shift <= 28 && offset < input.Length; shift += 7)
        {
            byte current = input[offset++];
            if (shift == 28 && current > 7) break;
            result |= (current & 127) << shift;
            if (current < 128) return result;
        }
        throw new InvalidDataException("The extension has an invalid CRX3 length.");
    }
}
