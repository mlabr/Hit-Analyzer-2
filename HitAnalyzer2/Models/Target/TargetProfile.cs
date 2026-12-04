using HitAnalyzer2.Enums;
using System.Text.Json.Serialization;

namespace HitAnalyzer2.Models
{
    internal sealed record TargetProfile
    {
        internal const string DefaultFileName = "air_rifle_cz.json";

        public required string TargetName { get; init; }
        public required TargetTypeEnum TargetType { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public TargetRingModel[]? Rings { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int Width { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int Height { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? MarkedRingPoints { get; init; }
    }
}
