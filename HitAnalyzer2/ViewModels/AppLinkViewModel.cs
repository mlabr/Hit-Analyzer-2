using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HitAnalyzer2.Models;
using HitAnalyzer2.Services.AppLink;
using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace HitAnalyzer2.ViewModels
{
    public partial class AppLinkViewModel : ViewModelBase
    {
        private readonly AppLinkService _appLinkService = new();
        private readonly HipListener _listener;
        private readonly ObservableCollection<string> _traffic = new();
        private const int TrafficCapacity = 500;
        private const int MaxPayloadLength = 1024;
        public ReadOnlyObservableCollection<string> Traffic { get; }

        [ObservableProperty] private bool _isEnabled;
        [ObservableProperty] private bool _showAdvanced;
        [ObservableProperty] private string? _receivePort;
        [ObservableProperty] private string? _destinationPort;
        [ObservableProperty] private string? _localAddress;
        [ObservableProperty] private string? _destinationAddress;
        [ObservableProperty] private string? _sid;
        [ObservableProperty] private string? _receiveStatus;

        internal AppLinkViewModel(AppLinkSettings settings, Action<long> onTrigger)
        {
            Traffic = new(_traffic);
            _listener = new HipListener(onTrigger, message => LogTraffic("RECEIVED", message));
            _isEnabled = settings.IsEnabled;
            ReceivePort = settings.ReceivePort.ToString(CultureInfo.InvariantCulture);
            DestinationPort = settings.DestinationPort.ToString(CultureInfo.InvariantCulture);
            LocalAddress = settings.LocalAddress;
            DestinationAddress = settings.DestinationAddress;
            Sid = settings.Sid;
        }

        partial void OnIsEnabledChanged(bool value) => ConfigureListener();

        internal void ConfigureListener()
        {
            ReceiveStatus = null;
            if (!IsEnabled)
            {
                StopListening();
                return;
            }

            if (!IPAddress.TryParse(LocalAddress?.Trim(), out var address) ||
                !int.TryParse(ReceivePort, NumberStyles.None, CultureInfo.InvariantCulture, out var port) ||
                port is < 1 or > 65535)
            {
                StopListening();
                ReceiveStatus = "Invalid HIP receive address or port.";
                return;
            }

            _listener.Configure(new IPEndPoint(address, port),
                ex => ReceiveStatus = $"Could not receive HIP messages. {ex.Message}");
        }

        internal void StopListening() => _listener.Dispose();

        internal void SimulateTrigger() => _listener.SimulateTrigger();

        partial void OnSidChanged(string? value)
        {
            if (value is { Length: 8 } && value.All(char.IsAsciiDigit))
                HipMessages.Sid = value;
        }

        internal AppLinkSettings GetConfiguration()
        {
            return new AppLinkSettings
            {
                IsEnabled = IsEnabled,
                ReceivePort = ParsePort(ReceivePort, "Receive port"),
                DestinationPort = ParsePort(DestinationPort, "Destination port"),
                LocalAddress = ParseAddress(LocalAddress, "Local IP address"),
                DestinationAddress = ParseAddress(DestinationAddress, "Destination IP address"),
                Sid = ParseSid()
            };
        }

        [RelayCommand]
        private Task SendTestAsync() => SendAsync(HipMessages.GetTest());

        internal Task SendMonoscopeHitAsync(Position? position) =>
            SendAsync(position is null
                ? HipMessages.GetMonoscopeOutOfRange()
                : HipMessages.GetMonoscopeHit(position.X, position.Y));

        private async Task SendAsync(string message)
        {
            if (!IsEnabled)
                return;

            try
            {
                var settings = GetConfiguration();
                await _appLinkService.SendAsync(settings, message);
                LogTraffic("SENT", message);
            }
            catch (Exception ex) when (ex is JsonException or SocketException)
            {
                LogTraffic("ERROR", ex.Message);
            }
        }

        private void LogTraffic(string direction, string message)
        {
            if (message.Length > MaxPayloadLength)
                message = message[..MaxPayloadLength] + "…";

            var display = new StringBuilder(message.Length);
            foreach (char character in message)
            {
                if (char.IsControl(character))
                    display.Append($"\\u{(int)character:X4}");
                else
                    display.Append(character);
            }
            if (_traffic.Count == TrafficCapacity)
                _traffic.RemoveAt(0);
            _traffic.Add(FormattableString.Invariant($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {direction,-8}  {display}"));
        }

        private static int ParsePort(string? value, string label)
        {
            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var port) ||
                port is < 1 or > 65535)
                throw new JsonException($"{label} must be between 1 and 65535.");

            return port;
        }

        private static string ParseAddress(string? value, string label)
        {
            if (!IPAddress.TryParse(value?.Trim(), out var address))
                throw new JsonException($"{label} must be a valid IP address.");

            return address.ToString();
        }

        private string ParseSid()
        {
            if (Sid is not { Length: 8 } sid || !sid.All(char.IsAsciiDigit))
                throw new JsonException("SID must contain exactly eight digits.");

            return sid;
        }
    }
}
