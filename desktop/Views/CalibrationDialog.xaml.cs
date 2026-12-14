using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Ignite.Desktop.Models;

namespace Ignite.Desktop.Views
{
    /// <summary>
    /// Radiometric temperature scale, emissivity, and spatial calibration dialog.
    /// </summary>
    public partial class CalibrationDialog : Window
    {
        private static readonly CultureInfo DeCulture = CultureInfo.GetCultureInfo("de-DE");
        private readonly RadiometricCalibration _sourceCalibration;

        /// <summary>
        /// Validated calibration settings produced when the dialog is accepted.
        /// </summary>
        public RadiometricCalibration ResultCalibration { get; private set; }

        /// <summary>
        /// True if the user requested launching the interactive 2-point image scale calibration tool.
        /// </summary>
        public bool StartTwoPointScaleCalibration { get; private set; }

        public CalibrationDialog(RadiometricCalibration currentCalibration)
        {
            InitializeComponent();

            _sourceCalibration = currentCalibration != null
                ? currentCalibration.Clone()
                : new RadiometricCalibration();

            ResultCalibration = _sourceCalibration.Clone();
            LoadCalibrationIntoForm(_sourceCalibration);
        }

        private void LoadCalibrationIntoForm(RadiometricCalibration cal)
        {
            TxtTMin.Text = cal.TMinC.ToString("0.0", DeCulture);
            TxtTMax.Text = cal.TMaxC.ToString("0.0", DeCulture);
            TxtEmissivity.Text = cal.Emissivity.ToString("0.00", DeCulture);
            TxtAmbientTemp.Text = cal.AmbientTempC.ToString("0.0", DeCulture);
            TxtReflectedTemp.Text = cal.ReflectedTempC.ToString("0.0", DeCulture);
            TxtPixelPitch.Text = cal.PixelPitchMm.ToString("0.###", DeCulture);
            TxtAcclimatization.Text = cal.AcclimatizationMinutes.ToString(CultureInfo.InvariantCulture);

            string camera = string.IsNullOrWhiteSpace(cal.CameraModel)
                ? "FLIR E8-XT (320×240 LWIR)"
                : cal.CameraModel.Trim();
            SelectOrSetCamera(camera);

            UpdateSpatialBadge(cal.IsSpatiallyCalibrated);
            UpdatePresetHighlight(cal.TMinC, cal.TMaxC, cal.Emissivity);
            HideValidationError();
        }

        private void SelectOrSetCamera(string cameraModel)
        {
            foreach (var item in ComboCameraModel.Items)
            {
                if (item is ComboBoxItem cbi &&
                    string.Equals(cbi.Content?.ToString(), cameraModel, StringComparison.OrdinalIgnoreCase))
                {
                    ComboCameraModel.SelectedItem = cbi;
                    return;
                }
            }

            ComboCameraModel.SelectedIndex = -1;
            ComboCameraModel.Text = cameraModel;
        }

        private void UpdateSpatialBadge(bool isCalibrated)
        {
            if (isCalibrated)
            {
                TxtSpatialStatus.Text = "2-Punkt kalibriert";
                if (TryFindResource("SuccessBgBrush") is Brush bg) BadgeSpatialStatus.Background = bg;
                if (TryFindResource("SuccessBrush") is Brush fg)
                {
                    BadgeSpatialStatus.BorderBrush = fg;
                    TxtSpatialStatus.Foreground = fg;
                }
            }
            else
            {
                TxtSpatialStatus.Text = "Standard-Maßstab";
                BadgeSpatialStatus.Background = new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xF9));
                if (TryFindResource("BorderBrightBrush") is Brush bd) BadgeSpatialStatus.BorderBrush = bd;
                if (TryFindResource("TextSecondaryBrush") is Brush fg) TxtSpatialStatus.Foreground = fg;
            }
        }

        private void ApplyPreset(double tMin, double tMax, double emissivity)
        {
            TxtTMin.Text = tMin.ToString("0.0", DeCulture);
            TxtTMax.Text = tMax.ToString("0.0", DeCulture);
            TxtEmissivity.Text = emissivity.ToString("0.00", DeCulture);
            UpdatePresetHighlight(tMin, tMax, emissivity);
            HideValidationError();
        }

        private void UpdatePresetHighlight(double tMin, double tMax, double emissivity)
        {
            SetChipActive(BtnPresetStandard, IsMatch(tMin, 20.0) && IsMatch(tMax, 42.0) && IsMatch(emissivity, 0.98));
            SetChipActive(BtnPresetNarrow, IsMatch(tMin, 24.0) && IsMatch(tMax, 38.0) && IsMatch(emissivity, 0.98));
            SetChipActive(BtnPresetInflammation, IsMatch(tMin, 26.0) && IsMatch(tMax, 40.0) && IsMatch(emissivity, 0.98));
            SetChipActive(BtnPresetIschemia, IsMatch(tMin, 18.0) && IsMatch(tMax, 34.0) && IsMatch(emissivity, 0.98));
        }

        private static bool IsMatch(double a, double b) => Math.Abs(a - b) < 0.005;

        private void SetChipActive(Button btn, bool active)
        {
            if (active)
            {
                btn.Background = new SolidColorBrush(Color.FromRgb(0xE0, 0xF2, 0xFE));
                if (TryFindResource("CyanBrush") is Brush cyan)
                {
                    btn.BorderBrush = cyan;
                    btn.Foreground = cyan;
                }
            }
            else
            {
                btn.ClearValue(BackgroundProperty);
                btn.ClearValue(BorderBrushProperty);
                btn.ClearValue(ForegroundProperty);
            }
        }

        private void BtnPresetStandard_Click(object sender, RoutedEventArgs e) => ApplyPreset(20.0, 42.0, 0.98);
        private void BtnPresetNarrow_Click(object sender, RoutedEventArgs e) => ApplyPreset(24.0, 38.0, 0.98);
        private void BtnPresetInflammation_Click(object sender, RoutedEventArgs e) => ApplyPreset(26.0, 40.0, 0.98);
        private void BtnPresetIschemia_Click(object sender, RoutedEventArgs e) => ApplyPreset(18.0, 34.0, 0.98);

        private void BtnApply_Click(object sender, RoutedEventArgs e)
        {
            if (!TryBuildValidatedCalibration(out RadiometricCalibration? calibrated))
            {
                return;
            }

            StartTwoPointScaleCalibration = false;
            ResultCalibration = calibrated!;
            DialogResult = true;
        }

        private void BtnStartTwoPointCalibration_Click(object sender, RoutedEventArgs e)
        {
            if (!TryBuildValidatedCalibration(out RadiometricCalibration? calibrated))
            {
                return;
            }

            StartTwoPointScaleCalibration = true;
            ResultCalibration = calibrated!;
            DialogResult = true;
        }

        private bool TryBuildValidatedCalibration(out RadiometricCalibration? calibration)
        {
            calibration = null;
            HideValidationError();

            if (!TryParseFlexibleDouble(TxtTMin.Text, out double tMin) || tMin < -20.0 || tMin > 60.0)
            {
                ShowValidationError("T_min muss zwischen -20,0 °C und 60,0 °C liegen.", TxtTMin);
                return false;
            }

            if (!TryParseFlexibleDouble(TxtTMax.Text, out double tMax) || tMax <= tMin || tMax > 150.0)
            {
                ShowValidationError("T_max muss größer als T_min sein (maximal 150,0 °C).", TxtTMax);
                return false;
            }

            if (!TryParseFlexibleDouble(TxtEmissivity.Text, out double emissivity) || emissivity < 0.50 || emissivity > 1.00)
            {
                ShowValidationError("Emissionsgrad ε muss zwischen 0,50 und 1,00 liegen (Menschliche Haut: 0,97–0,98).", TxtEmissivity);
                return false;
            }

            if (!TryParseFlexibleDouble(TxtAmbientTemp.Text, out double ambientTemp) || ambientTemp < -10.0 || ambientTemp > 50.0)
            {
                ShowValidationError("Raumtemperatur T_amb muss zwischen -10,0 °C und 50,0 °C liegen.", TxtAmbientTemp);
                return false;
            }

            if (!TryParseFlexibleDouble(TxtReflectedTemp.Text, out double reflectedTemp) || reflectedTemp < -10.0 || reflectedTemp > 60.0)
            {
                ShowValidationError("Reflektierte Temperatur T_refl muss zwischen -10,0 °C und 60,0 °C liegen.", TxtReflectedTemp);
                return false;
            }

            if (!TryParseFlexibleDouble(TxtPixelPitch.Text, out double pixelPitch) || pixelPitch < 0.05 || pixelPitch > 10.0)
            {
                ShowValidationError("Pixel-Maßstab muss zwischen 0,05 mm/px und 10,0 mm/px liegen.", TxtPixelPitch);
                return false;
            }

            if (!int.TryParse(TxtAcclimatization.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int acclimatization) ||
                acclimatization < 0 || acclimatization > 180)
            {
                ShowValidationError("Akklimatisierungszeit muss zwischen 0 und 180 Minuten liegen.", TxtAcclimatization);
                return false;
            }

            string cameraModel = ComboCameraModel.Text?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(cameraModel) && ComboCameraModel.SelectedItem is ComboBoxItem cbi)
            {
                cameraModel = cbi.Content?.ToString()?.Trim() ?? string.Empty;
            }
            if (string.IsNullOrEmpty(cameraModel))
            {
                cameraModel = "Generischer LWIR-Sensor (8–14 µm)";
            }

            var updated = _sourceCalibration.Clone();
            updated.TMinC = tMin;
            updated.TMaxC = tMax;
            updated.Emissivity = emissivity;
            updated.AmbientTempC = ambientTemp;
            updated.ReflectedTempC = reflectedTemp;
            updated.PixelPitchMm = pixelPitch;
            updated.AcclimatizationMinutes = acclimatization;
            updated.CameraModel = cameraModel;

            calibration = updated;
            return true;
        }

        private static bool TryParseFlexibleDouble(string? text, out double value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            string normalized = text.Trim().Replace(',', '.');
            return double.TryParse(
                normalized,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out value);
        }

        private void ShowValidationError(string message, TextBox focusTarget)
        {
            TxtValidationError.Text = message;
            BorderValidationError.Visibility = Visibility.Visible;
            focusTarget.Focus();
            focusTarget.SelectAll();
        }

        private void HideValidationError()
        {
            TxtValidationError.Text = string.Empty;
            BorderValidationError.Visibility = Visibility.Collapsed;
        }
    }
}
