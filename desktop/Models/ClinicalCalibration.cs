using System;

namespace Ignite.Desktop.Models
{
    /// <summary>
    /// Radiometrische und räumliche Kalibrierungsparameter für klinische LWIR-Thermogramme.
    /// Gewährleistet konsistente Temperatur- und Geometriemessung über Cursor, Sonden, ROIs und Arztberichte.
    /// </summary>
    public class RadiometricCalibration
    {
        public double TMinC { get; set; } = 20.0;
        public double TMaxC { get; set; } = 42.0;
        public double Emissivity { get; set; } = 0.98;
        public double AmbientTempC { get; set; } = 22.0;
        public double ReflectedTempC { get; set; } = 22.0;
        public double PixelPitchMm { get; set; } = 0.6;
        public int AcclimatizationMinutes { get; set; } = 15;
        public string CameraModel { get; set; } = "LWIR 8-14 um";
        public bool IsSpatiallyCalibrated { get; set; } = false;

        public double SpanK => Math.Max(0.1, TMaxC - TMinC);

        /// <summary>
        /// Konvertiert einen radiometrischen 8-Bit-Rohwert (0..255) in °C inklusive
        /// Stefan-Boltzmann-Emissionsgrad- und Umgebungskompensation (sofern ε &lt; 1,0).
        /// </summary>
        public double RawToCelsius(double rawVal) => RawToCelsius(rawVal, applyEmissivityCorrection: true);

        /// <summary>
        /// Konvertiert einen 8-Bit-Rohwert (0..255) optional mit oder ohne Emissionsgradkompensation in °C.
        /// </summary>
        public double RawToCelsius(double rawVal, bool applyEmissivityCorrection)
        {
            double norm = Math.Clamp(rawVal, 0.0, 255.0) / 255.0;
            double apparentC = TMinC + norm * SpanK;
            return applyEmissivityCorrection ? EmissivityCorrectedCelsius(apparentC) : apparentC;
        }

        /// <summary>
        /// Konvertiert eine Grauwert-Differenz in eine Temperaturdifferenz [K].
        /// </summary>
        public double RawDeltaToKelvin(double rawDelta)
        {
            return (rawDelta / 255.0) * SpanK;
        }

        /// <summary>
        /// Inverse Zuordnung von Objekttemperatur [°C] (inkl. Emissionsgradmodell) auf den 8-Bit-Rohwert.
        /// </summary>
        public byte CelsiusToRaw(double tempC)
        {
            double eps = Math.Clamp(Emissivity, 0.1, 1.0);
            double apparentC = tempC;
            if (Math.Abs(eps - 1.0) > 1e-6)
            {
                double tObjK = Math.Max(1.0, tempC + 273.15);
                double tReflK = Math.Max(1.0, ReflectedTempC + 273.15);
                double tApp4 = eps * Math.Pow(tObjK, 4) + (1.0 - eps) * Math.Pow(tReflK, 4);
                apparentC = Math.Pow(Math.Max(1.0, tApp4), 0.25) - 273.15;
            }

            double norm = (apparentC - TMinC) / SpanK;
            return (byte)Math.Clamp((int)Math.Round(norm * 255.0), 0, 255);
        }

        public double PixelsToMm(double px)
        {
            double pitch = Math.Max(0.01, PixelPitchMm);
            return px * pitch;
        }

        public double SquarePixelsToMm2(double px2)
        {
            double pitch = Math.Max(0.01, PixelPitchMm);
            return px2 * pitch * pitch;
        }

        /// <summary>
        /// Stefan-Boltzmann T^4-Kompensation der reflektierten Umgebungstemperatur:
        /// T_obj = ((T_app^4 - (1 - ε) · T_refl^4) / ε)^(1/4) - 273,15 °C.
        /// </summary>
        public double EmissivityCorrectedCelsius(double apparentC)
        {
            double eps = Math.Clamp(Emissivity, 0.1, 1.0);
            if (Math.Abs(eps - 1.0) <= 1e-6)
                return apparentC;

            double tAppK = Math.Max(1.0, apparentC + 273.15);
            double tReflK = Math.Max(1.0, ReflectedTempC + 273.15);
            double tObj4 = (Math.Pow(tAppK, 4) - (1.0 - eps) * Math.Pow(tReflK, 4)) / eps;

            double minK4 = Math.Pow(173.15, 4); // -100 °C Sicherheitsuntergrenze
            double maxK4 = Math.Pow(573.15, 4); // +300 °C Sicherheitsobergrenze
            double clamped4 = Math.Clamp(tObj4, minK4, maxK4);
            return Math.Pow(clamped4, 0.25) - 273.15;
        }

        public RadiometricCalibration Clone()
        {
            return new RadiometricCalibration
            {
                TMinC = TMinC,
                TMaxC = TMaxC,
                Emissivity = Emissivity,
                AmbientTempC = AmbientTempC,
                ReflectedTempC = ReflectedTempC,
                PixelPitchMm = PixelPitchMm,
                AcclimatizationMinutes = AcclimatizationMinutes,
                CameraModel = CameraModel,
                IsSpatiallyCalibrated = IsSpatiallyCalibrated
            };
        }
    }
}
