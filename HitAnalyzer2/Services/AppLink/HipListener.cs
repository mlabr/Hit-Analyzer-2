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
    internal sealed class HipListener(Action<long> onTrigger, Action<string, string> onHello) : IDisposable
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
                    if (ReferenceEquals(_client, client) && datagram.Buffer.Length is >= 16 and <= 1024)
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
            if (message.Length < 16 || !message.StartsWith("HA-", StringComparison.Ordinal) ||
                message[7] != '-' || (message.Length > 16 && message[16] != '-'))
                return;

            var sid = message.AsSpan(8, 8);
            if (sid.IndexOfAnyExceptInRange('0', '9') >= 0)
                return;

            var type = message.AsSpan(3, 4);
            if (type.SequenceEqual("0400"))
            {
                onHello("0400", sid.ToString());
                return;
            }

            if (!type.SequenceEqual("0401") || message.Length is < 18 or > 37)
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
