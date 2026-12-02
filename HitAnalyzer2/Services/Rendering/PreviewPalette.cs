using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using OpenCvSharp;
using System;

namespace HitAnalyzer2.Services.Rendering;

// Immutable snapshots: rendering threads never access Avalonia resources.
internal sealed record PreviewPalette(Scalar Background, Scalar Paper, Scalar Outline,
    Scalar MarkedArea, Scalar InnerOutline, Scalar Text, Scalar Hit, Scalar HitOutline,
    Scalar Mean, Scalar Cep50, Scalar Smallest, int RingThickness, int ScoreTextThickness, double ScoreTextScale)
{
    internal static PreviewPalette Light { get; private set; } = null!;
    internal static PreviewPalette Dark { get; private set; } = null!;
    internal static Scalar AimPosition { get; private set; }
    internal static Scalar LaserPosition { get; private set; }
    internal static Scalar Before { get; private set; }
    internal static Scalar After { get; private set; }

    internal static void Initialize(Application application, ThemeVariant? traceTheme = null)
    {
        Light = Read(ThemeVariant.Light);
        Dark = Read(ThemeVariant.Dark);
        traceTheme ??= ThemeVariant.Light;
        AimPosition = Color("AimPositionColor", traceTheme);
        LaserPosition = Color("LaserPositionColor", traceTheme);
        Before = Color("AimPathBeforeColor", traceTheme);
        After = Color("AimPathAfterColor", traceTheme);

        PreviewPalette Read(ThemeVariant theme) => new(
            Color("PreviewBackgroundColor", theme), Color("PreviewPaperColor", theme),
            Color("PreviewOutlineColor", theme), Color("PreviewMarkedAreaColor", theme),
            Color("PreviewInnerOutlineColor", theme), Color("PreviewTextColor", theme),
            Color("PreviewHitColor", theme), Color("PreviewHitOutlineColor", theme),
            Brush("MeanHitGroupBrush", theme), Brush("Cep50Brush", theme), Brush("SmallestHitGroupBrush", theme),
            (int)Number("PreviewRingThickness", theme), (int)Number("PreviewScoreTextThickness", theme),
            Number("PreviewScoreTextScale", theme));

        double Number(string key, ThemeVariant theme) =>
            application.TryFindResource(key, theme, out var value) && value is double number
                ? number : throw new InvalidOperationException($"Missing theme dimension '{key}'.");

        Scalar Color(string key, ThemeVariant theme) => Convert(
            application.TryFindResource(key, theme, out var value) && value is Color color
                ? color : throw new InvalidOperationException($"Missing theme color '{key}'."));

        Scalar Brush(string key, ThemeVariant theme) => Convert(
            application.TryFindResource(key, theme, out var value) && value is ISolidColorBrush brush
                ? brush.Color : throw new InvalidOperationException($"Missing theme brush '{key}'."));
    }

    // OpenCV uses BGRA, Avalonia uses ARGB.
    private static Scalar Convert(Color color) => new(color.B, color.G, color.R, color.A);
}
