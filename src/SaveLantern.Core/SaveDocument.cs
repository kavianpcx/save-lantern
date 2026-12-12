using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace SaveLantern.Core;

public enum SaveFormat { Json, RpgMakerMzText, RpgMakerMzBinary, RpgMakerMv }

public sealed record SaveDocument(SaveFormat Format, string Json, string Extension, bool HadBom)
{
    public const int Limit = 8 * 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly byte[] Bom = [0xef, 0xbb, 0xbf];
    private static readonly JsonDocumentOptions Options = new() { MaxDepth = 128 };

    public static string Describe(SaveFormat fmt) => fmt switch
    {
        SaveFormat.Json => "Plain JSON",
        SaveFormat.RpgMakerMzText => "RPG Maker MZ · UTF-8 byte string",
        SaveFormat.RpgMakerMzBinary => "RPG Maker MZ · binary zlib",
        SaveFormat.RpgMakerMv => "RPG Maker MV · LZ-String",
        _ => throw new ArgumentOutOfRangeException(nameof(fmt))
    };

    public static SaveDocument Load(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var original = ReadBounded(stream, "Save file");
        return Decode(original, Path.GetExtension(path));
    }

    public static SaveDocument Decode(byte[] bytes, string extension)
    {
        if (bytes.Length == 0 || bytes.Length > Limit)
            throw new InvalidDataException("Save file is empty or exceeds 8 MiB.");
        var ext = extension.ToLowerInvariant();
        bool hadBom = bytes.AsSpan().StartsWith(Bom);
        string text;
        SaveFormat format;
        switch (ext)
        {
            case ".rmmzsave":
                // MZ's standard file can start with ordinary zlib header bytes even though
                // following high bytes are represented as two UTF-8 bytes. Validate both.
                if (TryDecodeMzText(bytes, hadBom, out var decoded))
                {
                    format = SaveFormat.RpgMakerMzText;
                    text = decoded;
                }
                else
                {
                    format = SaveFormat.RpgMakerMzBinary;
                    text = DecodeMzZlib(bytes);
                }
                break;
            case ".rpgsave":
                format = SaveFormat.RpgMakerMv;
                text = LzString.Decode(Utf8.GetString(bytes.AsSpan(hadBom ? 3 : 0)).Trim(), Limit);
                break;
            case ".json":
            case ".save":
            case ".sav":
                format = SaveFormat.Json;
                text = Utf8.GetString(bytes.AsSpan(hadBom ? 3 : 0));
                break;
            default:
                throw new InvalidDataException("Unsupported extension. Open JSON, .save/.sav containing JSON, .rpgsave, or .rmmzsave.");
        }
        Validate(text);
        return new SaveDocument(format, text, ext, hadBom);
    }

    public byte[] Encode(string edited)
    {
        Validate(edited);
        var payload = Utf8.GetBytes(edited);
        byte[] packed;
        switch (Format)
        {
            case SaveFormat.Json:
                packed = payload;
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
        if (HadBom && Format != SaveFormat.RpgMakerMzBinary)
            packed = [.. Bom, .. packed];
        if (packed.Length > Limit)
            throw new InvalidDataException("Encoded save exceeds 8 MiB.");
        return packed;
    }

    public void WriteCopy(string path, string edited)
    {
        if (!string.Equals(Path.GetExtension(path), Extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Keep the original file extension (" + Extension + ").");
        if (File.Exists(path) || Directory.Exists(path))
            throw new IOException("That path already exists. Choose a new filename; Save Copy never overwrites.");
        var bytes = Encode(edited);
        var full = Path.GetFullPath(path);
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

    private static bool TryDecodeMzText(byte[] bytes, bool hadBom, out string text)
    {
        text = "";
        try
        {
            var packed = Utf8.GetString(bytes.AsSpan(hadBom ? 3 : 0));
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

    private static bool IsZlib(byte[] bytes) => bytes.Length >= 6 &&
        (bytes[0] & 15) == 8 && (bytes[0] >> 4) <= 7 && (bytes[1] & 32) == 0 &&
        (bytes[0] * 256 + bytes[1]) % 31 == 0;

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
