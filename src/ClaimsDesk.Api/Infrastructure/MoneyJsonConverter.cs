using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClaimsDesk.Api.Infrastructure;

/// <summary>Writes money as text with two decimals, so JavaScript never rounds it.</summary>
public sealed class MoneyJsonConverter : JsonConverter<decimal>
{
    public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        throw new NotSupportedException("Requests take money as text and check it with Validator.Money.");

    public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString("0.00", CultureInfo.InvariantCulture));
}
