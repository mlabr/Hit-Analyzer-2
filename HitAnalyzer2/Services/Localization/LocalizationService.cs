using Avalonia;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Reflection;

namespace HitAnalyzer2.Services.Localization
{
    public sealed record LanguageOption(string Code, string Name)
    {
        public override string ToString() => Name;
    }

    public sealed class LocalizationService : INotifyPropertyChanged
    {
        public static LocalizationService Current { get; } = new();
        public IReadOnlyList<LanguageOption> Languages { get; } =
            [new("en", "English"), new("cs", "Čeština")];
        private readonly Dictionary<string, string> _english = new();
        private Dictionary<string, string> _translations = new();
        private SettingsService? _settings;
        private LanguageOption _selectedLanguage = new("en", "English");
        public event PropertyChangedEventHandler? PropertyChanged;
        public string? Error { get; private set; }
        public string AudioLanguageText
        {
            get
            {
                var code = Audio.AudioSamples.GetLanguageCode(SelectedLanguage.Code);
                var name = Languages.FirstOrDefault(language => language.Code == code)?.Name ?? code;
                return Translate("Audio language: {0}", $"{name} ({code})");
            }
        }
        public string VersionText => Translate("Version {0}",
            typeof(LocalizationService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion.Split('+')[0].Replace('-', ' ') ?? "");

        public LanguageOption SelectedLanguage
        {
            get => _selectedLanguage;
            set
            {
                if (value is null || value.Code == _selectedLanguage.Code)
                    return;
                try
                {
                    var translations = ReadLanguage(value.Code);
                    _settings?.SaveLanguage(value.Code);
                    ApplyLanguage(value, translations);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    Error = Translate("Could not change language. {0}", ex.Message);
                    PropertyChanged?.Invoke(this, new(nameof(Error)));
                    PropertyChanged?.Invoke(this, new(nameof(SelectedLanguage)));
                }
            }
        }

        internal void Initialize(SettingsService settings)
        {
            _settings = settings;
            foreach (var item in ReadLanguage("en", embeddedOnly: true))
                _english.Add(item.Key, item.Value);
            var language = Languages.FirstOrDefault(item => item.Code == settings.Current.Language) ?? Languages[0];
            try
            {
                ApplyLanguage(language, ReadLanguage(language.Code));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                ApplyLanguage(Languages[0], new(_english));
                Error = $"Could not load language. {ex.Message}";
            }
        }

        private static Dictionary<string, string> ReadLanguage(string code, bool embeddedOnly = false)
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Data", "Languages", code + ".json");
            using var stream = !embeddedOnly && File.Exists(path) ? File.OpenRead(path)
                : typeof(LocalizationService).Assembly.GetManifestResourceStream($"HitAnalyzer2.Data.Languages.{code}.json")
                    ?? throw new FileNotFoundException("Language file is missing.", path);
            using var document = JsonDocument.Parse(stream);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new JsonException("A language file must contain a JSON object.");
            var result = new Dictionary<string, string>();
            Flatten(document.RootElement, "");
            return result;

            void Flatten(JsonElement element, string prefix)
            {
                foreach (var property in element.EnumerateObject())
                {
                    string key = prefix + property.Name;
                    if (property.Value.ValueKind == JsonValueKind.Object)
                        Flatten(property.Value, key + ".");
                    else if (property.Value.ValueKind == JsonValueKind.String)
                    {
                        if (!result.TryAdd(key, property.Value.GetString()!))
                            throw new JsonException($"Duplicate translation for {key}.");
                    }
                    else
                        throw new JsonException($"Invalid translation for {key}.");
                }
            }
        }

        private void ApplyLanguage(LanguageOption language, Dictionary<string, string> translations)
        {
            _selectedLanguage = language;
            _translations = translations;
            Error = null;
            foreach (var item in _english)
                Application.Current!.Resources["L." + item.Key] = translations.GetValueOrDefault(item.Key, item.Value);
            PropertyChanged?.Invoke(this, new(nameof(SelectedLanguage)));
            PropertyChanged?.Invoke(this, new(nameof(Error)));
            PropertyChanged?.Invoke(this, new(nameof(VersionText)));
            PropertyChanged?.Invoke(this, new(nameof(AudioLanguageText)));
        }

        public string Translate(string text, params object[] arguments)
        {
            var match = _english.FirstOrDefault(item => item.Value == text);
            string translated = match.Key is null ? text : _translations.GetValueOrDefault(match.Key, text);
            if (arguments.Length == 0)
                return translated;
            try
            {
                return string.Format(CultureInfo.CurrentCulture, translated, arguments);
            }
            catch (FormatException)
            {
                return string.Format(CultureInfo.CurrentCulture, text, arguments);
            }
        }

        public string TranslateDisplay(string text)
        {
            string translated = Translate(text);
            if (translated != text || SelectedLanguage.Code == "en")
                return translated;
            foreach (var entry in _english.Where(item => item.Value.Contains("{0}")))
            {
                string pattern = "^" + Regex.Escape(entry.Value).Replace(@"\{0}", "(.*)") + "$";
                var match = Regex.Match(text, pattern, RegexOptions.Singleline);
                if (match.Success)
                    return Translate(entry.Value, Translate(match.Groups[1].Value));
            }
            return text;
        }
    }
}
