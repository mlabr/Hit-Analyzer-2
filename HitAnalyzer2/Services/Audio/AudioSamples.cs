using System;

namespace HitAnalyzer2.Services.Audio
{
    internal static class AudioSamples
    {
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
