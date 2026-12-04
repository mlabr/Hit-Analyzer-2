using HitAnalyzer2.Enums;
using HitAnalyzer2.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HitAnalyzer2.Repository
{
    internal sealed class TargetFileRepository(string directory)
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter<TargetTypeEnum>() }
        };

        internal static TargetProfile LoadDefaultProfile()
        {
            using var stream = typeof(TargetFileRepository).Assembly.GetManifestResourceStream(
                $"HitAnalyzer2.Data.Targets.{TargetProfile.DefaultFileName}")
                ?? throw new FileNotFoundException("Missing embedded default target profile.");
            return ReadProfile(stream);
        }

        internal void RestoreMissingProfile(string fileName, TargetProfile profile)
        {
            if (string.IsNullOrWhiteSpace(fileName) || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                fileName.Contains('/') || fileName.Contains('\\') ||
                !string.Equals(Path.GetExtension(fileName), ".json", StringComparison.OrdinalIgnoreCase))
                throw new JsonException("Invalid target profile file name.");

            var path = Path.Combine(directory, fileName);
            if (File.Exists(path))
                return;

            ValidateProfile(profile);
            try
            {
                JsonFile.Write(path, profile, overwrite: false, JsonOptions);
            }
            catch (IOException) when (File.Exists(path))
            {
                // Another instance restored the profile first.
            }
        }

        internal IReadOnlyList<(string FileName, TargetModel Target, TargetProfile Profile)> LoadTargets(out string? loadError)
        {
            loadError = null;
            string[] paths;
            try
            {
                paths = Directory.GetFiles(directory, "*.json");
            }
            catch (DirectoryNotFoundException)
            {
                return [];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                loadError = ex.Message;
                return [];
            }

            Array.Sort(paths, StringComparer.OrdinalIgnoreCase);
            var targets = new List<(string, TargetModel, TargetProfile)>(paths.Length);
            foreach (var path in paths)
            {
                var fileName = Path.GetFileName(path);
                try
                {
                    using var stream = File.OpenRead(path);
                    var data = ReadProfile(stream);
                    var target = data.TargetType == TargetTypeEnum.Monoscope
                        ? new TargetModel
                        {
                            TargetName = data.TargetName,
                            TargetType = data.TargetType,
                            Width = data.Width,
                            Height = data.Height
                        }
                        : new TargetModel
                        {
                            TargetName = data.TargetName,
                            TargetType = data.TargetType,
                            Rings = Array.AsReadOnly(data.Rings!),
                            MarkedRingPoints = data.MarkedRingPoints
                        };
                    targets.Add((fileName, target, data));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    loadError ??= $"Could not load {fileName}. {ex.Message}";
                }
            }

            return targets.AsReadOnly();
        }

        private static TargetProfile ReadProfile(Stream stream)
        {
            var profile = JsonSerializer.Deserialize<TargetProfile>(stream, JsonOptions)
                ?? throw new JsonException("Missing target profile.");
            ValidateProfile(profile);
            return profile;
        }

        private static void ValidateProfile(TargetProfile profile)
        {
            if (string.IsNullOrWhiteSpace(profile.TargetName))
                throw new JsonException("Missing target name.");

            if (profile.TargetType == TargetTypeEnum.Monoscope)
            {
                if (profile.Width <= 0 || profile.Height <= 0)
                    throw new JsonException("Monoscope width and height must be positive pixel dimensions.");
                return;
            }

            if (profile.TargetType is not (TargetTypeEnum.CircleMetric or TargetTypeEnum.CircleImperial) ||
                profile.Rings is not { Length: > 0 } ||
                profile.Rings.Any(ring => ring is null || !double.IsFinite(ring.Diameter) ||
                    ring.Diameter <= 0 || !double.IsFinite(ring.PointValue)))
                throw new JsonException("Invalid circular target.");
        }
    }
}
