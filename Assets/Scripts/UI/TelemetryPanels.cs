using System;
using UnityEngine;
using UnityEngine.UIElements;
using WegMotor.Domain;

namespace WegMotor
{
    public sealed partial class LabInterface
    {
        static readonly TimeSpan Freshness = TimeSpan.FromSeconds(8);
        string remoteMode = "HTTPS";

        void DrawConnections()
        {
            Text(Content, "Fontes de dados", "headline");
            Text(Content, "Demonstração, serviço HTTPS ou assinatura MQTT sobre TLS. Acesso somente para leitura.", "body-text");
            telemetryLink = Text(Content, "", "muted-wrap");
            Button(Content, "Ativar demonstração", () =>
            {
                app.UseDemo();
                app.SetMode(AppMode.Monitoring);
                Open("Telemetria");
            }, app.UsingDemo ? "selected" : null);

            var tabs = Add(Content, "tools");
            SourceTab("HTTPS"); SourceTab("MQTT"); SourceTab("Gateway");
            bool mqtt = remoteMode == "MQTT";
            var address = Input(mqtt ? "Broker" : "URL");
            address.value = mqtt ? "mqtts://" : "https://";
            var topic = mqtt ? Input("Tópico") : null;
            if (topic != null) topic.value = "motors/{motorId}/telemetry";
            var user = mqtt ? Input("Usuário") : null;
            var secret = Input(mqtt ? "Senha" : "Token");
            secret.isPasswordField = true;
            Text(Content, mqtt ? "MQTT 3.1.1 · um tópico exato · porta padrão 8883." :
                "Consulta GET com o parâmetro motorId. Token Bearer opcional.", "muted-wrap");
            var errorLabel = Text(Content, "", "muted-wrap");
            Button(Content, "Conectar", () =>
            {
                if (!Uri.TryCreate(address.value.Trim(), UriKind.Absolute, out var uri))
                { errorLabel.text = "Endereço inválido."; return; }
                try
                {
                    IMotorTelemetryProvider provider = mqtt
                        ? new MqttTelemetryProvider(uri, topic.value.Trim(), user.value, secret.value)
                        : remoteMode == "Gateway" ? new IndustrialGatewayProvider(uri, secret.value)
                        : new RestTelemetryProvider(uri, secret.value);
                    secret.SetValueWithoutNotify("");
                    app.UseProvider(provider);
                    app.SetMode(AppMode.Monitoring);
                    Open("Telemetria");
                }
                catch (ArgumentException e) { errorLabel.text = e.Message; }
            }, "primary");

            void SourceTab(string source) => Button(tabs, source, () => { remoteMode = source; RefreshControls(); },
                remoteMode == source ? "selected" : null);
        }

        TextField Input(string label)
        {
            var input = new TextField(label) { maxLength = 1024, value = "" };
            input.AddToClassList("input");
            Content.Add(input);
            return input;
        }

        void DrawTelemetry()
        {
            var p = app.Profile;
            Text(Content, "Painel de telemetria", "headline");
            Text(Content, $"{p.manufacturer}  ·  {p.name}\n{F(p.kw)} kW nominais  ·  {p.poles} polos  ·  {p.PhaseName}", "body-text");
            telemetryLink = Text(Content, "", "muted-wrap");
            historyState = Text(Content, "", "muted-wrap");
            Button(Content, "Gerenciar fontes", () => Open("Conexões"));
            if (!app.UsingDemo)
                Toggle(Content, "Condicionar simulação a dados medidos", app.EnableTelemetryDrive,
                    value => { app.EnableTelemetryDrive = value; app.Dirty(); });

            Text(Content, "Histórico · até 60 amostras", "section");
            var choices = Add(Content, "tools");
            foreach (string key in new[] { "rpm", "current", "temperature", "vibration" })
            {
                var metric = Array.Find(Metric.All, m => m.Key == key);
                Button(choices, metric.Label, () => { selectedMetric = key; RefreshControls(); },
                    key == selectedMetric ? "selected" : null);
            }
            chart = Add(Content, "chart");
            chart.generateVisualContent += PaintChart;
            lastChartKey = null;
            liveAlarms = null;

            for (int i = 0; i < Metric.All.Length; i++)
            {
                if (i == 0) Text(Content, "Grandezas elétricas", "section");
                if (i == 6) Text(Content, "Grandezas mecânicas", "section");
                if (i == 10) Text(Content, "Condição do equipamento", "section");
                var row = Add(Content, "metric-row");
                Text(row, Metric.All[i].Label);
                var data = Add(row);
                metricValues[i] = Text(data, "—", "metric-value");
                metricSources[i] = Text(data, "Indisponível", "metric-source");
            }
            liveAlarms = Text(Content, "", "body-text");
        }
        Label liveAlarms;

        void RefreshTelemetry()
        {
            if (telemetryLink != null) telemetryLink.text = app.TelemetryStatus;
            if (historyState == null) return;
            var latest = app.History.Latest;
            bool stale = latest != null && latest.IsStale(DateTimeOffset.UtcNow, Freshness);
            string time = latest?.Timestamp.ToLocalTime().ToString("HH:mm:ss", Pt);
            string drive = app.EnableTelemetryDrive && !app.UsingDemo
                ? app.DrivenByTelemetry ? "\nCampo analítico com entradas medidas" : "\nCampo didático · aguardando corrente e frequência medidas"
                : "";
            historyState.text = latest == null ? "Aguardando a primeira amostra." :
                $"{StateText(latest.State)} · {time}" + (stale ? " · DESATUALIZADO" : "") + drive;
            for (int i = 0; i < Metric.All.Length; i++)
            {
                var metric = Metric.All[i];
                var reading = latest?.Get(metric.Key) ?? default;
                bool missing = reading.Origin == DataOrigin.Unavailable;
                metricValues[i].text = missing ? "— " + metric.Unit : F(reading.Value, "0.##") + " " + metric.Unit;
                metricSources[i].text = missing ? "Indisponível" : OriginText(reading.Origin) + " · " + time +
                    (stale ? " · desatualizado" : "");
            }
            if (liveAlarms != null) liveAlarms.text = latest == null ? "Alarmes indisponíveis."
                : latest.Alarms.Length == 0 ? "Nenhum alarme recebido." : "Alarmes recebidos\n" + string.Join("\n", latest.Alarms);
            if (lastChartKey != selectedMetric || lastChartSample != latest)
            {
                lastChartKey = selectedMetric;
                lastChartSample = latest;
                chart?.MarkDirtyRepaint();
            }
        }

        void PaintChart(MeshGenerationContext context)
        {
            var samples = app.History.Samples;
            var size = chart.contentRect.size;
            var painter = context.painter2D;
            if (size.x <= 48 || size.y <= 20) return;
            painter.lineWidth = 1;
            painter.strokeColor = new Color(0.19f, 0.3f, 0.42f);
            for (int j = 0; j < 4; j++)
            {
                float y = size.y - 10 - j * (size.y - 20) / 3;
                painter.BeginPath(); painter.MoveTo(new Vector2(10, y)); painter.LineTo(new Vector2(size.x - 10, y)); painter.Stroke();
            }
            if (samples.Count == 0) return;
            double low = double.PositiveInfinity, high = double.NegativeInfinity;
            foreach (var sample in samples)
            {
                var reading = sample.Get(selectedMetric);
                if (reading.Origin == DataOrigin.Unavailable) continue;
                low = Math.Min(low, reading.Value);
                high = Math.Max(high, reading.Value);
            }
            if (double.IsInfinity(low)) return;
            double padding = Math.Max((high - low) * 0.1, Math.Max(0.01, Math.Abs(high) * 0.01));
            double start = samples[0].Timestamp.ToUnixTimeMilliseconds();
            double span = Math.Max(1000, samples[samples.Count - 1].Timestamp.ToUnixTimeMilliseconds() - start);
            painter.strokeColor = new Color(0.4f, 0.82f, 1);
            painter.fillColor = painter.strokeColor;
            painter.lineWidth = 2;
            Vector2? previous = null;
            DateTimeOffset timestamp = default;
            foreach (var sample in samples)
            {
                var reading = sample.Get(selectedMetric);
                if (reading.Origin == DataOrigin.Unavailable) { previous = null; continue; }
                var point = new Vector2(
                    10 + (float)((sample.Timestamp.ToUnixTimeMilliseconds() - start) / span) * (size.x - 20),
                    size.y - 10 - (float)((reading.Value - low + padding) / (high - low + 2 * padding)) * (size.y - 20));
                if (previous.HasValue && sample.Timestamp - timestamp <= Freshness)
                {
                    painter.BeginPath(); painter.MoveTo(previous.Value); painter.LineTo(point); painter.Stroke();
                }
                else
                {
                    painter.BeginPath(); painter.Arc(point, 2, 0, 360); painter.Fill();
                }
                previous = point;
                timestamp = sample.Timestamp;
            }
        }

        static string StateText(string state)
        {
            switch (state)
            {
                case "running": return "Em operação";
                case "stopped": return "Parado";
                case "alarm": return "Em alarme";
                default: return "Estado indisponível";
            }
        }

        static string OriginText(DataOrigin origin)
        {
            switch (origin)
            {
                case DataOrigin.Measured: return "Medido";
                case DataOrigin.Calculated: return "Calculado";
                case DataOrigin.Estimated: return "Estimado";
                case DataOrigin.Simulated: return "Simulado";
                default: return "Indisponível";
            }
        }
    }
}
