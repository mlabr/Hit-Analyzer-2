using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace HitAnalyzer2.Services.Audio
{
    internal static class AudioSamples
    {
        internal static string GetLanguageCode(string requestedLanguage, IEnumerable<string>? loadedSamples = null)
        {
            var directory = Path.Combine(AppContext.BaseDirectory, "Data", "Audio");
            var samples = (loadedSamples ?? Directory.EnumerateFiles(directory, "*.wav", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(directory, path).Replace(Path.DirectorySeparatorChar, '/')))
                .ToHashSet(StringComparer.Ordinal);
            var english = samples.Where(name => name.StartsWith("en/", StringComparison.Ordinal)).ToArray();
            return english.Length > 0 && english.All(name => samples.Contains($"{requestedLanguage}/{name[3..]}"))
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
