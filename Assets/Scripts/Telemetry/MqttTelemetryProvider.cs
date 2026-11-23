using System;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WegMotor
{
    // MQTT 3.1.1 over TLS. A clean session subscribes to one exact topic at QoS 0.
    public sealed class MqttTelemetryProvider : RemoteTelemetryProvider
    {
        readonly string host, filter, username, password;
        readonly int port;
        CancellationTokenSource lifetime;
        Task operation;

        public MqttTelemetryProvider(Uri broker, string topic, string username, string password)
        {
            if (broker == null || broker.Scheme != "mqtts" || broker.Host.Length == 0 ||
                broker.UserInfo.Length != 0 || broker.AbsolutePath != "/" && broker.AbsolutePath != "" ||
                broker.Query.Length != 0 || broker.Fragment.Length != 0)
                throw new ArgumentException("Use mqtts://servidor:porta sem credenciais na URL.");
            if (!ValidTopic(topic) || (!string.IsNullOrEmpty(password) && string.IsNullOrEmpty(username)) ||
                (username?.Length ?? 0) > 1024 || (password?.Length ?? 0) > 1024)
                throw new ArgumentException("Informe um tópico exato e credenciais MQTT válidas.");
            host = broker.DnsSafeHost; port = broker.IsDefaultPort || broker.Port < 0 ? 8883 : broker.Port;
            filter = topic; this.username = username; this.password = password;
        }

        protected override void Start(string motorId)
        {
            Dispose();
            string topic = filter.Replace("{motorId}", motorId);
            if (!ValidTopic(topic)) { status = "O identificador não forma um tópico MQTT válido"; return; }
            lifetime = new CancellationTokenSource();
            operation = ConnectLoop(topic, lifetime.Token);
        }

        static bool ValidTopic(string topic) => !string.IsNullOrWhiteSpace(topic) &&
            Encoding.UTF8.GetByteCount(topic) <= 512 && topic.IndexOfAny(new[] { '#', '+', '\0' }) < 0 &&
            !Array.Exists(topic.ToCharArray(), char.IsControl);

        async Task ConnectLoop(string topic, CancellationToken token)
        {
            int delay = 1;
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using var tcp = new TcpClient();
                    using var cancel = token.Register(tcp.Dispose);
                    using var handshake = CancellationTokenSource.CreateLinkedTokenSource(token);
                    handshake.CancelAfter(TimeSpan.FromSeconds(10));
                    using var abortHandshake = handshake.Token.Register(tcp.Dispose);
                    await tcp.ConnectAsync(host, port).ConfigureAwait(false);
                    using var tls = new SslStream(tcp.GetStream());
                    await tls.AuthenticateAsClientAsync(host, null, SslProtocols.Tls12, true).ConfigureAwait(false);
                    await Send(tls, 0x10, ConnectPayload(), handshake.Token).ConfigureAwait(false);
                    var ack = await Read(tls, handshake.Token).ConfigureAwait(false);
                    if (ack.header != 0x20 || ack.body.Length != 2 || ack.body[0] != 0 || ack.body[1] != 0)
                        throw new IOException();
                    using var subscribe = new MemoryStream();
                    subscribe.WriteByte(0); subscribe.WriteByte(1);
                    WriteString(subscribe, topic);
                    subscribe.WriteByte(0);
                    await Send(tls, 0x82, subscribe.ToArray(), handshake.Token).ConfigureAwait(false);
                    abortHandshake.Dispose();
                    bool subscribed = false;
                    var topicBytes = Encoding.UTF8.GetBytes(topic);
                    using var heartbeat = CancellationTokenSource.CreateLinkedTokenSource(token);
                    var ping = Pulse(tls, tcp, heartbeat.Token);
                    try
                    {
                        while (!token.IsCancellationRequested)
                        {
                            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                            deadline.CancelAfter(TimeSpan.FromSeconds(24));
                            using var abortRead = deadline.Token.Register(tcp.Dispose);
                            var packet = await Read(tls, deadline.Token).ConfigureAwait(false);

                            if (!subscribed)
                            {
                                if (packet.header != 0x90 || packet.body.Length != 3 ||
                                    packet.body[0] != 0 || packet.body[1] != 1 || packet.body[2] != 0) throw new IOException();
                                subscribed = true;
                                delay = 1;
                                status = "MQTT TLS conectado · assinando tópico";
                                continue;
                            }
                            if (packet.header == 0xD0 && packet.body.Length == 0) continue;
                            if ((packet.header & 0xFE) != 0x30 || packet.body.Length < 2) throw new IOException();
                            int length = (packet.body[0] << 8) | packet.body[1];
                            int start = length + 2;
                            if (length != topicBytes.Length || packet.body.Length < start) throw new IOException();
                            for (int i = 0; i < length; i++) if (packet.body[i + 2] != topicBytes[i]) throw new IOException();
                            int size = packet.body.Length - start;
                            if (size > PayloadLimit) continue;
                            var data = new byte[size];
                            Buffer.BlockCopy(packet.body, start, data, 0, size);
                            status = "MQTT TLS conectado · recebendo amostras";
                            Accept(data, token);
                        }
                    }
                    finally
                    {
                        heartbeat.Cancel();
                        await ping.ConfigureAwait(false);
                    }
                }
                catch (Exception e) when (e is IOException || e is SocketException || e is AuthenticationException ||
                                          e is OperationCanceledException || e is ObjectDisposedException)
                {
                    if (!token.IsCancellationRequested) status = $"MQTT indisponível · reconexão em {delay} s";
                }
                try { await Task.Delay(delay * 1000, token).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
                delay = Math.Min(30, delay * 2);
            }
        }

        async Task Pulse(Stream stream, TcpClient tcp, CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    await Task.Delay(12000, token).ConfigureAwait(false);
                    await Send(stream, 0xC0, Array.Empty<byte>(), token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e) when (e is IOException || e is SocketException || e is ObjectDisposedException)
            {
                tcp.Dispose();
            }
        }

        byte[] ConnectPayload()
        {
            using var data = new MemoryStream();
            WriteString(data, "MQTT");
            data.WriteByte(4);
            data.WriteByte((byte)(2 | (string.IsNullOrEmpty(username) ? 0 : 0x80) |
                (string.IsNullOrEmpty(password) ? 0 : 0x40)));
            data.WriteByte(0); data.WriteByte(18);
            WriteString(data, "WEGAR" + Guid.NewGuid().ToString("N").Substring(0, 16));
            if (!string.IsNullOrEmpty(username)) WriteString(data, username);
            if (!string.IsNullOrEmpty(password)) WriteString(data, password);
            return data.ToArray();
        }

        static void WriteString(Stream stream, string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            stream.WriteByte((byte)(bytes.Length >> 8));
            stream.WriteByte((byte)bytes.Length);
            stream.Write(bytes, 0, bytes.Length);
        }

        static async Task Send(Stream stream, byte header, byte[] body, CancellationToken token)
        {
            using var packet = new MemoryStream();
            packet.WriteByte(header);
            int remaining = body.Length;
            do
            {
                int part = remaining % 128;
                remaining /= 128;
                packet.WriteByte((byte)(part | (remaining > 0 ? 128 : 0)));
            } while (remaining > 0);
            packet.Write(body, 0, body.Length);
            var bytes = packet.ToArray();
            await stream.WriteAsync(bytes, 0, bytes.Length, token).ConfigureAwait(false);
        }

        static async Task<(int header, byte[] body)> Read(Stream stream, CancellationToken token)
        {
            var one = new byte[1];
            await Exact(stream, one, token).ConfigureAwait(false);
            int header = one[0], size = 0, multiplier = 1;
            for (int i = 0; i < 4; i++)
            {
                await Exact(stream, one, token).ConfigureAwait(false);
                size += (one[0] & 127) * multiplier;
                if (size > PayloadLimit + 514) throw new IOException();
                if ((one[0] & 128) == 0)
                {
                    var body = new byte[size];
                    await Exact(stream, body, token).ConfigureAwait(false);
                    return (header, body);
                }
                multiplier *= 128;
            }
            throw new IOException();
        }

        static async Task Exact(Stream stream, byte[] bytes, CancellationToken token)
        {
            int cursor = 0;
            while (cursor < bytes.Length)
            {
                int count = await stream.ReadAsync(bytes, cursor, bytes.Length - cursor, token).ConfigureAwait(false);
                if (count <= 0) throw new EndOfStreamException();
                cursor += count;
            }
        }

        public override void Dispose()
        {
            if (lifetime == null) return;
            var previous = lifetime;
            previous.Cancel();
            _ = operation.ContinueWith(_ => previous.Dispose(), TaskScheduler.Default);
            lifetime = null;
        }
    }
}
