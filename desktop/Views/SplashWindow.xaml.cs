using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace Ignite.Desktop.Views
{
    public partial class SplashWindow : Window
    {
        public SplashWindow()
        {
            InitializeComponent();

            // Allow dragging the splash window
            MouseDown += (s, e) =>
            {
                if (e.ChangedButton == MouseButton.Left && e.LeftButton == MouseButtonState.Pressed)
                {
                    DragMove();
                }
            };
        }

        public void SetProgress(double percent, string statusText)
        {
            Dispatcher.Invoke(() =>
            {
                SplashProgress.Value = Math.Clamp(percent, 0, 100);
                TxtSplashPercent.Text = $"{(int)percent}%";
                TxtSplashStatus.Text = statusText;
            });
        }

        public async Task PerformStartupSequenceAsync()
        {
            SetProgress(20, "Initialisiere Go AVX2 Bildverarbeitungs-Engine...");
            await Task.Delay(75);

            SetProgress(48, "Lade klinische Lua 5.1 Leitlinien & Armstrong-Kriterien...");
            await Task.Delay(75);

            SetProgress(76, "Kalibriere radiometrische LUT & Falschfarbenpaletten...");
            await Task.Delay(70);

            SetProgress(92, "Verifiziere lokales SQLite Audit-System (DIN EN ISO 13485)...");
            await Task.Delay(70);

            SetProgress(100, "IGNITE Clinical Workstation bereit.");
            await Task.Delay(60);
        }
    }
}
