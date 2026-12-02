using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace HitAnalyzer2.Services.Audio
{
    internal static class AudioSamples
    {
        private const string EnglishPrefix = "en/";
        private const string EnglishSuffix = "_en.wav";
        private const string WaveExtension = ".wav";

        private static string LocalizedPath(string name, string language) => $"{language}/{name}_{language}.wav";

        internal static bool IsLocalized(string sample) =>
            sample.StartsWith(EnglishPrefix, StringComparison.Ordinal)
            && sample.EndsWith(WaveExtension, StringComparison.Ordinal);

        internal static string ResolveLocalizedPath(string sample, string language) =>
            LocalizedPath(sample[EnglishPrefix.Length..^WaveExtension.Length], language);

        internal static string GetLanguageCode(string requestedLanguage, IEnumerable<string>? loadedSamples = null)
        {
            var directory = Path.Combine(AppContext.BaseDirectory, "Data", "Audio");
            var samples = (loadedSamples ?? Directory.EnumerateFiles(directory, "*.wav", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(directory, path).Replace(Path.DirectorySeparatorChar, '/')))
                .ToHashSet(StringComparer.Ordinal);
            // Older build outputs may still contain this retired sample.
            var english = samples.Where(name => name != "en/shooting_stop_en.wav"
                && name.StartsWith(EnglishPrefix, StringComparison.Ordinal)
                && name.EndsWith(EnglishSuffix, StringComparison.Ordinal)).ToArray();
            return english.Length > 0 && english.All(name => samples.Contains(
                LocalizedPath(name[EnglishPrefix.Length..^EnglishSuffix.Length], requestedLanguage)))
                ? requestedLanguage : "en";
        }

        internal const string Gunshot = "default_gunshot.wav";
        internal const string SessionStarted = "en/shooting_started.wav";
        internal const string SessionEnded = "en/shooting_ended.wav";
        internal const string Center = "en/center.wav";

        internal static string Score(double points) =>
            FormattableString.Invariant($"en/{points:0}_points.wav");

        internal static string Direction(int sectorCount, int sector) => sectorCount == 8
            ? FormattableString.Invariant($"en/s8d{sector}.wav")
            : FormattableString.Invariant($"en/s12d{sector:00}.wav");
    }
}
