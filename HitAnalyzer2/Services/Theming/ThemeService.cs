using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace HitAnalyzer2.Services.Theming;

internal static class ThemeService
{
    private sealed class ThemeDefinition
    {
        public string Name { get; set; } = "";
        public string Variant { get; set; } = "";
        public Dictionary<string, string> Fluent { get; set; } = new();
        public Dictionary<string, string> Colors { get; set; } = new();
        public Dictionary<string, string> Brushes { get; set; } = new();
    }

    internal static void Initialize(Application application)
    {
        var fluent = new FluentTheme();
        Add("light", ThemeVariant.Light);
        Add("dark", ThemeVariant.Dark);
        application.Styles.Insert(0, fluent);

        void Add(string file, ThemeVariant variant)
        {
            var definition = Load(file, variant.ToString());
            var resources = new ResourceDictionary();
            foreach (var (key, value) in definition.Colors)
                resources[key] = Color.Parse(value);
            foreach (var (key, value) in definition.Brushes)
                resources[key] = new SolidColorBrush(Color.Parse(value));
            application.Resources.ThemeDictionaries[variant] = resources;

            var palette = new ColorPaletteResources();
            foreach (var (key, value) in definition.Fluent)
                typeof(ColorPaletteResources).GetProperty(key)!.SetValue(palette, Color.Parse(value));
            fluent.Palettes[variant] = palette;
        }
    }

    private static ThemeDefinition Load(string file, string variant)
    {
        using var embedded = typeof(ThemeService).Assembly
            .GetManifestResourceStream($"HitAnalyzer2.Data.Themes.{file}.json")
            ?? throw new InvalidOperationException($"Missing built-in theme '{file}'.");
        var defaults = JsonSerializer.Deserialize<ThemeDefinition>(embedded)!;
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "Themes", file + ".json");
        if (!File.Exists(path))
            return defaults;
        try
        {
            using var stream = File.OpenRead(path);
            var custom = JsonSerializer.Deserialize<ThemeDefinition>(stream)
                ?? throw new JsonException("Empty theme.");
            if (custom.Variant != variant)
                throw new JsonException("Incorrect theme variant.");
            // Validate every override before changing defaults, so a broken file is rejected as a whole.
            Validate(custom.Fluent, defaults.Fluent);
            Validate(custom.Colors, defaults.Colors);
            Validate(custom.Brushes, defaults.Brushes);
            Merge(custom.Fluent, defaults.Fluent);
            Merge(custom.Colors, defaults.Colors);
            Merge(custom.Brushes, defaults.Brushes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or FormatException or ArgumentException)
        {
            System.Diagnostics.Trace.WriteLine($"Could not load theme '{path}'; using built-in palette. {ex.Message}");
        }
        return defaults;
    }

    private static void Validate(Dictionary<string, string>? overrides, Dictionary<string, string> defaults)
    {
        if (overrides is null)
            throw new JsonException("Invalid theme section.");
        foreach (var (key, value) in overrides)
        {
            if (!defaults.ContainsKey(key))
                throw new JsonException($"Unknown theme color '{key}'.");
            if (!Color.TryParse(value, out _))
                throw new JsonException($"Invalid theme color '{key}'.");
        }
    }

    private static void Merge(Dictionary<string, string> source, Dictionary<string, string> destination)
    {
        foreach (var (key, value) in source)
            destination[key] = value;
    }
}
