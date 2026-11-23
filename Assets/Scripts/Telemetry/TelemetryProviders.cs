using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using WegMotor.Domain;

namespace WegMotor
{
    public interface IMotorTelemetryProvider : IDisposable
    {
        string Status { get; }
        void Poll(MotorProfile profile);
        bool TryRead(out TelemetrySample sample);
    }

    public sealed class MockTelemetryProvider : IMotorTelemetryProvider
    {
        TelemetrySample next;
        readonly SimulationSettings settings;
        readonly SimulationClock clock;
        public string Status => "Demonstração · dados sintéticos";

        public MockTelemetryProvider(SimulationSettings settings, SimulationClock clock)
        { this.settings = settings; this.clock = clock; }

        public void Poll(MotorProfile p)
        {
            bool run = settings.Energized && settings.Frequency > 0;
            next = new TelemetrySample(p.id, run ? "running" : "stopped", DateTimeOffset.UtcNow, null, DataOrigin.Simulated);
            double currentRms = Math.Sqrt((settings.CurrentA * settings.CurrentA +
                (p.kind == MotorKind.ThreePhase ? settings.CurrentB * settings.CurrentB + settings.CurrentC * settings.CurrentC : 0)) /
                (p.kind == MotorKind.ThreePhase ? 6 : 2));
            double current = run ? currentRms : 0;
            double voltage = run ? p.volts[0] * Math.Min(1, settings.Frequency / p.frequencyHz) : 0;
            double apparent = (p.kind == MotorKind.ThreePhase ? Math.Sqrt(3) : 1) * voltage * current / 1000;
            Set("voltage", voltage); Set("current", current); Set("frequency", run ? settings.Frequency : 0);
            Set("activePower", apparent * p.powerFactor); Set("apparentPower", apparent);
            if (run) Set("powerFactor", p.powerFactor);
            Set("rpm", clock.RotorRpm); Set("load", settings.Load * 100);
            Set("temperature", 25 + (run ? 24 * settings.Load : 0) + Math.Sin(clock.Seconds / 4));
            Set("vibration", run ? 0.7 + settings.Load + 0.15 * Math.Sin(clock.Seconds / 2) : 0);
            double synchronous = InductionMath.SynchronousRpm(run ? settings.Frequency : 0, settings.Poles);
            double alignedRpm = settings.Reverse && settings.Kind == MotorKind.ThreePhase ? -clock.RotorRpm : clock.RotorRpm;
            var slip = InductionMath.Slip(synchronous, alignedRpm);
            if (slip.HasValue) Set("slip", 100 * slip.Value);

            void Set(string key, double value) => next.Set(key, value, DataOrigin.Simulated);
        }

        public bool TryRead(out TelemetrySample sample)
        { sample = next; next = null; return sample != null; }
        public void Dispose() { }
    }

    public abstract class RemoteTelemetryProvider : IMotorTelemetryProvider
    {
        protected const int PayloadLimit = 16384;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        readonly object gate = new object();
        byte[] pending;
        string motorId;
        protected volatile string status = "Aguardando conexão";
        public string Status => status;

        public void Poll(MotorProfile profile)
        {
            if (motorId == profile.id) return;
            motorId = profile.id;
            lock (gate) pending = null;
            Start(profile.id);
        }

        protected void Accept(byte[] payload, CancellationToken token)
        {
            if (payload.Length > PayloadLimit) return;
            lock (gate) if (!token.IsCancellationRequested) pending = payload;
        }

        public bool TryRead(out TelemetrySample sample)
        {
            sample = null;
            byte[] payload;
            lock (gate) { payload = pending; pending = null; }
            if (payload == null) return false;
            try
            {
                var parsed = JsonUtility.FromJson<SamplePayload>(Utf8.GetString(payload));
                if (TelemetryValidation.TryParse(parsed, motorId, DateTimeOffset.UtcNow, out sample)) return true;
            }
            catch (ArgumentException) { }
            status = "Mensagem inválida para o motor selecionado";
            return false;
        }

        protected abstract void Start(string motorId);
        public abstract void Dispose();
    }

    public class RestTelemetryProvider : RemoteTelemetryProvider
    {
        readonly HttpClient client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, SslProtocols = SslProtocols.Tls12 });
        readonly Uri endpoint;
        readonly string bearer;
        CancellationTokenSource lifetime;
        Task operation;
        public RestTelemetryProvider(Uri endpoint, string bearer)
        {
            if (endpoint == null || endpoint.Scheme != "https" || endpoint.UserInfo.Length != 0)
                throw new ArgumentException("Informe uma URL HTTPS sem credenciais embutidas.");
            this.endpoint = endpoint; this.bearer = bearer;
            client.Timeout = Timeout.InfiniteTimeSpan;
        }

        protected override void Start(string motorId)
        {
            Stop();
            lifetime = new CancellationTokenSource();
            operation = Receive(motorId, lifetime.Token);
        }

        async Task Receive(string motorId, CancellationToken token)
        {
            var builder = new UriBuilder(endpoint);
            string query = builder.Query.TrimStart('?');
            builder.Query = (query.Length == 0 ? "" : query + "&") + "motorId=" + Uri.EscapeDataString(motorId);
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(TimeSpan.FromSeconds(8));
                    using var request = new HttpRequestMessage(HttpMethod.Get, builder.Uri);
                    if (!string.IsNullOrWhiteSpace(bearer))
                        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bearer);
                    using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
                    if (response.StatusCode != HttpStatusCode.OK ||
                        response.Content.Headers.ContentLength > PayloadLimit) throw new IOException();
                    using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                    using var output = new MemoryStream();
                    var buffer = new byte[2048];
                    int count;
                    while ((count = await stream.ReadAsync(buffer, 0, buffer.Length, timeout.Token).ConfigureAwait(false)) != 0)
                    {
                        if (output.Length + count > PayloadLimit) throw new IOException();
                        output.Write(buffer, 0, count);
                    }
                    if (!token.IsCancellationRequested) status = "HTTPS conectado · consulta a cada 2 s";
                    Accept(output.ToArray(), token);
                }
                catch (Exception e) when (e is IOException || e is HttpRequestException || e is OperationCanceledException || e is FormatException)
                {
                    if (!token.IsCancellationRequested) status = "HTTPS indisponível · nova tentativa em 2 s";
                }
                try { await Task.Delay(2000, token).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
            }
        }

        void Stop()
        {
            if (lifetime == null) return;
            var previous = lifetime;
            previous.Cancel();
            _ = operation.ContinueWith(_ => previous.Dispose(), TaskScheduler.Default);
            lifetime = null;
        }

        public override void Dispose() { Stop(); client.Dispose(); }
    }

    public sealed class IndustrialGatewayProvider : RestTelemetryProvider
    {
        public IndustrialGatewayProvider(Uri readOnlyEndpoint, string bearer) : base(readOnlyEndpoint, bearer) { }
    }

    public sealed class TelemetryHistory
    {
        readonly List<TelemetrySample> samples = new List<TelemetrySample>(60);
        public IReadOnlyList<TelemetrySample> Samples => samples;
        public TelemetrySample Latest => samples.Count == 0 ? null : samples[samples.Count - 1];
        public void Clear() => samples.Clear();
        public bool Add(TelemetrySample sample)
        {
            if (Latest != null && sample.Timestamp <= Latest.Timestamp) return false;
            if (samples.Count == 60) samples.RemoveAt(0);
            samples.Add(sample);
            return true;
        }
    }
}
