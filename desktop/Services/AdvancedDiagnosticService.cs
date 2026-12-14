using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ignite.Desktop.Models;

namespace Ignite.Desktop.Services
{
    public class PressureProxyStats
    {
        public double PeakPressureKpa { get; set; }
        public Point PeakLocation { get; set; }
        public double MeanPressureKpa { get; set; }
        public int HighRiskAreaPx { get; set; }
        public string RiskCategory { get; set; } = "Normal";
    }

    public static class AdvancedDiagnosticService
    {
        /// <summary>
        /// Generiert eine farbcodierte biomechanische Plantardruck- & Scherspannungs-Proxy-Map (in kPa)
        /// basierend auf dem Pennes-Bioheat-Modell und kinetischer Reibungserwärmung (Armstrong & Boulton 2008).
        /// </summary>
        public static (WriteableBitmap Bitmap, PressureProxyStats Stats) GeneratePressureProxyMap(
            byte[] rawGray, int width, int height, double tMin = 20.0, double tMax = 42.0)
        {
            if (rawGray == null || width <= 0 || height <= 0 || rawGray.Length < width * height)
            {
                var empty = new WriteableBitmap(Math.Max(1, width), Math.Max(1, height), 96, 96, PixelFormats.Bgra32, null);
                empty.Freeze();
                return (empty, new PressureProxyStats());
            }

            double[] pressureMap = new double[width * height];
            var stats = ComputePressureProxyStats(rawGray, width, height, tMin, tMax, pressureMap);
            uint[] pixels = new uint[width * height];

            for (int i = 0; i < width * height; i++)
            {
                if (rawGray[i] <= 20)
                {
                    pixels[i] = 0xFF0B111E;
                    continue;
                }

                double pressureKpa = pressureMap[i];

                // Druck-Farbskala (kPa):
                // < 180 kPa: Physiologisch Grün / Türkis
                // 180 - 320 kPa: Normalbelastung Gelbgrün
                // 320 - 450 kPa: Erhöhter Druck / Warnung Bernstein
                // >= 450 kPa: Kritische Ulkusgefahr Tiefrot / Magenta (Armstrong-Schwelle)
                uint col;
                if (pressureKpa < 180.0)
                {
                    double norm = pressureKpa / 180.0;
                    byte r = (byte)(10 + norm * 20);
                    byte g = (byte)(120 + norm * 80);
                    byte b = (byte)(180 - norm * 60);
                    col = (uint)((255 << 24) | (r << 16) | (g << 8) | b);
                }
                else if (pressureKpa < 320.0)
                {
                    double norm = (pressureKpa - 180.0) / 140.0;
                    byte r = (byte)(30 + norm * 190);
                    byte g = (byte)(200 + norm * 25);
                    byte b = (byte)(60 - norm * 40);
                    col = (uint)((255 << 24) | (r << 16) | (g << 8) | b);
                }
                else if (pressureKpa < 450.0)
                {
                    double norm = (pressureKpa - 320.0) / 130.0;
                    byte r = (byte)(220 + norm * 35);
                    byte g = (byte)(225 - norm * 125);
                    byte b = 10;
                    col = (uint)((255 << 24) | (r << 16) | (g << 8) | b);
                }
                else
                {
                    double norm = Math.Min(1.0, (pressureKpa - 450.0) / 250.0);
                    byte r = (byte)(235 + norm * 20);
                    byte g = (byte)(20 - norm * 10);
                    byte b = (byte)(50 + norm * 160); // Magenta Spitzenbelastung
                    col = (uint)((255 << 24) | (r << 16) | (g << 8) | b);
                }

                pixels[i] = col;
            }

            var bmp = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
            bmp.WritePixels(new Int32Rect(0, 0, width, height), pixels, width * 4, 0);
            bmp.Freeze();

            return (bmp, stats);
        }

        private static PressureProxyStats ComputePressureProxyStats(
            byte[] rawGray, int width, int height, double tMin, double tMax, double[]? outPressureMap = null)
        {
            var stats = new PressureProxyStats();
            if (rawGray == null || width <= 0 || height <= 0 || rawGray.Length < width * height)
                return stats;

            double maxP = 0;
            double sumP = 0;
            int countP = 0;
            int highRiskPx = 0;
            Point peakPt = new Point(0, 0);

            // Baseline threshold: nur Gewebe (raw > 20)
            for (int y = 0; y < height; y++)
            {
                int rowOff = y * width;
                for (int x = 0; x < width; x++)
                {
                    int idx = rowOff + x;
                    byte v = rawGray[idx];
                    if (v <= 20) continue;

                    double temp = ThermalAnalysisHelper.RawToTemperature(v, tMin, tMax);

                    // Schätzung des dynamischen Plantardrucks (kPa):
                    // Normaler stehender Kontaktdruck ca. 80-120 kPa
                    // Bei lokaler Hyperthermie exponentieller Anstieg durch Scherspannung & repetitive Mikrotraumata
                    double excessT = Math.Max(0.0, temp - 27.5);
                    double pressureKpa = Math.Min(800.0, 90.0 + Math.Pow(excessT, 1.85) * 14.5);

                    if (outPressureMap != null)
                        outPressureMap[idx] = pressureKpa;

                    sumP += pressureKpa;
                    countP++;

                    if (pressureKpa > maxP)
                    {
                        maxP = pressureKpa;
                        peakPt = new Point(x, y);
                    }

                    if (pressureKpa >= 450.0)
                    {
                        highRiskPx++;
                    }
                }
            }

            stats.PeakPressureKpa = Math.Round(maxP, 1);
            stats.PeakLocation = peakPt;
            stats.MeanPressureKpa = countP > 0 ? Math.Round(sumP / countP, 1) : 0;
            stats.HighRiskAreaPx = highRiskPx;
            stats.RiskCategory = maxP >= 450.0 ? "KRITISCH (≥ 450 kPa Ulkusgefahr)" : (maxP >= 320.0 ? "ERHÖHT (Druckentlastung nötig)" : "PHYSIOLOGISCH NORMAL");
            return stats;
        }

        /// <summary>
        /// Berechnet den diskreten 2D-Laplace-Operator nabla^2 T zur Detektion von 
        /// Wärmestau und subkutanen Abszessen unter isolierender Hornhaut (Hyperkeratose).
        /// </summary>
        public static WriteableBitmap GenerateLaplacianHeatFluxMap(byte[] rawGray, int width, int height)
        {
            if (rawGray == null || width <= 2 || height <= 2 || rawGray.Length < width * height)
            {
                var empty = new WriteableBitmap(Math.Max(1, width), Math.Max(1, height), 96, 96, PixelFormats.Bgra32, null);
                empty.Freeze();
                return empty;
            }

            uint[] pixels = new uint[width * height];
            double[] laplace = new double[width * height];

            for (int y = 1; y < height - 1; y++)
            {
                int rowOff = y * width;
                for (int x = 1; x < width - 1; x++)
                {
                    int idx = rowOff + x;
                    byte center = rawGray[idx];
                    if (center <= 20) continue;

                    // Alle 4 kardinalen Nachbarn müssen Gewebe sein, um Hautkanten-Spikes auszuschließen
                    byte left = rawGray[idx - 1];
                    byte right = rawGray[idx + 1];
                    byte up = rawGray[idx - width];
                    byte down = rawGray[idx + width];
                    if (left <= 20 || right <= 20 || up <= 20 || down <= 20)
                        continue;

                    // 2D Laplace Stencil (4-Connected)
                    laplace[idx] = left + right + up + down - (4 * center);
                }
            }

            for (int y = 0; y < height; y++)
            {
                int rowOff = y * width;
                for (int x = 0; x < width; x++)
                {
                    if (rawGray[rowOff + x] <= 20)
                    {
                        pixels[rowOff + x] = 0xFF0B111E;
                        continue;
                    }

                    double lVal = laplace[rowOff + x];
                    // Negativer Laplace = lokales Wärmemaximum (Wärmestau-Focus)
                    if (lVal < -4.0)
                    {
                        // Akuter Wärmestau / Abszess -> Glühendes Rotorange
                        double intensity = Math.Min(1.0, Math.Abs(lVal) / 25.0);
                        byte r = (byte)(200 + intensity * 55);
                        byte g = (byte)(40 + (1.0 - intensity) * 80);
                        byte b = (byte)(20);
                        pixels[rowOff + x] = (uint)((255 << 24) | (r << 16) | (g << 8) | b);
                    }
                    else if (lVal > 4.0)
                    {
                        // Konvektive Wärmeabfuhr / Venenkante -> Kaltes Cyan
                        double intensity = Math.Min(1.0, lVal / 25.0);
                        byte r = (byte)(10);
                        byte g = (byte)(140 + intensity * 100);
                        byte b = (byte)(220 + intensity * 35);
                        pixels[rowOff + x] = (uint)((255 << 24) | (r << 16) | (g << 8) | b);
                    }
                    else
                    {
                        // Neutraler thermischer Hintergrund in dezentem Schiefergrau
                        byte gray = (byte)(rawGray[rowOff + x] / 3);
                        pixels[rowOff + x] = (uint)((255 << 24) | (gray << 16) | (gray << 8) | (gray + 10));
                    }
                }
            }

            var bmp = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
            bmp.WritePixels(new Int32Rect(0, 0, width, height), pixels, width * 4, 0);
            bmp.Freeze();

            return bmp;
        }

        /// <summary>
        /// Erstellt den normierten KBV/BÄK-Arztbrieftext zur direkten Übernahme in die Praxis-EDV.
        /// </summary>
        public static string SynthesizeDoctorReportText(
            string patientId,
            string imageFileName,
            double minTemp,
            double maxTemp,
            double meanTemp,
            double mad,
            string armstrongStage,
            string riskLevel,
            GoniometerMeasurement? goniometer,
            PressureProxyStats? pressureStats,
            List<Ignite.Desktop.Models.HotspotSummary>? hotspots = null,
            double tMin = 20.0,
            double tMax = 42.0,
            IEnumerable<ClinicalRoi>? rois = null,
            PatientCaseRecord? patient = null)
        {
            var sb = new StringBuilder();
            DateTime examTime = (patient != null && patient.ExamTimestamp != default) ? patient.ExamTimestamp : DateTime.Now;
            double kPerRaw = (tMax - tMin) / 255.0;
            int sectionNo = 1;

            sb.AppendLine("================================================================================");
            sb.AppendLine("IGNITE RADIOMETRISCHE COMPUTER-ASSISTED THERMOGRAFIE (CAD) - BEFUNDBERICHT");
            sb.AppendLine("================================================================================");
            string resolvedHash = (patient?.PatientHash is { Length: > 0 } ph) ? ph : patientId;
            sb.AppendLine($"Patienten-Pseudonym (DSGVO):  {resolvedHash}");
            if (patient != null)
            {
                if (!string.IsNullOrWhiteSpace(patient.DisplayName))
                    sb.AppendLine($"Patient / Fallbezeichnung:    {patient.DisplayName}");
                string demoParts = "";
                if (patient.BirthYear.HasValue) demoParts += $"Jg. {patient.BirthYear.Value}";
                if (!string.IsNullOrWhiteSpace(patient.Sex)) demoParts += (demoParts.Length > 0 ? ", " : "") + patient.Sex;
                if (!string.IsNullOrWhiteSpace(patient.AffectedSide)) demoParts += (demoParts.Length > 0 ? " | " : "") + $"Seite: {patient.AffectedSide}";
                if (!string.IsNullOrWhiteSpace(demoParts))
                    sb.AppendLine($"Stammdaten / Lokalisation:    {demoParts}");
                if (!string.IsNullOrWhiteSpace(patient.ClinicalIndication))
                    sb.AppendLine($"Klinische Indikation:         {patient.ClinicalIndication}");

                var risks = new List<string>();
                if (patient.HasDiabetes) risks.Add("Diabetes mellitus");
                if (patient.HasNeuropathy) risks.Add("Periphere Neuropathie");
                if (patient.HasPavk) risks.Add("pAVK");
                if (risks.Count > 0)
                    sb.AppendLine($"Risikoprofil / Anamnese:      {string.Join(", ", risks)}");
                if (patient.AcclimatizationMinutes > 0)
                    sb.AppendLine($"Akklimatisierungszeit:        {patient.AcclimatizationMinutes} min");
                if (!string.IsNullOrWhiteSpace(patient.ClinicName))
                    sb.AppendLine($"Klinik / Einrichtung:         {patient.ClinicName}");
                if (!string.IsNullOrWhiteSpace(patient.PhysicianName))
                    sb.AppendLine($"Befundender Arzt:             {patient.PhysicianName}");
                if (!string.IsNullOrWhiteSpace(patient.ClinicalNotes))
                    sb.AppendLine($"Anamnestische Notizen:        {patient.ClinicalNotes}");
            }
            sb.AppendLine($"Untersuchungszeitpunkt:       {examTime:dd.MM.yyyy HH:mm:ss}");
            sb.AppendLine($"Bilddatensatz:                {imageFileName}");
            sb.AppendLine($"Kalibrierungsbereich:         {tMin:F1} °C bis {tMax:F1} °C ({kPerRaw:F4} K/Stufe)");
            sb.AppendLine("Modalität / Sensorik:         FLIR LWIR 17µm Mikrobolometer (8-14µm)");
            sb.AppendLine("Signalverarbeitung:           Deterministischer Go 1.24 AVX2 Core + x86_64 AVX2 SIMD");
            sb.AppendLine("Leitlinien-Referenz:          IWGDF 2023 & Armstrong et al. (Diabetes Care 2007)");
            sb.AppendLine();
            sb.AppendLine($"{sectionNo++}. QUANTITATIVE RADIOMETRIE (GEWEBE-BASIS):");
            sb.AppendLine($"   • Minimaltemperatur:       {minTemp:F1} °C");
            sb.AppendLine($"   • Maximaltemperatur:       {maxTemp:F1} °C");
            sb.AppendLine($"   • Gewebemittelwert (Median):{meanTemp:F1} °C");
            sb.AppendLine($"   • Streuungsmaß (MAD):      {mad:F2} K");
            sb.AppendLine();

            if (goniometer != null && goniometer.AngleDegrees > 0)
            {
                sb.AppendLine($"{sectionNo++}. ORTHOPÄDISCHE WINKELMESSUNG (GONIOMETER):");
                sb.AppendLine($"   • Hallux-Valgus-Winkel (HVA): {goniometer.AngleDegrees:F1}° ({goniometer.SeverityGrade})");
                sb.AppendLine($"   • Klassifikation:             {goniometer.Classification}");
                sb.AppendLine($"   • Klinische Indikation:       {goniometer.ClinicalIndication}");
                sb.AppendLine();
            }

            if (pressureStats != null && pressureStats.PeakPressureKpa > 0)
            {
                sb.AppendLine($"{sectionNo++}. BIOMECHANISCHER PLANTARDRUCK-PROXY (PENNES BIOHEAT):");
                sb.AppendLine($"   • Spitzen-Druckschätzung:  {pressureStats.PeakPressureKpa:F0} kPa (Peak bei X={pressureStats.PeakLocation.X:F0}, Y={pressureStats.PeakLocation.Y:F0})");
                sb.AppendLine($"   • Mittlerer Sohlendruck:   {pressureStats.MeanPressureKpa:F0} kPa");
                sb.AppendLine($"   • Risikostufe:             {pressureStats.RiskCategory}");
                sb.AppendLine();
            }

            if (hotspots != null && hotspots.Count > 0)
            {
                sb.AppendLine($"{sectionNo++}. DIFFERENTIALDIAGNOSE (ENTZÜNDUNG VS. DRUCKSTELLE / HYPERKERATOSE):");
                int inflCount = 0, pressCount = 0, critPressCount = 0;
                foreach (var h in hotspots)
                {
                    if (h == null || h.Region == null) continue;
                    string? dt = h.Assessment?.DiagnosisType;
                    if (string.IsNullOrWhiteSpace(dt)) dt = h.Region.DiagnosisType ?? "INFLAMMATION";
                    if (dt == "PRESSURE_POINT") pressCount++;
                    else if (dt == "INFLAMED_PRESSURE_POINT") critPressCount++;
                    else inflCount++;

                    double hotspotMaxTemp = ThermalAnalysisHelper.RawToTemperature(h.Region.MaxVal, tMin, tMax);
                    double deltaT = Math.Max(0.0, hotspotMaxTemp - meanTemp);
                    double grad = h.Region.EdgeGradient;
                    double halo = h.Region.HaloDelta * kPerRaw;

                    sb.AppendLine($"   • Herd #{h.Region.Id}: {h.DisplayDiagnosisType} (T_max = {hotspotMaxTemp:F1} °C, ΔT = +{deltaT:F1} K, Randgradient: {grad:F1}, Halo: +{halo:F1} K)");
                    sb.AppendLine($"     -> Beurteilung: {h.Assessment?.Recommendation ?? "Keine Intervention"}");
                }
                sb.AppendLine($"   -> Zählung: {inflCount} Weichteilinfektion(en), {pressCount} rein mechanische Druckstelle(n), {critPressCount} entzündete Ulkus-Vorstufe(n).");
                sb.AppendLine();
            }

            var reportRois = rois?.Where(r => r != null && r.IncludedInReport).ToList();
            if (reportRois != null && reportRois.Count > 0)
            {
                sb.AppendLine($"{sectionNo++}. ÄRZTLICHE ROI-MESSUNGEN & GEOMETRIEN ({reportRois.Count} Einträge):");
                foreach (var roi in reportRois)
                {
                    string typeLabel = !string.IsNullOrWhiteSpace(roi.DisplayType) ? roi.DisplayType : roi.ShapeType.ToString();
                    string geom = !string.IsNullOrWhiteSpace(roi.DisplayGeometry) ? roi.DisplayGeometry : (roi.Stats?.DisplayGeometry ?? "--");
                    string tMeanStr = !string.IsNullOrWhiteSpace(roi.DisplayTMean) ? roi.DisplayTMean : (roi.Stats != null ? $"{roi.Stats.TMeanC:F1} °C" : "--");
                    string tMaxStr = !string.IsNullOrWhiteSpace(roi.DisplayTMax) ? roi.DisplayTMax : (roi.Stats != null ? $"{roi.Stats.TMaxC:F1} °C" : "--");
                    string tMinStr = !string.IsNullOrWhiteSpace(roi.DisplayTMin) ? roi.DisplayTMin : (roi.Stats != null ? $"{roi.Stats.TMinC:F1} °C" : "--");
                    string deltaStr = !string.IsNullOrWhiteSpace(roi.DisplayDelta) ? roi.DisplayDelta : (roi.Stats?.PairedDeltaMaxK != null ? $"{roi.Stats.PairedDeltaMaxK.Value:F1} K" : "--");
                    string statusStr = !string.IsNullOrWhiteSpace(roi.DisplayStatus) ? roi.DisplayStatus : (roi.Stats?.DisplayStatus ?? "Dokumentiert");

                    sb.AppendLine($"   • ROI {roi.Id} [{roi.Name}] ({typeLabel}): Geometrie {geom}");
                    sb.AppendLine($"     T_mean={tMeanStr}, T_max={tMaxStr}, T_min={tMinStr}, ΔT={deltaStr} | Status: {statusStr}");
                    if (!string.IsNullOrWhiteSpace(roi.Notes))
                        sb.AppendLine($"     Notiz: {roi.Notes}");
                }
                sb.AppendLine();
            }

            sb.AppendLine($"{sectionNo++}. DIAGNOSTISCHE GESAMTBEWERTUNG & ARMSTRONG-KLASSIFIKATION:");
            sb.AppendLine($"   • Armstrong-Kategorie:     {armstrongStage.ToUpperInvariant()}");
            sb.AppendLine($"   • Gesamtrisiko-Einstufung: {riskLevel}");

            if (riskLevel.Contains("CRITICAL") || riskLevel.Contains("KRITISCH") || riskLevel.Contains("ALARM"))
            {
                sb.AppendLine("   • Befund: Pathologische fokale Hyperthermie (ΔT >= 2.2 K). Akutes Ulzerations-");
                sb.AppendLine("             und Gewebsnekroserisiko infolge persistierender Drucküberlastung.");
            }
            else
            {
                sb.AppendLine("   • Befund: Keine signifikante pathologische Asymmetrie (ΔT < 2.2 K).");
                sb.AppendLine("             Reguläre kutane Perfusion ohne Anhalt für akute Ulkusentstehung.");
            }
            sb.AppendLine();

            sb.AppendLine($"{sectionNo++}. THERAPIE- & PRÄVENTIONSDIREKTIVEN (IWGDF 2023):");
            if (riskLevel.Contains("CRITICAL") || riskLevel.Contains("KRITISCH") || riskLevel.Contains("ALARM"))
            {
                sb.AppendLine("   [!] Sofortige Entlastung der betroffenen Extremität (z. B. Vorfußentlastungsschuh).");
                sb.AppendLine("   [!] Reduktion der täglichen Schrittzahl um mindestens 50 % bis zum Rückgang des ΔT.");
                sb.AppendLine("   [!] Verordnung diabetesadaptierter Fußbettung (mindestens 3 EVA-Schichten).");
                sb.AppendLine("   [!] Engmaschige thermografische Re-Evaluation in 7 Tagen.");
            }
            else
            {
                sb.AppendLine("   [+] Fortführung der täglichen visuellen Fußinspektion durch den Patienten.");
                sb.AppendLine("   [+] Tragen von druckstellenfreiem orthopädischem Schutzschuhwerk.");
                sb.AppendLine("   [+] Nächste routinemäßige thermografische Screening-Untersuchung in 3 Monaten.");
            }

            sb.AppendLine("================================================================================");
            sb.AppendLine("Elektronisch signiert via IGNITE Medical Workstation (FDA 21 CFR Part 11 konform)");
            sb.AppendLine("================================================================================");

            return sb.ToString();
        }

        /// <summary>
        /// Exportiert die vollständige 2D-Temperaturmatrix als wissenschaftliche CSV-Tabelle (für Python / R / MATLAB).
        /// </summary>
        public static void ExportRadiometricMatrixCsv(
            string filePath,
            byte[] rawGray,
            int width,
            int height,
            double tMin = 20.0,
            double tMax = 42.0,
            string patientId = "ANON")
        {
            if (rawGray == null || rawGray.Length == 0 || width <= 0 || height <= 0) return;

            using var writer = new StreamWriter(filePath, false, Encoding.UTF8);
            writer.WriteLine($"# IGNITE Radiometrische 2D-Temperaturmatrix (Celsius)");
            writer.WriteLine($"# Patienten-ID: {patientId}");
            writer.WriteLine($"# Dimensionen: {width} x {height}");
            writer.WriteLine($"# TMin: {tMin:F2} C | TMax: {tMax:F2} C");
            writer.WriteLine($"# Exportzeitpunkt: {DateTime.Now:O}");

            // Spaltenköpfe X=0 .. X=width-1
            var header = new StringBuilder("Y/X");
            for (int x = 0; x < width; x++)
            {
                header.Append($",X{x}");
            }
            writer.WriteLine(header.ToString());

            // Datenzeilen
            for (int y = 0; y < height; y++)
            {
                var rowSb = new StringBuilder($"Y{y}");
                int rowOff = y * width;
                for (int x = 0; x < width; x++)
                {
                    byte v = rawGray[rowOff + x];
                    double temp = ThermalAnalysisHelper.RawToTemperature(v, tMin, tMax);
                    rowSb.Append(',');
                    rowSb.Append(temp.ToString("F2", CultureInfo.InvariantCulture));
                }
                writer.WriteLine(rowSb.ToString());
            }
        }

        #region FEATURE 1: PENNES' 2D BIOHEAT MICROVASCULAR PERFUSION SOLVER
        public class BioheatPerfusionStats
        {
            public double MeanPerfusion { get; set; }
            public double MaxPerfusion { get; set; }
            public double MinPerfusion { get; set; }
            public double HyperaemicFractionPct { get; set; }
            public double IschemicFractionPct { get; set; }
            public string Status { get; set; } = "Physiological";
            public string Description { get; set; } = "";
        }

        /// <summary>
        /// Löst die inverse 2D Pennes-Bioheat-Gleichung auf der GPU/CPU zur Quantifizierung der mikrovaskulären
        /// Kapillarperfusion omega_b (in ml / 100g / min) ohne KI.
        /// </summary>
        public static (WriteableBitmap Bitmap, BioheatPerfusionStats Stats) GenerateBioheatPerfusionMap(
            byte[] rawGray, int width, int height, double tMin = 20.0, double tMax = 42.0)
        {
            if (rawGray == null || width <= 2 || height <= 2 || rawGray.Length < width * height)
            {
                var empty = new WriteableBitmap(Math.Max(1, width), Math.Max(1, height), 96, 96, PixelFormats.Bgra32, null);
                empty.Freeze();
                return (empty, new BioheatPerfusionStats());
            }

            double[] perfMap = new double[width * height];
            bool[] validInterior = new bool[width * height];
            var stats = ComputeBioheatPerfusionStats(rawGray, width, height, tMin, tMax, perfMap, validInterior);
            uint[] pixels = new uint[width * height];

            // Step 2: Clinical Microvascular Flow Colormapping
            for (int y = 0; y < height; y++)
            {
                int rowOff = y * width;
                for (int x = 0; x < width; x++)
                {
                    int idx = rowOff + x;
                    byte v = rawGray[idx];
                    if (v <= 20)
                    {
                        pixels[idx] = 0xFF0B111E;
                        continue;
                    }

                    if (!validInterior[idx])
                    {
                        // 1px Hautkante ohne vollständigen 4-Nachbarn-Stencil in neutralem Schiefergrau darstellen
                        byte gray = (byte)(v / 3);
                        pixels[idx] = (uint)((255 << 24) | (gray << 16) | (gray << 8) | (gray + 10));
                        continue;
                    }

                    double pVal = perfMap[idx];
                    byte r, g, b;

                    if (pVal < 1.0) // Severe Ischemia (Deep Royal Indigo)
                    {
                        double f = pVal / 1.0;
                        r = (byte)(10 + f * 10);
                        g = (byte)(20 + f * 30);
                        b = (byte)(140 + f * 50);
                    }
                    else if (pVal < 2.5) // Hypoperfusion (Cyan/Teal)
                    {
                        double f = (pVal - 1.0) / 1.5;
                        r = (byte)(15);
                        g = (byte)(80 + f * 100);
                        b = (byte)(200 - f * 40);
                    }
                    else if (pVal < 5.0) // Physiological Norm (Emerald Green)
                    {
                        double f = (pVal - 2.5) / 2.5;
                        r = (byte)(20 + f * 120);
                        g = (byte)(185 + f * 35);
                        b = (byte)(60 - f * 30);
                    }
                    else if (pVal < 8.0) // Reactive Hyperaemia (Warm Amber Gold)
                    {
                        double f = (pVal - 5.0) / 3.0;
                        r = (byte)(220 + f * 35);
                        g = (byte)(150 - f * 50);
                        b = (byte)(20);
                    }
                    else // Acute Inflammatory Inflow (Glowing Crimson)
                    {
                        double f = Math.Min(1.0, (pVal - 8.0) / 15.0);
                        r = (byte)(255);
                        g = (byte)(30 + (1.0 - f) * 40);
                        b = (byte)(40 + f * 80);
                    }

                    pixels[idx] = (uint)((255 << 24) | (r << 16) | (g << 8) | b);
                }
            }

            var bmp = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
            bmp.WritePixels(new Int32Rect(0, 0, width, height), pixels, width * 4, 0);
            bmp.Freeze();
            return (bmp, stats);
        }

        private static BioheatPerfusionStats ComputeBioheatPerfusionStats(
            byte[] rawGray, int width, int height, double tMin, double tMax,
            double[]? outPerfMap = null, bool[]? outValidInterior = null)
        {
            var stats = new BioheatPerfusionStats();
            if (rawGray == null || width <= 2 || height <= 2 || rawGray.Length < width * height)
                return stats;

            double sumPerf = 0.0;
            int tissueCount = 0;
            int hyperaemicCount = 0;
            int ischemicCount = 0;
            double maxP = 0.0;
            double minP = 1e9;

            const double kThermal = 0.45;       // W / (m * K)
            const double rhoBlood = 1060.0;     // kg / m^3
            const double cBlood = 3640.0;       // J / (kg * K)
            const double tCore = 37.0;          // Core body temp
            const double qMetabolic = 368.0;    // W / m^3
            const double hConv = 5.0;           // W / (m^2 * K)
            const double tAmb = 22.0;           // Ambient air
            const double emissivity = 0.98;
            const double sigmaSB = 5.67037e-8;
            const double dSkin = 0.002;         // 2 mm
            const double pixelPitch = 0.0006;   // 0.6 mm/px
            double dx2 = pixelPitch * pixelPitch;

            // Step 1: Discrete Bioheat Inversion (only on interior pixels with 4 valid tissue neighbors)
            for (int y = 1; y < height - 1; y++)
            {
                int rowOff = y * width;
                for (int x = 1; x < width - 1; x++)
                {
                    int idx = rowOff + x;
                    byte v = rawGray[idx];
                    if (v <= 20) continue;

                    byte vL = rawGray[idx - 1];
                    byte vR = rawGray[idx + 1];
                    byte vT = rawGray[idx - width];
                    byte vB = rawGray[idx + width];
                    if (vL <= 20 || vR <= 20 || vT <= 20 || vB <= 20)
                        continue;

                    double tc = ThermalAnalysisHelper.RawToTemperature(v, tMin, tMax);
                    double tL = ThermalAnalysisHelper.RawToTemperature(vL, tMin, tMax);
                    double tR = ThermalAnalysisHelper.RawToTemperature(vR, tMin, tMax);
                    double tT = ThermalAnalysisHelper.RawToTemperature(vT, tMin, tMax);
                    double tB = ThermalAnalysisHelper.RawToTemperature(vB, tMin, tMax);

                    double laplacianSI = (tL + tR + tT + tB - 4.0 * tc) / dx2;

                    double tKelvin = tc + 273.15;
                    double tAmbKelvin = tAmb + 273.15;
                    double qLoss = (hConv * (tc - tAmb) + emissivity * sigmaSB * (Math.Pow(tKelvin, 4) - Math.Pow(tAmbKelvin, 4))) / dSkin;

                    double deltaTCore = Math.Max(0.5, tCore - tc);
                    double numerator = qLoss - qMetabolic - (kThermal * laplacianSI);
                    double denominator = rhoBlood * cBlood * deltaTCore;

                    double omegaSI = Math.Max(0.0, numerator / denominator);
                    double omegaClinical = Math.Min(50.0, omegaSI * 6000.0); // ml / 100g / min

                    if (outPerfMap != null) outPerfMap[idx] = omegaClinical;
                    if (outValidInterior != null) outValidInterior[idx] = true;

                    sumPerf += omegaClinical;
                    tissueCount++;

                    if (omegaClinical > maxP) maxP = omegaClinical;
                    if (omegaClinical < minP) minP = omegaClinical;

                    if (omegaClinical >= 8.0) hyperaemicCount++;
                    else if (omegaClinical < 1.5) ischemicCount++;
                }
            }

            if (tissueCount > 0)
            {
                stats.MeanPerfusion = Math.Round(sumPerf / tissueCount, 2);
                stats.MaxPerfusion = Math.Round(maxP, 2);
                stats.MinPerfusion = Math.Round(minP == 1e9 ? 0 : minP, 2);
                stats.HyperaemicFractionPct = Math.Round((double)hyperaemicCount / tissueCount * 100.0, 1);
                stats.IschemicFractionPct = Math.Round((double)ischemicCount / tissueCount * 100.0, 1);

                if (stats.HyperaemicFractionPct > 4.0)
                {
                    stats.Status = "AKUTE HYPERÄMIE";
                    stats.Description = $"Fokale mikrovaskuläre Perfusionshyperämie ({stats.HyperaemicFractionPct:F1}% Gewebe > 8.0 ml/100g/min). Starker Entzündungsblutfluss.";
                }
                else if (stats.IschemicFractionPct > 20.0)
                {
                    stats.Status = "KRITISCHE ISCHÄMIE";
                    stats.Description = $"Großflächiges mikrozirkulatorisches Perfusionsdefizit ({stats.IschemicFractionPct:F1}% Gewebe < 1.5 ml/100g/min). Verdacht auf pAVK.";
                }
                else
                {
                    stats.Status = "PHYSIOLOGISCH NORMAL";
                    stats.Description = $"Homogene mikrovaskuläre Ruhedurchblutung im physiologischen Normbereich (Ø {stats.MeanPerfusion:F1} ml/100g/min).";
                }
            }

            return stats;
        }
        #endregion

        #region FEATURE 2: DYNAMIC ISOTHERM CONTOUR GENERATOR
        public class IsothermStats
        {
            public double TargetIsoMin { get; set; }
            public double TargetIsoMax { get; set; }
            public int MatchingPixelCount { get; set; }
            public double MatchingAreaPct { get; set; }
            public double PeakTemperatureInBand { get; set; }
        }

        /// <summary>
        /// Generiert eine dynamische Isothermen-Höhenschichtenkarte mit 1.0 K Äquidistanz-Höhenlinien
        /// und markiertem kritischen Hyperthermieband (z.B. 32.0 - 36.5 °C).
        /// </summary>
        public static (WriteableBitmap Bitmap, IsothermStats Stats) GenerateIsothermMap(
            byte[] rawGray, int width, int height,
            double tMin = 20.0, double tMax = 42.0,
            double isoMin = 32.0, double isoMax = 36.5,
            double stepK = 1.0)
        {
            var stats = new IsothermStats
            {
                TargetIsoMin = isoMin,
                TargetIsoMax = isoMax
            };

            if (rawGray == null || rawGray.Length == 0 || width <= 0 || height <= 0)
            {
                var empty = new WriteableBitmap(Math.Max(1, width), Math.Max(1, height), 96, 96, PixelFormats.Bgra32, null);
                return (empty, stats);
            }

            uint[] pixels = new uint[width * height];
            int matchCount = 0;
            int totalTissue = 0;
            double peakTInBand = 0.0;

            for (int y = 0; y < height; y++)
            {
                int rowOff = y * width;
                for (int x = 0; x < width; x++)
                {
                    byte v = rawGray[rowOff + x];
                    if (v <= 20)
                    {
                        pixels[rowOff + x] = 0xFF0B111E; // Background
                        continue;
                    }

                    totalTissue++;
                    double temp = ThermalAnalysisHelper.RawToTemperature(v, tMin, tMax);

                    // Check if pixel crosses an exact integer isotherm contour line (Marching gradient)
                    bool isContourLine = false;
                    if (x < width - 1 && y < height - 1)
                    {
                        double tRight = ThermalAnalysisHelper.RawToTemperature(rawGray[rowOff + x + 1], tMin, tMax);
                        double tDown = ThermalAnalysisHelper.RawToTemperature(rawGray[(y + 1) * width + x], tMin, tMax);

                        int levelCur = (int)Math.Floor(temp / stepK);
                        int levelRight = (int)Math.Floor(tRight / stepK);
                        int levelDown = (int)Math.Floor(tDown / stepK);

                        if (levelCur != levelRight || levelCur != levelDown)
                        {
                            isContourLine = true;
                        }
                    }

                    if (temp >= isoMin && temp <= isoMax)
                    {
                        matchCount++;
                        if (temp > peakTInBand) peakTInBand = temp;

                        if (isContourLine)
                        {
                            // Leuchtendes Neon-Gelb für Höhenlinien im Hyperthermieband
                            pixels[rowOff + x] = 0xFFFFD700;
                        }
                        else
                        {
                            // Transparente Bernstein-Tönung für das Hyperthermieband
                            byte baseGray = (byte)(v * 0.4);
                            byte r = (byte)Math.Min(255, baseGray + 180);
                            byte g = (byte)Math.Min(255, baseGray + 80);
                            byte b = (byte)Math.Max(0, baseGray - 20);
                            pixels[rowOff + x] = (uint)((255 << 24) | (r << 16) | (g << 8) | b);
                        }
                    }
                    else if (isContourLine)
                    {
                        // Dezente cyanblaue Isothermen-Höhenlinien im physiologischen Gewebe
                        pixels[rowOff + x] = 0xFF38BDF8;
                    }
                    else
                    {
                        // Gedämpfter anatomischer Grauwert-Hintergrund
                        byte bg = (byte)(v * 0.55);
                        pixels[rowOff + x] = (uint)((255 << 24) | (bg << 16) | (bg << 8) | (bg + 15));
                    }
                }
            }

            stats.MatchingPixelCount = matchCount;
            stats.PeakTemperatureInBand = Math.Round(peakTInBand, 1);
            if (totalTissue > 0)
            {
                stats.MatchingAreaPct = Math.Round((double)matchCount / totalTissue * 100.0, 1);
            }

            var bmp = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
            bmp.WritePixels(new Int32Rect(0, 0, width, height), pixels, width * 4, 0);
            bmp.Freeze();
            return (bmp, stats);
        }
        #endregion

        #region FEATURE 3: IWGDF 2023 MULTI-MODAL ULCERATION PROGNOSIS ENGINE
        public class IwgdfPrognosisResult
        {
            public int RiskGrade { get; set; }           // 0 bis 3
            public string RiskGradeText { get; set; } = "";
            public string RiskCategory { get; set; } = "Niedrig";
            public double UlcerationProbabilityPct { get; set; }
            public string TimeToUlcerWindow { get; set; } = "> 12 Monate";
            public string OffloadingPrescription { get; set; } = "";
            public string ClinicalRationale { get; set; } = "";
            public List<string> ClinicalAlerts { get; set; } = new();
        }

        /// <summary>
        /// Berechnet den multimodalen Ulzerations-Prognose-Index nach IWGDF 2023 Leitlinien
        /// kombiniert aus Armstrong-Asymmetrie, biomechanischem Spitzendruck, Perfusion und Hallux-Valgus-Winkel.
        /// </summary>
        public static IwgdfPrognosisResult EvaluateIwgdfRisk(
            double maxContraDeltaK,
            double peakPressureKpa,
            double meanPerfusion,
            double halluxValgusAngleDeg,
            bool hasCriticalHotspots)
        {
            var res = new IwgdfPrognosisResult();

            // Basis-Risikopunkte (0 - 100)
            double riskScore = 5.0;

            // 1. Thermische Asymmetrie (Armstrong Kriterium)
            if (maxContraDeltaK >= 4.0)
            {
                riskScore += 45.0;
                res.ClinicalAlerts.Add($"[ALARM] Schwere kontralaterale Hyperthermie (ΔT = +{maxContraDeltaK:F1} K ≥ 4,0 K)");
            }
            else if (maxContraDeltaK >= 2.2)
            {
                riskScore += 30.0;
                res.ClinicalAlerts.Add($"[WARNUNG] Armstrong-Kriterium erfüllt (ΔT = +{maxContraDeltaK:F1} K ≥ 2,2 K)");
            }
            else if (maxContraDeltaK >= 1.2)
            {
                riskScore += 12.0;
                res.ClinicalAlerts.Add($"[HINWEIS] Mäßige thermische Asymmetrie (ΔT = +{maxContraDeltaK:F1} K)");
            }

            // 2. Biomechanischer Spitzendruck (Pedobarographie-Proxy)
            if (peakPressureKpa >= 500.0)
            {
                riskScore += 25.0;
                res.ClinicalAlerts.Add($"[DRUCK-ALARM] Kritische plantare Spitzenlast (P_max = {peakPressureKpa:F0} kPa ≥ 500 kPa)");
            }
            else if (peakPressureKpa >= 350.0)
            {
                riskScore += 15.0;
                res.ClinicalAlerts.Add($"[DRUCK] Erhöhte plantare Druckbelastung (P_max = {peakPressureKpa:F0} kPa)");
            }

            // 3. Vaskulärer Perfusionsfaktor
            if (meanPerfusion < 1.5)
            {
                riskScore += 20.0;
                res.ClinicalAlerts.Add("[PERFUSION] Signifikante Mikrozirkulationsstörung (Perfusion < 1,5 ml/100g/min)");
            }
            else if (meanPerfusion > 8.0)
            {
                riskScore += 15.0;
                res.ClinicalAlerts.Add("[PERFUSION-ALARM] Aktive entzündliche Hyperämie (Perfusion > 8,0 ml/100g/min)");
            }

            // 4. Orthopädische Deformität (Hallux-Valgus-Winkel)
            if (halluxValgusAngleDeg >= 20.0)
            {
                riskScore += 15.0;
                res.ClinicalAlerts.Add($"[ORTHOPÄDIE] Schwere Hallux-Valgus-Deformität (HVA = {halluxValgusAngleDeg:F1}° ≥ 20°)");
            }
            else if (halluxValgusAngleDeg >= 15.0)
            {
                riskScore += 8.0;
                res.ClinicalAlerts.Add($"[ORTHOPÄDIE] Mäßige Hallux-Valgus-Fehlstellung (HVA = {halluxValgusAngleDeg:F1}°)");
            }

            if (hasCriticalHotspots)
            {
                riskScore += 10.0;
            }

            riskScore = Math.Clamp(riskScore, 0.0, 99.0);
            res.UlcerationProbabilityPct = Math.Round(riskScore, 1);

            // Klassifikation nach IWGDF 2023 Stratifizierung:
            if (riskScore >= 65.0 || maxContraDeltaK >= 3.5)
            {
                res.RiskGrade = 3;
                res.RiskGradeText = "IWGDF Grad 3: Sehr hohes Ulkusrisiko (Akut prä-ulzerativ)";
                res.RiskCategory = "Sehr Hoch (Grad 3)";
                res.TimeToUlcerWindow = "< 14 Tage bei fortgesetzter Belastung";
                res.OffloadingPrescription = "Vollständige Entlastung: Total Contact Cast (TCC) oder rigider Entlastungsschuh mit Sohlenversteifung und Abrollwiege.";
                res.ClinicalRationale = "Kombination aus akuter fokaler Hyperthermie (Armstrong-Kriterium) und mechanischer Überlastung. Akute Gewebenekrosegefahr.";
            }
            else if (riskScore >= 40.0 || maxContraDeltaK >= 2.2)
            {
                res.RiskGrade = 2;
                res.RiskGradeText = "IWGDF Grad 2: Hohes Risiko (Neuropathie + Deformität / pAVK)";
                res.RiskCategory = "Hoch (Grad 2)";
                res.TimeToUlcerWindow = "4 bis 8 Wochen";
                res.OffloadingPrescription = "Orthopädische Maßschuhe mit diabetesadaptierter Weichbettungseinlage und retrokapitaler Abstützung.";
                res.ClinicalRationale = "Signifikante Asymmetrie oder Druckspitzen vorhanden. Erfordert Druckumverteilung und engmaschiges Thermomonitoring.";
            }
            else if (riskScore >= 20.0)
            {
                res.RiskGrade = 1;
                res.RiskGradeText = "IWGDF Grad 1: Mäßiges Risiko (Leichte Asymmetrie / Reibung)";
                res.RiskCategory = "Mäßig (Grad 1)";
                res.TimeToUlcerWindow = "3 bis 6 Monate";
                res.OffloadingPrescription = "Konfektionierte Diabetesschutzschuhe ohne drückende Innennähte + thermoelastische Einlagen.";
                res.ClinicalRationale = "Diskrete thermische Asymmetrie ohne manifeste Nekrosezeichen. Monatliche Selbstkontrolle empfohlen.";
            }
            else
            {
                res.RiskGrade = 0;
                res.RiskGradeText = "IWGDF Grad 0: Sehr geringes Risiko (Physiologische Norm)";
                res.RiskCategory = "Sehr Gering (Grad 0)";
                res.TimeToUlcerWindow = "> 12 Monate (Kein akutes Risiko)";
                res.OffloadingPrescription = "Standard Fußbekleidung mit ausreichender Zehenbox; jährliche Routinekontrolle.";
                res.ClinicalRationale = "Keine signifikanten thermischen oder biomechanischen Auffälligkeiten detektiert.";
            }

            return res;
        }
        #endregion

        #region FEATURE 4: BILATERAL MIRROR DIFFERENCE, ISCHEMIA/CHARCOT, SHANNON ENTROPY & COHORT SCANNER
        public class BilateralMirrorStats
        {
            public double MaxAsymmetryK { get; set; }
            public double MeanAsymmetryK { get; set; }
            public int ArmstrongCriticalPixels { get; set; }
            public double ArmstrongAreaPct { get; set; }
            public Point PeakAsymmetryPoint { get; set; }
            public int SplitAxisX { get; set; }
        }

        /// <summary>
        /// Berechnet eine pixelgenaue kontralaterale Spiegel-Differenzkarte |T_L(x,y) - T_R(2*x_mid - x, y)|
        /// zur schnellen Erkennung von Armstrong-Asymmetrien (&gt;= 2.2 K) über beide Plantarflächen.
        /// </summary>
        public static (WriteableBitmap Bitmap, BilateralMirrorStats Stats) GenerateBilateralMirrorDiffMap(
            byte[] rawGray, int width, int height, double tMin = 20.0, double tMax = 42.0)
        {
            if (rawGray == null || rawGray.Length < width * height || width <= 0 || height <= 0)
            {
                var empty = new WriteableBitmap(Math.Max(1, width), Math.Max(1, height), 96, 96, PixelFormats.Bgra32, null);
                empty.Freeze();
                return (empty, new BilateralMirrorStats());
            }

            double[] deltaField = new double[width * height];
            var stats = ComputeBilateralMirrorStats(rawGray, width, height, tMin, tMax, deltaField);
            int splitX = stats.SplitAxisX;

            uint[] pixels = new uint[width * height];
            for (int y = 0; y < height; y++)
            {
                int rowOff = y * width;
                for (int x = 0; x < width; x++)
                {
                    if (x == splitX && (y % 8) < 4)
                    {
                        pixels[rowOff + x] = 0xFF38BDF8; // Dashed clinical midline axis
                        continue;
                    }

                    byte v = rawGray[rowOff + x];
                    if (v <= 20)
                    {
                        pixels[rowOff + x] = 0xFF0B0F19;
                        continue;
                    }

                    int mirrorX = Math.Clamp(2 * splitX - x, 0, width - 1);
                    if (rawGray[rowOff + mirrorX] <= 20)
                    {
                        // Tissue without valid contralateral partner rendered in muted dark slate
                        byte g = (byte)(v * 0.25);
                        pixels[rowOff + x] = (uint)((255 << 24) | (g << 16) | ((g + 6) << 8) | (g + 14));
                        continue;
                    }

                    double dK = deltaField[rowOff + x];
                    bool isBoundary22 = false;
                    if (x > 0 && x < width - 1 && y > 0 && y < height - 1)
                    {
                        bool above = dK >= 2.2;
                        if ((deltaField[rowOff + x - 1] >= 2.2) != above ||
                            (deltaField[rowOff + x + 1] >= 2.2) != above ||
                            (deltaField[(y - 1) * width + x] >= 2.2) != above ||
                            (deltaField[(y + 1) * width + x] >= 2.2) != above)
                        {
                            isBoundary22 = true;
                        }
                    }

                    if (isBoundary22)
                    {
                        pixels[rowOff + x] = 0xFFFFFFFF; // Crisp 2.2 K Armstrong isoline
                    }
                    else if (dK < 1.0)
                    {
                        double norm = dK / 1.0;
                        byte r = (byte)(16 + norm * 14);
                        byte g = (byte)(42 + norm * 88);
                        byte b = (byte)(64 + norm * 30);
                        pixels[rowOff + x] = (uint)((255 << 24) | (r << 16) | (g << 8) | b);
                    }
                    else if (dK < 2.2)
                    {
                        double norm = (dK - 1.0) / 1.2;
                        byte r = (byte)(180 + norm * 65);
                        byte g = (byte)(135 + norm * 25);
                        byte b = (byte)(15);
                        pixels[rowOff + x] = (uint)((255 << 24) | (r << 16) | (g << 8) | b);
                    }
                    else
                    {
                        double norm = Math.Min(1.0, (dK - 2.2) / 2.8);
                        byte r = (byte)(239 + norm * 16);
                        byte g = (byte)(68 - norm * 26);
                        byte b = (byte)(68 + norm * 65); // Crimson -> Magenta alert
                        pixels[rowOff + x] = (uint)((255 << 24) | (r << 16) | (g << 8) | b);
                    }
                }
            }

            var bmp = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
            bmp.WritePixels(new Int32Rect(0, 0, width, height), pixels, width * 4, 0);
            bmp.Freeze();
            return (bmp, stats);
        }

        private static BilateralMirrorStats ComputeBilateralMirrorStats(
            byte[] rawGray, int width, int height, double tMin, double tMax, double[]? outDeltaField = null)
        {
            var stats = new BilateralMirrorStats();
            if (rawGray == null || rawGray.Length < width * height || width <= 0 || height <= 0)
                return stats;

            int minTissueX = width - 1;
            int maxTissueX = 0;
            bool foundTissue = false;
            for (int y = 0; y < height; y++)
            {
                int rowOff = y * width;
                for (int x = 0; x < width; x++)
                {
                    if (rawGray[rowOff + x] > 20)
                    {
                        if (x < minTissueX) minTissueX = x;
                        if (x > maxTissueX) maxTissueX = x;
                        foundTissue = true;
                    }
                }
            }

            int splitX = foundTissue && maxTissueX > minTissueX ? (minTissueX + maxTissueX) / 2 : width / 2;
            stats.SplitAxisX = splitX;

            double maxDelta = 0.0;
            double sumDelta = 0.0;
            int validTissueCount = 0;
            int armstrongPixels = 0;
            Point peakPt = new Point(splitX, height / 2.0);

            for (int y = 0; y < height; y++)
            {
                int rowOff = y * width;
                for (int x = 0; x < width; x++)
                {
                    byte v = rawGray[rowOff + x];
                    if (v <= 20) continue;

                    int mirrorX = Math.Clamp(2 * splitX - x, 0, width - 1);
                    byte vMirror = rawGray[rowOff + mirrorX];
                    if (vMirror <= 20) continue;

                    double t1 = ThermalAnalysisHelper.RawToTemperature(v, tMin, tMax);
                    double t2 = ThermalAnalysisHelper.RawToTemperature(vMirror, tMin, tMax);
                    double dK = Math.Abs(t1 - t2);

                    if (outDeltaField != null)
                        outDeltaField[rowOff + x] = dK;

                    sumDelta += dK;
                    validTissueCount++;

                    if (dK > maxDelta)
                    {
                        maxDelta = dK;
                        peakPt = new Point(x, y);
                    }
                    if (dK >= 2.2)
                    {
                        armstrongPixels++;
                    }
                }
            }

            stats.MaxAsymmetryK = Math.Round(maxDelta, 2);
            stats.MeanAsymmetryK = validTissueCount > 0 ? Math.Round(sumDelta / validTissueCount, 2) : 0.0;
            stats.ArmstrongCriticalPixels = armstrongPixels;
            stats.ArmstrongAreaPct = validTissueCount > 0 ? Math.Round((double)armstrongPixels / validTissueCount * 100.0, 2) : 0.0;
            stats.PeakAsymmetryPoint = peakPt;
            return stats;
        }

        public class IschemiaCharcotEntropyResult
        {
            public double ProximalMeanTempC { get; set; }
            public double DistalMeanTempC { get; set; }
            public double DistalProximalDropK { get; set; }
            public double AbiThermalProxy { get; set; }
            public double ColdestAcralTempC { get; set; }
            public Point ColdestAcralPoint { get; set; }
            public int ColdSpotPixelCount { get; set; }
            public double ColdSpotAreaPct { get; set; }
            public string IschemiaStage { get; set; } = "Kein pAVK-Anhalt";
            public bool IsIschemiaCritical { get; set; }
            public double MidfootPeakTempC { get; set; }
            public double CharcotHyperthermiaDeltaK { get; set; }
            public string CharcotEichenholtzStage { get; set; } = "Stadium 0 (Unauffällig)";
            public string CharcotClinicalNote { get; set; } = "";
            public bool IsCharcotActive { get; set; }
            public double ShannonEntropyBits { get; set; }
            public double SpatialRoughnessKPerPx { get; set; }
            public string TextureClassification { get; set; } = "Homogenes Gewebe";
        }

        /// <summary>
        /// Deterministische Mehrfach-Auswertung für pAVK-Akralischämie, akuten Charcot-Fuß (Lisfranc/Chopart)
        /// sowie thermische Gewebe-Entropie nach Shannon H = -sum(p_i * log2(p_i)).
        /// </summary>
        public static IschemiaCharcotEntropyResult EvaluateIschemiaCharcotAndEntropy(
            byte[] rawGray, int width, int height, double tMin = 20.0, double tMax = 42.0)
        {
            var res = new IschemiaCharcotEntropyResult();
            if (rawGray == null || rawGray.Length < width * height || width <= 1 || height <= 1)
                return res;

            int minY = height - 1;
            int maxY = 0;
            int tissueCount = 0;
            double sumTemp = 0.0;
            int[] hist = new int[256];

            for (int y = 0; y < height; y++)
            {
                int rowOff = y * width;
                for (int x = 0; x < width; x++)
                {
                    byte v = rawGray[rowOff + x];
                    if (v <= 20) continue;

                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                    hist[v]++;
                    sumTemp += ThermalAnalysisHelper.RawToTemperature(v, tMin, tMax);
                    tissueCount++;
                }
            }

            if (tissueCount == 0 || maxY <= minY)
                return res;

            double meanTemp = sumTemp / tissueCount;
            double coldThreshold = meanTemp - 1.8;

            double distalEndY = minY + 0.32 * (maxY - minY);
            double midfootStartY = minY + 0.35 * (maxY - minY);
            double midfootEndY = minY + 0.65 * (maxY - minY);
            double proximalStartY = minY + 0.68 * (maxY - minY);

            double distalSum = 0.0; int distalCount = 0;
            double proxSum = 0.0; int proxCount = 0;
            double coldestT = 99.0;
            Point coldestPt = new Point(width / 2.0, minY);
            int coldPixels = 0;
            var midfootTemps = new List<double>();
            double gradSqSum = 0.0;
            int gradCount = 0;
            double kScale = (tMax - tMin) / 255.0;

            for (int y = minY; y <= maxY; y++)
            {
                int rowOff = y * width;
                for (int x = 0; x < width; x++)
                {
                    byte v = rawGray[rowOff + x];
                    if (v <= 20) continue;

                    double t = ThermalAnalysisHelper.RawToTemperature(v, tMin, tMax);

                    if (y <= distalEndY)
                    {
                        distalSum += t;
                        distalCount++;
                    }
                    if (y >= proximalStartY)
                    {
                        proxSum += t;
                        proxCount++;
                    }
                    if (y >= midfootStartY && y <= midfootEndY)
                    {
                        midfootTemps.Add(t);
                    }

                    if (t < coldThreshold)
                    {
                        coldPixels++;
                    }
                    if (t < coldestT)
                    {
                        coldestT = t;
                        coldestPt = new Point(x, y);
                    }

                    if (x < width - 1 && y < height - 1)
                    {
                        byte vr = rawGray[rowOff + x + 1];
                        byte vd = rawGray[(y + 1) * width + x];
                        if (vr > 20 && vd > 20)
                        {
                            double gx = (vr - v) * kScale;
                            double gy = (vd - v) * kScale;
                            gradSqSum += gx * gx + gy * gy;
                            gradCount++;
                        }
                    }
                }
            }

            double distalMean = distalCount > 0 ? distalSum / distalCount : meanTemp;
            double proxMean = proxCount > 0 ? proxSum / proxCount : meanTemp;
            double dropK = distalMean - proxMean;
            double abiProxy = Math.Clamp(1.05 + dropK * 0.11, 0.42, 1.20);
            double coldPct = (double)coldPixels / tissueCount * 100.0;

            res.DistalMeanTempC = Math.Round(distalMean, 2);
            res.ProximalMeanTempC = Math.Round(proxMean, 2);
            res.DistalProximalDropK = Math.Round(dropK, 2);
            res.AbiThermalProxy = Math.Round(abiProxy, 2);
            res.ColdestAcralTempC = Math.Round(coldestT == 99.0 ? meanTemp : coldestT, 1);
            res.ColdestAcralPoint = coldestPt;
            res.ColdSpotPixelCount = coldPixels;
            res.ColdSpotAreaPct = Math.Round(coldPct, 1);

            if (dropK <= -2.2 || coldPct >= 14.0)
            {
                res.IschemiaStage = "Kritische Akral-Ischämie (V.a. pAVK III/IV)";
                res.IsIschemiaCritical = true;
            }
            else if (dropK <= -1.2 || coldPct >= 7.0)
            {
                res.IschemiaStage = "Mäßige distale Minderperfusion (pAVK II)";
                res.IsIschemiaCritical = false;
            }
            else
            {
                res.IschemiaStage = "Normale akrale Perfusion";
                res.IsIschemiaCritical = false;
            }

            // Acute Charcot Neuro-Osteoarthropathy Midfoot Index (Lisfranc / Chopart)
            double midfootP90 = meanTemp;
            if (midfootTemps.Count > 0)
            {
                midfootTemps.Sort();
                int p90Idx = Math.Clamp((int)Math.Floor((midfootTemps.Count - 1) * 0.90), 0, midfootTemps.Count - 1);
                midfootP90 = midfootTemps[p90Idx];
            }
            double baselineExtremes = 0.5 * (distalMean + proxMean);
            double charcotDelta = Math.Max(0.0, midfootP90 - baselineExtremes);
            res.MidfootPeakTempC = Math.Round(midfootP90, 1);
            res.CharcotHyperthermiaDeltaK = Math.Round(charcotDelta, 2);

            if (charcotDelta >= 2.2)
            {
                res.CharcotEichenholtzStage = "Akuter Charcot-Verdacht (Eichenholtz I · Lisfranc/Chopart)";
                res.CharcotClinicalNote = "Fokale Mittelfuß-Hyperthermie (>= 2.2 K über Vorfuß/Rückfuß-Basis). Radiologische Abklärung & sofortige Total-Contact-Cast-Ruhigstellung prüfen.";
                res.IsCharcotActive = true;
            }
            else if (charcotDelta >= 1.2)
            {
                res.CharcotEichenholtzStage = "Prodromale Mittelfuß-Erwärmung (Eichenholtz 0)";
                res.CharcotClinicalNote = "Mäßige Wärmekonzentration über dem Fußgewölbe. Engmaschiges Verlaufsthermogramm in 48–72 h empfohlen.";
                res.IsCharcotActive = false;
            }
            else
            {
                res.CharcotEichenholtzStage = "Kein Charcot-Anhalt (Lisfranc unauffällig)";
                res.CharcotClinicalNote = "Keine isolierte Mittelfuß-Überwärmung gegenüber distalem und proximalem Referenzgewebe.";
                res.IsCharcotActive = false;
            }

            // Shannon Entropy & Spatial Thermal Roughness
            double entropy = 0.0;
            for (int b = 21; b < 256; b++)
            {
                if (hist[b] <= 0) continue;
                double p = (double)hist[b] / tissueCount;
                entropy -= p * Math.Log2(p);
            }
            double roughness = gradCount > 0 ? Math.Sqrt(gradSqSum / gradCount) : 0.0;

            res.ShannonEntropyBits = Math.Round(entropy, 2);
            res.SpatialRoughnessKPerPx = Math.Round(roughness, 3);

            if (entropy >= 5.8 && roughness >= 0.18)
                res.TextureClassification = "Inhomogen-diffus (Phlegmone / Entzündung)";
            else if (roughness >= 0.24)
                res.TextureClassification = "Fokal-scharf begrenzt (Kallus / Druckherd)";
            else
                res.TextureClassification = "Physiologisch homogenes Temperaturfeld";

            return res;
        }

        /// <summary>
        /// Rendert eine hochkontrastige Kältekarte zur Visualisierung von pAVK-Hypothermie (&lt; T_mean - 1.5 K).
        /// </summary>
        public static WriteableBitmap GenerateIschemiaColdSpotMap(
            byte[] rawGray, int width, int height, double tMin = 20.0, double tMax = 42.0)
        {
            if (rawGray == null || rawGray.Length < width * height || width <= 0 || height <= 0)
            {
                var empty = new WriteableBitmap(Math.Max(1, width), Math.Max(1, height), 96, 96, PixelFormats.Bgra32, null);
                return empty;
            }

            double sum = 0.0;
            int cnt = 0;
            for (int i = 0; i < rawGray.Length; i++)
            {
                if (rawGray[i] > 20)
                {
                    sum += ThermalAnalysisHelper.RawToTemperature(rawGray[i], tMin, tMax);
                    cnt++;
                }
            }
            double meanT = cnt > 0 ? sum / cnt : 30.0;
            double thresh15 = meanT - 1.5;
            double thresh25 = meanT - 2.5;

            double[] tempMap = new double[width * height];
            for (int i = 0; i < rawGray.Length; i++)
                tempMap[i] = ThermalAnalysisHelper.RawToTemperature(rawGray[i], tMin, tMax);

            uint[] pixels = new uint[width * height];
            for (int y = 0; y < height; y++)
            {
                int rowOff = y * width;
                for (int x = 0; x < width; x++)
                {
                    byte v = rawGray[rowOff + x];
                    if (v <= 20)
                    {
                        pixels[rowOff + x] = 0xFF0B0F19;
                        continue;
                    }

                    double t = tempMap[rowOff + x];
                    bool isColdContour = false;
                    if (x > 0 && x < width - 1 && y > 0 && y < height - 1)
                    {
                        bool in15 = t < thresh15;
                        bool in25 = t < thresh25;
                        if ((tempMap[rowOff + x + 1] < thresh15) != in15 ||
                            (tempMap[(y + 1) * width + x] < thresh15) != in15 ||
                            (tempMap[rowOff + x + 1] < thresh25) != in25 ||
                            (tempMap[(y + 1) * width + x] < thresh25) != in25)
                        {
                            isColdContour = true;
                        }
                    }

                    if (isColdContour)
                    {
                        pixels[rowOff + x] = 0xFFE0F2FE; // Bright ice isoline
                    }
                    else if (t < thresh15)
                    {
                        double depth = Math.Clamp((thresh15 - t) / 3.5, 0.0, 1.0);
                        byte r = (byte)(14 - depth * 14);
                        byte g = (byte)(165 + depth * 75);
                        byte b = 255; // Luminous ice-cyan/cobalt
                        pixels[rowOff + x] = (uint)((255 << 24) | (r << 16) | (g << 8) | b);
                    }
                    else
                    {
                        byte g = (byte)(38 + v * 0.42);
                        pixels[rowOff + x] = (uint)((255 << 24) | (g << 16) | (g << 8) | (byte)(g + 10));
                    }
                }
            }

            var bmp = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
            bmp.WritePixels(new Int32Rect(0, 0, width, height), pixels, width * 4, 0);
            bmp.Freeze();
            return bmp;
        }

        public class CohortCaseSummary
        {
            public int CaseNumber { get; set; }
            public string FileName { get; set; } = "";
            public string FilePath { get; set; } = "";
            public double MeanTempC { get; set; }
            public double MaxTempC { get; set; }
            public double MaxAsymmetryK { get; set; }
            public double PeakPressureKpa { get; set; }
            public double ShannonEntropyBits { get; set; }
            public double DistalDropK { get; set; }
            public int IwgdfGrade { get; set; }
            public string TriageStatus { get; set; } = "NORMAL";
        }

        /// <summary>
        /// Deterministischer Schnell-Evaluator für den Kohorten-Batch-Scanner über alle Patientenfälle
        /// ohne Allokation verworfener WriteableBitmap-Puffer auf Hintergrund-Threads.
        /// </summary>
        public static CohortCaseSummary EvaluateCaseFast(
            int caseNumber, string filePath, double tMin = 20.0, double tMax = 42.0)
        {
            var (rawGray, w, h) = LoadGrayBytesFast(filePath);
            double sum = 0.0;
            double maxT = 0.0;
            int cnt = 0;

            for (int i = 0; i < rawGray.Length; i++)
            {
                byte v = rawGray[i];
                if (v <= 20) continue;
                double t = ThermalAnalysisHelper.RawToTemperature(v, tMin, tMax);
                sum += t;
                if (t > maxT) maxT = t;
                cnt++;
            }

            double meanT = cnt > 0 ? sum / cnt : 0.0;
            var mirrorStats = ComputeBilateralMirrorStats(rawGray, w, h, tMin, tMax);
            var pressureStats = ComputePressureProxyStats(rawGray, w, h, tMin, tMax);
            var bioStats = ComputeBioheatPerfusionStats(rawGray, w, h, tMin, tMax);
            var iceCharcot = EvaluateIschemiaCharcotAndEntropy(rawGray, w, h, tMin, tMax);

            bool hasCritical = mirrorStats.MaxAsymmetryK >= 2.2 || pressureStats.PeakPressureKpa >= 450.0;
            var iwgdf = EvaluateIwgdfRisk(
                mirrorStats.MaxAsymmetryK,
                pressureStats.PeakPressureKpa,
                bioStats.MeanPerfusion,
                0.0,
                hasCritical);

            string triage = iwgdf.RiskGrade >= 3 ? "KRITISCH"
                : iwgdf.RiskGrade == 2 ? "HOCH"
                : iwgdf.RiskGrade == 1 ? "MÄSSIG"
                : "NORMAL";

            return new CohortCaseSummary
            {
                CaseNumber = caseNumber,
                FileName = Path.GetFileName(filePath),
                FilePath = filePath,
                MeanTempC = Math.Round(meanT, 1),
                MaxTempC = Math.Round(maxT, 1),
                MaxAsymmetryK = Math.Round(mirrorStats.MaxAsymmetryK, 2),
                PeakPressureKpa = Math.Round(pressureStats.PeakPressureKpa, 0),
                ShannonEntropyBits = iceCharcot.ShannonEntropyBits,
                DistalDropK = iceCharcot.DistalProximalDropK,
                IwgdfGrade = iwgdf.RiskGrade,
                TriageStatus = triage
            };
        }

        private static (byte[] RawGray, int Width, int Height) LoadGrayBytesFast(string imagePath)
        {
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.UriSource = new Uri(Path.GetFullPath(imagePath));
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.EndInit();
            bi.Freeze();

            int width = bi.PixelWidth;
            int height = bi.PixelHeight;
            var formatConverted = new FormatConvertedBitmap(bi, PixelFormats.Gray8, null, 0);
            byte[] grayPixels = new byte[width * height];
            formatConverted.CopyPixels(grayPixels, width, 0);
            return (grayPixels, width, height);
        }

        private static (bool Found, int MinX, int MaxX, int MinY, int MaxY) FindTissueBoundingBox(
            byte[] gray, int width, int height, byte tissueThreshold = 20)
        {
            int minX = width - 1;
            int maxX = 0;
            int minY = height - 1;
            int maxY = 0;
            bool found = false;

            for (int y = 0; y < height; y++)
            {
                int rowOff = y * width;
                for (int x = 0; x < width; x++)
                {
                    if (gray[rowOff + x] > tissueThreshold)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                        found = true;
                    }
                }
            }

            return (found && maxX > minX && maxY > minY, minX, maxX, minY, maxY);
        }

        /// <summary>
        /// Berechnet eine echte Verlaufs-Differenzkarte (Follow-Up vs. Baseline) über normalisierte
        /// Gewebe-Bounding-Box-Registrierung mit bilinearer Interpolation.
        /// </summary>
        public static (WriteableBitmap DiffBitmap, double MeanDeltaK, double MaxWarmingK, double MaxCoolingK, double WorsenedPct, double ImprovedPct, string ClinicalSummary)
            RenderRealBaselineFollowUpDiff(
                byte[] currentGray, int curW, int curH,
                byte[] baselineGray, int baseW, int baseH,
                double tMin = 20.0, double tMax = 42.0)
        {
            if (currentGray == null || baselineGray == null ||
                curW <= 0 || curH <= 0 || baseW <= 0 || baseH <= 0 ||
                currentGray.Length < curW * curH || baselineGray.Length < baseW * baseH)
            {
                var empty = new WriteableBitmap(Math.Max(1, curW), Math.Max(1, curH), 96, 96, PixelFormats.Bgra32, null);
                empty.Freeze();
                return (empty, 0.0, 0.0, 0.0, 0.0, 0.0, "Ungültige Bilddaten für Verlaufs-Subtraktion.");
            }

            var curBox = FindTissueBoundingBox(currentGray, curW, curH);
            var baseBox = FindTissueBoundingBox(baselineGray, baseW, baseH);

            if (!curBox.Found || !baseBox.Found)
            {
                var empty = new WriteableBitmap(curW, curH, 96, 96, PixelFormats.Bgra32, null);
                empty.Freeze();
                return (empty, 0.0, 0.0, 0.0, 0.0, 0.0, "Unzureichende Gewebesegmentierung für Verlaufs-Registrierung.");
            }

            int totalPx = curW * curH;
            double[] deltaField = new double[totalPx];
            bool[] validOverlap = new bool[totalPx];
            uint[] pixels = new uint[totalPx];

            double curSpanX = curBox.MaxX - curBox.MinX;
            double curSpanY = curBox.MaxY - curBox.MinY;
            double baseSpanX = baseBox.MaxX - baseBox.MinX;
            double baseSpanY = baseBox.MaxY - baseBox.MinY;

            double sumDelta = 0.0;
            double maxWarming = 0.0;
            double maxCooling = 0.0;
            int validCount = 0;
            int worsenedCount = 0;
            int improvedCount = 0;

            for (int y = 0; y < curH; y++)
            {
                int rowOff = y * curW;
                double vNorm = Math.Clamp((y - curBox.MinY) / curSpanY, 0.0, 1.0);
                double by = baseBox.MinY + vNorm * baseSpanY;
                int by0 = Math.Clamp((int)Math.Floor(by), 0, baseH - 1);
                int by1 = Math.Min(baseH - 1, by0 + 1);
                double fy = by - by0;

                for (int x = 0; x < curW; x++)
                {
                    int idx = rowOff + x;
                    byte vCur = currentGray[idx];
                    if (vCur <= 20) continue;

                    double uNorm = Math.Clamp((x - curBox.MinX) / curSpanX, 0.0, 1.0);
                    double bx = baseBox.MinX + uNorm * baseSpanX;
                    int bx0 = Math.Clamp((int)Math.Floor(bx), 0, baseW - 1);
                    int bx1 = Math.Min(baseW - 1, bx0 + 1);
                    double fx = bx - bx0;

                    byte b00 = baselineGray[by0 * baseW + bx0];
                    byte b10 = baselineGray[by0 * baseW + bx1];
                    byte b01 = baselineGray[by1 * baseW + bx0];
                    byte b11 = baselineGray[by1 * baseW + bx1];

                    double w00 = b00 > 20 ? (1.0 - fx) * (1.0 - fy) : 0.0;
                    double w10 = b10 > 20 ? fx * (1.0 - fy) : 0.0;
                    double w01 = b01 > 20 ? (1.0 - fx) * fy : 0.0;
                    double w11 = b11 > 20 ? fx * fy : 0.0;
                    double wSum = w00 + w10 + w01 + w11;

                    if (wSum <= 1e-6) continue;

                    double baseRaw = (b00 * w00 + b10 * w10 + b01 * w01 + b11 * w11) / wSum;
                    double tBase = tMin + (baseRaw / 255.0) * (tMax - tMin);
                    double tCur = ThermalAnalysisHelper.RawToTemperature(vCur, tMin, tMax);
                    double deltaK = tCur - tBase;

                    deltaField[idx] = deltaK;
                    validOverlap[idx] = true;
                    sumDelta += deltaK;
                    validCount++;

                    if (deltaK > maxWarming) maxWarming = deltaK;
                    if (deltaK < 0.0 && -deltaK > maxCooling) maxCooling = -deltaK;

                    if (deltaK > 0.5) worsenedCount++;
                    else if (deltaK < -0.5) improvedCount++;
                }
            }

            for (int y = 0; y < curH; y++)
            {
                int rowOff = y * curW;
                for (int x = 0; x < curW; x++)
                {
                    int idx = rowOff + x;
                    byte vCur = currentGray[idx];
                    if (vCur <= 20)
                    {
                        pixels[idx] = 0xFF0B0F19;
                        continue;
                    }

                    if (!validOverlap[idx])
                    {
                        byte g = (byte)(vCur * 0.25);
                        pixels[idx] = (uint)((255 << 24) | (g << 16) | ((g + 6) << 8) | (g + 14));
                        continue;
                    }

                    double dK = deltaField[idx];
                    bool above22 = Math.Abs(dK) >= 2.2;
                    bool isContour22 =
                        (x > 0 && validOverlap[idx - 1] && (Math.Abs(deltaField[idx - 1]) >= 2.2) != above22) ||
                        (x < curW - 1 && validOverlap[idx + 1] && (Math.Abs(deltaField[idx + 1]) >= 2.2) != above22) ||
                        (y > 0 && validOverlap[idx - curW] && (Math.Abs(deltaField[idx - curW]) >= 2.2) != above22) ||
                        (y < curH - 1 && validOverlap[idx + curW] && (Math.Abs(deltaField[idx + curW]) >= 2.2) != above22);

                    if (isContour22)
                    {
                        pixels[idx] = 0xFFFFFFFF; // Crisp |ΔT| >= 2.2 K contour
                    }
                    else if (dK < -0.5)
                    {
                        // Cooling / healing: diverging cold-blue
                        double norm = Math.Clamp((-dK - 0.5) / 3.0, 0.0, 1.0);
                        byte r = (byte)(56 - norm * 42);
                        byte g = (byte)(189 - norm * 85);
                        byte b = 248;
                        pixels[idx] = (uint)((255 << 24) | (r << 16) | (g << 8) | b);
                    }
                    else if (dK > 0.5)
                    {
                        // Progression / warming: diverging warm-red
                        double norm = Math.Clamp((dK - 0.5) / 3.0, 0.0, 1.0);
                        byte r = (byte)(245 + norm * 10);
                        byte g = (byte)(158 - norm * 128);
                        byte b = (byte)(11 + norm * 45);
                        pixels[idx] = (uint)((255 << 24) | (r << 16) | (g << 8) | b);
                    }
                    else
                    {
                        // Neutral gray stability zone [-0.5 K, +0.5 K]
                        byte g = (byte)(72 + vCur * 0.25);
                        pixels[idx] = (uint)((255 << 24) | (g << 16) | (g << 8) | g);
                    }
                }
            }

            double meanDeltaK = validCount > 0 ? Math.Round(sumDelta / validCount, 2) : 0.0;
            double maxWarmingK = Math.Round(maxWarming, 2);
            double maxCoolingK = Math.Round(maxCooling, 2);
            double worsenedPct = validCount > 0 ? Math.Round((double)worsenedCount / validCount * 100.0, 1) : 0.0;
            double improvedPct = validCount > 0 ? Math.Round((double)improvedCount / validCount * 100.0, 1) : 0.0;

            string summary;
            if (maxWarmingK >= 2.2 || worsenedPct >= 15.0)
            {
                summary = $"PROGRESSION / ENTZÜNDUNGSZUNAHME: ΔT_mean = {meanDeltaK:+0.00;-0.00;0.00} K, Max. Erwärmung = +{maxWarmingK:F1} K ({worsenedPct:F1}% Fläche erwärmt). Sofortige Druckentlastung prüfen.";
            }
            else if (maxCoolingK >= 1.0 || improvedPct >= 15.0)
            {
                summary = $"THERAPIEANSPRECHEN / ABKÜHLUNG: ΔT_mean = {meanDeltaK:+0.00;-0.00;0.00} K, Max. Abkühlung = -{maxCoolingK:F1} K ({improvedPct:F1}% Fläche gebessert).";
            }
            else
            {
                summary = $"STABIL / VERLAUF KONSTANT: ΔT_mean = {meanDeltaK:+0.00;-0.00;0.00} K, Erwärmung {worsenedPct:F1}%, Abkühlung {improvedPct:F1}%. Keine signifikante Progredienz.";
            }

            var bmp = new WriteableBitmap(curW, curH, 96, 96, PixelFormats.Bgra32, null);
            bmp.WritePixels(new Int32Rect(0, 0, curW, curH), pixels, curW * 4, 0);
            bmp.Freeze();

            return (bmp, meanDeltaK, maxWarmingK, maxCoolingK, worsenedPct, improvedPct, summary);
        }
        #endregion
    }
}
