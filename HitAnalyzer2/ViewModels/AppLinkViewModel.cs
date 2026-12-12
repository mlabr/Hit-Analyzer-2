using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HitAnalyzer2.Models;
using HitAnalyzer2.Services.AppLink;
using System;
using System.Collections.Generic;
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
        private sealed record SendConfiguration(AppLinkSettings? Settings, string? Error);
        private volatile SendConfiguration? _sendConfiguration;
        private readonly Queue<string> _traffic = new(TrafficCapacity);
        private const int TrafficCapacity = 500;
        private const int MaxPayloadLength = 1024;
        public string TrafficText => string.Join(Environment.NewLine, _traffic);

        [ObservableProperty] private bool _isEnabled;
        [ObservableProperty] private string? _receivePort;
        [ObservableProperty] private string? _destinationPort;
        [ObservableProperty] private string? _localAddress;
        [ObservableProperty] private string? _destinationAddress;
        [ObservableProperty] private string? _sid;
        [ObservableProperty] private string? _receiveStatus;

        internal AppLinkViewModel(AppLinkSettings settings, Action<long> onTrigger)
        {
            _listener = new HipListener(onTrigger, message => LogTraffic("RECEIVED", message));
            _isEnabled = settings.IsEnabled;
            ReceivePort = settings.ReceivePort.ToString(CultureInfo.InvariantCulture);
            DestinationPort = settings.DestinationPort.ToString(CultureInfo.InvariantCulture);
            LocalAddress = settings.LocalAddress;
            DestinationAddress = settings.DestinationAddress;
            Sid = settings.Sid;
            RefreshSendConfiguration();
            PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(IsEnabled) or nameof(ReceivePort) or nameof(DestinationPort)
                    or nameof(LocalAddress) or nameof(DestinationAddress) or nameof(Sid))
                    RefreshSendConfiguration();
            };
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
        private Task SendTestAsync() => SendAsync(HipMessages.GetTest);

        [RelayCommand]
        private void ClearConsole()
        {
            _traffic.Clear();
            OnPropertyChanged(nameof(TrafficText));
        }

        internal Task SendMonoscopeHitAsync(Position? position) =>
            SendAsync(sid => position is null
                ? HipMessages.GetMonoscopeOutOfRange(sid)
                : HipMessages.GetMonoscopeHit(sid, position.X, position.Y));

        private void RefreshSendConfiguration()
        {
            // Publish a complete snapshot for hits evaluated on the camera thread.
            try
            {
                _sendConfiguration = IsEnabled ? new(GetConfiguration(), null) : null;
            }
            catch (JsonException ex)
            {
                _sendConfiguration = new(null, ex.Message);
            }
        }

        private async Task SendAsync(Func<string, string> createMessage)
        {
            var configuration = _sendConfiguration;
            if (configuration is null)
                return;

            if (configuration.Settings is not { } settings)
            {
                LogSendResult("ERROR", configuration.Error!);
                return;
            }

            string message = createMessage(settings.Sid);
            try
            {
                await _appLinkService.SendAsync(settings, message).ConfigureAwait(false);
                LogSendResult("SENT", message);
            }
            catch (SocketException ex)
            {
                LogSendResult("ERROR", ex.Message);
            }
        }

        private void LogSendResult(string direction, string message)
        {
            var timestamp = DateTime.Now;
            if (Dispatcher.UIThread.CheckAccess())
                LogTraffic(direction, message, timestamp);
            else
                Dispatcher.UIThread.Post(() => LogTraffic(direction, message, timestamp));
        }

        private void LogTraffic(string direction, string message, DateTime? timestamp = null)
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
                _traffic.Dequeue();
            _traffic.Enqueue(FormattableString.Invariant($"{timestamp ?? DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {direction,-8}  {display}"));
            OnPropertyChanged(nameof(TrafficText));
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
