using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

internal sealed class BillingDateJsonConverter : JsonConverter<DateOnly>
{
    public override DateOnly Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            if (DateOnly.TryParseExact(reader.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date))
            {
                return date;
            }

            // The old client sent date selections encoded as UTC timestamps.
            if (reader.TryGetDateTimeOffset(out var timestamp))
            {
                return DateOnly.FromDateTime(timestamp.UtcDateTime);
            }
        }

        throw new JsonException("Expected a date in YYYY-MM-DD format.");
    }

    public override void Write(Utf8JsonWriter writer, DateOnly value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
}
