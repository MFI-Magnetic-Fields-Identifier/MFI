using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using WegMotor.Domain;

namespace WegMotor
{
    public sealed partial class LabInterface
    {
        static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
        readonly MotorArApp app;
        readonly GameObject document;
        readonly PanelSettings panel;
        readonly VisualElement overlay, root, stage, side, sideHeader, noteLayer, cameraActions;
        readonly ScrollView scroll;
        readonly Label title, stageKicker, stageHint, state, notice, rpm, sync, slip, footerTime, footerSource;
        readonly Label annotation;
        readonly Button[] modeButtons = new Button[3];
        string page = "Simulação";
        int pointer = -1;
        Vector2 start, last;
        bool dragging;
        float previousWidth;
        Label windingState, liveReadings, telemetryLink, selection, arMessage;
        readonly Label[] metricValues = new Label[Metric.All.Length], metricSources = new Label[Metric.All.Length];
        Label historyState;
        VisualElement chart;
        string selectedMetric = "rpm";
        string lastChartKey;
        TelemetrySample lastChartSample;

        public LabInterface(MotorArApp app)
        {
            this.app = app;
            panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UI/MotorTheme");
            panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            document = new GameObject("Interface pt-BR");
            document.SetActive(false);
            document.transform.SetParent(app.transform, false);
            document.AddComponent<UIDocument>().panelSettings = panel;
            document.SetActive(true);
            overlay = document.GetComponent<UIDocument>().rootVisualElement;
            overlay.style.flexGrow = 1;
            overlay.pickingMode = PickingMode.Ignore;
            root = Add(overlay, "app");
            root.styleSheets.Add(Resources.Load<StyleSheet>("UI/Console"));
            root.style.flexGrow = 1;
            var header = Add(root, "header");
            var wordmark = Add(header, "wordmark");
            Text(wordmark, "W↯", "logo");
            var mark = Add(wordmark);
            Text(mark, "WEG Motor AR", "brand-title");
            Text(mark, "Laboratório de máquinas elétricas", "brand-subtitle");
            state = Text(header, "", "status");
            var modes = Add(root, "mode-bar");
            modeButtons[0] = Button(modes, "Laboratório", () => SwitchMode(AppMode.Laboratory));
            modeButtons[1] = Button(modes, "Realidade aumentada", () => SwitchMode(AppMode.AugmentedReality));
            modeButtons[2] = Button(modes, "Monitoramento", () => SwitchMode(AppMode.Monitoring));
            notice = Text(root, "", "notice");

            var work = Add(root, "workspace");
            var left = Add(work, "left");
            stage = Add(left, "stage");
            var stageHead = Add(stage, "stage-head");
            stageKicker = Text(stageHead, "", "kicker");
            title = Text(stageHead, "", "stage-title");
            IgnorePicking(stageHead);
            var controls = Add(stage, "stage-controls");
            controls.pickingMode = PickingMode.Ignore;
            stageHint = Text(controls, "Arraste para girar · toque para inspecionar", "caption desktop-hint");
            stageHint.pickingMode = PickingMode.Ignore;
            cameraActions = Add(controls, "row");
            cameraActions.pickingMode = PickingMode.Ignore;
            Button(cameraActions, "−", () => app.Zoom(1.16f), "quiet");
            Button(cameraActions, "+", () => app.Zoom(0.86f), "quiet");
            Button(cameraActions, "Enquadrar", app.ViewCut, "quiet");
            stage.RegisterCallback<GeometryChangedEvent>(_ => Layout());
            stage.RegisterCallback<PointerDownEvent>(BeginPointer);
            stage.RegisterCallback<PointerMoveEvent>(MovePointer);
            stage.RegisterCallback<PointerUpEvent>(EndPointer);
            stage.RegisterCallback<PointerCancelEvent>(_ => pointer = -1);
            stage.RegisterCallback<WheelEvent>(e =>
            {
                app.Zoom(Mathf.Exp(e.delta.y * 0.032f));
                e.StopPropagation();
            });

            var cards = Add(left, "cards");
            sync = Card(cards, "CAMPO SÍNCRONO", "rpm · calculado");
            rpm = Card(cards, "ROTOR", "rpm · simulado");
            slip = Card(cards, "ESCORREGAMENTO", "% · calculado");
            slip.parent.style.marginRight = 0;
            var utilityBar = Add(left, "tools");
            utilityBar.style.marginTop = 6;
            Button(utilityBar, "Início", () => Open("Início"));
            Button(utilityBar, "Motores", () => Open("Motores"));
            Button(utilityBar, "Cenários", () => Open("Cenários"));
            Button(utilityBar, "Conexões", () => Open("Conexões"));
            Button(utilityBar, "Ajustes", () => Open("Ajustes"));

            side = Add(work, "side");
            sideHeader = Add(side, "side-header");
            scroll = new ScrollView { horizontalScrollerVisibility = ScrollerVisibility.Hidden, verticalScrollerVisibility = ScrollerVisibility.Auto };
            scroll.AddToClassList("side-main");
            side.Add(scroll);
            var footer = Add(root, "footer");
            footerTime = Text(footer, "", "caption");
            footerSource = Text(footer, "Modelo analítico · intensidade relativa", "caption desktop-hint");

            noteLayer = Add(overlay);
            noteLayer.style.position = Position.Absolute;
            noteLayer.style.left = noteLayer.style.top = noteLayer.style.right = noteLayer.style.bottom = 0;
            noteLayer.pickingMode = PickingMode.Ignore;
            noteLayer.generateVisualContent += DrawAnnotation;
            annotation = Text(noteLayer, "", "stage-head caption");
            annotation.pickingMode = PickingMode.Ignore;
            annotation.style.bottom = StyleKeyword.Auto;
            overlay.RegisterCallback<GeometryChangedEvent>(_ => Layout());
            ShowMode();
        }

        void Layout()
        {
            if (Screen.width != previousWidth)
            {
                previousWidth = Screen.width;
                bool portrait = Screen.width < Screen.height;
                panel.scale = portrait ? Mathf.Clamp(Screen.width / 460f, 0.65f, 6) :
                    Mathf.Clamp(Screen.width / 1440f, 0.76f, 1.7f);
            }
            bool narrow = overlay.resolvedStyle.width < 755 || Screen.width < Screen.height;
            root.EnableInClassList("narrow", narrow);
            var view = stage.worldBound;
            if (view.width > 0 && view.height > 0)
                app.StageViewport(view, overlay.resolvedStyle.width, overlay.resolvedStyle.height);
        }

        void BeginPointer(PointerDownEvent e)
        {
            if (e.target != stage || e.button != 0 || pointer >= 0) return;
            pointer = e.pointerId; start = last = e.position;
            dragging = false;
            stage.CapturePointer(pointer);
            e.StopPropagation();
        }

        void MovePointer(PointerMoveEvent e)
        {
            if (e.pointerId != pointer) return;
            Vector2 current = e.position;
            dragging |= (current - start).sqrMagnitude > 16;
            if (dragging) app.Orbit(current - last);
            last = current;
        }

        void EndPointer(PointerUpEvent e)
        {
            if (e.pointerId != pointer) return;
            stage.ReleasePointer(pointer);
            pointer = -1;
            if (dragging) return;
            app.Touch(new Vector2(e.position.x * Screen.width / overlay.resolvedStyle.width,
                Screen.height - e.position.y * Screen.height / overlay.resolvedStyle.height));
        }

        void SwitchMode(AppMode mode)
        {
            if (app.Mode == mode) ShowMode();
            else app.SetMode(mode);
        }

        public void ShowMode()
        {
            bool ar = app.Mode == AppMode.AugmentedReality;
            bool monitoring = app.Mode == AppMode.Monitoring;
            root.style.backgroundColor = new Color(0, 0, 0, 0);
            side.EnableInClassList("ar-side", ar);
            cameraActions.style.display = ar ? DisplayStyle.None : DisplayStyle.Flex;
            stageHint.text = ar ? "Toque na superfície para posicionar" : "Arraste para girar · toque para inspecionar";
            for (int i = 0; i < modeButtons.Length; i++) modeButtons[i].EnableInClassList("selected", i == (int)app.Mode);
            Open(ar ? "Alinhamento" : monitoring ? "Telemetria" : "Simulação");
        }

        void Open(string tab)
        {
            page = tab;
            RefreshControls();
            scroll.scrollOffset = Vector2.zero;
        }

        public void RefreshControls()
        {
            if (scroll == null) return;
            float oldOffset = scroll.scrollOffset.y;
            sideHeader.Clear();
            scroll.Clear();
            windingState = liveReadings = telemetryLink = selection = historyState = arMessage = null;
            Array.Clear(metricValues, 0, metricValues.Length);
            chart = waveform = null;
            var choices = Add(sideHeader, "tools");
            if (app.Mode == AppMode.AugmentedReality) Tab("Alinhamento");
            if (app.Mode == AppMode.Monitoring) Tab("Telemetria");
            Tab("Simulação"); Tab("Camadas"); Tab("Peças");
            if (page == "Detalhes" || page == "Ajustes" || page == "Conexões" || page == "Motores" || page == "Cenários" || page == "Início")
                Text(sideHeader, page, "kicker");
            switch (page)
            {
                case "Simulação": DrawSimulation(); break;
                case "Camadas": DrawLayers(); break;
                case "Peças": DrawParts(); break;
                case "Alinhamento": DrawAlignment(); break;
                case "Telemetria": DrawTelemetry(); break;
                case "Início": DrawHome(); break;
                case "Motores": DrawCatalog(); break;
                case "Detalhes": DrawDetails(); break;
                case "Cenários": DrawScenarios(); break;
                case "Conexões": DrawConnections(); break;
                case "Ajustes": DrawSettings(); break;
            }
            scroll.scrollOffset = new Vector2(0, oldOffset);
            RefreshLive();

            void Tab(string name) => Button(choices, name, () => Open(name), page == name ? "selected" : null);
        }

        public void RefreshSelection()
        {
            if (selection != null) selection.text = app.Motor.Selection == null ? "Toque no motor ou escolha uma peça."
                : app.Motor.Selection.Name + "  ·  " + app.Motor.Selection.Description;
        }

        public void RefreshLive()
        {
            var p = app.Profile;
            bool ar = app.Mode == AppMode.AugmentedReality;
            stageKicker.text = (p.demonstration ? "DEMONSTRAÇÃO" : "DADOS DE PLACA") + "  /  " +
                (app.Motor.Cut == MotorCut.Radial ? "CORTE RADIAL" :
                    app.Motor.Cut == MotorCut.Longitudinal ? "CORTE LONGITUDINAL" : "VISTA DO CONJUNTO");
            title.text = p.name;
            state.text = ar ? app.Ar.Status : app.Mode == AppMode.Monitoring ? app.TelemetryStatus :
                app.Settings.Energized ? "Simulação · energizado" : "Simulação · desligado";
            notice.text = app.Status ?? "";
            notice.style.display = app.Status == null ? DisplayStyle.None : DisplayStyle.Flex;
            sync.text = F(app.Synchronous, "N0");
            rpm.text = F(app.Clock.RotorRpm, "N0");
            slip.text = app.Slip.HasValue ? F(app.Slip.Value * 100, "N2") : "—";
            footerTime.text = "t físico " + F(app.Clock.Seconds, "0.000") + " s   ·   " +
                F(app.Clock.Playback, "0.000") + "×   ·   " + (app.Clock.Running ? "reproduzindo" : "em pausa");
            footerSource.text = app.DrivenByTelemetry ? "Campo analítico · entradas medidas" : app.Motor.Selection?.Name ?? "Modelo analítico · unidade relativa";
            if (windingState != null)
                windingState.text = "Auxiliar " + (app.Frame?.AuxiliaryActive == true ? "em circuito" : "fora de circuito");
            if (liveReadings != null && app.Frame != null)
            {
                var f = app.Frame;
                liveReadings.text = app.Settings.Kind == MotorKind.ThreePhase
                    ? $"Corrente instantânea  A {F(f.CurrentA)}   B {F(f.CurrentB)}   C {F(f.CurrentC)} A"
                    : $"Corrente instantânea  principal {F(f.CurrentA)}   auxiliar {F(f.CurrentB)} A";
            }
            if (arMessage != null) arMessage.text = app.Ar.Status;
            if (ar) stageHint.text = app.Ar.Reposition ? "Toque numa superfície" : "Toque para inspecionar";
            RefreshTelemetry();
            waveform?.MarkDirtyRepaint();
            RefreshAnnotation();
            noteLayer.MarkDirtyRepaint();
        }

        Vector2? annotationOrigin;
        Vector2 annotationPosition;

        void RefreshAnnotation()
        {
            var point = app.AnnotationPoint();
            annotation.style.display = point.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
            annotationOrigin = null;
            if (!point.HasValue) return;
            var sample = app.History.Latest;
            bool fresh = sample != null && !sample.IsStale(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(8));
            annotation.text = $"{app.Profile.name}  ·  {F(app.Profile.kw)} kW (placa)\n" +
                $"I {FormatMetric("current")}   n {FormatMetric("rpm")}   f {FormatMetric("frequency")}   T {FormatMetric("temperature")}\n" +
                (fresh ? StateText(sample.State) : "Telemetria indisponível ou desatualizada");
            var size = noteLayer.worldBound.size;
            Vector2 origin = Vector2.Scale(point.Value, size);
            var labelPosition = origin + new Vector2(-105, -105);
            labelPosition.x = Mathf.Clamp(labelPosition.x, 8, Mathf.Max(8, size.x - 255));
            labelPosition.y = Mathf.Clamp(labelPosition.y, 110, Mathf.Max(110, size.y - 98));
            annotation.style.left = labelPosition.x;
            annotation.style.top = labelPosition.y;
            annotationOrigin = origin;
            annotationPosition = labelPosition;

            string FormatMetric(string key)
            {
                var reading = sample?.Get(key) ?? default;
                if (!fresh || reading.Origin == DataOrigin.Unavailable) return "—";
                var metric = Array.Find(Metric.All, m => m.Key == key);
                return F(reading.Value) + " " + metric.Unit + " (" + OriginText(reading.Origin) + ")";
            }
        }

        void DrawAnnotation(MeshGenerationContext context)
        {
            if (!annotationOrigin.HasValue) return;
            var painter = context.painter2D;
            painter.strokeColor = new Color(0.49f, 0.83f, 1f);
            painter.lineWidth = 1.5f;
            painter.BeginPath();
            painter.MoveTo(annotationOrigin.Value);
            painter.LineTo(annotationPosition + new Vector2(105, 55));
            painter.Stroke();
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(document);
            UnityEngine.Object.Destroy(panel);
        }

        static string F(double value, string format = "0.0") => value.ToString(format, Pt);
        static VisualElement Add(VisualElement parent, string classes = null)
        {
            var node = new VisualElement();
            Class(node, classes);
            parent.Add(node);
            return node;
        }
        static void Class(VisualElement node, string classes)
        {
            if (classes == null) return;
            foreach (string name in classes.Split(' ')) if (name.Length != 0) node.AddToClassList(name);
        }
        static Label Text(VisualElement parent, string value, string classes = null)
        {
            var label = new Label(value) { enableRichText = false };
            Class(label, classes);
            parent.Add(label);
            return label;
        }
        static Button Button(VisualElement parent, string label, Action click, string classes = null)
        {
            var button = new Button(click) { text = label };
            Class(button, classes);
            parent.Add(button);
            return button;
        }
        static Label Card(VisualElement parent, string title, string unit)
        {
            var card = Add(parent, "card");
            Text(card, title, "kicker");
            var value = Text(card, "—", "value");
            Text(card, unit, "caption");
            return value;
        }

        static void IgnorePicking(VisualElement node)
        {
            node.pickingMode = PickingMode.Ignore;
            foreach (var child in node.Children()) IgnorePicking(child);
        }
    }
}
