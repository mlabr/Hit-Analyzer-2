using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HitAnalyzer2.Repository
{
    internal sealed class TriggerTypeJsonConverter : JsonConverter<TriggerTypeEnum>
    {
        private static readonly JsonConverter<TriggerTypeEnum> StandardConverter =
            (JsonConverter<TriggerTypeEnum>)new JsonStringEnumConverter<TriggerTypeEnum>()
                .CreateConverter(typeof(TriggerTypeEnum), JsonSerializerOptions.Default);

        public override TriggerTypeEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String &&
                string.Equals(reader.GetString(), "FirstSpot", StringComparison.OrdinalIgnoreCase))
                return TriggerTypeEnum.InstantSpot;

            return StandardConverter.Read(ref reader, typeToConvert, options);
        }

        public override void Write(Utf8JsonWriter writer, TriggerTypeEnum value, JsonSerializerOptions options) =>
            StandardConverter.Write(writer, value, options);
    }
}
