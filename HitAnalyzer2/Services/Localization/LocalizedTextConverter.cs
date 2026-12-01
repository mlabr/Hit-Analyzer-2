using Avalonia;
using Avalonia.Data;
using Avalonia.Data.Converters;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace HitAnalyzer2.Services.Localization
{
    public sealed class LocalizedTextConverter : IMultiValueConverter
    {
        public static LocalizedTextConverter Instance { get; } = new();

        public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
            values.Count > 0 && values[0] is { } value &&
                value != AvaloniaProperty.UnsetValue && value is not BindingNotification
                ? LocalizationService.Current.TranslateDisplay(value.ToString() ?? "")
                : null;
    }
}
