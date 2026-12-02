using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace HitAnalyzer2.Services.AppLink
{
    // Started, stopped and used from the UI thread.
    internal sealed class HipListener(Action<long> onTrigger) : IDisposable
    {
        private readonly Dictionary<string, ulong> _lastTriggerIds = new(StringComparer.Ordinal);
        private UdpClient? _client;
        private IPEndPoint? _endpoint;
        private ulong _testTriggerId;
        private ulong _lastTestTriggerId;

        internal void Configure(IPEndPoint? endpoint, Action<SocketException> onError)
        {
            if (Equals(_endpoint, endpoint))
                return;

            Dispose();
            if (endpoint is null)
                return;

            try
            {
                var client = new UdpClient(endpoint);
                _client = client;
                _endpoint = endpoint;
                _ = ReceiveAsync(client, onError);
            }
            catch (SocketException ex)
            {
                onError(ex);
            }
        }

        internal void SimulateTrigger() =>
            HandleMessage(FormattableString.Invariant($"HA-0401-00000000-{++_testTriggerId}"), isTest: true);

        private async Task ReceiveAsync(UdpClient client, Action<SocketException> onError)
        {
            try
            {
                while (ReferenceEquals(_client, client))
                {
                    var datagram = await client.ReceiveAsync();
                    if (ReferenceEquals(_client, client) && datagram.Buffer.Length is >= 18 and <= 37)
                        HandleMessage(Encoding.ASCII.GetString(datagram.Buffer), isTest: false);
                }
            }
            catch (ObjectDisposedException) when (!ReferenceEquals(_client, client))
            {
            }
            catch (SocketException ex)
            {
                if (ReferenceEquals(_client, client))
                {
                    Dispose();
                    onError(ex);
                }
            }
        }

        private void HandleMessage(string message, bool isTest)
        {
            Console.WriteLine(message);
            const string prefix = "HA-0401-";
            if (message.Length is < 18 or > 37 ||
                !message.StartsWith(prefix, StringComparison.Ordinal) || message[16] != '-')
                return;

            var sid = message.AsSpan(prefix.Length, 8);
            foreach (char digit in sid)
                if (!char.IsAsciiDigit(digit))
                    return;

            var triggerId = message.AsSpan(17);
            if (triggerId.IndexOfAnyExceptInRange('0', '9') >= 0 ||
                !ulong.TryParse(triggerId, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                return;

            if (isTest)
            {
                if (id <= _lastTestTriggerId)
                    return;
                _lastTestTriggerId = id;
            }
            else
            {
                string sender = sid.ToString();
                if (_lastTriggerIds.TryGetValue(sender, out var previousId) && id <= previousId)
                    return;
                _lastTriggerIds[sender] = id;
            }

            onTrigger(Stopwatch.GetTimestamp());
        }

        public void Dispose()
        {
            var client = _client;
            _client = null;
            _endpoint = null;
            client?.Dispose();
        }
    }
}
