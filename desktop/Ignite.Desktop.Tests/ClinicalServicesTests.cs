using System;
using System.IO;
using System.Windows;
using Ignite.Desktop.Services;
using Xunit;

namespace Ignite.Desktop.Tests
{
    public class ClinicalServicesTests
    {
        [Fact]
        public void ThermalAnalysisHelper_RoundTripsTemperatureAndSamplesProfile()
        {
            Assert.Equal(20.0, ThermalAnalysisHelper.RawToTemperature(0), 2);
            Assert.Equal(42.0, ThermalAnalysisHelper.RawToTemperature(255), 2);
            Assert.Equal(255, ThermalAnalysisHelper.TemperatureToRaw(42.0));
            Assert.Equal(0, ThermalAnalysisHelper.TemperatureToRaw(20.0));
            Assert.Equal(0, ThermalAnalysisHelper.TemperatureToRaw(30.0, tMin: 35.0, tMax: 30.0));

            const int w = 20, h = 10;
            byte[] gray = new byte[w * h];
            for (int x = 0; x < w; x++)
            {
                gray[5 * w + x] = (byte)(x * 12);
            }

            var stats = ThermalAnalysisHelper.SampleProfileLine(gray, w, h, new Point(0, 5), new Point(19, 5));
            Assert.Equal(20, stats.SampleCount);
            Assert.True(stats.MaxTemp > stats.MinTemp);
            Assert.True(stats.MaxGradient > 0.0);
        }

        [Fact]
        public void OrthopedicGoniometerService_ClassifiesAllHalluxValgusGrades()
        {
            var deg = OrthopedicGoniometerService.CalculateGoniometer(new Point(0, 0), new Point(0, 0), new Point(10, 0));
            Assert.Equal(0, deg.AngleDegrees);
            Assert.False(deg.IsPathologic);

            var normal = OrthopedicGoniometerService.CalculateGoniometer(new Point(0, 100), new Point(0, 0), new Point(0, -100));
            Assert.Equal(0.0, normal.AngleDegrees);
            Assert.False(normal.IsPathologic);
            Assert.Contains("Grad 0", normal.SeverityGrade);

            // ~18 deg deviation (Grad I: 15..20 deg)
            double rad18 = 18.0 * Math.PI / 180.0;
            var mild = OrthopedicGoniometerService.CalculateGoniometer(
                new Point(0, 100),
                new Point(0, 0),
                new Point(100 * Math.Sin(rad18), -100 * Math.Cos(rad18)));
            Assert.InRange(mild.AngleDegrees, 17.5, 18.5);
            Assert.True(mild.IsPathologic);
            Assert.Contains("Grad I", mild.SeverityGrade);

            // ~30 deg deviation (Grad II: 20..39 deg)
            double rad30 = 30.0 * Math.PI / 180.0;
            var moderate = OrthopedicGoniometerService.CalculateGoniometer(
                new Point(0, 100),
                new Point(0, 0),
                new Point(100 * Math.Sin(rad30), -100 * Math.Cos(rad30)));
            Assert.True(moderate.IsPathologic);
            Assert.Contains("Grad II", moderate.SeverityGrade);

            // ~45 deg deviation (Grad III: > 39 deg)
            var severe = OrthopedicGoniometerService.CalculateGoniometer(new Point(0, 100), new Point(0, 0), new Point(100, -100));
            Assert.Equal(45.0, severe.AngleDegrees);
            Assert.True(severe.IsPathologic);
            Assert.Contains("Grad III", severe.SeverityGrade);
        }

        [Fact]
        public void DatabaseService_MemoryAuditChainAndPseudonymizationWorkAndDispose()
        {
            using var db = new DatabaseService(":memory:");
            string anon1 = db.EnsurePatient("Max Mustermann");
            string anon2 = db.EnsurePatient("Max Mustermann");
            Assert.StartsWith("ANON-", anon1);
            Assert.Equal(anon1, anon2);

            db.LogEvaluation(anon1, "test-data/bild (1).jpeg", "MAD", 1, 4.2, "CRITICAL", 180.5);
            db.LogAuditAction("EXPORT_PDF", "IWGDF Arztbrief exportiert");

            var integrity = db.VerifyAuditChainIntegrity();
            Assert.True(integrity.IsValid, integrity.StatusText);
            Assert.Equal(2, integrity.CheckedCount);

            var recent = db.GetRecentEvaluations();
            Assert.Single(recent);
            Assert.Equal(anon1, recent[0].PatientHash);
        }

        [Fact]
        public void ClinicalAngiosomeAndPaletteServices_ProduceValidClinicalOutputs()
        {
            const int w = 40, h = 60;
            byte[] gray = new byte[w * h];
            for (int y = 5; y < 55; y++)
            {
                for (int x = 5; x < 35; x++)
                {
                    gray[y * w + x] = (byte)(y < 20 && x < 20 ? 225 : 140);
                }
            }

            var angiosomes = ClinicalAngiosomeService.ComputeAngiosomes(gray, w, h);
            Assert.Equal(6, angiosomes.Count);

            var overlay = PaletteService.CreateIsothermOverlayBitmap(gray, w, h, 36.0, 42.0);
            Assert.Equal(w, overlay.PixelWidth);
            Assert.Equal(h, overlay.PixelHeight);
            Assert.True(overlay.IsFrozen);
        }

        [Fact]
        public void EngineService_ValidatesCachePathAndResolvesExecutable()
        {
            var engine = new EngineService();
            Assert.Throws<ArgumentException>(() => engine.GetCacheFilePath("  "));
            string path = engine.GetCacheFilePath("unit_probe.json");
            Assert.EndsWith("unit_probe.json", path);
            Assert.False(string.IsNullOrWhiteSpace(engine.CoreExecutablePath));
            Assert.True(Directory.Exists(engine.CacheDirectory));
        }
    }
}
