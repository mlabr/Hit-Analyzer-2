using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace HitAnalyzer2.Services.Theming;

public sealed record ThemeOption(string Id, string Name)
{
    public override string ToString() => Name;
}

internal static class ThemeService
{
    private static readonly string[] BuiltInIds = ["light", "dark", "high-contrast-light", "high-contrast-dark"];

    internal static string NormalizeId(string id) => id switch
    {
        "Light" => "light",
        "Dark" => "dark",
        "HighContrastLight" => "high-contrast-light",
        "HighContrastDark" => "high-contrast-dark",
        _ => id
    };

    internal static ThemeOption[] GetOptions()
    {
        var options = new List<ThemeOption> { new("System", "System") };
        var directory = Path.Combine(AppContext.BaseDirectory, "Data", "Themes");
        var files = Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, "*.json").Select(Path.GetFileNameWithoutExtension).OfType<string>()
            : Enumerable.Empty<string>();
        foreach (var id in BuiltInIds.Concat(files.OrderBy(name => name, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.Ordinal))
        {
            if (id == "System")
                continue;
            try
            {
                var definition = Load(id);
                options.Add(new(id, definition.Name));
            }
            catch (Exception ex) when (IsThemeError(ex))
            {
                System.Diagnostics.Trace.WriteLine($"Could not list theme '{id}'. {ex.Message}");
            }
        }
        return options.ToArray();
    }

    private sealed class ThemeDefinition
    {
        public string Name { get; set; } = "";
        public string Variant { get; set; } = "";
        public Dictionary<string, string> Fluent { get; set; } = new();
        public Dictionary<string, string> Colors { get; set; } = new();
        public Dictionary<string, string> Brushes { get; set; } = new();
        public Dictionary<string, double> Typography { get; set; } = new();
        public Dictionary<string, double> Controls { get; set; } = new();
        public Dictionary<string, double> Preview { get; set; } = new();
    }

    private static FluentTheme? _fluent;

    internal static ThemeVariant Initialize(Application application, string selectedId = "System")
    {
        selectedId = NormalizeId(selectedId);
        ThemeDefinition? selected = null;
        if (selectedId != "System")
        {
            try { selected = Load(selectedId); }
            catch (Exception ex) when (IsThemeError(ex))
            {
                System.Diagnostics.Trace.WriteLine($"Could not apply theme '{selectedId}'; using system theme. {ex.Message}");
            }
        }
        var fluent = new FluentTheme();
        Add(selected?.Variant == "Light" ? selected : Load("light"), ThemeVariant.Light);
        Add(selected?.Variant == "Dark" ? selected : Load("dark"), ThemeVariant.Dark);
        if (_fluent is not null)
            application.Styles.Remove(_fluent);
        application.Styles.Insert(0, fluent);
        _fluent = fluent;
        return selected is null ? ThemeVariant.Default
            : selected.Variant == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;

        void Add(ThemeDefinition definition, ThemeVariant variant)
        {
            var resources = new ResourceDictionary();
            foreach (var (key, value) in definition.Colors)
                resources[key] = Color.Parse(value);
            foreach (var (key, value) in definition.Brushes)
                resources[key] = new SolidColorBrush(Color.Parse(value));
            foreach (var (key, value) in definition.Typography)
                resources["Theme" + key] = value;
            foreach (var (key, value) in definition.Controls)
                resources["Theme" + key] = key switch
                {
                    "BorderThickness" => (object)new Thickness(value),
                    "CornerRadius" => new CornerRadius(value),
                    _ => value
                };
            foreach (var (key, value) in definition.Preview)
                resources["Preview" + key] = value;
            application.Resources.ThemeDictionaries[variant] = resources;

            var palette = new ColorPaletteResources();
            foreach (var (key, value) in definition.Fluent)
                typeof(ColorPaletteResources).GetProperty(key)!.SetValue(palette, Color.Parse(value));
            fluent.Palettes[variant] = palette;
        }
    }

    private static bool IsThemeError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or JsonException or FormatException or ArgumentException;

    private static ThemeDefinition Load(string file)
    {
        if (string.IsNullOrWhiteSpace(file) || file.IndexOfAny(['/', '\\', ':']) >= 0 || file is "." or "..")
            throw new JsonException("Invalid theme identifier.");
        var builtIn = BuiltInIds.Contains(file);
        ThemeDefinition? defaults = builtIn ? ReadEmbedded(file) : null;
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "Themes", file + ".json");
        if (!File.Exists(path))
            return defaults ?? throw new FileNotFoundException("Theme file is missing.", path);
        try
        {
            using var stream = File.OpenRead(path);
            var custom = JsonSerializer.Deserialize<ThemeDefinition>(stream)
                ?? throw new JsonException("Empty theme.");
            if (string.IsNullOrWhiteSpace(custom.Name))
                throw new JsonException("Theme name is missing.");
            if (custom.Variant is not ("Light" or "Dark") || (defaults is not null && custom.Variant != defaults.Variant))
                throw new JsonException("Incorrect theme variant.");
            defaults ??= ReadEmbedded(custom.Variant.ToLowerInvariant());
            // Validate every override before changing defaults, so a broken file is rejected as a whole.
            Validate(custom.Fluent, defaults.Fluent);
            Validate(custom.Colors, defaults.Colors);
            var allowedBrushes = new Dictionary<string, string>(defaults.Brushes);
            foreach (var (key, value) in ReadEmbedded("high-contrast-" + custom.Variant.ToLowerInvariant()).Brushes)
                allowedBrushes.TryAdd(key, value);
            Validate(custom.Brushes, allowedBrushes);
            ValidateNumbers(custom.Typography, defaults.Typography, "Typography");
            ValidateNumbers(custom.Controls, defaults.Controls, "Controls");
            ValidateNumbers(custom.Preview, defaults.Preview, "Preview");
            MergeNumbers(custom.Typography, defaults.Typography);
            MergeNumbers(custom.Controls, defaults.Controls);
            MergeNumbers(custom.Preview, defaults.Preview);
            Merge(custom.Fluent, defaults.Fluent);
            Merge(custom.Colors, defaults.Colors);
            Merge(custom.Brushes, defaults.Brushes);
            defaults.Name = custom.Name;
        }
        catch (Exception ex) when (builtIn && IsThemeError(ex))
        {
            System.Diagnostics.Trace.WriteLine($"Could not load theme '{path}'; using built-in palette. {ex.Message}");
        }
        return defaults!;
    }

    private static ThemeDefinition ReadEmbedded(string file)
    {
        using var stream = typeof(ThemeService).Assembly.GetManifestResourceStream($"HitAnalyzer2.Data.Themes.{file}.json")
            ?? throw new InvalidOperationException($"Missing built-in theme '{file}'.");
        return JsonSerializer.Deserialize<ThemeDefinition>(stream)!;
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

    private static void ValidateNumbers(Dictionary<string, double>? values, Dictionary<string, double> defaults, string section)
    {
        if (values is null)
            throw new JsonException($"Invalid theme section '{section}'.");
        foreach (var (key, value) in values)
        {
            var (min, max) = (section, key) switch
            {
                ("Typography", _) => (10d, 48d),
                ("Controls", "BorderThickness") => (0d, 4d),
                ("Controls", "CornerRadius") => (0d, 16d),
                ("Controls", "MinHeight") => (24d, 64d),
                ("Preview", "ScoreTextScale") => (0.5d, 2d),
                _ => (1d, 4d)
            };
            if (!defaults.ContainsKey(key) || !double.IsFinite(value) || value < min || value > max
                || (section == "Preview" && key != "ScoreTextScale" && value != Math.Truncate(value)))
                throw new JsonException($"Invalid theme value '{section}.{key}'.");
        }
    }

    private static void MergeNumbers(Dictionary<string, double> source, Dictionary<string, double> destination)
    {
        foreach (var (key, value) in source)
            destination[key] = value;
    }

    private static void Merge(Dictionary<string, string> source, Dictionary<string, string> destination)
    {
        foreach (var (key, value) in source)
            destination[key] = value;
    }
}
