using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace DRNumber;

static class JsonCodec
{
    internal static T ReadLegacy<T,TBits>(ref Utf8JsonReader reader, JsonSerializerOptions options,
        Func<TBits,T> fromBits)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        string preferred = options.PropertyNamingPolicy?.ConvertName("Bits") ?? "Bits";
        JsonElement bits = default;
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (!property.Name.Equals(preferred, StringComparison.OrdinalIgnoreCase) &&
                !property.Name.Equals("Bits", StringComparison.OrdinalIgnoreCase)) continue;
            if (bits.ValueKind != JsonValueKind.Undefined) throw new JsonException("Duplicate DRNumber Bits property.");
            bits = property.Value;
        }
        if (bits.ValueKind != JsonValueKind.Number)
            throw new JsonException("Expected numeric Bits in a legacy DRNumber object.");
        try
        {
            // Direct converter calls can pass mutable options. Retain the serializer's
            // default resolver and freezing behavior in reflection-enabled applications.
            if (!options.IsReadOnly)
            {
                if (JsonSerializer.IsReflectionEnabledByDefault)
                    return fromBits(DeserializeWithDefaultResolver<TBits>(bits, options));

                options.MakeReadOnly();
            }
            var metadata = (JsonTypeInfo<TBits>)options.GetTypeInfo(typeof(TBits));
            return fromBits(bits.Deserialize(metadata)!);
        }
        catch (ArgumentException e) { throw new JsonException("Reserved DRNumber encoding.", e); }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The original reflection path is reached only when System.Text.Json enables reflection.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "Reflection-disabled consumers use the resolved JsonTypeInfo instead.")]
    private static TBits DeserializeWithDefaultResolver<TBits>(JsonElement bits, JsonSerializerOptions options) =>
        bits.Deserialize<TBits>(options)!;

    internal static T Read<T>(ref Utf8JsonReader reader) where T : ISpanParsable<T>
    {
        // A short contiguous token has at most as many UTF-16 code
        // units as input bytes, including escaped strings.
        if (!reader.HasValueSequence && reader.ValueSpan.Length <= 128 &&
            reader.TokenType is JsonTokenType.String or JsonTokenType.PropertyName or JsonTokenType.Number)
        {
            Span<char> buffer = stackalloc char[128];
            int length;
            if (reader.TokenType == JsonTokenType.Number)
            {
                // A JSON number token contains only ASCII by construction.
                ReadOnlySpan<byte> bytes = reader.ValueSpan;
                length = bytes.Length;
                for (int i = 0; i < length; i++)
                    buffer[i] = (char)bytes[i];
            }
            else
                length = reader.CopyString(buffer);
            if (T.TryParse(buffer[..length], CultureInfo.InvariantCulture, out var compact))
            {
                ResearchTrace.Mark("json-span");
                return compact;
            }
            throw new JsonException("Invalid or out-of-range DRNumber value.");
        }

        ResearchTrace.Mark("json-string");
        string? text = reader.TokenType switch
        {
            JsonTokenType.String or JsonTokenType.PropertyName => reader.GetString(),
            JsonTokenType.Number when reader.HasValueSequence => Encoding.UTF8.GetString(reader.ValueSequence.ToArray()),
            JsonTokenType.Number => Encoding.UTF8.GetString(reader.ValueSpan),
            _ => throw new JsonException("Expected a DRNumber string or a finite JSON number.")
        };
        return T.TryParse(text, CultureInfo.InvariantCulture, out var result) ? result :
            throw new JsonException("Invalid or out-of-range DRNumber value.");
    }
    internal static void WriteRaw(Utf8JsonWriter writer, UInt128 bits, int bytes, bool property = false)
    {
        Span<byte> text = stackalloc byte[34];
        text[0] = (byte)'0';
        text[1] = (byte)'x';
        ReadOnlySpan<byte> hex = "0123456789ABCDEF"u8;
        int length = 2 + 2 * bytes;
        ulong low = (ulong)bits;
        for (int i = length - 1; i >= length - 16; i--)
        {
            text[i] = hex[(int)(low & 15)];
            low >>= 4;
        }
        if (bytes == 16)
        {
            ulong high = (ulong)(bits >> 64);
            for (int i = 17; i >= 2; i--)
            {
                text[i] = hex[(int)(high & 15)];
                high >>= 4;
            }
        }
        var word = text[..length];
        if (property)
            writer.WritePropertyName(word);
        else
            writer.WriteStringValue(word);
    }
}

/// <summary>Converts between JSON tokens and DRNumber64 values.</summary>
public sealed class DRNumber64JsonConverter : JsonConverter<DRNumber64>
{
    /// <summary>Reads a number, a raw hexadecimal word, or a supported legacy object.</summary>
    public override DRNumber64 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.StartObject
            ? JsonCodec.ReadLegacy<DRNumber64,ulong>(ref reader, options, DRNumber64.FromBits)
            : JsonCodec.Read<DRNumber64>(ref reader);

    /// <summary>Reads an encoded number used as a JSON property name.</summary>
    public override DRNumber64 ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert,
        JsonSerializerOptions options) => JsonCodec.Read<DRNumber64>(ref reader);

    /// <summary>Writes the stored word as a hexadecimal JSON string.</summary>
    public override void Write(Utf8JsonWriter writer, DRNumber64 value, JsonSerializerOptions options) =>
        JsonCodec.WriteRaw(writer, value.Bits, DRNumber64.ByteSize);

    /// <summary>Writes the stored word as a hexadecimal JSON property name.</summary>
    public override void WriteAsPropertyName(Utf8JsonWriter writer, DRNumber64 value, JsonSerializerOptions options) =>
        JsonCodec.WriteRaw(writer, value.Bits, DRNumber64.ByteSize, property: true);
}

/// <summary>Converts between JSON tokens and DRNumber128 values.</summary>
public sealed class DRNumber128JsonConverter : JsonConverter<DRNumber128>
{
    /// <summary>Reads a number, a raw hexadecimal word, or a supported legacy object.</summary>
    public override DRNumber128 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.StartObject
            ? JsonCodec.ReadLegacy<DRNumber128,UInt128>(ref reader, options, DRNumber128.FromBits)
            : JsonCodec.Read<DRNumber128>(ref reader);

    /// <summary>Reads an encoded number used as a JSON property name.</summary>
    public override DRNumber128 ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert,
        JsonSerializerOptions options) => JsonCodec.Read<DRNumber128>(ref reader);

    /// <summary>Writes the stored word as a hexadecimal JSON string.</summary>
    public override void Write(Utf8JsonWriter writer, DRNumber128 value, JsonSerializerOptions options) =>
        JsonCodec.WriteRaw(writer, value.Bits, DRNumber128.ByteSize);

    /// <summary>Writes the stored word as a hexadecimal JSON property name.</summary>
    public override void WriteAsPropertyName(Utf8JsonWriter writer, DRNumber128 value, JsonSerializerOptions options) =>
        JsonCodec.WriteRaw(writer, value.Bits, DRNumber128.ByteSize, property: true);
}
