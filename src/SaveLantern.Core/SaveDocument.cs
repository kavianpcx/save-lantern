using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace SaveLantern.Core;

public enum SaveFormat { Json, GzipJson, RpgMakerMzText, RpgMakerMzBinary, RpgMakerMv, JsonUtf16Le, JsonUtf16Be, Base64Json }

public sealed class SaveDocument
{
    private readonly byte[] openingBytes;
    private readonly string? originalPath;
    public SaveFormat Format { get; }
    public string Json { get; }
    public string Extension { get; }
    public bool HadBom { get; }

    private SaveDocument(SaveFormat format, string json, string extension, bool hadBom, byte[] openingBytes, string? originalPath)
    {
        Format = format;
        Json = json;
        Extension = extension;
        HadBom = hadBom;
        this.openingBytes = openingBytes;
        this.originalPath = originalPath;
    }
    public const int Limit = 8 * 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly UnicodeEncoding Utf16Le = new(false, true, true);
    private static readonly UnicodeEncoding Utf16Be = new(true, true, true);
    private static readonly byte[] Bom = [0xef, 0xbb, 0xbf];
    private static readonly JsonDocumentOptions Options = new() { MaxDepth = 128 };
    private static readonly uint[] CrcTable = BuildCrcTable();

    public static string Describe(SaveFormat fmt) => fmt switch
    {
        SaveFormat.Base64Json => "Base64 · JSON",
        SaveFormat.Json => "Plain JSON",
        SaveFormat.JsonUtf16Le => "Plain JSON · UTF-16 LE",
        SaveFormat.JsonUtf16Be => "Plain JSON · UTF-16 BE",
        SaveFormat.GzipJson => "GZip · JSON",
        SaveFormat.RpgMakerMzText => "RPG Maker MZ · UTF-8 byte string",
        SaveFormat.RpgMakerMzBinary => "RPG Maker MZ · binary zlib",
        SaveFormat.RpgMakerMv => "RPG Maker MV · LZ-String",
        _ => throw new ArgumentOutOfRangeException(nameof(fmt))
    };

    public static SaveDocument Load(string path)
    {
        string full = Path.GetFullPath(path);
        using var stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read);
        var original = ReadBounded(stream, "Save file");
        return DecodeOwned(original, Path.GetExtension(full), full);
    }

    public static SaveDocument Decode(byte[] bytes, string extension)
    {
        CheckLength(bytes);
        return DecodeOwned((byte[])bytes.Clone(), extension);
    }

    private static void CheckLength(byte[] bytes)
    {
        if (bytes.Length == 0 || bytes.Length > Limit)
            throw new InvalidDataException("Save file is empty or exceeds 8 MiB.");
    }

    private static SaveDocument DecodeOwned(byte[] bytes, string extension, string? originalPath = null)
    {
        CheckLength(bytes);
        bool hadBom = bytes.AsSpan().StartsWith(Bom);
        var body = bytes.AsSpan(hadBom ? Bom.Length : 0);
        SaveDocument Checked(SaveFormat format, string json, bool bom)
        {
            Validate(json);
            return new SaveDocument(format, json, extension, bom, bytes, originalPath);
        }

        // A BOM marks UTF-16 explicitly; never guess across arbitrary binary data.
        if (bytes.AsSpan().StartsWith(Utf16Le.Preamble))
            return Checked(SaveFormat.JsonUtf16Le, Utf16Le.GetString(bytes.AsSpan(2)), true);
        if (bytes.AsSpan().StartsWith(Utf16Be.Preamble))
            return Checked(SaveFormat.JsonUtf16Be, Utf16Be.GetString(bytes.AsSpan(2)), true);

        // These are static codecs only. Never let a filename invoke an object deserializer.
        if (bytes.Length >= 3 && bytes[0] == 0x1f && bytes[1] == 0x8b)
        {
            var jsonBytes = DecodeGzip(bytes);
            bool jsonBom = jsonBytes.AsSpan().StartsWith(Bom);
            return Checked(SaveFormat.GzipJson, Utf8.GetString(jsonBytes.AsSpan(jsonBom ? Bom.Length : 0)), jsonBom);
        }

        string? text;
        try { text = Utf8.GetString(body); }
        catch (DecoderFallbackException) { text = null; }
        if (text is not null)
        {
            var lead = TrimJsonWhitespace(text.AsSpan());
            bool knownJson = extension.ToLowerInvariant() is ".json" or ".sav" or ".save";
            bool likelyJson = !lead.IsEmpty && (lead[0] is '{' or '[' || knownJson && "0123456789-\"tfn".Contains(lead[0]));
            if (likelyJson)
            {
                try { return Checked(SaveFormat.Json, text, hadBom); }
                catch (JsonException) when (LooksLikeMv(text)) { /* Try the validated compression codec next. */ }
            }
        }

        bool mzTextHeader = text is { Length: >= 6 } && text[0] <= 255 && text[1] <= 255 &&
            IsZlibHeader((byte)text[0], (byte)text[1]);
        if (IsZlib(body) || mzTextHeader)
        {
            // MZ's standard file can start with ordinary zlib header bytes even though
            // following high bytes are represented as two UTF-8 bytes. Validate both.
            if (mzTextHeader && TryDecodeMzText(text!, out var decoded))
                return Checked(SaveFormat.RpgMakerMzText, decoded, hadBom);
            return Checked(SaveFormat.RpgMakerMzBinary, DecodeMzZlib(bytes), false);
        }

        if (text is not null && LooksLikeMv(text))
        {
            var buffer = new byte[bytes.Length];
            if (Convert.TryFromBase64String(text.Trim(), buffer, out int count))
            {
                var decodedBytes = buffer.AsSpan(0, count);
                var content = decodedBytes.TrimStart((byte)' ');
                if (!content.IsEmpty && (content[0] == '{' || content[0] == '[' || content[0] is 9 or 10 or 13))
                {
                    try
                    {
                        var inner = Utf8.GetString(decodedBytes);
                        if (inner.TrimStart().StartsWith('{') || inner.TrimStart().StartsWith('['))
                            return Checked(SaveFormat.Base64Json, inner, hadBom);
                    }
                    catch (Exception ex) when (ex is DecoderFallbackException or JsonException or InvalidDataException) { }
                }
            }
            try { return Checked(SaveFormat.RpgMakerMv, LzString.Decode(text.Trim(), Limit), hadBom); }
            catch (Exception ex) when (ex is InvalidDataException || ex is JsonException || ex is DecoderFallbackException)
            {
                if (extension.Equals(".rpgsave", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("This is not a valid or supported RPG Maker MV save.", ex);
            }
        }
        throw new InvalidDataException("Unrecognized save data. Supports Base64 JSON, UTF-8 or BOM-marked UTF-16 JSON, GZip JSON, and standard RPG Maker MV/MZ saves.");
    }

    private static ReadOnlySpan<char> TrimJsonWhitespace(ReadOnlySpan<char> text)
    {
        int i = 0;
        while (i < text.Length && text[i] is ' ' or '\t' or '\r' or '\n') i++;
        return text[i..];
    }

    private static bool LooksLikeMv(string text)
    {
        var trimmed = text.AsSpan().Trim();
        if (trimmed.Length < 4 || (trimmed.Length & 3) != 0) return false;
        int padding = 0;
        for (int i = trimmed.Length - 1; i >= 0 && trimmed[i] == '='; i--)
            if (++padding > 3) return false;
        foreach (var ch in trimmed[..(trimmed.Length - padding)])
            if (!(char.IsAsciiLetterOrDigit(ch) || ch is '+' or '/')) return false;
        return true;
    }

    public byte[] Encode(string edited)
    {
        Validate(edited);
        var payload = Utf8.GetBytes(edited);
        byte[] packed;
        switch (Format)
        {
            case SaveFormat.Base64Json:
                packed = Utf8.GetBytes(Convert.ToBase64String(payload));
                break;
            case SaveFormat.Json:
                packed = payload;
                break;
            case SaveFormat.JsonUtf16Le:
                packed = [.. Utf16Le.GetPreamble(), .. Utf16Le.GetBytes(edited)];
                break;
            case SaveFormat.JsonUtf16Be:
                packed = [.. Utf16Be.GetPreamble(), .. Utf16Be.GetBytes(edited)];
                break;
            case SaveFormat.GzipJson:
                using (var output = new MemoryStream())
                {
                    using (var z = new GZipStream(output, CompressionLevel.Fastest, true))
                    {
                        if (HadBom) z.Write(Bom);
                        z.Write(payload);
                    }
                    packed = output.ToArray();
                }
                break;
            case SaveFormat.RpgMakerMv:
                packed = Utf8.GetBytes(LzString.Encode(edited));
                break;
            case SaveFormat.RpgMakerMzText:
            case SaveFormat.RpgMakerMzBinary:
                using (var output = new MemoryStream())
                {
                    using (var z = new ZLibStream(output, CompressionLevel.Fastest, true))
                        z.Write(payload);
                    packed = output.ToArray();
                }
                if (Format == SaveFormat.RpgMakerMzText)
                    packed = Utf8.GetBytes(Encoding.Latin1.GetString(packed));
                break;
            default:
                throw new InvalidOperationException("Unknown save format.");
        }
        if (HadBom && Format is (SaveFormat.Base64Json or SaveFormat.Json or SaveFormat.RpgMakerMv or SaveFormat.RpgMakerMzText))
            packed = [.. Bom, .. packed];
        if (packed.Length > Limit)
            throw new InvalidDataException("Encoded save exceeds 8 MiB.");
        return packed;
    }

    public void WriteCopy(string path, string edited)
    {
        var full = CheckDestination(path);
        var output = Encode(edited);
        var reopened = DecodeOwned(output, Extension);
        if (reopened.Format != Format || reopened.Json != edited)
            throw new InvalidDataException("The edited data cannot be reopened in the original format.");
        WriteNew(full, output);
    }

    // Always use the bytes actually opened, even if the source was changed or removed later.
    public void ExportBackup(string path)
    {
        var full = CheckDestination(path);
        WriteNew(full, openingBytes);
    }

    private string CheckDestination(string path)
    {
        var full = Path.GetFullPath(path);
        if (!string.Equals(Path.GetExtension(full), Extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(Extension.Length == 0 ? "Keep the original file without an extension." : "Keep the original file extension (" + Extension + ").");
        if (originalPath is not null && string.Equals(full, originalPath,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new IOException("Choose a different path from the opened source.");
        if (File.Exists(full) || Directory.Exists(full))
            throw new IOException("That path already exists. Choose a new filename; Save Lantern never overwrites.");
        return full;
    }

    private static void WriteNew(string full, byte[] bytes)
    {
        string temp = Path.Combine(Path.GetDirectoryName(full)!, ".savelantern-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool created = false;
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                stream.Write(bytes);
                stream.Flush(true);
            }
            File.Move(temp, full, overwrite: false);
            created = false;
        }
        finally
        {
            if (created)
            {
                try { File.Delete(temp); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    public static void Validate(string text)
    {
        if (Utf8.GetByteCount(text) > Limit)
            throw new InvalidDataException("Decoded save exceeds 8 MiB.");
        using var doc = JsonDocument.Parse(text, Options);
        RejectDuplicateKeys(doc.RootElement);
    }

    private static void RejectDuplicateKeys(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var prop in value.EnumerateObject())
            {
                if (!keys.Add(prop.Name))
                    throw new InvalidDataException("JSON contains duplicate object keys. Edit those manually before saving.");
                RejectDuplicateKeys(prop.Value);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (var child in value.EnumerateArray()) RejectDuplicateKeys(child);
    }

    private static bool TryDecodeMzText(string packed, out string text)
    {
        text = "";
        try
        {
            if (packed.Any(ch => ch > 255)) return false;
            text = DecodeMzZlib(Encoding.Latin1.GetBytes(packed));
            return true;
        }
        catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is DecoderFallbackException)
        {
            return false;
        }
    }

    private static string DecodeMzZlib(byte[] payload)
    {
        if (!IsZlib(payload))
            throw new InvalidDataException("Unsupported RPG Maker MZ zlib header.");
        using var z = new ZLibStream(new MemoryStream(payload), CompressionMode.Decompress);
        var bytes = ReadBounded(z, "Decoded save");
        // ZLibStream may accept truncation; the specified Adler-32 trailer must exist and match.
        if (System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(payload.AsSpan(payload.Length - 4))
            != Adler32(bytes))
            throw new InvalidDataException("RPG Maker MZ checksum did not match.");
        return Utf8.GetString(bytes);
    }

    private static bool IsZlib(ReadOnlySpan<byte> bytes) => bytes.Length >= 6 && IsZlibHeader(bytes[0], bytes[1]);

    private static bool IsZlibHeader(byte first, byte second) =>
        (first & 15) == 8 && (first >> 4) <= 7 && (second & 32) == 0 && (first * 256 + second) % 31 == 0;

    private static byte[] DecodeGzip(byte[] bytes)
    {
        if (bytes.Length < 18 || bytes[2] != 8 || (bytes[3] & 0xe0) != 0)
            throw new InvalidDataException("Unsupported or damaged GZip header.");
        using var z = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
        var decoded = ReadBounded(z, "Decoded save");
        var tail = bytes.AsSpan(bytes.Length - 8);
        var crc = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(tail);
        var size = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(tail[4..]);
        if (size != (uint)decoded.Length || crc != ComputeCrc(decoded))
            throw new InvalidDataException("GZip JSON checksum or size did not match.");
        return decoded;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint index = 0; index < table.Length; index++)
        {
            uint value = index;
            for (var bit = 0; bit < 8; bit++)
                value = (value & 1) != 0 ? 0xedb88320u ^ (value >> 1) : value >> 1;
            table[index] = value;
        }
        return table;
    }

    private static uint ComputeCrc(byte[] bytes)
    {
        uint crc = uint.MaxValue;
        foreach (var b in bytes) crc = CrcTable[(crc ^ b) & 255] ^ (crc >> 8);
        return ~crc;
    }

    private static uint Adler32(byte[] bytes)
    {
        uint a = 1, b = 0;
        foreach (var value in bytes)
        {
            a = (a + value) % 65521;
            b = (b + a) % 65521;
        }
        return (b << 16) | a;
    }

    private static byte[] ReadBounded(Stream stream, string label)
    {
        using var output = new MemoryStream();
        var buffer = new byte[65536];
        for (int n; (n = stream.Read(buffer)) > 0;)
        {
            if (output.Length + n > Limit)
                throw new InvalidDataException(label + " exceeds 8 MiB.");
            output.Write(buffer, 0, n);
        }
        return output.ToArray();
    }
}
