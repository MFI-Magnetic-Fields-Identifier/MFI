using System;
using UnityEngine;
using UnityEngine.UIElements;
using WegMotor.Domain;

namespace WegMotor
{
    public sealed partial class LabInterface
    {
        VisualElement Content => scroll.contentContainer;

        void DrawHome()
        {
            Text(Content, "Explore uma máquina elétrica", "headline");
            Text(Content, "Inspecione a montagem, acompanhe as correntes e visualize o campo no corte transversal.", "body-text");
            Button(Content, "Abrir simulação", () => Open("Simulação"), "primary");
            Button(Content, "Escolher um motor", () => Open("Motores"));
            Button(Content, "Abrir cenários educacionais", () => Open("Cenários"));
            Text(Content, "A representação magnética é analítica e usa intensidade relativa. A câmera fornece imagem e rastreamento espacial.", "muted-wrap");
        }

        void DrawSimulation()
        {
            var s = app.Settings;
            var clock = app.Clock;
            Text(Content, "Tempo da simulação", "section");
            var row = Add(Content, "tools");
            Button(row, clock.Running ? "Pausar" : "Reproduzir", () =>
            {
                clock.Running = !clock.Running;
                RefreshControls();
            }, "primary");
            Button(row, "Passo", () => { clock.Running = false; clock.Advance(0.001, s); app.Dirty(); RefreshControls(); });
            Button(row, "Reiniciar", () => { app.Reset(); RefreshControls(); });
            var presets = Add(Content, "tools");
            Button(presets, "Lenta", () => { clock.Playback = 0.004; RefreshControls(); });
            Button(presets, "Didática", () => { clock.Playback = 0.02; RefreshControls(); });
            Button(presets, "Tempo real", () => { clock.Playback = 1; RefreshControls(); });
            Range("Reprodução ×", 0.001f, 1, clock.Playback, v => clock.Playback = v);
            Text(Content, "Passo de 1 ms físico. A telemetria tem um intervalo próprio.", "muted-wrap");

            if (app.Scenario >= 0)
            {
                var scenario = LabScenario.All[app.Scenario];
                var card = Add(Content, "entry");
                Text(card, scenario.Title, "section");
                Text(card, scenario.Explanation, "body-text");
                Text(card, scenario.Observe, "muted-wrap");
            }

            Text(Content, "Alimentação e campo", "section");
            Toggle(Content, "Energizar modelo didático", s.Energized, v => { s.Energized = v; app.Dirty(); });
            Range("Frequência · Hz", 0, (float)Math.Max(120, app.Profile.frequencyHz), s.Frequency, v => s.Frequency = v);
            var poleOptions = Add(Content, "tools");
            Text(poleOptions, "Polos ", "caption");
            var poles = Text(poleOptions, s.Poles.ToString(Pt), "section");
            Button(poleOptions, "−", () => ChangePoles(-2));
            Button(poleOptions, "+", () => ChangePoles(2));
            float peak = (float)Math.Min(20000, Math.Sqrt(2) * app.Profile.amps[0] * 2);
            Range(s.Kind == MotorKind.ThreePhase ? "Pico A · A" : "Pico principal · A", 0, peak, s.CurrentA, v => s.CurrentA = v);
            Range(s.Kind == MotorKind.ThreePhase ? "Pico B · A" : "Pico auxiliar · A", 0, peak, s.CurrentB, v => s.CurrentB = v);
            if (s.Kind == MotorKind.ThreePhase)
            {
                Range("Pico C · A", 0, peak, s.CurrentC, v => s.CurrentC = v);
                Toggle(Content, "Inverter sequência para ACB", s.Reverse, v => { s.Reverse = v; app.Dirty(); });
            }
            Range("Ganho visual ×", 0, 3, s.FieldGain * peak / 2, v => s.FieldGain = Math.Min(10, v * 2 / peak));
            liveReadings = Text(Content, "", "muted-wrap");
            if (!app.DrivenByTelemetry) DrawWaveform();

            if (s.Kind == MotorKind.SinglePhase)
            {
                Text(Content, "Circuito auxiliar", "section");
                var aux = Add(Content, "tools");
                Aux("Aberto", AuxiliaryCircuit.Off);
                Aux("Permanente", AuxiliaryCircuit.Permanent);
                Aux("Partida", AuxiliaryCircuit.StartOnly);
                Toggle(Content, "Capacitor no modelo", s.Capacitor, v => { s.Capacitor = v; app.Dirty(); });
                Range("Atraso auxiliar · °", -180, 180, s.AuxiliaryLag, v => s.AuxiliaryLag = v);
                windingState = Text(Content, "", "muted-wrap");
                void Aux(string label, AuxiliaryCircuit circuit) =>
                    Button(aux, label, () => { s.Auxiliary = circuit; app.Dirty(); RefreshControls(); },
                        s.Auxiliary == circuit ? "selected" : null);
            }

            Text(Content, "Mecânica simulada", "section");
            Range("Carga · %", 0, 100, 100 * s.Load, v => s.Load = v / 100);
            Toggle(Content, "Ajustar rotação manualmente", s.ManualRotor, v =>
            {
                s.ManualRotor = v;
                RefreshControls();
            });
            if (s.ManualRotor)
            {
                float bound = (float)Math.Min(24000, Math.Max(7200, app.Profile.SynchronousRpm * 2));
                Range("Rotação alvo · rpm", -bound, bound, s.ManualRotorRpm, v => s.ManualRotorRpm = v);
            }
            else Range("Escorregamento de referência · %", -10, 100, 100 * s.SlipFraction, v => s.SlipFraction = v / 100);

            void ChangePoles(int amount)
            {
                s.Poles = Mathf.Clamp(s.Poles + amount, 2, 24);
                poles.text = s.Poles.ToString(Pt);
                app.Dirty();
            }
        }

        void DrawLayers()
        {
            var field = app.Field;
            Text(Content, "Seção magnética", "section");
            Toggle(Content, "Vetores", field.Vectors, v => { field.Vectors = v; app.Dirty(); });
            Toggle(Content, "Linhas de fluxo didáticas", field.Flow, v => { field.Flow = v; app.Dirty(); });
            Toggle(Content, "Mapa de intensidade resultante", field.Heatmap, v => { field.Heatmap = v; app.Dirty(); });
            var legend = Add(Content, "row");
            Swatch(legend, new Color(0.1f, 0.35f, 0.62f));
            Text(legend, "0     →     ≥ 2 u.r.   ", "caption");
            Swatch(legend, new Color(1, 0.7f, 0.28f));
            Text(Content, "O mapa relaciona a cor à magnitude. O comprimento das setas usa a mesma escala.", "muted-wrap");
            Text(Content, "Contribuições", "section");
            bool single = app.Settings.Kind == MotorKind.SinglePhase;
            AddLayer(0, "Resultante");
            AddLayer(1, single ? "Principal" : "Fase A");
            AddLayer(2, single ? "Auxiliar" : "Fase B");
            if (!single) AddLayer(3, "Fase C");
            else
            {
                AddLayer(4, "Onda direta");
                AddLayer(5, "Onda reversa");
            }
            Text(Content, "Densidade", "section");
            var options = Add(Content, "tools");
            Quality("Baixa", FieldQuality.Low);
            Quality("Média", FieldQuality.Medium);
            Quality("Alta", FieldQuality.High);
            return;

            void AddLayer(int index, string label)
            {
                var row = Add(Content, "row");
                var swatch = Swatch(row, field.Colors[index]);
                var on = Toggle(row, label, field.Layers[index], v => { field.Layers[index] = v; app.Dirty(); });
                on.style.flexGrow = 1;
                var color = new TextField { value = "#" + ColorUtility.ToHtmlStringRGB(field.Colors[index]), maxLength = 7 };
                color.style.width = 79;
                color.AddToClassList("input");
                row.Add(color);
                color.RegisterCallback<FocusOutEvent>(_ =>
                {
                    if (ColorUtility.TryParseHtmlString(color.value, out var next))
                    {
                        field.Colors[index] = next;
                        swatch.style.backgroundColor = next;
                        app.Dirty();
                    }
                    color.SetValueWithoutNotify("#" + ColorUtility.ToHtmlStringRGB(field.Colors[index]));
                });
            }

            void Quality(string label, FieldQuality value) =>
                Button(options, label, () => { field.Quality = value; app.Dirty(); RefreshControls(); },
                    field.Quality == value ? "selected" : null);
        }

        void DrawParts()
        {
            Text(Content, "Inspeção do motor", "section");
            var row = Add(Content, "tools");
            Cut("Montado", MotorCut.Assembly);
            Cut("Longitudinal", MotorCut.Longitudinal);
            Cut("Radial", MotorCut.Radial);
            Toggle(Content, "Carcaça translúcida", app.Transparent, app.SetTransparency);
            Range("Vista explodida", 0, 1.5f, app.Motor.Explosion, v => app.Motor.Explosion = v);
            selection = Text(Content, "", "body-text");
            RefreshSelection();
            foreach (var part in app.Motor.Parts)
            {
                var line = Add(Content, "row");
                Toggle(line, "", part.Node.gameObject.activeSelf, part.Node.gameObject.SetActive);
                Button(line, part.Name, () => { app.Motor.Select(part); RefreshSelection(); });
            }
            void Cut(string label, MotorCut cut) =>
                Button(row, label, () => { app.Motor.Cut = cut; app.ViewCut(); RefreshControls(); },
                    app.Motor.Cut == cut ? "selected" : null);
        }

        void DrawAlignment()
        {
            var ar = app.Ar;
            var calibration = ar.Adjustment;
            Text(Content, "Posicionamento AR", "section");
            arMessage = Text(Content, ar.Status, "body-text");
            Text(Content, "Mantenha distância segura de equipamentos energizados e partes móveis.", "muted-wrap");
            var row = Add(Content, "tools");
            Button(row, "Reposicionar", () => { ar.Locked = false; ar.Reposition = true; RefreshControls(); }, "primary");
            Toggle(Content, "Usar imagens cadastradas", ar.UseMarkers, v => ar.UseMarkers = v);
            Toggle(Content, "Bloquear posição", ar.Locked, v => { ar.Locked = v; if (v && ar.Located) ar.Reposition = false; });
            Toggle(Content, "Oclusão por profundidade, quando disponível", ar.Occlusion, v => ar.Occlusion = v);
            Text(Content, "Calibração local", "section");
            Range("Escala ×", 0.25f, 3, calibration.Scale, v => { calibration.Scale = v; ar.ApplyCalibration(); });
            Range("Rotação · °", -180, 180, calibration.Yaw, v => { calibration.Yaw = v; ar.ApplyCalibration(); });
            Range("Deslocamento X · m", -1, 1, calibration.Offset.x, v => { calibration.Offset.x = v; ar.ApplyCalibration(); });
            Range("Deslocamento Y · m", -1, 1, calibration.Offset.y, v => { calibration.Offset.y = v; ar.ApplyCalibration(); });
            Range("Deslocamento Z · m", -1, 1, calibration.Offset.z, v => { calibration.Offset.z = v; ar.ApplyCalibration(); });
            var buttons = Add(Content, "tools");
            var feedback = Text(Content, "", "muted-wrap");
            Button(buttons, "Salvar calibração", () => { ar.SaveCalibration(); feedback.text = "Calibração salva para este perfil."; });
            Button(buttons, "Zerar ajustes", () => { ar.ClearCalibration(); RefreshControls(); });
        }

        void DrawCatalog()
        {
            Text(Content, "Biblioteca de motores", "headline");
            foreach (var profile in app.Catalog.Profiles)
            {
                var card = Add(Content, "entry");
                Text(card, profile.demonstration ? "DEMONSTRAÇÃO" : "DADOS DOCUMENTADOS", "kicker");
                Text(card, profile.name, "section");
                Text(card, $"{profile.PhaseName} · {profile.poles} polos · {F(profile.kw)} kW", "body-text");
                Button(card, profile == app.Profile ? "Ver detalhes" : "Selecionar", () =>
                {
                    app.SelectMotor(profile.id);
                    Open("Detalhes");
                }, profile == app.Profile ? "selected" : null);
            }
            Text(Content, "Importação de perfil", "section");
            var json = new TextField { multiline = true, maxLength = 32768 };
            json.AddToClassList("input"); json.AddToClassList("json");
            Content.Add(json);
            Button(Content, "Importar JSON", () =>
            {
                if (app.Catalog.TryImport(json.value, out var profile, out var message))
                {
                    string saved = app.Catalog.SaveImportedProfiles();
                    app.SelectMotor(profile.id);
                    Open("Detalhes");
                    Text(Content, saved, "body-text");
                }
                else json.tooltip = importStatus.text = message;
            });
            importStatus = Text(Content, "Cole um objeto de perfil JSON.", "muted-wrap");
        }
        Label importStatus;

        void DrawDetails()
        {
            var p = app.Profile;
            Text(Content, p.name, "headline");
            Text(Content, p.demonstration ? "Perfil DEMONSTRAÇÃO" : p.manufacturer + " · dados de placa", "kicker");
            Text(Content, $"{p.line} · {p.PhaseName} · {p.poles} polos", "body-text");
            Text(Content, $"{F(p.kw, "0.##")} kW · {F(p.cv, "0.##")} cv · {F(p.frequencyHz)} Hz", "body-text");
            Text(Content, $"Nominal {F(p.ratedRpm, "N0")} rpm   ·   síncrona calculada {F(p.SynchronousRpm, "N0")} rpm", "body-text");
            for (int i = 0; i < p.volts.Length; i++)
                Text(Content, $"{F(p.volts[i], "0.##")} V / {F(p.amps[i], "0.##")} A", "body-text");
            Text(Content, $"FP {F(p.powerFactor, "0.00")} · rendimento {F(p.efficiency)}% · fator de serviço {F(p.serviceFactor, "0.00")}", "body-text");
            Text(Content, $"Carcaça {Available(p.frame)} · IP {Available(p.protection)} · montagem {Available(p.mounting)}", "body-text");
            Text(Content, $"Ventilação {Available(p.ventilation)} · isolação {Available(p.insulation)}", "body-text");
            Text(Content, $"Código {Available(p.productCode)} · série {Available(p.serial)}", "body-text");
            Text(Content, "A geometria e a distribuição magnética usam parâmetros didáticos.", "muted-wrap");
            if (!p.demonstration && Uri.TryCreate(p.source, UriKind.Absolute, out var source) && source.Scheme == "https")
                Button(Content, "Abrir fonte de dados", () => Application.OpenURL(source.AbsoluteUri));
            Button(Content, "Inspecionar componentes", () => Open("Peças"), "primary");
            static string Available(string value) => string.IsNullOrWhiteSpace(value) ? "—" : value;
        }

        void DrawScenarios()
        {
            Text(Content, "Experimentos guiados", "headline");
            for (int i = 0; i < LabScenario.All.Length; i++)
            {
                int index = i;
                var scenario = LabScenario.All[i];
                var card = Add(Content, "entry");
                Text(card, scenario.Title, "section");
                Text(card, scenario.Explanation, "body-text");
                Button(card, "Executar cenário", () => { app.ApplyScenario(index); Open("Simulação"); });
            }
        }

        void DrawSettings()
        {
            Text(Content, "Configurações", "headline");
            Text(Content, "Idioma da interface · Português (Brasil)", "body-text");
            Text(Content, "A densidade visual controla a quantidade de vetores e células. A reprodução controla o tempo físico por segundo de tela.", "muted-wrap");
            Button(Content, "Densidade e cores do campo", () => Open("Camadas"));
            Button(Content, "Velocidade de reprodução", () => Open("Simulação"));
            Button(Content, "Fontes de telemetria", () => Open("Conexões"));
        }

        void Range(string caption, float min, float max, double value, Action<float> apply)
        {
            var field = new Slider(caption, min, max) { value = (float)value, showInputField = true };
            field.AddToClassList("control");
            field.RegisterValueChangedCallback(e => { if (float.IsFinite(e.newValue)) { apply(e.newValue); app.Dirty(); } });
            Content.Add(field);
        }

        static Toggle Toggle(VisualElement parent, string text, bool value, Action<bool> apply)
        {
            var field = new Toggle { text = text, value = value };
            field.AddToClassList("toggle");
            field.RegisterValueChangedCallback(e => apply(e.newValue));
            parent.Add(field);
            return field;
        }

        static VisualElement Swatch(VisualElement parent, Color color)
        {
            var swatch = Add(parent, "swatch");
            swatch.style.backgroundColor = color;
            return swatch;
        }
    }
}
