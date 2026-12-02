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
    Scalar Mean, Scalar Cep50, Scalar Smallest)
{
    internal static PreviewPalette Light { get; private set; } = null!;
    internal static PreviewPalette Dark { get; private set; } = null!;
    internal static Scalar AimPosition { get; private set; }
    internal static Scalar LaserPosition { get; private set; }
    internal static Scalar Before { get; private set; }
    internal static Scalar After { get; private set; }

    internal static void Initialize(Application application)
    {
        Light = Read(ThemeVariant.Light);
        Dark = Read(ThemeVariant.Dark);
        AimPosition = Color("AimPositionColor", ThemeVariant.Light);
        LaserPosition = Color("LaserPositionColor", ThemeVariant.Light);
        Before = Color("AimPathBeforeColor", ThemeVariant.Light);
        After = Color("AimPathAfterColor", ThemeVariant.Light);

        PreviewPalette Read(ThemeVariant theme) => new(
            Color("PreviewBackgroundColor", theme), Color("PreviewPaperColor", theme),
            Color("PreviewOutlineColor", theme), Color("PreviewMarkedAreaColor", theme),
            Color("PreviewInnerOutlineColor", theme), Color("PreviewTextColor", theme),
            Color("PreviewHitColor", theme), Color("PreviewHitOutlineColor", theme),
            Brush("MeanHitGroupBrush", theme), Brush("Cep50Brush", theme), Brush("SmallestHitGroupBrush", theme));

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
