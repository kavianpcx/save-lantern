using System.Text;
using System.Text.Json;

namespace SaveLantern.Core;

public static class JsonEdit
{
    private static readonly JsonDocumentOptions Options = new() { MaxDepth = 128 };

    public static string ReplaceScalar(string document, IReadOnlyList<string> address, string replacement)
    {
        SaveDocument.Validate(document);
        SaveDocument.Validate(replacement);
        using var root = JsonDocument.Parse(document, Options);
        using var next = JsonDocument.Parse(replacement, Options);
        if (!IsScalar(next.RootElement))
            throw new InvalidDataException("A field value must be one JSON string, number, boolean, or null.");
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, MaxDepth = 128 }))
            Write(root.RootElement, writer, address, 0, next.RootElement);
        var text = Encoding.UTF8.GetString(stream.ToArray()) + "\n";
        SaveDocument.Validate(text);
        return text;
    }

    public static bool IsScalar(JsonElement e) => e.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array or JsonValueKind.Undefined);

    private static void Write(JsonElement node, Utf8JsonWriter writer, IReadOnlyList<string> address, int depth, JsonElement value)
    {
        if (depth == address.Count)
        {
            if (!IsScalar(node))
                throw new InvalidDataException("Select a scalar field; edit the raw JSON for containers.");
            value.WriteTo(writer);
            return;
        }
        var part = address[depth];
        if (node.ValueKind == JsonValueKind.Object && node.TryGetProperty(part, out _))
        {
            writer.WriteStartObject();
            foreach (var prop in node.EnumerateObject())
            {
                writer.WritePropertyName(prop.Name);
                if (prop.Name == part) Write(prop.Value, writer, address, depth + 1, value);
                else prop.Value.WriteTo(writer);
            }
            writer.WriteEndObject();
            return;
        }
        if (node.ValueKind == JsonValueKind.Array && int.TryParse(part, out var index)
            && index >= 0 && index < node.GetArrayLength())
        {
            writer.WriteStartArray();
            int i = 0;
            foreach (var item in node.EnumerateArray())
            {
                if (i++ == index) Write(item, writer, address, depth + 1, value);
                else item.WriteTo(writer);
            }
            writer.WriteEndArray();
            return;
        }
        throw new InvalidDataException("That field no longer exists. Validate the JSON and select it again.");
    }
}
