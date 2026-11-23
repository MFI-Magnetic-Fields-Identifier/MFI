using System;
using UnityEngine;
using UnityEngine.UIElements;
using WegMotor.Domain;

namespace WegMotor
{
    public sealed partial class LabInterface
    {
        VisualElement waveform;

        void DrawWaveform()
        {
            Text(Content, "Correntes em um ciclo elétrico", "section");
            waveform = Add(Content, "chart waveform");
            waveform.generateVisualContent += PaintWaveform;
            var legend = Add(Content, "row");
            bool single = app.Settings.Kind == MotorKind.SinglePhase;
            Swatch(legend, app.Field.Colors[1]);
            Text(legend, single ? "Principal   " : "A   ", "caption");
            Swatch(legend, app.Field.Colors[2]);
            Text(legend, single ? "Auxiliar   " : "B   ", "caption");
            if (!single)
            {
                Swatch(legend, app.Field.Colors[3]);
                Text(legend, "C   ", "caption");
            }
            Text(legend, "0° → 360°", "caption");
        }

        void PaintWaveform(MeshGenerationContext context)
        {
            var size = waveform.contentRect.size;
            if (size.x < 50 || size.y < 20) return;
            var painter = context.painter2D;
            var settings = app.Settings;
            double amplitude = Math.Max(0.1, Math.Max(settings.CurrentA, Math.Max(settings.CurrentB, settings.CurrentC)));
            int traces = settings.Kind == MotorKind.ThreePhase ? 3 : 2;
            float left = 12, width = size.x - 24, middle = size.y * 0.5f;
            painter.strokeColor = new Color(0.18f, 0.29f, 0.43f);
            painter.lineWidth = 1;
            for (int i = 0; i <= 4; i++)
            {
                float x = left + i * width / 4;
                Segment(new Vector2(x, 10), new Vector2(x, size.y - 10));
            }
            Segment(new Vector2(left, middle), new Vector2(left + width, middle));
            for (int phase = 0; phase < traces; phase++)
            {
                painter.strokeColor = app.Field.Colors[phase + 1];
                painter.lineWidth = 1.6f;
                painter.BeginPath();
                for (int j = 0; j <= 48; j++)
                {
                    var frame = AnalyticField.EvaluateAt(settings, InductionMath.Tau * j / 48.0, app.Clock.RotorRpm);
                    double current = phase == 0 ? frame.CurrentA : phase == 1 ? frame.CurrentB : frame.CurrentC;
                    var point = new Vector2(left + width * j / 48, middle - (float)(current / amplitude) * (middle - 10));
                    if (j == 0) painter.MoveTo(point);
                    else painter.LineTo(point);
                }
                painter.Stroke();
            }
            double angle = (app.Clock.ElectricalAngle + InductionMath.Tau) % InductionMath.Tau;
            float cursor = left + (float)(angle / InductionMath.Tau) * width;
            painter.lineWidth = 1;
            painter.strokeColor = new Color(0.85f, 0.95f, 1, 0.7f);
            Segment(new Vector2(cursor, 8), new Vector2(cursor, size.y - 8));

            void Segment(Vector2 start, Vector2 end)
            {
                painter.BeginPath();
                painter.MoveTo(start);
                painter.LineTo(end);
                painter.Stroke();
            }
        }
    }
}
