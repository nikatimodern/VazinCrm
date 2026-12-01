#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CRM.EndPoint.FrontEnd.Models.Access;

/// <summary>Response-only decoration: preserves legacy row fields and adds server-computed capabilities.</summary>
public static class CapabilityRows
{
    public static IEnumerable<CapabilityRow<T>> Attach<T>(IEnumerable<T> rows, Func<T, object?> capabilities) =>
        rows.Select(row => new CapabilityRow<T>(row, capabilities(row) ?? new Dictionary<string, bool>()));
}

[JsonConverter(typeof(CapabilityRowConverterFactory))]
public sealed record CapabilityRow<T>(T Record, object Capabilities);

public sealed class CapabilityRowConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(CapabilityRow<>);
    public override JsonConverter CreateConverter(Type type, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(CapabilityRowConverter<>).MakeGenericType(type.GetGenericArguments()[0]))!;

    private sealed class CapabilityRowConverter<T> : JsonConverter<CapabilityRow<T>>
    {
        public override CapabilityRow<T> Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
            throw new NotSupportedException("Capability rows are output models.");
        public override void Write(Utf8JsonWriter writer, CapabilityRow<T> value, JsonSerializerOptions options)
        {
            // Serialize the original row with its existing naming, ignore and cycle rules.
            // No entity is mutated and no database/navigation property is added for UI metadata.
            var record = JsonSerializer.SerializeToElement(value.Record, options);
            writer.WriteStartObject();
            foreach (var property in record.EnumerateObject())
                if (property.Name != "capabilities") property.WriteTo(writer);
            writer.WritePropertyName("capabilities");
            JsonSerializer.Serialize(writer, value.Capabilities, options);
            writer.WriteEndObject();
        }
    }
}
