using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Ignite.Desktop.Models;

namespace Ignite.Desktop.Services
{
    public class ClinicalReportModel
    {
        public string PatientId { get; set; } = "UNKNOWN";
        public DateTime ExamDate { get; set; } = DateTime.Now;
        public string Modality { get; set; } = "FLIR LWIR 17µm (8-14µm)";
        public string ImageFileName { get; set; } = string.Empty;
        public string Base64ImagePng { get; set; } = string.Empty;
        public string? OriginalBase64ImagePng { get; set; }

        public double MinTemp { get; set; }
        public double MaxTemp { get; set; }
        public double MeanTemp { get; set; }
        public double MadDeviation { get; set; }
        public double SimdLatencyMs { get; set; }

        public string ArmstrongStage { get; set; } = "Grad 0";
        public string OverallRiskLevel { get; set; } = "PHYSIOLOGISCH";
        public string OverallRecommendation { get; set; } = "Regulärer Befund, keine akute Intervention erforderlich.";
        public string? PhysicianImpression { get; set; }
        public double? BilateralMaxDeltaK { get; set; }

        public PatientCaseRecord? PatientProfile { get; set; }
        public RadiometricCalibration? Calibration { get; set; }
        public List<ClinicalRoi>? CustomRois { get; set; }
        public List<ThermalProbePoint>? Probes { get; set; }
        public ThermalProfileStats? ProfileStats { get; set; }
        public GoniometerMeasurement? Goniometer { get; set; }
        public List<AngiosomeTerritory>? Angiosomes { get; set; }
        public Reconstruction3DResult? Reconstruction3D { get; set; }
        public AdvancedDiagnosticService.BioheatPerfusionStats? BioheatPerfusion { get; set; }
        public AdvancedDiagnosticService.IwgdfPrognosisResult? IwgdfPrognosis { get; set; }
        public AdvancedDiagnosticService.IschemiaCharcotEntropyResult? IschemiaStats { get; set; }
        public PredictiveUlcerRisk? Prediction { get; set; }
        public ThermalAnalysisHelper.DualProbeComparison? DualProbe { get; set; }
        public List<HotspotReportItem> Hotspots { get; set; } = new();
    }

    public class HotspotReportItem
    {
        public int Id { get; set; }
        public int AreaPx { get; set; }
        public double AreaPercent { get; set; }
        public double MaxTemp { get; set; }
        public double Circularity { get; set; }
        public string RiskLevel { get; set; } = "BENIGN";
        public string DiagnosisType { get; set; } = "INFLAMMATION";
        public string DisplayDiagnosisType { get; set; } = "Entzündung";
        public double EdgeGradient { get; set; }
        public double HaloDelta { get; set; }
        public string Recommendation { get; set; } = string.Empty;
    }

    public static class ClinicalReportService
    {
        private static string E(string? value)
        {
            return WebUtility.HtmlEncode(StripEmojis(value));
        }

        private static string StripEmojis(string? input)
        {
            if (string.IsNullOrEmpty(input))
                return string.Empty;

            var sb = new StringBuilder(input.Length);
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 < input.Length && char.IsLowSurrogate(input[i + 1]))
                        i++;
                    continue;
                }

                if (c is '\u26A0' or '\u2705' or '\u2139' or '\u274C' or '\u2B50' or '\uFE0F' or '\u200D')
                {
                    continue;
                }

                sb.Append(c);
            }

            return sb.ToString().Trim();
        }

        public static string GenerateHtmlReport(ClinicalReportModel model)
        {
            model ??= new ClinicalReportModel();
            var de = CultureInfo.GetCultureInfo("de-DE");
            var inv = CultureInfo.InvariantCulture;

            string displayPatientId = !string.IsNullOrWhiteSpace(model.PatientProfile?.PatientHash)
                ? model.PatientProfile.PatientHash
                : model.PatientId;

            string hashInput = $"{displayPatientId}_{model.ExamDate:O}_{model.MaxTemp.ToString("F1", inv)}_{model.ArmstrongStage}";
            string sha256Hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(hashInput))).ToLowerInvariant()[..16];

            string clinicName = !string.IsNullOrWhiteSpace(model.PatientProfile?.ClinicName)
                ? model.PatientProfile.ClinicName
                : "Diabetologisches CAD-Zentrum";

            string physicianName = model.PatientProfile?.PhysicianName ?? string.Empty;

            string riskBadgeClass = model.OverallRiskLevel switch
            {
                "CRITICAL" or "KRITISCH" or "ARMSTRONG-ALARM" => "badge-critical",
                "WARNING" or "WARNUNG" or "HYPERTHERMIE-STRESS" => "badge-warning",
                _ => "badge-success"
            };

            double kPerRaw = model.Calibration != null && model.Calibration.TMaxC > model.Calibration.TMinC
                ? (model.Calibration.TMaxC - model.Calibration.TMinC) / 255.0
                : (ThermalAnalysisHelper.DefaultTMax - ThermalAnalysisHelper.DefaultTMin) / 255.0;

            int sectionNo = 1;

            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html>");
            sb.AppendLine("<html lang='de'>");
            sb.AppendLine("<head>");
            sb.AppendLine("    <meta charset='utf-8'/>");
            sb.AppendLine($"    <title>IGNITE Klinischer Befundbericht - {E(displayPatientId)}</title>");
            sb.AppendLine("    <style>");
            sb.AppendLine("        @page { size: A4 portrait; margin: 15mm 15mm 20mm 15mm; }");
            sb.AppendLine("        * { box-sizing: border-box; }");
            sb.AppendLine("        body { font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif; background: #F8FAFC; color: #1E293B; margin: 0; padding: 24px; font-size: 13px; line-height: 1.5; }");
            sb.AppendLine("        .page-container { max-width: 920px; margin: 0 auto; background: #FFFFFF; border: 1px solid #E2E8F0; border-radius: 12px; padding: 32px; box-shadow: 0 4px 16px rgba(0,0,0,0.04); }");
            sb.AppendLine("        .header { display: flex; justify-content: space-between; align-items: flex-start; border-bottom: 2px solid #0284C7; padding-bottom: 16px; margin-bottom: 20px; }");
            sb.AppendLine("        .logo-title h1 { margin: 0; font-size: 20px; color: #0F172A; letter-spacing: -0.5px; }");
            sb.AppendLine("        .logo-title .subtitle { color: #0284C7; font-size: 11px; font-weight: bold; text-transform: uppercase; margin-top: 2px; }");
            sb.AppendLine("        .header-meta { text-align: right; font-size: 11px; color: #64748B; }");
            sb.AppendLine("        .header-meta strong { color: #1E293B; }");
            sb.AppendLine("        .section-title { font-size: 14px; font-weight: bold; color: #0F172A; border-bottom: 1px solid #E2E8F0; padding-bottom: 6px; margin-top: 24px; margin-bottom: 12px; display: flex; align-items: center; gap: 8px; }");
            sb.AppendLine("        .sec-num { display: inline-flex; align-items: center; justify-content: center; width: 22px; height: 22px; border-radius: 6px; background: #E0F2FE; color: #0369A1; font-size: 11px; font-weight: 700; }");
            sb.AppendLine("        .meta-grid { display: grid; grid-template-columns: repeat(4, 1fr); gap: 12px; background: #F8FAFC; border: 1px solid #E2E8F0; border-radius: 8px; padding: 12px; margin-bottom: 16px; }");
            sb.AppendLine("        .meta-box .label { font-size: 10px; font-weight: bold; color: #64748B; text-transform: uppercase; }");
            sb.AppendLine("        .meta-box .val { font-size: 13px; font-weight: bold; color: #0F172A; margin-top: 2px; word-break: break-word; }");
            sb.AppendLine("        .banner { border-radius: 8px; padding: 14px; margin-bottom: 20px; display: flex; align-items: center; justify-content: space-between; gap: 16px; }");
            sb.AppendLine("        .banner-critical { background: #FEE2E2; border: 1.5px solid #DC2626; color: #991B1B; }");
            sb.AppendLine("        .banner-warning { background: #FEF3C7; border: 1.5px solid #D97706; color: #92400E; }");
            sb.AppendLine("        .banner-success { background: #ECFDF5; border: 1.5px solid #059669; color: #065F46; }");
            sb.AppendLine("        .image-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 14px; margin: 16px 0; }");
            sb.AppendLine("        .image-container { text-align: center; margin: 12px 0; background: #F1F5F9; border: 1px solid #CBD5E1; border-radius: 8px; padding: 12px; }");
            sb.AppendLine("        .image-grid .image-container { margin: 0; }");
            sb.AppendLine("        .image-container img { max-width: 100%; max-height: 360px; border-radius: 6px; box-shadow: 0 2px 8px rgba(0,0,0,0.1); }");
            sb.AppendLine("        .image-caption { font-size: 10.5px; color: #64748B; margin-top: 8px; font-style: italic; }");
            sb.AppendLine("        table { width: 100%; border-collapse: collapse; margin-top: 8px; margin-bottom: 16px; font-size: 11px; }");
            sb.AppendLine("        th { background: #F1F5F9; color: #475569; font-weight: 600; text-align: left; padding: 7px 8px; border: 1px solid #E2E8F0; }");
            sb.AppendLine("        td { padding: 7px 8px; border: 1px solid #E2E8F0; color: #1E293B; vertical-align: top; }");
            sb.AppendLine("        tr:nth-child(even) { background: #F8FAFC; }");
            sb.AppendLine("        .badge { display: inline-block; padding: 2px 8px; border-radius: 4px; font-weight: bold; font-size: 10px; }");
            sb.AppendLine("        .badge-critical { background: #DC2626; color: #FFFFFF; }");
            sb.AppendLine("        .badge-warning { background: #D97706; color: #FFFFFF; }");
            sb.AppendLine("        .badge-success { background: #059669; color: #FFFFFF; }");
            sb.AppendLine("        .badge-info { background: #0284C7; color: #FFFFFF; }");
            sb.AppendLine("        .chart-card { background: #F8FAFC; border: 1px solid #E2E8F0; border-radius: 8px; padding: 12px; margin-bottom: 16px; }");
            sb.AppendLine("        .impression-box { background: #F8FAFC; border: 1px solid #CBD5E1; border-left: 4px solid #0F172A; border-radius: 0 8px 8px 0; padding: 12px 16px; margin: 16px 0; }");
            sb.AppendLine("        .guidelines-box { background: #F0F9FF; border-left: 4px solid #0284C7; padding: 12px 16px; border-radius: 0 8px 8px 0; margin-bottom: 20px; }");
            sb.AppendLine("        .guidelines-box h4 { margin: 0 0 6px 0; font-size: 12px; color: #0369A1; }");
            sb.AppendLine("        .guidelines-box ul { margin: 0; padding-left: 18px; }");
            sb.AppendLine("        .guidelines-box li { margin-bottom: 4px; font-size: 11.5px; }");
            sb.AppendLine("        .signature-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 40px; margin-top: 36px; padding-top: 20px; border-top: 1px solid #E2E8F0; }");
            sb.AppendLine("        .signature-line { border-bottom: 1px solid #94A3B8; height: 35px; margin-bottom: 6px; }");
            sb.AppendLine("        .signature-title { font-size: 10.5px; color: #64748B; }");
            sb.AppendLine("        @media print {");
            sb.AppendLine("            body { background: #FFFFFF; padding: 0; font-size: 12px; }");
            sb.AppendLine("            .page-container { border: none; box-shadow: none; padding: 0; max-width: 100%; }");
            sb.AppendLine("            .no-print { display: none; }");
            sb.AppendLine("        }");
            sb.AppendLine("    </style>");
            sb.AppendLine("</head>");
            sb.AppendLine("<body>");
            sb.AppendLine("<div class='page-container'>");

            // 1. Header
            sb.AppendLine("    <div class='header'>");
            sb.AppendLine("        <div class='logo-title'>");
            sb.AppendLine("            <h1>IGNITE MEDICAL PACS SUITE v5.0.0</h1>");
            sb.AppendLine("            <div class='subtitle'>Radiometrische Computer-Assisted Diagnostics (CAD) &amp; Thermographie</div>");
            sb.AppendLine("        </div>");
            sb.AppendLine("        <div class='header-meta'>");
            sb.AppendLine($"            <div><strong>BEFUND-ID:</strong> IGN-{model.ExamDate.ToString("yyyyMMdd", inv)}-{sha256Hash.ToUpperInvariant()}</div>");
            sb.AppendLine($"            <div><strong>DATUM:</strong> {model.ExamDate.ToString("dd.MM.yyyy HH:mm:ss", de)}</div>");
            sb.AppendLine($"            <div><strong>KLINIK:</strong> {E(clinicName)}</div>");
            if (!string.IsNullOrWhiteSpace(physicianName))
            {
                sb.AppendLine($"            <div><strong>ARZT:</strong> {E(physicianName)}</div>");
            }
            sb.AppendLine("        </div>");
            sb.AppendLine("    </div>");

            // 2. Demographics & Hardware
            sb.AppendLine("    <div class='meta-grid'>");
            sb.AppendLine($"        <div class='meta-box'><div class='label'>Patienten-Pseudonym</div><div class='val'>{E(displayPatientId)}</div></div>");
            sb.AppendLine($"        <div class='meta-box'><div class='label'>Modalität &amp; Detektor</div><div class='val'>{E(model.Modality)}</div></div>");
            sb.AppendLine($"        <div class='meta-box'><div class='label'>Bilddatensatz</div><div class='val'>{E(model.ImageFileName)}</div></div>");
            sb.AppendLine($"        <div class='meta-box'><div class='label'>SIMD Latenz (AVX2)</div><div class='val'>{model.SimdLatencyMs.ToString("F1", de)} ms (256-Bit)</div></div>");
            sb.AppendLine("    </div>");

            // Optional Patient Case Record
            if (model.PatientProfile != null)
            {
                var p = model.PatientProfile;
                var riskTags = new List<string>();
                if (p.HasDiabetes) riskTags.Add("Diabetes mellitus");
                if (p.HasNeuropathy) riskTags.Add("Neuropathie");
                if (p.HasPavk) riskTags.Add("pAVK");
                string riskFactors = riskTags.Count > 0 ? string.Join(", ", riskTags) : "Keine angegeben";
                string birthSex = (p.BirthYear.HasValue ? $"Jg. {p.BirthYear.Value}" : "Jg. --") +
                                  (!string.IsNullOrWhiteSpace(p.Sex) ? $" / {p.Sex}" : string.Empty);

                sb.AppendLine("    <div class='meta-grid'>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Patient / Fallname</div><div class='val'>{E(string.IsNullOrWhiteSpace(p.DisplayName) ? p.PatientHash : p.DisplayName)}</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Geburtsjahr / Geschlecht</div><div class='val'>{E(birthSex)}</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Betroffene Seite</div><div class='val'>{E(string.IsNullOrWhiteSpace(p.AffectedSide) ? "Beidseits" : p.AffectedSide)}</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Risikofaktoren</div><div class='val' style='font-size:11.5px;'>{E(riskFactors)}</div></div>");
                if (!string.IsNullOrWhiteSpace(p.ClinicalIndication))
                {
                    sb.AppendLine($"        <div class='meta-box' style='grid-column: span 2;'><div class='label'>Klinische Indikation</div><div class='val' style='font-size:11.5px; font-weight:normal;'>{E(p.ClinicalIndication)}</div></div>");
                }
                if (!string.IsNullOrWhiteSpace(p.ClinicalNotes))
                {
                    sb.AppendLine($"        <div class='meta-box' style='grid-column: span 2;'><div class='label'>Anamnestische Notizen</div><div class='val' style='font-size:11.5px; font-weight:normal;'>{E(p.ClinicalNotes)}</div></div>");
                }
                sb.AppendLine("    </div>");
            }

            // Optional Radiometric Calibration Block
            if (model.Calibration != null)
            {
                var cal = model.Calibration;
                sb.AppendLine("    <div class='meta-grid'>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Kalibrierbereich (T_min–T_max)</div><div class='val'>{cal.TMinC.ToString("F1", de)} – {cal.TMaxC.ToString("F1", de)} °C</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Emissionsgrad (ε)</div><div class='val'>{cal.Emissivity.ToString("F2", de)}</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Umgebungs- / Reflekt. Temp.</div><div class='val'>{cal.AmbientTempC.ToString("F1", de)} °C / {cal.ReflectedTempC.ToString("F1", de)} °C</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Pixelabstand / Akklimatisation</div><div class='val'>{(cal.IsSpatiallyCalibrated ? $"{cal.PixelPitchMm.ToString("F2", de)} mm/px" : "Nicht skaliert")} · {cal.AcclimatizationMinutes} min</div></div>");
                if (!string.IsNullOrWhiteSpace(cal.CameraModel))
                {
                    sb.AppendLine($"        <div class='meta-box' style='grid-column: span 4;'><div class='label'>Kameramodell / Kalibrierung</div><div class='val' style='font-size:11.5px; font-weight:normal;'>{E(cal.CameraModel)}</div></div>");
                }
                sb.AppendLine("    </div>");
            }

            // 3. Executive Diagnostic Callout Banner
            string upperRisk = (model.OverallRiskLevel ?? string.Empty).ToUpperInvariant();
            string bannerClass = upperRisk.Contains("KRITISCH") || upperRisk.Contains("CRITICAL") || upperRisk.Contains("ALARM")
                ? "banner-critical"
                : (upperRisk.Contains("WARNUNG") || upperRisk.Contains("STRESS") || upperRisk.Contains("GRENZWERTIG") ? "banner-warning" : "banner-success");

            sb.AppendLine($"    <div class='banner {bannerClass}'>");
            sb.AppendLine("        <div>");
            sb.AppendLine($"            <div style='font-size: 15px; font-weight: bold;'>DIAGNOSTISCHES GESAMTERGEBNIS: {E(model.OverallRiskLevel)}</div>");
            sb.AppendLine($"            <div style='font-size: 11.5px; margin-top: 3px;'>{E(model.OverallRecommendation)}</div>");
            sb.AppendLine("        </div>");
            sb.AppendLine($"        <div style='text-align: right; flex-shrink: 0;'><span class='badge {riskBadgeClass}' style='font-size: 12px; padding: 6px 12px;'>ARMSTRONG {E(model.ArmstrongStage.ToUpperInvariant())}</span></div>");
            sb.AppendLine("    </div>");

            // 4. Embedded Original + Diagnostic Images Side-by-Side
            bool hasOrig = !string.IsNullOrWhiteSpace(model.OriginalBase64ImagePng);
            bool hasDiag = !string.IsNullOrWhiteSpace(model.Base64ImagePng);
            if (hasOrig && hasDiag)
            {
                sb.AppendLine("    <div class='image-grid'>");
                sb.AppendLine("        <div class='image-container'>");
                sb.AppendLine($"            <img src='data:image/png;base64,{E(model.OriginalBase64ImagePng!.Trim())}' alt='Original Thermogramm'/>");
                sb.AppendLine("            <div class='image-caption'>Abbildung 1a: Kalibriertes LWIR-Ausgangsthermogramm.</div>");
                sb.AppendLine("        </div>");
                sb.AppendLine("        <div class='image-container'>");
                sb.AppendLine($"            <img src='data:image/png;base64,{E(model.Base64ImagePng.Trim())}' alt='Diagnostischer Overlay Befund'/>");
                sb.AppendLine("            <div class='image-caption'>Abbildung 1b: Diagnostischer Befund-Overlay mit Foci und ROI-Annotationen.</div>");
                sb.AppendLine("        </div>");
                sb.AppendLine("    </div>");
            }
            else if (hasDiag)
            {
                sb.AppendLine("    <div class='image-container'>");
                sb.AppendLine($"        <img src='data:image/png;base64,{E(model.Base64ImagePng.Trim())}' alt='Thermogramm Befund'/>");
                sb.AppendLine("        <div class='image-caption'>Abbildung 1: Kalibriertes Plantar-Thermogramm mit detektierten Hyperthermie-Foci und Druckverteilung.</div>");
                sb.AppendLine("    </div>");
            }
            else if (hasOrig)
            {
                sb.AppendLine("    <div class='image-container'>");
                sb.AppendLine($"        <img src='data:image/png;base64,{E(model.OriginalBase64ImagePng!.Trim())}' alt='Original Thermogramm'/>");
                sb.AppendLine("        <div class='image-caption'>Abbildung 1: Kalibriertes LWIR-Ausgangsthermogramm.</div>");
                sb.AppendLine("    </div>");
            }

            // Radiometrische Basis-Kennwerte
            sb.AppendLine($"    <div class='section-title'><span class='sec-num'>{sectionNo++}</span> Radiometrische Basis-Kennwerte (Global)</div>");
            sb.AppendLine("    <div class='meta-grid'>");
            sb.AppendLine($"        <div class='meta-box'><div class='label'>T Minimal</div><div class='val'>{model.MinTemp.ToString("F1", de)} °C</div></div>");
            sb.AppendLine($"        <div class='meta-box'><div class='label'>T Maximal</div><div class='val' style='color:#DC2626;'>{model.MaxTemp.ToString("F1", de)} °C</div></div>");
            sb.AppendLine($"        <div class='meta-box'><div class='label'>T Mittelwert</div><div class='val'>{model.MeanTemp.ToString("F1", de)} °C</div></div>");
            sb.AppendLine($"        <div class='meta-box'><div class='label'>MAD-Streuung{(model.BilateralMaxDeltaK.HasValue ? " / Max ΔT" : "")}</div><div class='val'>{model.MadDeviation.ToString("F2", de)} K{(model.BilateralMaxDeltaK.HasValue ? $" / {model.BilateralMaxDeltaK.Value.ToString("F1", de)} K" : "")}</div></div>");
            sb.AppendLine("    </div>");

            // Orthopädische Goniometrie
            if (model.Goniometer != null && model.Goniometer.AngleDegrees > 0)
            {
                sb.AppendLine($"    <div class='section-title'><span class='sec-num'>{sectionNo++}</span> Orthopädische Winkelmessung (Digitales Goniometer)</div>");
                sb.AppendLine("    <div class='meta-grid'>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Hallux-Valgus-Winkel (HVA)</div><div class='val' style='color:#0284C7;'>{model.Goniometer.AngleDegrees.ToString("F1", de)}°</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Orthopädischer Schweregrad</div><div class='val'>{E(model.Goniometer.SeverityGrade)}</div></div>");
                sb.AppendLine($"        <div class='meta-box' style='grid-column: span 2;'><div class='label'>Klinische Handlungsempfehlung</div><div class='val' style='font-size:11.5px; font-weight:normal;'>{E(model.Goniometer.ClinicalIndication)}</div></div>");
                sb.AppendLine("    </div>");
            }

            // Detektierte Hyperthermie-Herde
            if (model.Hotspots.Count > 0)
            {
                sb.AppendLine($"    <div class='section-title'><span class='sec-num'>{sectionNo++}</span> Detektierte Foci &amp; Differentialdiagnose (Entzündung vs. Druckstelle) ({model.Hotspots.Count} Areale)</div>");
                sb.AppendLine("    <table>");
                sb.AppendLine("        <thead>");
                sb.AppendLine("            <tr><th>ID</th><th>Fläche</th><th>Max Temp</th><th>Differentialdiagnose</th><th>Randgradient / Halo</th><th>Risikostufe</th><th>Klinische Bewertung &amp; Empfehlung</th></tr>");
                sb.AppendLine("        </thead>");
                sb.AppendLine("        <tbody>");
                foreach (var h in model.Hotspots)
                {
                    string hBadge = h.RiskLevel == "CRITICAL" ? "badge-critical" : (h.DiagnosisType == "PRESSURE_POINT" ? "badge-warning" : "badge-info");
                    double haloK = h.HaloDelta * kPerRaw;
                    sb.AppendLine("            <tr>");
                    sb.AppendLine($"                <td>#{h.Id}</td>");
                    sb.AppendLine($"                <td>{h.AreaPx} px ({h.AreaPercent.ToString("F1", de)}%)</td>");
                    sb.AppendLine($"                <td>{h.MaxTemp.ToString("F1", de)} °C</td>");
                    sb.AppendLine($"                <td><strong>{E(h.DisplayDiagnosisType)}</strong></td>");
                    sb.AppendLine($"                <td style='font-size:10px;'>G: {h.EdgeGradient.ToString("F1", de)} | Halo: +{haloK.ToString("F1", de)} K</td>");
                    sb.AppendLine($"                <td><span class='badge {hBadge}'>{E(h.RiskLevel)}</span></td>");
                    sb.AppendLine($"                <td>{E(h.Recommendation)}</td>");
                    sb.AppendLine("            </tr>");
                }
                sb.AppendLine("        </tbody>");
                sb.AppendLine("    </table>");
            }

            // Custom Clinical ROIs & Geometry Measurements
            var reportRois = model.CustomRois?.Where(r => r != null && r.IncludedInReport).ToList();
            if (reportRois != null && reportRois.Count > 0)
            {
                sb.AppendLine($"    <div class='section-title'><span class='sec-num'>{sectionNo++}</span> Ärztliche ROI- &amp; Geometriemessungen ({reportRois.Count} Regionen)</div>");
                sb.AppendLine("    <table>");
                sb.AppendLine("        <thead>");
                sb.AppendLine("            <tr><th>ID</th><th>Name</th><th>Typ</th><th>Geometrie</th><th>T_mean</th><th>T_max</th><th>T_min</th><th>MAD / Std</th><th>ΔT</th><th>Status</th></tr>");
                sb.AppendLine("        </thead>");
                sb.AppendLine("        <tbody>");
                foreach (var roi in reportRois)
                {
                    string typeText = !string.IsNullOrWhiteSpace(roi.DisplayType) ? roi.DisplayType : roi.ShapeType.ToString();
                    string geomText = !string.IsNullOrWhiteSpace(roi.DisplayGeometry) ? roi.DisplayGeometry : (roi.Stats?.DisplayGeometry ?? "--");
                    string tMeanText = !string.IsNullOrWhiteSpace(roi.DisplayTMean) ? roi.DisplayTMean : (roi.Stats != null ? $"{roi.Stats.TMeanC.ToString("F1", de)} °C" : "--");
                    string tMaxText = !string.IsNullOrWhiteSpace(roi.DisplayTMax) ? roi.DisplayTMax : (roi.Stats != null ? $"{roi.Stats.TMaxC.ToString("F1", de)} °C" : "--");
                    string tMinText = !string.IsNullOrWhiteSpace(roi.DisplayTMin) ? roi.DisplayTMin : (roi.Stats != null ? $"{roi.Stats.TMinC.ToString("F1", de)} °C" : "--");
                    string madStdText = roi.Stats != null ? $"{roi.Stats.MadC.ToString("F2", de)} / {roi.Stats.StdDevC.ToString("F2", de)} K" : "--";
                    string deltaText = !string.IsNullOrWhiteSpace(roi.DisplayDelta)
                        ? roi.DisplayDelta
                        : (roi.Stats?.PairedDeltaMaxK != null ? $"{roi.Stats.PairedDeltaMaxK.Value.ToString("F1", de)} K" : "--");
                    string statusText = !string.IsNullOrWhiteSpace(roi.DisplayStatus) ? roi.DisplayStatus : (roi.Stats?.DisplayStatus ?? "Dokumentiert");
                    string roiBadge = roi.Stats?.IsArmstrongPositive == true ? "badge-critical" : "badge-success";

                    sb.AppendLine("            <tr>");
                    sb.AppendLine($"                <td>{E($"{roi.Id}")}</td>");
                    sb.AppendLine($"                <td><strong>{E(roi.Name)}</strong>{(!string.IsNullOrWhiteSpace(roi.Notes) ? $"<div style='font-size:10px;color:#64748B;'>{E(roi.Notes)}</div>" : "")}</td>");
                    sb.AppendLine($"                <td>{E(typeText)}</td>");
                    sb.AppendLine($"                <td>{E(geomText)}</td>");
                    sb.AppendLine($"                <td>{E(tMeanText)}</td>");
                    sb.AppendLine($"                <td>{E(tMaxText)}</td>");
                    sb.AppendLine($"                <td>{E(tMinText)}</td>");
                    sb.AppendLine($"                <td>{E(madStdText)}</td>");
                    sb.AppendLine($"                <td>{E(deltaText)}</td>");
                    sb.AppendLine($"                <td><span class='badge {roiBadge}'>{E(statusText)}</span></td>");
                    sb.AppendLine("            </tr>");
                }
                sb.AppendLine("        </tbody>");
                sb.AppendLine("    </table>");
            }

            // Thermal Probes Table
            if (model.Probes != null && model.Probes.Count > 0)
            {
                sb.AppendLine($"    <div class='section-title'><span class='sec-num'>{sectionNo++}</span> Kalibrierte Punkt-Thermosonden ({model.Probes.Count} Messpunkte)</div>");
                sb.AppendLine("    <table>");
                sb.AppendLine("        <thead>");
                sb.AppendLine("            <tr><th>Sonden-ID</th><th>Bezeichnung</th><th>Koordinaten (px)</th><th>Rohwert (0–255)</th><th>Temperatur (°C)</th></tr>");
                sb.AppendLine("        </thead>");
                sb.AppendLine("        <tbody>");
                foreach (var pr in model.Probes)
                {
                    sb.AppendLine("            <tr>");
                    sb.AppendLine($"                <td>#{pr.Id}</td>");
                    sb.AppendLine($"                <td><strong>{E(string.IsNullOrWhiteSpace(pr.Label) ? $"P{pr.Id}" : pr.Label)}</strong></td>");
                    sb.AppendLine($"                <td>X={pr.Position.X.ToString("F0", de)}, Y={pr.Position.Y.ToString("F0", de)}</td>");
                    sb.AppendLine($"                <td>{pr.RawVal}</td>");
                    sb.AppendLine($"                <td><strong>{pr.Temperature.ToString("F1", de)} °C</strong></td>");
                    sb.AppendLine("            </tr>");
                }
                sb.AppendLine("        </tbody>");
                sb.AppendLine("    </table>");
            }

            // Inline SVG Thermal Line Profile Chart
            if (model.ProfileStats != null && model.ProfileStats.Samples != null && model.ProfileStats.Samples.Count >= 2)
            {
                sb.AppendLine($"    <div class='section-title'><span class='sec-num'>{sectionNo++}</span> Thermisches Linienprofil ({model.ProfileStats.TotalLengthPx.ToString("F0", de)} px)</div>");
                sb.AppendLine(BuildInlineSvgProfileChart(model.ProfileStats, de, inv));
            }

            // Taylor & Palmer Angiosom Territorien
            if (model.Angiosomes != null && model.Angiosomes.Count > 0)
            {
                sb.AppendLine($"    <div class='section-title'><span class='sec-num'>{sectionNo++}</span> Vaskuläre Perfusion: Taylor &amp; Palmer Angiosome</div>");
                sb.AppendLine("    <table>");
                sb.AppendLine("        <thead>");
                sb.AppendLine("            <tr><th>ID</th><th>Territorium</th><th>Versorgende Leitarterie</th><th>T Mittel</th><th>ΔT (K)</th><th>Status</th></tr>");
                sb.AppendLine("        </thead>");
                sb.AppendLine("        <tbody>");
                foreach (var a in model.Angiosomes)
                {
                    string aBadge = a.IsOcclusionSuspect ? "badge-critical" : (a.IsHyperemicFocal ? "badge-warning" : "badge-success");
                    sb.AppendLine("            <tr>");
                    sb.AppendLine($"                <td><strong>{E(a.Id)}</strong></td>");
                    sb.AppendLine($"                <td>{E(a.TerritoryName)}</td>");
                    sb.AppendLine($"                <td style='font-size:10.5px;'>{E(a.FeederArtery)}</td>");
                    sb.AppendLine($"                <td>{a.MeanTemp.ToString("F1", de)} °C</td>");
                    sb.AppendLine($"                <td>{a.DeltaT.ToString("F1", de)} K</td>");
                    sb.AppendLine($"                <td><span class='badge {aBadge}'>{E(a.PerfusionStatus)}</span></td>");
                    sb.AppendLine("            </tr>");
                }
                sb.AppendLine("        </tbody>");
                sb.AppendLine("    </table>");
            }

            // 3D-Anatomische Rekonstruktion & Lambert-Kantenkorrektur
            if (model.Reconstruction3D != null && model.Reconstruction3D.MaxDepthMm > 0)
            {
                sb.AppendLine($"    <div class='section-title'><span class='sec-num'>{sectionNo++}</span> 3D-Anatomische Rekonstruktion &amp; Lambert-Kantenkühlungs-Kompensation</div>");
                sb.AppendLine("    <div class='meta-grid'>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Anatomische Wölbung (Z_max)</div><div class='val'>{model.Reconstruction3D.MaxDepthMm.ToString("F1", de)} mm</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Max. Einstrahlwinkel (θ_max)</div><div class='val'>{model.Reconstruction3D.MaxIncidenceAngleDeg.ToString("F1", de)}°</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Mittlere Randkorrektur</div><div class='val' style='color:#0284C7;'>+{model.Reconstruction3D.MeanCorrectionK.ToString("F2", de)} K</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Kompensierte Randpixel</div><div class='val'>{model.Reconstruction3D.CompensatedPixelCount.ToString("N0", de)} px</div></div>");
                sb.AppendLine("    </div>");
            }

            // Pennes 2D Mikrovaskuläre Bioheat Perfusion
            if (model.BioheatPerfusion != null)
            {
                sb.AppendLine($"    <div class='section-title'><span class='sec-num'>{sectionNo++}</span> Mikrovaskuläre Gewebsperfusion (Inverse Pennes 2D Bioheat PDE)</div>");
                sb.AppendLine("    <div class='meta-grid'>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Mittlere Perfusion (Ø ω_b)</div><div class='val'>{model.BioheatPerfusion.MeanPerfusion.ToString("F1", de)} ml/100g/min</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Spitzenperfusion (Max ω_b)</div><div class='val'>{model.BioheatPerfusion.MaxPerfusion.ToString("F1", de)} ml/100g/min</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Hyperämie-Anteil (&gt;8 ml)</div><div class='val' style='color:#EF4444;'>{model.BioheatPerfusion.HyperaemicFractionPct.ToString("F1", de)}%</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Ischämie-Defizit (&lt;1,5 ml)</div><div class='val' style='color:#0284C7;'>{model.BioheatPerfusion.IschemicFractionPct.ToString("F1", de)}%</div></div>");
                sb.AppendLine("    </div>");
                sb.AppendLine($"    <p style='font-size:11.5px; margin: 4px 0 16px 0; color:#334155;'><strong>Vaskuläre Beurteilung:</strong> {E(model.BioheatPerfusion.Description)}</p>");
            }

            // Optional pAVK / Charcot / Shannon Entropy
            if (model.IschemiaStats != null)
            {
                var isch = model.IschemiaStats;
                sb.AppendLine($"    <div class='section-title'><span class='sec-num'>{sectionNo++}</span> Akral-Ischämie (pAVK), Charcot-Index &amp; Thermische Entropie</div>");
                sb.AppendLine("    <div class='meta-grid'>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Distal-Proximal Drop</div><div class='val'>{isch.DistalProximalDropK.ToString("F2", de)} K (ABI-Proxy {isch.AbiThermalProxy.ToString("F2", de)})</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>pAVK-Klassifikation</div><div class='val' style='font-size:11.5px;'>{E(isch.IschemiaStage)}</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Charcot-Index (Mittelfuß)</div><div class='val'>{isch.CharcotHyperthermiaDeltaK.ToString("F2", de)} K ({E(isch.CharcotEichenholtzStage)})</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Shannon-Entropie / Textur</div><div class='val'>{isch.ShannonEntropyBits.ToString("F2", de)} bit · {E(isch.TextureClassification)}</div></div>");
                sb.AppendLine("    </div>");
            }

            // IWGDF 2023 Multi-Modale Ulzerations-Prognose
            if (model.IwgdfPrognosis != null)
            {
                string iwgdfBadge = model.IwgdfPrognosis.RiskGrade >= 3 ? "badge-critical" : (model.IwgdfPrognosis.RiskGrade >= 2 ? "badge-warning" : "badge-success");
                sb.AppendLine($"    <div class='section-title'><span class='sec-num'>{sectionNo++}</span> IWGDF 2023 Multimodale Ulzerations-Prognose &amp; Schuhverordnung</div>");
                sb.AppendLine("    <div class='meta-grid'>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>IWGDF Risikokategorie</div><div class='val'><span class='badge {iwgdfBadge}'>{E(model.IwgdfPrognosis.RiskGradeText)}</span></div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Ulkus-Wahrscheinlichkeit P(U)</div><div class='val' style='color:#DC2626;'>{model.IwgdfPrognosis.UlcerationProbabilityPct.ToString("F1", de)}%</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Prognostiziertes Zeitfenster</div><div class='val'>{E(model.IwgdfPrognosis.TimeToUlcerWindow)}</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Schuhwerk-Empfehlung</div><div class='val' style='font-size:11px;'>{E(model.IwgdfPrognosis.OffloadingPrescription)}</div></div>");
                sb.AppendLine("    </div>");
                if (model.IwgdfPrognosis.ClinicalAlerts != null && model.IwgdfPrognosis.ClinicalAlerts.Count > 0)
                {
                    sb.AppendLine("    <ul style='font-size:11px; color:#DC2626; margin: 4px 0 14px 20px;'>");
                    foreach (var alert in model.IwgdfPrognosis.ClinicalAlerts)
                    {
                        sb.AppendLine($"        <li>{E(alert)}</li>");
                    }
                    sb.AppendLine("    </ul>");
                }
            }

            // Optional 7-Day Predictive Risk
            if (model.Prediction != null)
            {
                var pred = model.Prediction;
                sb.AppendLine($"    <div class='section-title'><span class='sec-num'>{sectionNo++}</span> 7-Tage Ulkus-Prädiktion &amp; Wagner-Armstrong-Einstufung</div>");
                sb.AppendLine("    <div class='meta-grid'>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>7-Tage Risiko</div><div class='val'>{pred.ProbabilityPercent.ToString("F1", de)}% ({E(pred.RiskTier)})</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Wagner-Armstrong</div><div class='val'>{E(pred.WagnerArmstrongStage)}</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>THDI / Autonome Neuropathie</div><div class='val'>{pred.ThermalDissipationIndex.ToString("F3", de)} K/px² · ANS {pred.AutonomicNeuropathyScore.ToString("F1", de)}/10</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Kontrollintervall</div><div class='val'>{pred.RecommendedFollowupHours} h · {E(pred.CharcotRiskStatus)}</div></div>");
                sb.AppendLine("    </div>");
            }

            // Dual-Sonden Fourier Wärmefluss
            if (model.DualProbe != null)
            {
                sb.AppendLine($"    <div class='section-title'><span class='sec-num'>{sectionNo++}</span> Duale Punktsonden &amp; Fourier-Wärmeleitung</div>");
                sb.AppendLine("    <div class='meta-grid'>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Bilateral ΔT</div><div class='val'>{model.DualProbe.DeltaT.ToString("F1", de)} K</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Bioheat Wärmefluss (q)</div><div class='val'>{model.DualProbe.BioheatConductiveFluxWattsM2.ToString("F0", de)} W/m²</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Thermischer Gradient (|∇T|)</div><div class='val'>{model.DualProbe.ThermalGradientKPerCm.ToString("F2", de)} K/cm</div></div>");
                sb.AppendLine($"        <div class='meta-box'><div class='label'>Abstand (P₁–P₂)</div><div class='val'>{model.DualProbe.DistanceMm.ToString("F1", de)} mm</div></div>");
                sb.AppendLine("    </div>");
                sb.AppendLine($"    <p style='font-size:11px; margin: 4px 0 16px 0;'><strong>Flussvektor:</strong> {E(model.DualProbe.ConductionDirection)} — {E(model.DualProbe.ClinicalAssessment)}</p>");
            }

            // Physician Impression
            if (!string.IsNullOrWhiteSpace(model.PhysicianImpression))
            {
                sb.AppendLine("    <div class='impression-box'>");
                sb.AppendLine("        <div style='font-size:11px; font-weight:bold; color:#0F172A; text-transform:uppercase; margin-bottom:4px;'>Ärztliche Beurteilung &amp; Klinischer Eindruck</div>");
                sb.AppendLine($"        <div style='font-size:12px; white-space:pre-wrap;'>{E(model.PhysicianImpression)}</div>");
                sb.AppendLine("    </div>");
            }

            // Leitlinienkonforme IWGDF 2023 Handlungsempfehlungen
            sb.AppendLine("    <div class='guidelines-box'>");
            sb.AppendLine("        <h4>Leitlinienkonforme klinische Therapie- &amp; Präventionsdirektiven (IWGDF 2023):</h4>");
            sb.AppendLine("        <ul>");
            sb.AppendLine("            <li><strong>Asymmetrie-Schwelle ΔT ≥ 2,2 K:</strong> Nachweis eines prädiktiven Ulkusrisikos. Sofortige temporäre Reduktion der Gehstrecke um mindestens 50% und Verordnung orthopädischer Entlastungsschuhe.</li>");
            sb.AppendLine("            <li><strong>Mittelfuß-Hyperthermie (CII ≥ 2,0 K):</strong> Verdacht auf akute Charcot-Neuroarthropathie (Stadium 0/1). Dringende Indikation zur Entlastung mittels Total Contact Cast (TCC) sowie MRT-Bestätigungsdiagnostik.</li>");
            sb.AppendLine("            <li><strong>Goniometrie (HVA &gt; 20°):</strong> Druckspitzen unter dem MTP-I Gelenk durch Abrollhilfe und Weichbettungseinlage kompensieren. Bei therapierefraktären Schmerzen orthopädische OP-Vorstellung.</li>");
            sb.AppendLine("            <li><strong>Thermografische Verlaufskontrolle:</strong> Re-Untersuchung innerhalb von 7–14 Tagen zur Überprüfung des Entzündungsrückgangs.</li>");
            sb.AppendLine("        </ul>");
            sb.AppendLine("    </div>");

            // Signature Block
            sb.AppendLine("    <div class='signature-grid'>");
            sb.AppendLine("        <div>");
            sb.AppendLine("            <div class='signature-line'></div>");
            sb.AppendLine($"            <div class='signature-title'>Unterschrift Befundender Arzt / Diabetologe{(!string.IsNullOrWhiteSpace(physicianName) ? $" ({E(physicianName)})" : "")}</div>");
            sb.AppendLine("        </div>");
            sb.AppendLine("        <div>");
            sb.AppendLine("            <div class='signature-line'></div>");
            sb.AppendLine($"            <div class='signature-title'>Elektronisch signiert via IGNITE Core (SHA-256: {sha256Hash})</div>");
            sb.AppendLine("        </div>");
            sb.AppendLine("    </div>");

            // Print button for browser
            sb.AppendLine("    <div class='no-print' style='text-align: center; margin-top: 30px;'>");
            sb.AppendLine("        <button onclick='window.print()' style='background: #0284C7; color: #FFFFFF; border: none; padding: 10px 24px; font-size: 13px; font-weight: bold; border-radius: 6px; cursor: pointer;'>Bericht drucken / als PDF speichern (Strg + P)</button>");
            sb.AppendLine("    </div>");

            sb.AppendLine("</div>");
            sb.AppendLine("</body>");
            sb.AppendLine("</html>");

            return sb.ToString();
        }

        private static string BuildInlineSvgProfileChart(ThermalProfileStats stats, CultureInfo de, CultureInfo inv)
        {
            const double svgW = 640.0;
            const double svgH = 190.0;
            const double padL = 48.0;
            const double padR = 16.0;
            const double padT = 16.0;
            const double padB = 30.0;
            double plotW = svgW - padL - padR;
            double plotH = svgH - padT - padB;

            double minT = stats.Samples.Min(s => s.Temperature);
            double maxT = stats.Samples.Max(s => s.Temperature);
            double spanT = Math.Max(0.5, maxT - minT);
            double totalDist = Math.Max(1.0, stats.TotalLengthPx);

            var linePoints = new StringBuilder();
            var areaPoints = new StringBuilder();
            double peakX = padL;
            double peakY = padT;
            double peakTemp = double.MinValue;

            areaPoints.Append(string.Format(inv, "{0:F1},{1:F1} ", padL, padT + plotH));

            foreach (var s in stats.Samples)
            {
                double x = padL + (s.Distance / totalDist) * plotW;
                double y = padT + (1.0 - (s.Temperature - minT) / spanT) * plotH;
                string pt = string.Format(inv, "{0:F1},{1:F1}", x, y);
                linePoints.Append(pt).Append(' ');
                areaPoints.Append(pt).Append(' ');

                if (s.Temperature > peakTemp)
                {
                    peakTemp = s.Temperature;
                    peakX = x;
                    peakY = y;
                }
            }

            areaPoints.Append(string.Format(inv, "{0:F1},{1:F1}", padL + plotW, padT + plotH));
            double midT = 0.5 * (minT + maxT);

            var chart = new StringBuilder();
            chart.AppendLine("    <div class='chart-card'>");
            chart.AppendLine($"        <svg viewBox='0 0 {svgW.ToString("F0", inv)} {svgH.ToString("F0", inv)}' width='100%' height='180' xmlns='http://www.w3.org/2000/svg'>");
            chart.AppendLine("            <rect x='0' y='0' width='640' height='190' fill='#FFFFFF' rx='6'/>");
            // Grid lines
            for (int g = 0; g <= 2; g++)
            {
                double gy = padT + (g / 2.0) * plotH;
                double labelT = g == 0 ? maxT : (g == 1 ? midT : minT);
                chart.AppendLine(string.Format(inv,
                    "            <line x1='{0:F1}' y1='{1:F1}' x2='{2:F1}' y2='{1:F1}' stroke='#E2E8F0' stroke-width='1'/>",
                    padL, gy, padL + plotW));
                chart.AppendLine(string.Format(inv,
                    "            <text x='{0:F1}' y='{1:F1}' font-size='9.5' fill='#64748B' text-anchor='end'>{2} °C</text>",
                    padL - 5, gy + 3, WebUtility.HtmlEncode(labelT.ToString("F1", de))));
            }
            chart.AppendLine(string.Format(inv,
                "            <polygon points='{0}' fill='#0284C7' fill-opacity='0.12'/>",
                areaPoints.ToString().Trim()));
            chart.AppendLine(string.Format(inv,
                "            <polyline points='{0}' fill='none' stroke='#0284C7' stroke-width='2.2' stroke-linejoin='round'/>",
                linePoints.ToString().Trim()));
            chart.AppendLine(string.Format(inv,
                "            <circle cx='{0:F1}' cy='{1:F1}' r='4' fill='#DC2626' stroke='#FFFFFF' stroke-width='1.5'/>",
                peakX, peakY));
            chart.AppendLine(string.Format(inv,
                "            <text x='{0:F1}' y='{1:F1}' font-size='9.5' fill='#64748B' text-anchor='start'>0 px</text>",
                padL, svgH - 8));
            chart.AppendLine(string.Format(inv,
                "            <text x='{0:F1}' y='{1:F1}' font-size='9.5' fill='#64748B' text-anchor='end'>{2} px</text>",
                padL + plotW, svgH - 8, WebUtility.HtmlEncode(totalDist.ToString("F0", de))));
            chart.AppendLine("        </svg>");
            chart.AppendLine($"        <div style='font-size:11px; color:#475569; margin-top:6px;'>Min: <strong>{stats.MinTemp.ToString("F1", de)} °C</strong> | Max: <strong style='color:#DC2626;'>{stats.MaxTemp.ToString("F1", de)} °C</strong> | Mittelwert: <strong>{stats.MeanTemp.ToString("F1", de)} °C</strong> | Max. Gradient: <strong>{stats.MaxGradient.ToString("F2", de)} K/px</strong> | Messpunkte: {stats.SampleCount}</div>");
            chart.AppendLine("    </div>");
            return chart.ToString();
        }

        public static async Task<(bool Success, string Message)> ExportPdfFromHtmlAsync(string htmlContent, string outputPdfPath)
        {
            if (string.IsNullOrWhiteSpace(htmlContent))
                return (false, "HTML-Berichtsinhalt ist leer.");

            if (string.IsNullOrWhiteSpace(outputPdfPath))
                return (false, "Kein Zielpfad für den PDF-Export angegeben.");

            string? browserExe = FindHeadlessPdfBrowser();
            if (string.IsNullOrWhiteSpace(browserExe))
            {
                return (false, "Weder Microsoft Edge (msedge.exe) noch Google Chrome (chrome.exe) gefunden. Bitte HTML exportieren und im Browser als PDF drucken.");
            }

            string fullPdfPath = Path.GetFullPath(outputPdfPath);
            string? pdfDir = Path.GetDirectoryName(fullPdfPath);
            if (!string.IsNullOrWhiteSpace(pdfDir))
            {
                Directory.CreateDirectory(pdfDir);
            }

            string tempHtmlPath = Path.Combine(Path.GetTempPath(), $"ignite_report_{Guid.NewGuid():N}.html");

            try
            {
                await File.WriteAllTextAsync(tempHtmlPath, htmlContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                string tempHtmlUri = new Uri(tempHtmlPath).AbsoluteUri;

                var psi = new ProcessStartInfo
                {
                    FileName = browserExe,
                    Arguments = $"--headless --disable-gpu --no-pdf-header-footer --print-to-pdf=\"{fullPdfPath}\" \"{tempHtmlUri}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                using var process = new Process { StartInfo = psi };
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(45));

                if (!process.Start())
                {
                    return (false, $"PDF-Renderer '{Path.GetFileName(browserExe)}' konnte nicht gestartet werden.");
                }

                Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync(cts.Token);
                Task<string> stderrTask = process.StandardError.ReadToEndAsync(cts.Token);

                try
                {
                    await process.WaitForExitAsync(cts.Token);
                    await Task.WhenAll(stdoutTask, stderrTask);
                }
                catch (OperationCanceledException)
                {
                    try
                    {
                        if (!process.HasExited)
                            process.Kill(entireProcessTree: true);
                    }
                    catch
                    {
                        // Best-effort cleanup on timeout
                    }
                    return (false, "PDF-Export Zeitüberschreitung nach 45 Sekunden.");
                }

                string stderr = await stderrTask;
                if (process.ExitCode != 0)
                {
                    return (false, $"PDF-Export fehlgeschlagen (Exit-Code {process.ExitCode}): {stderr.Trim()}");
                }

                if (!File.Exists(fullPdfPath))
                {
                    return (false, "PDF-Datei wurde vom Renderer nicht erstellt.");
                }

                var fileInfo = new FileInfo(fullPdfPath);
                if (fileInfo.Length <= 0)
                {
                    return (false, "Erzeugte PDF-Datei ist leer (0 Bytes).");
                }

                double sizeKb = fileInfo.Length / 1024.0;
                return (true, $"PDF-Befundbericht erfolgreich erstellt ({sizeKb:F1} KB): {fullPdfPath}");
            }
            catch (Exception ex)
            {
                return (false, $"PDF-Export Fehler: {ex.Message}");
            }
            finally
            {
                try
                {
                    if (File.Exists(tempHtmlPath))
                        File.Delete(tempHtmlPath);
                }
                catch
                {
                    // Best-effort cleanup of temporary HTML file
                }
            }
        }

        private static string? FindHeadlessPdfBrowser()
        {
            string[] roots =
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            };

            string[] relativeCandidates =
            {
                Path.Combine("Microsoft", "Edge", "Application", "msedge.exe"),
                Path.Combine("Google", "Chrome", "Application", "chrome.exe")
            };

            foreach (string root in roots)
            {
                if (string.IsNullOrWhiteSpace(root)) continue;
                foreach (string rel in relativeCandidates)
                {
                    string candidate = Path.Combine(root, rel);
                    if (File.Exists(candidate))
                        return candidate;
                }
            }

            string? pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrWhiteSpace(pathEnv))
            {
                foreach (string rawEntry in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                {
                    string dir = rawEntry.Trim().Trim('"');
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    foreach (string exe in new[] { "msedge.exe", "chrome.exe" })
                    {
                        try
                        {
                            string candidate = Path.Combine(dir, exe);
                            if (File.Exists(candidate))
                                return candidate;
                        }
                        catch
                        {
                            // Ignore invalid PATH entry
                        }
                    }
                }
            }

            return null;
        }
    }
}
