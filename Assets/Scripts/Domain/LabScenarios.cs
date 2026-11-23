using System;

namespace WegMotor.Domain
{
    public sealed class LabScenario
    {
        public readonly string Title, Explanation, Observe;
        public readonly MotorKind Kind;
        public readonly Action<SimulationSettings> Configure;
        public readonly bool CutPower;

        LabScenario(string title, string explanation, string observe, MotorKind kind,
            Action<SimulationSettings> configure, bool cutPower = false)
        {
            Title = title; Explanation = explanation; Observe = observe; Kind = kind;
            Configure = configure; CutPower = cutPower;
        }

        public static readonly LabScenario[] All =
        {
            new LabScenario("Trifásico equilibrado", "Três correntes senoidais de mesma amplitude com separação elétrica de 120°.",
                "Ative A, B e C e compare cada contribuição com a onda resultante.", MotorKind.ThreePhase, s => { }),
            new LabScenario("Inversão de duas fases", "A sequência ACB inverte o sentido da onda viajante.",
                "Alterne ABC e ACB e observe a rotação do campo.", MotorKind.ThreePhase, s => s.Reverse = true),
            new LabScenario("Frequência de alimentação", "A velocidade síncrona varia diretamente com a frequência.",
                "Compare 30 Hz e 60 Hz mantendo quatro polos.", MotorKind.ThreePhase, s => s.Frequency = 30),
            new LabScenario("Número de polos", "A ordem da harmônica espacial é igual ao número de pares de polos.",
                "Reduza de oito para quatro polos e compare a velocidade e a seção de campo.", MotorKind.ThreePhase, s => s.Poles = 8),
            new LabScenario("Campo e rotor", "O rotor de indução em regime motor gira abaixo da velocidade síncrona.",
                "Varie a rotação manual e observe o escorregamento calculado.", MotorKind.ThreePhase, s => { s.ManualRotor = true; s.ManualRotorRpm = 1500; }),
            new LabScenario("Partida monofásica", "O enrolamento auxiliar defasado cria uma componente girante dominante. O circuito de partida abre a 75% da rotação síncrona no modelo.",
                "Use o passo temporal e observe a desconexão do auxiliar.", MotorKind.SinglePhase, s => s.Auxiliary = AuxiliaryCircuit.StartOnly),
            new LabScenario("Campo monofásico pulsante", "O enrolamento principal isolado produz duas ondas contrarrotativas de amplitudes iguais.",
                "Ative Direto e Reverso e compare as contribuições.", MotorKind.SinglePhase, s => s.Auxiliary = AuxiliaryCircuit.Off),
            new LabScenario("Defasagem do auxiliar", "Uma diferença na fase da corrente resulta no desequilíbrio das ondas direta e reversa.",
                "Compare o atraso de 35° com o de 90°.", MotorKind.SinglePhase, s => { s.Auxiliary = AuxiliaryCircuit.Permanent; s.AuxiliaryLag = 35; }),
            new LabScenario("Desequilíbrio trifásico", "Correntes de amplitudes diferentes alteram a superposição vetorial.",
                "Diminua a fase B e acompanhe as mudanças de direção e intensidade.", MotorKind.ThreePhase, s => s.CurrentB *= 0.35),
            new LabScenario("Desligamento e desaceleração", "O campo imposto zera e a rotação decai segundo uma função exponencial didática.",
                "Reinicie para repetir e use a escala de reprodução para acelerar a observação.", MotorKind.ThreePhase, s => { }, true)
        };
    }
}
