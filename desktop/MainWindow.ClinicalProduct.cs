using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Ignite.Desktop.Models;
using Ignite.Desktop.Services;
using Ignite.Desktop.Views;

namespace Ignite.Desktop
{
    public partial class MainWindow
    {
        private sealed class CommandPaletteAction
        {
            public string Title { get; set; } = string.Empty;
            public string Category { get; set; } = string.Empty;
            public string Shortcut { get; set; } = string.Empty;
            public Action Execute { get; set; } = () => { };
        }

        private sealed class ClinicalAlertItem
        {
            public string Title { get; set; } = string.Empty;
            public string Severity { get; set; } = "INFO";
            public TabItem? TargetTab { get; set; }
            public override string ToString() => $"[{Severity}] {Title}";
        }

        private PatientCaseRecord _activePatientProfile = new();
        private bool _showOsd = true;
        private bool _enableIsothermOverlay = false;
        private ImageSource? _cachedIsothermOverlayBmp = null;

        // Real Baseline-vs-Follow-up State
        private string? _baselineImagePath;
        private byte[]? _baselineGrayPixels;
        private int _baselineWidth;
        private int _baselineHeight;
        private WriteableBitmap? _cachedBaselineDiffBitmap;
        private string _baselineDiffSummary = string.Empty;

        private DispatcherTimer? _toastTimer;
        private readonly List<CommandPaletteAction> _allCommands = new();
        private readonly List<ClinicalAlertItem> _clinicalAlerts = new();

        // =====================================================================
        // DYNAMIC CALIBRATED COLORBAR & PHYSICAL SCALE BAR
        // =====================================================================
        private void UpdateDynamicColorbar()
        {
            if (ImgLutColorbar == null || TxtLutMax == null || TxtLutMin == null ||
                TxtLutMidHigh == null || TxtLutMidLow == null || TxtLutUnit == null)
                return;

            var lutBar = PaletteService.GenerateColorbarBitmap(_activePalette, 12, 136, _windowWidth, _windowCenter, _invertLut);
            ImgLutColorbar.Source = lutBar;

            double halfW = _windowWidth * 0.5;
            double lowRaw = Math.Clamp(_windowCenter - halfW, 0.0, 255.0);
            double highRaw = Math.Clamp(_windowCenter + halfW, 0.0, 255.0);

            double tLowC = _calibration.RawToCelsius(lowRaw);
            double tHighC = _calibration.RawToCelsius(highRaw);

            if (_invertLut)
            {
                (tLowC, tHighC) = (tHighC, tLowC);
            }

            if (_activeViewMode == ActiveViewMode.PressureProxy)
            {
                TxtLutUnit.Text = "kPa";
                TxtLutMax.Text = "600+";
                TxtLutMidHigh.Text = "450";
                TxtLutMidLow.Text = "250";
                TxtLutMin.Text = "90";
            }
            else if (_activeViewMode == ActiveViewMode.BioheatPerfusion)
            {
                TxtLutUnit.Text = "ml/100g";
                TxtLutMax.Text = "25,0";
                TxtLutMidHigh.Text = "12,0";
                TxtLutMidLow.Text = "4,5";
                TxtLutMin.Text = "0,5";
            }
            else if (_activeViewMode == ActiveViewMode.BilateralMirrorDiff || _activeViewMode == ActiveViewMode.BaselineFollowUpDiff)
            {
                TxtLutUnit.Text = "ΔT K";
                TxtLutMax.Text = "+4,0";
                TxtLutMidHigh.Text = "+2,2";
                TxtLutMidLow.Text = _activeViewMode == ActiveViewMode.BaselineFollowUpDiff ? "-1,5" : "1,0";
                TxtLutMin.Text = _activeViewMode == ActiveViewMode.BaselineFollowUpDiff ? "-4,0" : "0,0";
            }
            else
            {
                TxtLutUnit.Text = "°C";
                double span = tHighC - tLowC;
                TxtLutMax.Text = $"{tHighC:F1}";
                TxtLutMidHigh.Text = $"{(tLowC + span * 0.67):F1}";
                TxtLutMidLow.Text = $"{(tLowC + span * 0.33):F1}";
                TxtLutMin.Text = $"{tLowC:F1}";
            }
        }

        private void UpdateDynamicScaleBar()
        {
            if (BorderScaleBar == null || BarScaleGraphic == null || TxtScaleBarLabel == null)
                return;

            double pitch = Math.Max(0.02, _calibration.PixelPitchMm);
            double zoom = Math.Max(0.25, _currentZoom);
            double[] candidateMm = { 5, 10, 20, 25, 50, 100, 150, 200 };
            double chosenMm = 50.0;
            double barWidthPx = 83.0;

            foreach (double mm in candidateMm)
            {
                double w = (mm / pitch) * zoom;
                if (w >= 54.0 && w <= 136.0)
                {
                    chosenMm = mm;
                    barWidthPx = w;
                    break;
                }
            }

            if (barWidthPx < 54.0 || barWidthPx > 136.0)
            {
                chosenMm = candidateMm.OrderBy(mm => Math.Abs(((mm / pitch) * zoom) - 90.0)).First();
                barWidthPx = Math.Clamp((chosenMm / pitch) * zoom, 36.0, 148.0);
            }

            BarScaleGraphic.Width = barWidthPx;
            TxtScaleBarLabel.Text = $"{chosenMm:F0} mm ({pitch:F2} mm/px)";
        }

        // =====================================================================
        // DYNAMIC CLINICAL OSD & METADATA HEADERS
        // =====================================================================
        private void UpdateClinicalOsd()
        {
            string patientLine = string.IsNullOrWhiteSpace(_activePatientProfile.DisplayName)
                ? _activePatientId
                : $"{_activePatientProfile.DisplayName} ({_activePatientProfile.Sex})";

            string birthPart = _activePatientProfile.BirthYear.HasValue ? $"Jg. {_activePatientProfile.BirthYear.Value}" : "o. A.";
            string caseFile = !string.IsNullOrEmpty(_currentImagePath) ? System.IO.Path.GetFileName(_currentImagePath) : "Kein Bild";
            string tsStr = DateTime.Now.ToString("dd.MM.yyyy HH:mm");

            if (TxtOsdVp1TopLeft != null)
            {
                TxtOsdVp1TopLeft.Text =
                    $"PATIENT: {patientLine}\n" +
                    $"ID: {_activePatientId} · {birthPart}\n" +
                    $"INDIKATION: {_activePatientProfile.ClinicalIndication}\n" +
                    $"DATEI: {caseFile} ({tsStr})";
            }

            if (HudVp1TopRight != null)
            {
                HudVp1TopRight.Text =
                    $"SENSOR: {_calibration.CameraModel}\n" +
                    $"MATRIX: {_rawWidth}×{_rawHeight} px\n" +
                    $"PITCH: {_calibration.PixelPitchMm:F2} mm/px{(_calibration.IsSpatiallyCalibrated ? " [KAL]" : "")}\n" +
                    $"ZOOM: {(_currentZoom * 100):F0}%";
            }

            double lowRaw = Math.Clamp(_windowCenter - _windowWidth * 0.5, 0, 255);
            double highRaw = Math.Clamp(_windowCenter + _windowWidth * 0.5, 0, 255);
            double lowC = _calibration.RawToCelsius(lowRaw);
            double highC = _calibration.RawToCelsius(highRaw);

            if (HudVp1BottomLeft != null)
            {
                HudVp1BottomLeft.Text =
                    $"LUT: {_activePalette.ToString().ToUpperInvariant()}{(_invertLut ? " [INV]" : "")}\n" +
                    $"SPAN: {lowC:F1}–{highC:F1} °C (W:{_windowWidth:F0}/L:{_windowCenter:F0})\n" +
                    $"ε={_calibration.Emissivity:F2} · RAUM {_calibration.AmbientTempC:F1} °C · AKKLIM. {_calibration.AcclimatizationMinutes} min";
            }

            if (TxtOsdVp2TopLeft != null)
            {
                string modeStr = ComboThresholdMode?.SelectedIndex == 1 ? "GAUSS (σ)" : "ROBUST MAD";
                TxtOsdVp2TopLeft.Text =
                    $"BEFUNDUNG: TOP-HAT + FRANGI-HESSE\n" +
                    $"STATISTIK: {modeStr} (k={SliderK?.Value ?? 3.0:F1})\n" +
                    $"LEITLINIEN: LUA 5.1 / ARMSTRONG >= 2,2 K";
            }

            if (HudVp2TopRight != null)
            {
                int hotspots = _latestResult?.TotalHotspots ?? 0;
                HudVp2TopRight.Text =
                    $"ROIs / MESSUNGEN: {_clinicalRois.Count}\n" +
                    $"HERDE DETEKTIERT: {hotspots}\n" +
                    $"AUDIT: SHA-256 SQLITE LOG";
            }

            if (HudVp2BottomLeft != null)
            {
                HudVp2BottomLeft.Text =
                    $"ANSICHT: {_activeViewMode}\n" +
                    $"SEITE: {_activePatientProfile.AffectedSide.ToUpperInvariant()}\n" +
                    $"STATUS: {(_latestResult?.HighestRisk ?? "BEREIT")}";
            }

            if (PatientIdText != null)
            {
                PatientIdText.Text = string.IsNullOrWhiteSpace(_activePatientProfile.DisplayName)
                    ? $"PATIENT: {_activePatientId}"
                    : $"{_activePatientId} · {_activePatientProfile.DisplayName}";
            }

            if (TxtHeaderCalibSummary != null)
            {
                TxtHeaderCalibSummary.Text = $"ε={_calibration.Emissivity:F2} · {_calibration.TMinC:F0}–{_calibration.TMaxC:F0}°C · {_calibration.PixelPitchMm:F2} mm/px";
            }

            if (TxtStatusCalibration != null)
            {
                TxtStatusCalibration.Text = $"ε={_calibration.Emissivity:F2} | {_calibration.TMinC:F1}–{_calibration.TMaxC:F1} °C | {_calibration.PixelPitchMm:F2} mm/px | Raum {_calibration.AmbientTempC:F1} °C";
            }

            if (TxtInspectorPatientTitle != null)
            {
                TxtInspectorPatientTitle.Text = !string.IsNullOrEmpty(_currentImagePath)
                    ? $"{_activePatientId} · {_activePatientProfile.DisplayName}"
                    : $"Bereit · {_activePatientId}";
            }

            if (TxtInspectorSensorSubtitle != null)
            {
                TxtInspectorSensorSubtitle.Text = $"{_calibration.CameraModel} · {_rawWidth}×{_rawHeight} px · {_calibration.PixelPitchMm:F2} mm/px · ε={_calibration.Emissivity:F2}";
            }
        }

        private void ChkShowOsd_Click(object sender, RoutedEventArgs e)
        {
            _showOsd = ChkShowOsd?.IsChecked == true;
            Visibility vis = _showOsd ? Visibility.Visible : Visibility.Collapsed;
            if (GridOsdVp1 != null) GridOsdVp1.Visibility = vis;
            if (GridOsdVp2 != null) GridOsdVp2.Visibility = vis;
        }

        private void ToggleOsdVisibility()
        {
            _showOsd = !_showOsd;
            if (ChkShowOsd != null) ChkShowOsd.IsChecked = _showOsd;
            ChkShowOsd_Click(this, new RoutedEventArgs());
        }

        // =====================================================================
        // LIVE ISOTHERM OVERLAY ON TOP OF DIAGNOSTIC VIEWPORT
        // =====================================================================
        private void UpdateIsothermOverlayImage()
        {
            if (ImgIsothermOverlay == null) return;

            if (!_enableIsothermOverlay || _rawGrayPixels == null || _rawWidth <= 0 || _rawHeight <= 0)
            {
                ImgIsothermOverlay.Visibility = Visibility.Collapsed;
                ImgIsothermOverlay.Source = null;
                return;
            }

            _cachedIsothermOverlayBmp = PaletteService.CreateIsothermOverlayBitmap(
                _rawGrayPixels, _rawWidth, _rawHeight, _isothermLow, _isothermHigh, _calibration.TMinC, _calibration.TMaxC);
            ImgIsothermOverlay.Width = _rawWidth;
            ImgIsothermOverlay.Height = _rawHeight;
            ImgIsothermOverlay.Source = _cachedIsothermOverlayBmp;
            ImgIsothermOverlay.Visibility = Visibility.Visible;
        }

        private void ChkIsothermOverlay_Click(object sender, RoutedEventArgs e)
        {
            _enableIsothermOverlay = ChkIsothermOverlay?.IsChecked == true;
            if (ChkIsothermOverlayTab != null) ChkIsothermOverlayTab.IsChecked = _enableIsothermOverlay;
            UpdateIsothermOverlayImage();
        }

        private void ChkIsothermOverlayTab_Click(object sender, RoutedEventArgs e)
        {
            _enableIsothermOverlay = ChkIsothermOverlayTab?.IsChecked == true;
            if (ChkIsothermOverlay != null) ChkIsothermOverlay.IsChecked = _enableIsothermOverlay;
            UpdateIsothermOverlayImage();
        }

        // =====================================================================
        // REAL BASELINE VS FOLLOW-UP DST
        // =====================================================================
        private void BtnLoadBaselineImage_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Filter = "Wärmebilder (*.jpeg;*.jpg;*.png;*.bmp)|*.jpeg;*.jpg;*.png;*.bmp|Alle Dateien (*.*)|*.*",
                Title = "Baseline / Voraufnahme für Verlaufsvergleich laden"
            };
            if (dlg.ShowDialog() == true)
            {
                LoadBaselineFile(dlg.FileName);
            }
        }

        private void LoadBaselineFile(string path)
        {
            try
            {
                var loaded = PaletteService.LoadCalibratedImage(path, _activePalette);
                _baselineImagePath = path;
                _baselineGrayPixels = loaded.rawGray;
                _baselineWidth = loaded.width;
                _baselineHeight = loaded.height;
                _cachedBaselineDiffBitmap = null;

                if (RbViewBaselineDiff != null)
                {
                    RbViewBaselineDiff.IsChecked = true;
                }
                else
                {
                    RenderRealBaselineDiffIntoViewport();
                }

                SaveCurrentStudyAnnotations();
                ShowToast($"Voraufnahme geladen: {System.IO.Path.GetFileName(path)}", "success");
            }
            catch (Exception ex)
            {
                ShowClinicalErrorDialog("Fehler beim Laden der Voraufnahme", "Die Baseline-Datei konnte nicht als Thermogramm dekodiert werden.", ex);
            }
        }

        private void BtnClearBaselineImage_Click(object sender, RoutedEventArgs e)
        {
            _baselineImagePath = null;
            _baselineGrayPixels = null;
            _baselineWidth = 0;
            _baselineHeight = 0;
            _cachedBaselineDiffBitmap = null;
            _baselineDiffSummary = string.Empty;
            if (TxtBaselineStatus != null)
                TxtBaselineStatus.Text = "Keine Voraufnahme geladen. Laden Sie eine Baseline-Aufnahme für die echte Heilungs-/Progressionskarte.";
            if (TxtBaselineDiffMetrics != null)
                TxtBaselineDiffMetrics.Text = string.Empty;
            if (_activeViewMode == ActiveViewMode.BaselineFollowUpDiff)
                RefreshResultImageOnly();
            SaveCurrentStudyAnnotations();
        }

        private void RenderRealBaselineDiffIntoViewport()
        {
            if (_rawGrayPixels == null || _rawWidth <= 0 || _rawHeight <= 0) return;

            if (_baselineGrayPixels == null || _baselineWidth <= 0 || _baselineHeight <= 0)
            {
                ImgResult.Source = PaletteService.ApplyPalette(_rawGrayPixels, _rawWidth, _rawHeight, _activePalette, _windowWidth, _windowCenter, _invertLut);
                if (TxtBaselineStatus != null)
                    TxtBaselineStatus.Text = "Bitte Voraufnahme (Baseline) laden, um den echten Vorher/Nachher-Vergleich zu berechnen.";
                if (TxtBaselineDiffMetrics != null)
                    TxtBaselineDiffMetrics.Text = "";
                return;
            }

            var diff = AdvancedDiagnosticService.RenderRealBaselineFollowUpDiff(
                _rawGrayPixels, _rawWidth, _rawHeight,
                _baselineGrayPixels, _baselineWidth, _baselineHeight,
                _calibration.TMinC, _calibration.TMaxC);

            _cachedBaselineDiffBitmap = diff.DiffBitmap;
            _baselineDiffSummary = diff.ClinicalSummary;
            ImgResult.Source = _cachedBaselineDiffBitmap;

            string baseName = System.IO.Path.GetFileName(_baselineImagePath ?? "Baseline");
            if (TxtBaselineStatus != null)
                TxtBaselineStatus.Text = $"Baseline aktiv: {baseName} ({_baselineWidth}×{_baselineHeight} px)";
            if (TxtBaselineDiffMetrics != null)
                TxtBaselineDiffMetrics.Text =
                    $"ΔT_mean: {diff.MeanDeltaK:+0.00;-0.00;0.00} K | Max Erwärmung: +{diff.MaxWarmingK:F1} K | Max Abkühlung: -{diff.MaxCoolingK:F1} K\n" +
                    $"Erwärmt (>+0,5K): {diff.WorsenedPct:F1}% | Gebessert (<-0,5K): {diff.ImprovedPct:F1}%\n{diff.ClinicalSummary}";
        }

        // =====================================================================
        // LIVE TAB REPORT & REAL PDF EXPORT
        // =====================================================================
        private void UpdateLiveReportTab()
        {
            if (TxtRepPatient == null) return;

            string pName = string.IsNullOrWhiteSpace(_activePatientProfile.DisplayName)
                ? _activePatientId
                : $"{_activePatientProfile.DisplayName} ({_activePatientProfile.Sex}, {_activePatientProfile.BirthYear?.ToString() ?? "o. A."})";
            TxtRepPatient.Text = $"{pName} [{_activePatientId}]";
            if (TxtRepExamId != null) TxtRepExamId.Text = System.IO.Path.GetFileName(_currentImagePath ?? "Keine Datei");
            if (TxtRepIndication != null) TxtRepIndication.Text = $"{_activePatientProfile.ClinicalIndication} · {_activePatientProfile.AffectedSide}";
            if (TxtRepDate != null) TxtRepDate.Text = DateTime.Now.ToString("dd.MM.yyyy HH:mm");
            if (TxtRepCalib != null) TxtRepCalib.Text = $"Kalibrierung: {_calibration.TMinC:F1}–{_calibration.TMaxC:F1} °C · ε={_calibration.Emissivity:F2} · Raum {_calibration.AmbientTempC:F1} °C · {_calibration.PixelPitchMm:F2} mm/px";

            bool isCritical = _latestResult?.HighestRisk == "CRITICAL" || _clinicalRois.Any(r => r.Stats.IsArmstrongPositive);
            bool isWarning = !isCritical && (_latestResult?.HighestRisk == "MODERATE" || _latestResult?.HighestRisk == "WARNING");

            if (BorderRepRiskBanner != null && TxtRepRiskTitle != null && TxtRepRiskBadge != null && TxtRepRiskSub != null)
            {
                if (_latestResult == null && _clinicalRois.Count == 0)
                {
                    BorderRepRiskBanner.Background = new SolidColorBrush(Color.FromRgb(241, 245, 249));
                    BorderRepRiskBanner.BorderBrush = SafeFindBrush("BorderBrightBrush", Brushes.LightGray);
                    TxtRepRiskTitle.Text = "ANALYSE AUSSTEHEND";
                    TxtRepRiskTitle.Foreground = SafeFindBrush("TextPrimaryBrush", Brushes.Black);
                    TxtRepRiskBadge.Text = "BEREIT";
                    TxtRepRiskSub.Text = "Führen Sie die Befundung aus oder legen Sie ROIs an.";
                }
                else if (isCritical)
                {
                    BorderRepRiskBanner.Background = SafeFindBrush("CriticalBgBrush", Brushes.MistyRose);
                    BorderRepRiskBanner.BorderBrush = SafeFindBrush("CriticalBrush", Brushes.Red);
                    TxtRepRiskTitle.Text = "KRITISCHES ULKUS- / ENTZÜNDUNGSRISIKO";
                    TxtRepRiskTitle.Foreground = SafeFindBrush("CriticalBrush", Brushes.Red);
                    TxtRepRiskBadge.Text = "ARMSTRONG ≥ 2,2 K";
                    TxtRepRiskSub.Text = "Signifikante Hyperthermie bzw. kontralaterale Asymmetrie erkannt. Sofortige Druckentlastung und klinische Kontrolle empfohlen.";
                }
                else if (isWarning)
                {
                    BorderRepRiskBanner.Background = SafeFindBrush("WarningBgBrush", Brushes.LightYellow);
                    BorderRepRiskBanner.BorderBrush = SafeFindBrush("WarningBrush", Brushes.Orange);
                    TxtRepRiskTitle.Text = "ERHÖHTE THERMISCHE AKTIVITÄT";
                    TxtRepRiskTitle.Foreground = SafeFindBrush("WarningBrush", Brushes.DarkOrange);
                    TxtRepRiskBadge.Text = "KONTROLLE 48–72 H";
                    TxtRepRiskSub.Text = "Grenzwertige Erwärmung ohne voll ausgeprägten akuten Fokus. Engmaschige Verlaufskontrolle empfohlen.";
                }
                else
                {
                    BorderRepRiskBanner.Background = SafeFindBrush("SuccessBgBrush", Brushes.Honeydew);
                    BorderRepRiskBanner.BorderBrush = SafeFindBrush("SuccessBrush", Brushes.Green);
                    TxtRepRiskTitle.Text = "PHYSIOLOGISCH / UNTERARMSTRONG-SCHWELLE";
                    TxtRepRiskTitle.Foreground = SafeFindBrush("SuccessBrush", Brushes.Green);
                    TxtRepRiskBadge.Text = "ARMSTRONG GRAD 0";
                    TxtRepRiskSub.Text = "Keine signifikante Seitenasymmetrie oder akute Weichteilentzündung im aktuellen Befund.";
                }
            }

            if (TxtRepMetrics != null)
            {
                if (_rawGrayPixels != null && _rawWidth > 0 && _rawHeight > 0)
                {
                    var ext = ThermalAnalysisHelper.FindExtrema(_rawGrayPixels, _rawWidth, _rawHeight, _calibration.TMinC, _calibration.TMaxC);
                    double medC = _latestResult?.Stats != null
                        ? _calibration.RawToCelsius(_latestResult.Stats.OrigMedian)
                        : (_cachedHistogram?.MedianTemp ?? 30.0);
                    double madK = _latestResult?.Stats != null ? _calibration.RawDeltaToKelvin(_latestResult.Stats.Mad) : 0.0;
                    int hc = _latestResult?.TotalHotspots ?? 0;
                    TxtRepMetrics.Text =
                        $"• T_min: {ext.Min.Temp:F1} °C  |  T_max: {ext.Max.Temp:F1} °C  |  Gewebemedian: {medC:F1} °C (MAD ±{madK:F2} K)\n" +
                        $"• Detektierte Herde: {hc}  |  Laufzeit Go/AVX2: {(_latestResult?.Timing?.TotalMs ?? 0):F1} ms\n" +
                        (_goniometerMeasurement != null ? $"• Hallux-Valgus-Winkel (HVA): {_goniometerMeasurement.AngleDegrees:F1}° ({_goniometerMeasurement.SeverityGrade})" : "• Orthopädischer Winkel: nicht gemessen");
                }
                else
                {
                    TxtRepMetrics.Text = "Noch keine radiometrischen Messwerte.";
                }
            }

            if (TxtRepRoiSummary != null)
            {
                var repRois = _clinicalRois.Where(r => r.IncludedInReport).ToList();
                if (repRois.Count == 0)
                {
                    TxtRepRoiSummary.Text = "Keine manuell gezeichneten ROIs oder Geometrie-Messungen im Bericht vorgemerkt.";
                }
                else
                {
                    var sb = new StringBuilder();
                    foreach (var r in repRois.Take(10))
                    {
                        sb.AppendLine($"• [{r.Id}] {r.Name} ({r.DisplayType}): Mean {r.DisplayTMean}, Max {r.DisplayTMax}, {r.DisplayGeometry}" +
                            (r.Stats.PairedDeltaMeanK.HasValue ? $", ΔT={r.DisplayDelta} ({r.DisplayStatus})" : ""));
                    }
                    if (repRois.Count > 10) sb.AppendLine($"  ... sowie {repRois.Count - 10} weitere ROIs.");
                    TxtRepRoiSummary.Text = sb.ToString().TrimEnd();
                }
            }
        }

        private void BtnInsertRoisToReport_Click(object sender, RoutedEventArgs e)
        {
            if (TxtRepImpression == null) return;
            var repRois = _clinicalRois.Where(r => r.IncludedInReport).ToList();
            if (repRois.Count == 0)
            {
                ShowToast("Keine ROIs zum Übernehmen in den Arztbericht vorhanden.", "info");
                return;
            }

            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(TxtRepImpression.Text))
            {
                sb.AppendLine(TxtRepImpression.Text.TrimEnd());
            }
            sb.AppendLine("Quantitative ROI-Befundung:");
            foreach (var r in repRois)
            {
                string d = r.Stats.PairedDeltaMeanK.HasValue ? $" | ΔT={r.DisplayDelta} [{r.DisplayStatus}]" : "";
                sb.AppendLine($"- {r.Name} ({r.DisplayType}): Mean {r.DisplayTMean}, Max {r.DisplayTMax}, {r.DisplayGeometry}{d}");
            }
            TxtRepImpression.Text = sb.ToString().TrimEnd();
            SelectInspectorTab(TabReport);
            SaveCurrentStudyAnnotations();
            ShowToast($"{repRois.Count} ROI-Messungen in den Arztbericht übernommen.", "success");
        }

        private string CaptureCleanUnzoomedPngBase64(Grid? canvas, bool hideCurtain)
        {
            if (canvas == null || _rawWidth <= 0 || _rawHeight <= 0) return string.Empty;

            Transform? savedTransform = canvas.LayoutTransform;
            Visibility savedCurtainVis = CanvasCurtain?.Visibility ?? Visibility.Collapsed;
            Visibility savedCurtainRawVis = ImgCurtainRaw?.Visibility ?? Visibility.Collapsed;
            try
            {
                canvas.LayoutTransform = Transform.Identity;
                if (hideCurtain)
                {
                    if (CanvasCurtain != null) CanvasCurtain.Visibility = Visibility.Collapsed;
                    if (ImgCurtainRaw != null) ImgCurtainRaw.Visibility = Visibility.Collapsed;
                }
                canvas.Measure(new Size(_rawWidth, _rawHeight));
                canvas.Arrange(new Rect(0, 0, _rawWidth, _rawHeight));
                canvas.UpdateLayout();

                var rtb = new RenderTargetBitmap(_rawWidth, _rawHeight, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(canvas);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                using var ms = new MemoryStream();
                enc.Save(ms);
                return Convert.ToBase64String(ms.ToArray());
            }
            catch
            {
                return string.Empty;
            }
            finally
            {
                canvas.LayoutTransform = savedTransform;
                if (hideCurtain)
                {
                    if (CanvasCurtain != null) CanvasCurtain.Visibility = savedCurtainVis;
                    if (ImgCurtainRaw != null) ImgCurtainRaw.Visibility = savedCurtainRawVis;
                }
                canvas.InvalidateMeasure();
                canvas.UpdateLayout();
            }
        }

        private ClinicalReportModel BuildCurrentClinicalReportModel()
        {
            if (_cachedAngiosomes.Count == 0 && _rawGrayPixels != null && _rawWidth > 0 && _rawHeight > 0)
            {
                _cachedAngiosomes = ClinicalAngiosomeService.ComputeAngiosomes(_rawGrayPixels, _rawWidth, _rawHeight, _calibration.TMinC, _calibration.TMaxC);
            }

            string diagBase64 = CaptureCleanUnzoomedPngBase64(CanvasResult, hideCurtain: true);
            string origBase64 = CaptureCleanUnzoomedPngBase64(CanvasOriginal, hideCurtain: false);

            double repMin = _calibration.TMinC;
            double repMax = _calibration.TMaxC;
            if (_rawGrayPixels != null && _rawWidth > 0 && _rawHeight > 0)
            {
                var extrema = ThermalAnalysisHelper.FindExtrema(_rawGrayPixels, _rawWidth, _rawHeight, _calibration.TMinC, _calibration.TMaxC);
                repMin = extrema.Min.Temp;
                repMax = extrema.Max.Temp;
            }

            bool hasCriticalRoi = _clinicalRois.Any(r => r.Stats.IsArmstrongPositive);
            bool isCritical = _latestResult?.HighestRisk == "CRITICAL" || hasCriticalRoi;
            string armstrongStage = isCritical
                ? "Grad 1 (Kritisches Ulkusrisiko, ΔT >= 2,2 K)"
                : ((_latestResult?.HighestRisk == "MODERATE" || _latestResult?.HighestRisk == "WARNING")
                    ? "Grad 0 (Prä-ulzerative Hyperthermie)"
                    : "Grad 0 (Physiologisch)");

            double meanC = _latestResult?.Stats != null
                ? _calibration.RawToCelsius(_latestResult.Stats.OrigMedian)
                : (_cachedHistogram?.MedianTemp ?? 30.5);
            double madK = _latestResult?.Stats != null
                ? Math.Round(_calibration.RawDeltaToKelvin(_latestResult.Stats.Mad), 2)
                : (_cachedHistogram?.MadTemp ?? 0.0);

            var model = new ClinicalReportModel
            {
                PatientId = _activePatientId,
                ExamDate = DateTime.Now,
                Modality = $"{_calibration.CameraModel} (LWIR 8-14 um)",
                ImageFileName = System.IO.Path.GetFileName(_currentImagePath ?? "Thermogramm.png"),
                Base64ImagePng = diagBase64,
                OriginalBase64ImagePng = origBase64,
                MinTemp = repMin,
                MaxTemp = repMax,
                MeanTemp = meanC,
                MadDeviation = madK,
                SimdLatencyMs = _latestResult?.Timing?.TotalMs ?? 0.0,
                ArmstrongStage = armstrongStage,
                OverallRiskLevel = isCritical ? "CRITICAL" : (_latestResult?.HighestRisk ?? "PHYSIOLOGISCH"),
                OverallRecommendation = isCritical
                    ? "Pathologische Hyperthermie bzw. Seitenasymmetrie (ΔT >= 2,2 K nach Armstrong). Sofortige Druckentlastung und fachärztliche Wundinspektion indiziert."
                    : "Keine akute pathologische Asymmetrie nachweisbar. Präventive Fußpflege und Verlaufsbeobachtung gemäß IWGDF.",
                PhysicianImpression = TxtRepImpression?.Text,
                PatientProfile = _activePatientProfile,
                Calibration = _calibration.Clone(),
                CustomRois = _clinicalRois.Where(r => r.IncludedInReport).ToList(),
                Probes = _probePoints.ToList(),
                ProfileStats = _activeProfileStats,
                Goniometer = _goniometerMeasurement,
                Angiosomes = _cachedAngiosomes,
                Reconstruction3D = _latestResult?.Reconstruction3D,
                BioheatPerfusion = _cachedBioheatStats,
                IschemiaStats = _cachedIschemiaCharcot,
                Prediction = _latestPredictiveRisk,
                BilateralMaxDeltaK = _cachedMirrorStats?.MaxAsymmetryK,
                DualProbe = _probePoints.Count >= 2 ? ThermalAnalysisHelper.CompareProbes(_probePoints[0], _probePoints[1], _calibration.PixelPitchMm) : null
            };

            if (_rawGrayPixels != null && _rawWidth > 0 && _rawHeight > 0)
            {
                if (_pressureStats == null)
                {
                    var (pBmp, pStats) = AdvancedDiagnosticService.GeneratePressureProxyMap(_rawGrayPixels, _rawWidth, _rawHeight, _calibration.TMinC, _calibration.TMaxC);
                    _cachedPressureBitmap = pBmp;
                    _pressureStats = pStats;
                }

                double maxContra = _cachedMirrorStats?.MaxAsymmetryK ?? 0.0;
                if (_probePoints.Count >= 2) maxContra = Math.Max(maxContra, Math.Abs(_probePoints[0].Temperature - _probePoints[1].Temperature));
                if (_latestResult?.Hotspots != null && _latestResult.Hotspots.Count > 0)
                    maxContra = Math.Max(maxContra, _latestResult.Hotspots.Max(h => ComputeHotspotDeltaT(h?.Region, _latestResult.Stats?.OrigMedian ?? 0)));
                foreach (var r in _clinicalRois)
                {
                    if (r.Stats.PairedDeltaMeanK.HasValue) maxContra = Math.Max(maxContra, Math.Abs(r.Stats.PairedDeltaMeanK.Value));
                }

                double pPerf = _cachedBioheatStats?.MeanPerfusion ?? 3.5;
                double hva = _goniometerMeasurement?.AngleDegrees ?? 0.0;
                model.IwgdfPrognosis = AdvancedDiagnosticService.EvaluateIwgdfRisk(maxContra, _pressureStats?.PeakPressureKpa ?? 120.0, pPerf, hva, (_latestResult?.Hotspots?.Count ?? 0) > 0);
            }

            if (_latestResult?.Hotspots != null)
            {
                foreach (var h in _latestResult.Hotspots)
                {
                    string dt = !string.IsNullOrWhiteSpace(h.Assessment?.DiagnosisType)
                        ? h.Assessment!.DiagnosisType
                        : (h.Region?.DiagnosisType ?? "INFLAMMATION");

                    model.Hotspots.Add(new HotspotReportItem
                    {
                        Id = h.Region?.Id ?? 0,
                        AreaPx = h.Region?.AreaPixels ?? 0,
                        AreaPercent = h.Region?.AreaPercent ?? 0.0,
                        MaxTemp = h.Region?.MaxVal != null ? _calibration.RawToCelsius(h.Region.MaxVal) : 0,
                        Circularity = h.Region?.Circularity ?? 0.0,
                        RiskLevel = h.Assessment?.RiskLevel ?? "BENIGN",
                        DiagnosisType = dt,
                        DisplayDiagnosisType = h.DisplayDiagnosisType,
                        EdgeGradient = h.Region?.EdgeGradient ?? 0.0,
                        HaloDelta = _calibration.RawDeltaToKelvin(h.Region?.HaloDelta ?? 0.0),
                        Recommendation = h.Assessment?.Recommendation ?? "Keine Intervention"
                    });
                }
            }

            return model;
        }

        private async void ExportClinicalPdfDirect_Click(object sender, RoutedEventArgs e)
        {
            if (_originalBitmap == null && _latestResult == null)
            {
                ShowToast("Bitte zuerst ein Thermogramm öffnen.", "info");
                return;
            }

            var dlg = new SaveFileDialog
            {
                Filter = "PDF Arztbrief (*.pdf)|*.pdf",
                FileName = $"Ignite_Arztbrief_{_activePatientId}_{DateTime.Now:yyyyMMdd_HHmm}.pdf",
                Title = "Klinischen Befundbericht als PDF speichern"
            };
            if (dlg.ShowDialog() != true) return;

            AnalysisProgressBar.Visibility = Visibility.Visible;
            StatusText.Text = "Erzeuge PDF-Arztbrief (DIN A4)...";

            try
            {
                var model = BuildCurrentClinicalReportModel();
                string html = ClinicalReportService.GenerateHtmlReport(model);
                var (ok, message) = await ClinicalReportService.ExportPdfFromHtmlAsync(html, dlg.FileName);

                if (ok)
                {
                    _dbService?.LogAuditAction("EXPORT_REPORT_PDF", $"PDF-Arztbrief gespeichert: {dlg.FileName}");
                    ShowToast($"PDF-Arztbrief erstellt: {System.IO.Path.GetFileName(dlg.FileName)}", "success");
                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = dlg.FileName, UseShellExecute = true });
                    }
                    catch { }
                }
                else
                {
                    string fallbackHtml = System.IO.Path.ChangeExtension(dlg.FileName, ".html");
                    File.WriteAllText(fallbackHtml, html, Encoding.UTF8);
                    _dbService?.LogAuditAction("EXPORT_REPORT_HTML_FALLBACK", $"HTML-Befundbericht gespeichert: {fallbackHtml}");
                    ShowToast($"Kein lokales PDF-Druckmodul gefunden — HTML gespeichert ({System.IO.Path.GetFileName(fallbackHtml)}).", "warning");
                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = fallbackHtml, UseShellExecute = true });
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                ShowClinicalErrorDialog("Fehler beim PDF-Export", "Der strukturierte PDF-Befundbericht konnte nicht erstellt werden.", ex);
            }
            finally
            {
                AnalysisProgressBar.Visibility = Visibility.Collapsed;
            }
        }

        // =====================================================================
        // PATIENT INTAKE, RADIOMETRIC CALIBRATION & SQLITE STUDY PERSISTENCE
        // =====================================================================
        private void BtnOpenPatientIntake_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var allProfiles = _dbService?.GetAllPatientProfiles() ?? new List<PatientCaseRecord>();
                _activePatientProfile.PatientHash = _activePatientId;
                var dlg = new PatientIntakeDialog(allProfiles, _activePatientProfile) { Owner = this };

                if (dlg.ShowDialog() == true)
                {
                    string hash = _dbService != null
                        ? _dbService.EnsurePatient(dlg.RawPatientIdentifier)
                        : _activePatientId;
                    _activePatientId = hash;
                    _activePatientProfile = dlg.ResultProfile;
                    _activePatientProfile.PatientHash = hash;

                    _calibration.AcclimatizationMinutes = _activePatientProfile.AcclimatizationMinutes;
                    _dbService?.SavePatientProfile(_activePatientProfile);
                    _dbService?.LogAuditAction("UPDATE_PATIENT_PROFILE", $"Patientendaten aktualisiert ({hash})");

                    UpdateClinicalOsd();
                    UpdateLiveReportTab();
                    SaveCurrentStudyAnnotations();
                    ShowToast($"Patientenakte aktiv: {_activePatientProfile.DisplayName} ({hash})", "success");
                }
            }
            catch (Exception ex)
            {
                ShowClinicalErrorDialog("Fehler in der Patientenaufnahme", "Das Patientenprofil konnte nicht gespeichert werden.", ex);
            }
        }

        private void BtnOpenCalibration_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var dlg = new CalibrationDialog(_calibration) { Owner = this };
                if (dlg.ShowDialog() == true)
                {
                    PushUndoSnapshot("Radiometrische Kalibrierung");
                    _calibration = dlg.ResultCalibration.Clone();
                    _activePatientProfile.AcclimatizationMinutes = _calibration.AcclimatizationMinutes;

                    // Sync W/L displayed °C span & recalculate all ROIs / histogram / biomechanics
                    UpdateHistogramData();
                    UpdateAnatomicalZonesData();
                    UpdateBiomechanicsUI();
                    UpdateIschemiaCharcotEntropyUI();
                    RecomputeAllRoisAndRefreshUi();
                    ApplyWindowLevelToViewports();
                    UpdateDynamicScaleBar();
                    UpdateClinicalOsd();
                    UpdateIsothermOverlayImage();
                    UpdateLiveReportTab();
                    SaveCurrentStudyAnnotations();

                    _dbService?.LogAuditAction("UPDATE_CALIBRATION",
                        $"T=[{_calibration.TMinC:F1}..{_calibration.TMaxC:F1}]°C, eps={_calibration.Emissivity:F2}, pitch={_calibration.PixelPitchMm:F3} mm/px");

                    if (dlg.StartTwoPointScaleCalibration)
                    {
                        _activeTool = ActiveCanvasTool.ScaleCalibration2Pt;
                        UpdateToolInstructions();
                        ShowToast("Ziehen Sie nun eine bekannte Referenzstrecke im Thermogramm.", "info");
                    }
                    else
                    {
                        ShowToast($"Kalibrierung aktualisiert ({_calibration.TMinC:F1}–{_calibration.TMaxC:F1} °C, ε={_calibration.Emissivity:F2}).", "success");
                    }
                }
            }
            catch (Exception ex)
            {
                ShowClinicalErrorDialog("Fehler bei der Kalibrierung", "Die Kalibrierungsparameter konnten nicht angewendet werden.", ex);
            }
        }

        private void SaveCurrentStudyAnnotations()
        {
            if (_dbService == null || string.IsNullOrWhiteSpace(_currentImagePath)) return;
            try
            {
                string key = System.IO.Path.GetFullPath(_currentImagePath);
                var bundle = new StudyAnnotationBundle
                {
                    ImageKey = key,
                    Patient = _activePatientProfile,
                    Calibration = _calibration,
                    Rois = _clinicalRois,
                    BaselineImagePath = _baselineImagePath,
                    ReportImpression = TxtRepImpression?.Text ?? string.Empty,
                    SavedAt = DateTime.Now
                };
                string json = JsonSerializer.Serialize(bundle);
                _dbService.SaveStudyAnnotations(key, _activePatientId, json);
            }
            catch { }
        }

        private bool TryRestoreStudyAnnotations(string imagePath)
        {
            if (_dbService == null || string.IsNullOrWhiteSpace(imagePath)) return false;
            try
            {
                string key = System.IO.Path.GetFullPath(imagePath);
                string? json = _dbService.LoadStudyAnnotations(key);
                if (string.IsNullOrWhiteSpace(json)) return false;

                var bundle = JsonSerializer.Deserialize<StudyAnnotationBundle>(json);
                if (bundle == null) return false;

                if (bundle.Calibration != null) _calibration = bundle.Calibration;
                if (bundle.Patient != null && !string.IsNullOrWhiteSpace(bundle.Patient.PatientHash))
                {
                    _activePatientProfile = bundle.Patient;
                    _activePatientId = bundle.Patient.PatientHash;
                }

                _clinicalRois.Clear();
                if (bundle.Rois != null)
                {
                    _clinicalRois.AddRange(bundle.Rois);
                    _roiSequenceCounter = Math.Max(_roiSequenceCounter, _clinicalRois.Count + 1);
                }
                _selectedRoi = _clinicalRois.FirstOrDefault();

                if (TxtRepImpression != null) TxtRepImpression.Text = bundle.ReportImpression ?? string.Empty;

                if (!string.IsNullOrWhiteSpace(bundle.BaselineImagePath) && File.Exists(bundle.BaselineImagePath))
                {
                    var loadedBase = PaletteService.LoadCalibratedImage(bundle.BaselineImagePath, _activePalette);
                    _baselineImagePath = bundle.BaselineImagePath;
                    _baselineGrayPixels = loadedBase.rawGray;
                    _baselineWidth = loadedBase.width;
                    _baselineHeight = loadedBase.height;
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        // =====================================================================
        // CASE NAVIGATION (PREV / NEXT) & AUDIT / INTEGRITY HANDLERS
        // =====================================================================
        private void BtnPrevCase_Click(object sender, RoutedEventArgs e)
        {
            if (_filmstripFiles.Count == 0) return;
            int next = _activeFilmstripIndex > 0 ? _activeFilmstripIndex - 1 : _filmstripFiles.Count - 1;
            LoadFilmstripCase(next);
        }

        private void BtnNextCase_Click(object sender, RoutedEventArgs e)
        {
            if (_filmstripFiles.Count == 0) return;
            int next = (_activeFilmstripIndex + 1) % _filmstripFiles.Count;
            LoadFilmstripCase(next);
        }

        private void BtnBrandLogo_MouseDown(object sender, MouseButtonEventArgs e) => BtnZoomFit_Click(sender, e);

        private void BtnVerifyAuditChain_Click(object sender, RoutedEventArgs e)
        {
            if (_dbService == null || TxtAuditIntegrity == null || BorderAuditIntegrity == null) return;
            var (isValid, checkedCount, statusText) = _dbService.VerifyAuditChainIntegrity();
            TxtAuditIntegrity.Text = statusText;
            if (isValid)
            {
                BorderAuditIntegrity.Background = SafeFindBrush("SuccessBgBrush", Brushes.Honeydew);
                BorderAuditIntegrity.BorderBrush = SafeFindBrush("SuccessBrush", Brushes.Green);
                TxtAuditIntegrity.Foreground = new SolidColorBrush(Color.FromRgb(22, 101, 52));
                ShowToast($"Audit-Integrität bestätigt ({checkedCount} signierte Einträge).", "success");
            }
            else
            {
                BorderAuditIntegrity.Background = SafeFindBrush("CriticalBgBrush", Brushes.MistyRose);
                BorderAuditIntegrity.BorderBrush = SafeFindBrush("CriticalBrush", Brushes.Red);
                TxtAuditIntegrity.Foreground = SafeFindBrush("CriticalBrush", Brushes.Red);
                ShowToast("WARNUNG: SHA-256 Audit-Hash-Kette inkonsistent!", "error");
            }
        }

        private void GridAudit_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (GridAudit?.SelectedItem is EvaluationRecord rec && !string.IsNullOrWhiteSpace(rec.ImagePath) && File.Exists(rec.ImagePath))
            {
                LoadImage(rec.ImagePath);
                ShowToast($"Gespeicherte Studie geladen ({rec.PatientHash}).", "info");
            }
        }

        // =====================================================================
        // TOAST BANNER, ERROR DIALOG, ALERTS POPUP & CTRL+K COMMAND PALETTE
        // =====================================================================
        private void ShowToast(string message, string severity = "info")
        {
            if (StatusText != null) StatusText.Text = message;
            if (BorderToast == null || TxtToastMessage == null || ToastAccentDot == null) return;

            TxtToastMessage.Text = message;
            ToastAccentDot.Background = severity switch
            {
                "success" => SafeFindBrush("SuccessBrush", Brushes.LimeGreen),
                "warning" => SafeFindBrush("WarningBrush", Brushes.Orange),
                "error" => SafeFindBrush("CriticalBrush", Brushes.Red),
                _ => new SolidColorBrush(Color.FromRgb(56, 189, 248))
            };
            BorderToast.Visibility = Visibility.Visible;

            _toastTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.6) };
            _toastTimer.Stop();
            _toastTimer.Tick -= ToastTimer_Tick;
            _toastTimer.Tick += ToastTimer_Tick;
            _toastTimer.Start();
        }

        private void ToastTimer_Tick(object? sender, EventArgs e)
        {
            _toastTimer?.Stop();
            if (BorderToast != null) BorderToast.Visibility = Visibility.Collapsed;
        }

        private void ShowClinicalErrorDialog(string title, string summary, Exception ex)
        {
            ShowToast($"{title}: {ex.Message}", "error");
            var dlg = new Window
            {
                Title = title,
                Width = 460,
                Height = 250,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Background = SafeFindBrush("AppBgBrush", Brushes.WhiteSmoke)
            };

            var root = new Grid { Margin = new Thickness(16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            root.Children.Add(new TextBlock { Text = summary, FontWeight = FontWeights.SemiBold, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });

            var exp = new Expander { Header = "Technische Details anzeigen", Margin = new Thickness(0, 0, 0, 10) };
            exp.Content = new TextBox { Text = ex.Message, IsReadOnly = true, Height = 75, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top };
            Grid.SetRow(exp, 1);
            root.Children.Add(exp);

            var okBtn = new Button { Content = "Verstanden", HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(14, 5, 14, 5), IsDefault = true };
            if (TryFindResource("VoicemodPrimaryButtonStyle") is Style pStyle) okBtn.Style = pStyle;
            okBtn.Click += (_, _) => dlg.Close();
            Grid.SetRow(okBtn, 2);
            root.Children.Add(okBtn);

            dlg.Content = root;
            dlg.ShowDialog();
        }

        private void RefreshClinicalAlerts()
        {
            _clinicalAlerts.Clear();

            int roiAlarms = _clinicalRois.Count(r => r.Stats.IsArmstrongPositive);
            if (roiAlarms > 0)
            {
                _clinicalAlerts.Add(new ClinicalAlertItem
                {
                    Severity = "ALARM",
                    Title = $"{roiAlarms} ROI(s) überschreiten Armstrong ΔT >= 2,2 K",
                    TargetTab = TabRoiMeasurements
                });
            }

            if (_latestResult?.HighestRisk == "CRITICAL")
            {
                _clinicalAlerts.Add(new ClinicalAlertItem
                {
                    Severity = "KRITISCH",
                    Title = $"{_latestResult.TotalHotspots} kritische Entzündungsherde detektiert",
                    TargetTab = TabHotspots
                });
            }

            if (_cachedIschemiaCharcot != null)
            {
                if (_cachedIschemiaCharcot.IsIschemiaCritical)
                    _clinicalAlerts.Add(new ClinicalAlertItem { Severity = "pAVK", Title = $"Akrale Hypothermie / Ischämie ({_cachedIschemiaCharcot.IschemiaStage})", TargetTab = TabIschemiaCharcot });
                if (_cachedIschemiaCharcot.IsCharcotActive)
                    _clinicalAlerts.Add(new ClinicalAlertItem { Severity = "CHARCOT", Title = $"Mittelfuß-Hyperthermie (+{_cachedIschemiaCharcot.CharcotHyperthermiaDeltaK:F1} K)", TargetTab = TabIschemiaCharcot });
            }

            if (_pressureStats != null && _pressureStats.PeakPressureKpa >= 450.0)
            {
                _clinicalAlerts.Add(new ClinicalAlertItem
                {
                    Severity = "DRUCK",
                    Title = $"Kritischer Plantardruck-Proxy ({_pressureStats.PeakPressureKpa:F0} kPa)",
                    TargetTab = TabBiomechanics
                });
            }

            if (ListClinicalAlerts != null)
            {
                ListClinicalAlerts.ItemsSource = null;
                ListClinicalAlerts.ItemsSource = _clinicalAlerts;
            }
            if (TxtAlertsSummaryCount != null) TxtAlertsSummaryCount.Text = $"{_clinicalAlerts.Count} aktiv";
            if (BadgeAlertCount != null && TxtAlertCount != null)
            {
                BadgeAlertCount.Visibility = _clinicalAlerts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                TxtAlertCount.Text = $"{_clinicalAlerts.Count}";
            }
        }

        private void BtnClinicalAlerts_Click(object sender, RoutedEventArgs e)
        {
            RefreshClinicalAlerts();
            if (PopupAlerts != null)
            {
                PopupAlerts.IsOpen = !PopupAlerts.IsOpen;
            }
        }

        private void ListClinicalAlerts_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ListClinicalAlerts?.SelectedItem is ClinicalAlertItem alert && alert.TargetTab != null)
            {
                if (PopupAlerts != null) PopupAlerts.IsOpen = false;
                SelectInspectorTab(alert.TargetTab);
            }
        }

        private void BuildCommandPaletteActions()
        {
            if (_allCommands.Count > 0) return;

            void Add(string cat, string title, string shortcut, Action act) =>
                _allCommands.Add(new CommandPaletteAction { Category = cat, Title = title, Shortcut = shortcut, Execute = act });

            Add("Analyse", "Vollständige radiometrische Befundung starten", "F5", () => BtnRunAnalysis_Click(this, new RoutedEventArgs()));
            Add("Patient", "Patientenaufnahme & Fallakte öffnen", "Strg+N", () => BtnOpenPatientIntake_Click(this, new RoutedEventArgs()));
            Add("Datei", "Thermogramm öffnen...", "Strg+O", () => MenuOpenImage_Click(this, new RoutedEventArgs()));
            Add("Datei", "Voraufnahme (Baseline) für Vorher/Nachher laden...", "", () => BtnLoadBaselineImage_Click(this, new RoutedEventArgs()));
            Add("Kalibrierung", "Radiometrie (°C, ε) & 2-Punkt-Maßstab kalibrieren...", "", () => BtnOpenCalibration_Click(this, new RoutedEventArgs()));
            Add("Kalibrierung", "2-Punkt Maßstab direkt im Bild messen", "", () => { _activeTool = ActiveCanvasTool.ScaleCalibration2Pt; UpdateToolInstructions(); });
            Add("ROI", "Rechteck-ROI zeichnen", "R", () => { if (RbToolRoiRect != null) RbToolRoiRect.IsChecked = true; });
            Add("ROI", "Ellipsen-/Kreis-ROI zeichnen", "E", () => { if (RbToolRoiEllipse != null) RbToolRoiEllipse.IsChecked = true; });
            Add("ROI", "Polygon-ROI zeichnen", "P", () => { if (RbToolRoiPolygon != null) RbToolRoiPolygon.IsChecked = true; });
            Add("ROI", "Freihand-/Wundflächen-ROI zeichnen", "", () => { if (RbToolRoiFreehand != null) RbToolRoiFreehand.IsChecked = true; });
            Add("ROI", "Spot-Messsonde setzen", "", () => { if (RbToolProbe != null) RbToolProbe.IsChecked = true; });
            Add("ROI", "Ausgewählte ROI kontralateral spiegeln (L ↔ R)", "", () => BtnMirrorSelectedRoi_Click(this, new RoutedEventArgs()));
            Add("Messung", "Distanz-Lineal (mm / cm)", "M", () => { if (RbToolRuler != null) RbToolRuler.IsChecked = true; });
            Add("Messung", "3-Punkt Winkelmessung", "", () => { if (RbToolAngle != null) RbToolAngle.IsChecked = true; });
            Add("Messung", "4-Punkt Cobb-Winkel", "", () => { if (RbToolCobb != null) RbToolCobb.IsChecked = true; });
            Add("Messung", "Hallux-Valgus Goniometer (HVA)", "", () => { if (RbToolGoniometer != null) RbToolGoniometer.IsChecked = true; });
            Add("Messung", "Thermisches Schnittprofil T(s)", "", () => { if (RbToolProfile != null) RbToolProfile.IsChecked = true; });
            Add("Ansicht", "2D Dual-View", "F1", () => { if (RbViewDual != null) RbViewDual.IsChecked = true; });
            Add("Ansicht", "Vorhang-Split (Curtain Wipe)", "F2", () => { if (RbViewCurtain != null) RbViewCurtain.IsChecked = true; });
            Add("Ansicht", "3D-Topographie-Relief", "F3", () => { if (RbView3DRelief != null) RbView3DRelief.IsChecked = true; });
            Add("Ansicht", "Gefäßbaum (DSA)", "F4", () => { if (RbViewDSA != null) RbViewDSA.IsChecked = true; });
            Add("Ansicht", "Vorher/Nachher Verlaufs-Differenz", "", () => { if (RbViewBaselineDiff != null) RbViewBaselineDiff.IsChecked = true; });
            Add("Ansicht", "Bilaterale Spiegelkarte |T_L − T_R|", "F8", () => { if (RbViewMirrorDiff != null) RbViewMirrorDiff.IsChecked = true; });
            Add("Ansicht", "pAVK Akrale Ischämie-Map", "F9", () => { if (RbViewIschemia != null) RbViewIschemia.IsChecked = true; });
            Add("Ansicht", "OSD Bild-Telemetrie umschalten", "O", ToggleOsdVisibility);
            Add("Ansicht", "Farbskala (LUT) invertieren", "I", () => { if (ChkInvertLut != null) { ChkInvertLut.IsChecked = !(ChkInvertLut.IsChecked == true); ChkInvertLut_Click(this, new RoutedEventArgs()); } });
            Add("Ansicht", "Isothermen-Overlay umschalten", "", () => { if (ChkIsothermOverlay != null) { ChkIsothermOverlay.IsChecked = !(ChkIsothermOverlay.IsChecked == true); ChkIsothermOverlay_Click(this, new RoutedEventArgs()); } });
            Add("Export", "Ärztlicher Befundbericht direkt als PDF speichern...", "", () => ExportClinicalPdfDirect_Click(this, new RoutedEventArgs()));
            Add("Export", "ROIs & Messungen als CSV exportieren...", "", () => BtnExportRoisCsv_Click(this, new RoutedEventArgs()));
            Add("Export", "Annotierter PACS-Snapshot (PNG)", "Strg+Umschalt+S", () => ExportAnnotatedPacsSnapshot_Click(this, new RoutedEventArgs()));
            Add("System", "DSGVO Audit-Integrität prüfen", "", () => { SelectInspectorTab(TabAudit); BtnVerifyAuditChain_Click(this, new RoutedEventArgs()); });
            Add("System", "42 Pipeline-Stufen anzeigen", "Strg+P", () => BtnViewStages_Click(this, new RoutedEventArgs()));
            Add("System", "Kohorten-Batch-Analyse starten", "F11", () => MenuCohortScan_Click(this, new RoutedEventArgs()));
        }

        private void BtnCommandPalette_Click(object sender, RoutedEventArgs e) => OpenCommandPalette();

        private void OpenCommandPalette()
        {
            BuildCommandPaletteActions();
            if (GridCommandPalette == null || TxtCommandSearch == null) return;
            GridCommandPalette.Visibility = Visibility.Visible;
            TxtCommandSearch.Text = string.Empty;
            FilterCommandPalette(string.Empty);
            TxtCommandSearch.Focus();
        }

        private void CloseCommandPalette()
        {
            if (GridCommandPalette != null) GridCommandPalette.Visibility = Visibility.Collapsed;
        }

        private void FilterCommandPalette(string query)
        {
            if (ListCommands == null) return;
            string q = (query ?? string.Empty).Trim().ToLowerInvariant();
            var filtered = _allCommands
                .Where(c => string.IsNullOrEmpty(q) || c.Title.ToLowerInvariant().Contains(q) || c.Category.ToLowerInvariant().Contains(q))
                .ToList();

            ListCommands.Items.Clear();
            foreach (var cmd in filtered)
            {
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var cat = new TextBlock { Text = cmd.Category.ToUpperInvariant(), FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = SafeFindBrush("CyanBrush", Brushes.SteelBlue), VerticalAlignment = VerticalAlignment.Center };
                var title = new TextBlock { Text = cmd.Title, FontSize = 12, Foreground = SafeFindBrush("TextPrimaryBrush", Brushes.Black), VerticalAlignment = VerticalAlignment.Center };
                var kbd = new TextBlock { Text = cmd.Shortcut, FontSize = 10, FontFamily = new FontFamily("Cascadia Mono, Consolas"), Foreground = SafeFindBrush("TextMutedBrush", Brushes.Gray), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };

                Grid.SetColumn(cat, 0);
                Grid.SetColumn(title, 1);
                Grid.SetColumn(kbd, 2);
                row.Children.Add(cat);
                row.Children.Add(title);
                row.Children.Add(kbd);

                ListCommands.Items.Add(new ListBoxItem { Content = row, Tag = cmd });
            }

            if (ListCommands.Items.Count > 0) ListCommands.SelectedIndex = 0;
        }

        private void ExecuteSelectedCommandFromPalette()
        {
            if (ListCommands?.SelectedItem is ListBoxItem item && item.Tag is CommandPaletteAction cmd)
            {
                CloseCommandPalette();
                cmd.Execute();
            }
        }

        private void TxtCommandSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            FilterCommandPalette(TxtCommandSearch?.Text ?? string.Empty);
        }

        private void TxtCommandSearch_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                CloseCommandPalette();
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                ExecuteSelectedCommandFromPalette();
            }
            else if (e.Key == Key.Down && ListCommands != null && ListCommands.Items.Count > 0)
            {
                e.Handled = true;
                ListCommands.SelectedIndex = Math.Min(ListCommands.Items.Count - 1, ListCommands.SelectedIndex + 1);
                ListCommands.ScrollIntoView(ListCommands.SelectedItem);
            }
            else if (e.Key == Key.Up && ListCommands != null && ListCommands.Items.Count > 0)
            {
                e.Handled = true;
                ListCommands.SelectedIndex = Math.Max(0, ListCommands.SelectedIndex - 1);
                ListCommands.ScrollIntoView(ListCommands.SelectedItem);
            }
        }

        private void ListCommands_MouseDoubleClick(object sender, MouseButtonEventArgs e) => ExecuteSelectedCommandFromPalette();
        private void GridCommandPalette_BackdropMouseDown(object sender, MouseButtonEventArgs e) => CloseCommandPalette();
        private void CommandPaletteCard_MouseDown(object sender, MouseButtonEventArgs e) => e.Handled = true;
    }
}
