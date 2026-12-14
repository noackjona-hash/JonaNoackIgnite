using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Ignite.Desktop.Models;

namespace Ignite.Desktop.Views
{
    /// <summary>
    /// Clinical patient intake &amp; local GDPR (DSGVO) pseudonymization dialog.
    /// </summary>
    public partial class PatientIntakeDialog : Window
    {
        private readonly List<PatientCaseRecord> _allPatients;
        private string _selectedExistingHash = string.Empty;
        private DateTime _preservedExamTimestamp = default;
        private bool _isSuppressingSelection;

        /// <summary>
        /// Trimmed local identifier passed to <c>DatabaseService.EnsurePatient(...)</c>.
        /// </summary>
        public string RawPatientIdentifier { get; private set; } = string.Empty;

        /// <summary>
        /// Structured clinical patient case profile returned when confirmed.
        /// </summary>
        public PatientCaseRecord ResultProfile { get; private set; } = new PatientCaseRecord();

        public PatientIntakeDialog(List<PatientCaseRecord> existingPatients, PatientCaseRecord activePatient)
        {
            InitializeComponent();

            _allPatients = existingPatients != null
                ? existingPatients.Where(p => p != null).ToList()
                : new List<PatientCaseRecord>();

            RefreshPatientList(string.Empty);

            var initial = activePatient ?? new PatientCaseRecord();
            LoadRecordIntoForm(initial);

            if (!string.IsNullOrWhiteSpace(initial.PatientHash))
            {
                var match = _allPatients.FirstOrDefault(p =>
                    string.Equals(p.PatientHash, initial.PatientHash, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                {
                    _isSuppressingSelection = true;
                    ListPatients.SelectedItem = match;
                    _isSuppressingSelection = false;
                }
            }

            UpdateHints();
        }

        private void RefreshPatientList(string query)
        {
            string trimmed = (query ?? string.Empty).Trim();
            IEnumerable<PatientCaseRecord> filtered = _allPatients;

            if (!string.IsNullOrEmpty(trimmed))
            {
                filtered = _allPatients.Where(p =>
                    (!string.IsNullOrEmpty(p.PatientHash) && p.PatientHash.Contains(trimmed, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(p.DisplayName) && p.DisplayName.Contains(trimmed, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(p.ClinicalIndication) && p.ClinicalIndication.Contains(trimmed, StringComparison.OrdinalIgnoreCase)));
            }

            var list = filtered.ToList();
            ListPatients.ItemsSource = list;
            TxtPatientCount.Text = list.Count.ToString(CultureInfo.InvariantCulture);
        }

        private void LoadRecordIntoForm(PatientCaseRecord record)
        {
            _selectedExistingHash = record.PatientHash ?? string.Empty;
            _preservedExamTimestamp = record.ExamTimestamp;

            TxtIdentifier.Text = _selectedExistingHash;
            TxtDisplayName.Text = record.DisplayName ?? string.Empty;
            TxtBirthYear.Text = record.BirthYear.HasValue
                ? record.BirthYear.Value.ToString(CultureInfo.InvariantCulture)
                : string.Empty;

            SelectComboBoxValue(ComboSex, record.Sex, "--");
            SelectComboBoxValue(ComboAffectedSide, record.AffectedSide, "Bilateral");
            SelectComboBoxValue(ComboIndication, record.ClinicalIndication, "Diabetisches Fußsyndrom (Screening)");

            ChkDiabetes.IsChecked = record.HasDiabetes;
            ChkNeuropathy.IsChecked = record.HasNeuropathy;
            ChkPavk.IsChecked = record.HasPavk;

            int acclimatization = record.AcclimatizationMinutes > 0 ? record.AcclimatizationMinutes : 15;
            TxtAcclimatization.Text = acclimatization.ToString(CultureInfo.InvariantCulture);

            TxtPhysician.Text = record.PhysicianName ?? string.Empty;
            TxtClinic.Text = record.ClinicName ?? string.Empty;
            TxtNotes.Text = record.ClinicalNotes ?? string.Empty;

            TxtActiveHashBadge.Text = string.IsNullOrWhiteSpace(_selectedExistingHash)
                ? "Neuer Fall"
                : _selectedExistingHash;

            HideValidationError();
            UpdateHints();
        }

        private static void SelectComboBoxValue(ComboBox combo, string? value, string fallback)
        {
            string target = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

            foreach (var item in combo.Items)
            {
                if (item is ComboBoxItem cbi &&
                    string.Equals(cbi.Content?.ToString(), target, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedItem = cbi;
                    return;
                }
            }

            if (combo.IsEditable)
            {
                combo.SelectedIndex = -1;
                combo.Text = target;
                return;
            }

            foreach (var item in combo.Items)
            {
                if (item is ComboBoxItem cbi &&
                    string.Equals(cbi.Content?.ToString(), fallback, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedItem = cbi;
                    return;
                }
            }

            if (combo.Items.Count > 0)
            {
                combo.SelectedIndex = 0;
            }
        }

        private static string ReadComboBoxValue(ComboBox combo, string fallback)
        {
            if (combo.IsEditable)
            {
                string text = combo.Text?.Trim() ?? string.Empty;
                if (!string.IsNullOrEmpty(text))
                {
                    return text;
                }
            }

            if (combo.SelectedItem is ComboBoxItem cbi)
            {
                string? content = cbi.Content?.ToString();
                if (!string.IsNullOrWhiteSpace(content))
                {
                    return content.Trim();
                }
            }

            return fallback;
        }

        private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            TxtSearchHint.Visibility = string.IsNullOrEmpty(TxtSearch.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
            RefreshPatientList(TxtSearch.Text);
        }

        private void TxtIdentifier_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateHints();
        }

        private void TxtDisplayName_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateHints();
        }

        private void UpdateHints()
        {
            TxtSearchHint.Visibility = string.IsNullOrEmpty(TxtSearch.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
            TxtIdentifierHint.Visibility = string.IsNullOrEmpty(TxtIdentifier.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
            TxtDisplayNameHint.Visibility = string.IsNullOrEmpty(TxtDisplayName.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void ListPatients_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isSuppressingSelection)
            {
                return;
            }

            if (ListPatients.SelectedItem is PatientCaseRecord selected)
            {
                LoadRecordIntoForm(selected);
            }
        }

        private void BtnNewPatient_Click(object sender, RoutedEventArgs e)
        {
            _isSuppressingSelection = true;
            ListPatients.SelectedItem = null;
            _isSuppressingSelection = false;

            _selectedExistingHash = string.Empty;
            _preservedExamTimestamp = default;

            TxtIdentifier.Text = string.Empty;
            TxtDisplayName.Text = "Neuer Fall...";
            TxtBirthYear.Text = string.Empty;
            SelectComboBoxValue(ComboSex, "--", "--");
            SelectComboBoxValue(ComboAffectedSide, "Bilateral", "Bilateral");
            SelectComboBoxValue(ComboIndication, "Diabetisches Fußsyndrom (Screening)", "Diabetisches Fußsyndrom (Screening)");

            ChkDiabetes.IsChecked = false;
            ChkNeuropathy.IsChecked = false;
            ChkPavk.IsChecked = false;
            TxtAcclimatization.Text = "15";
            TxtNotes.Text = string.Empty;
            TxtActiveHashBadge.Text = "Neuer Fall";

            HideValidationError();
            UpdateHints();
            TxtIdentifier.Focus();
        }

        private void BtnGenerateTempId_Click(object sender, RoutedEventArgs e)
        {
            string suffix = Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant();
            TxtIdentifier.Text = $"FALL-{DateTime.Now:yyyyMMdd}-{suffix}";
            TxtIdentifier.CaretIndex = TxtIdentifier.Text.Length;
            HideValidationError();
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            HideValidationError();

            // Validate optional BirthYear
            int? birthYear = null;
            string birthYearText = TxtBirthYear.Text.Trim();
            if (!string.IsNullOrEmpty(birthYearText))
            {
                int currentYear = DateTime.Now.Year;
                if (!int.TryParse(birthYearText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedYear) ||
                    parsedYear < 1900 || parsedYear > currentYear)
                {
                    ShowValidationError($"Bitte ein gültiges Geburtsjahr zwischen 1900 und {currentYear} eingeben (oder Feld leer lassen).");
                    TxtBirthYear.Focus();
                    TxtBirthYear.SelectAll();
                    return;
                }
                birthYear = parsedYear;
            }

            // Validate AcclimatizationMinutes
            string acclimText = TxtAcclimatization.Text.Trim();
            int acclimatizationMinutes = 15;
            if (!string.IsNullOrEmpty(acclimText))
            {
                if (!int.TryParse(acclimText, NumberStyles.Integer, CultureInfo.InvariantCulture, out acclimatizationMinutes) ||
                    acclimatizationMinutes < 0 || acclimatizationMinutes > 180)
                {
                    ShowValidationError("Bitte eine gültige Akklimatisierungszeit zwischen 0 und 180 Minuten eingeben.");
                    TxtAcclimatization.Focus();
                    TxtAcclimatization.SelectAll();
                    return;
                }
            }

            // Ensure non-empty raw identifier for local SHA-256 pseudonymization
            string rawId = TxtIdentifier.Text.Trim();
            if (string.IsNullOrEmpty(rawId))
            {
                string suffix = Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant();
                rawId = $"FALL-{DateTime.Now:yyyyMMdd}-{suffix}";
            }

            string displayName = TxtDisplayName.Text.Trim();
            if (string.IsNullOrEmpty(displayName) || string.Equals(displayName, "Neuer Fall...", StringComparison.Ordinal))
            {
                displayName = rawId.StartsWith("ANON-", StringComparison.OrdinalIgnoreCase)
                    ? rawId
                    : $"Fall {rawId}";
            }

            string resolvedHash;
            if (!string.IsNullOrWhiteSpace(_selectedExistingHash) &&
                string.Equals(rawId, _selectedExistingHash, StringComparison.OrdinalIgnoreCase))
            {
                resolvedHash = _selectedExistingHash;
            }
            else if (rawId.StartsWith("ANON-", StringComparison.OrdinalIgnoreCase))
            {
                resolvedHash = rawId.ToUpperInvariant();
            }
            else
            {
                resolvedHash = string.Empty;
            }

            RawPatientIdentifier = rawId;
            ResultProfile = new PatientCaseRecord
            {
                PatientHash = resolvedHash,
                DisplayName = displayName,
                BirthYear = birthYear,
                Sex = ReadComboBoxValue(ComboSex, "--"),
                AffectedSide = ReadComboBoxValue(ComboAffectedSide, "Bilateral"),
                ClinicalIndication = ReadComboBoxValue(ComboIndication, "Diabetisches Fußsyndrom (Screening)"),
                HasDiabetes = ChkDiabetes.IsChecked == true,
                HasNeuropathy = ChkNeuropathy.IsChecked == true,
                HasPavk = ChkPavk.IsChecked == true,
                AcclimatizationMinutes = acclimatizationMinutes,
                PhysicianName = TxtPhysician.Text.Trim(),
                ClinicName = TxtClinic.Text.Trim(),
                ClinicalNotes = TxtNotes.Text.Trim(),
                ExamTimestamp = _preservedExamTimestamp == default ? DateTime.Now : _preservedExamTimestamp
            };

            DialogResult = true;
        }

        private void ShowValidationError(string message)
        {
            TxtValidationError.Text = message;
            BorderValidationError.Visibility = Visibility.Visible;
        }

        private void HideValidationError()
        {
            TxtValidationError.Text = string.Empty;
            BorderValidationError.Visibility = Visibility.Collapsed;
        }
    }
}
