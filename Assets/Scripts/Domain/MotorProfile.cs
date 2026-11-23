using System;
using System.Collections.Generic;

namespace WegMotor.Domain
{
    public enum MotorKind { ThreePhase, SinglePhase }
    public enum AuxiliaryCircuit { Off, Permanent, StartOnly }

    [Serializable]
    public sealed class MotorProfile
    {
        public string id, name, manufacturer, line, productCode, serial, source;
        public string frame, protection, mounting, ventilation, insulation;
        public bool demonstration;
        public MotorKind kind;
        public AuxiliaryCircuit auxiliary;
        public int poles;
        public double frequencyHz, ratedRpm, kw, cv, powerFactor, efficiency, serviceFactor;
        public double radiusM, bodyLengthM, auxiliaryRatio, auxiliaryLagDeg;
        public double[] volts, amps;
        public string PhaseName => kind == MotorKind.ThreePhase ? "Trifásico" : "Monofásico";
        public double SynchronousRpm => InductionMath.SynchronousRpm(frequencyHz, poles);
    }

    public interface IMotorRepository
    {
        IReadOnlyList<MotorProfile> Profiles { get; }
        MotorProfile Find(string id);
    }

    public interface IMotorIdentificationService
    {
        MotorProfile Resolve(string marker);
    }

    public interface IMotorDataValidator
    {
        bool TryValidate(MotorProfile profile, out string error);
    }

    public sealed class MotorDataValidator : IMotorDataValidator
    {
        public bool TryValidate(MotorProfile p, out string error)
        {
            error = "Perfil incompleto ou grandezas nominais fora dos limites.";
            if (p == null || string.IsNullOrWhiteSpace(p.id) || p.id.Length > 64 ||
                string.IsNullOrWhiteSpace(p.name) || p.name.Length > 120 ||
                string.IsNullOrWhiteSpace(p.manufacturer) ||
                !Enum.IsDefined(typeof(MotorKind), p.kind) ||
                !Enum.IsDefined(typeof(AuxiliaryCircuit), p.auxiliary) ||
                (p.kind == MotorKind.ThreePhase && p.auxiliary != AuxiliaryCircuit.Off) ||
                (!p.demonstration && (!Uri.TryCreate(p.source, UriKind.Absolute, out var source) || source.Scheme != "https")) ||
                p.poles < 2 || p.poles > 24 || p.poles % 2 != 0 ||
                !In(p.frequencyHz, 1, 400) || !In(p.ratedRpm, 1, p.SynchronousRpm) ||
                !In(p.kw, 0.001, 20000) || !In(p.cv, 0, 30000) ||
                !In(p.powerFactor, 0, 1) || !In(p.efficiency, 0, 100) || !In(p.serviceFactor, 0, 3) ||
                !In(p.radiusM, 0.02, 5) || !In(p.bodyLengthM, 0.02, 10) ||
                !In(p.auxiliaryRatio, 0, 2) || !In(p.auxiliaryLagDeg, -180, 180) ||
                p.volts == null || p.amps == null || p.volts.Length != p.amps.Length ||
                p.volts.Length < 1 || p.volts.Length > 8)
                return false;
            for (int i = 0; i < p.volts.Length; i++)
                if (!In(p.volts[i], 1, 15000) || !In(p.amps[i], 0.001, 20000))
                    return false;
            error = null;
            return true;
        }

        internal static bool In(double value, double min, double max) => value >= min && value <= max;
    }
}
