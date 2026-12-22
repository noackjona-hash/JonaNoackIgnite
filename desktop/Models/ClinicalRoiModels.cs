using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using System.Windows;

namespace Ignite.Desktop.Models
{
    public enum RoiShapeType
    {
        Rectangle,
        Ellipse,
        Polygon,
        Freehand,
        SpotKernel,
        DistanceRuler,
        Angle3Point,
        CobbAngle4Point
    }

    public class RoiPoint
    {
        public double X { get; set; }
        public double Y { get; set; }

        public RoiPoint() { }

        public RoiPoint(double x, double y)
        {
            X = x;
            Y = y;
        }

        [JsonIgnore]
        public Point WpfPoint => new Point(X, Y);
    }

    public class RoiStatistics
    {
        public int PixelCount { get; set; }
        public double AreaMm2 { get; set; }
        public double AreaCm2 { get; set; }
        public double PerimeterMm { get; set; }
        public double LengthMm { get; set; }
        public double MinorAxisMm { get; set; }
        public double MajorAxisMm { get; set; }
        public double AngleDegrees { get; set; }
        public double TMinC { get; set; }
        public double TMaxC { get; set; }
        public double TMeanC { get; set; }
        public double TMedianC { get; set; }
        public double MadC { get; set; }
        public double StdDevC { get; set; }
        public double P10C { get; set; }
        public double P90C { get; set; }
        public int PeakX { get; set; }
        public int PeakY { get; set; }
        public int MinX { get; set; }
        public int MinY { get; set; }
        public double? PairedDeltaMeanK { get; set; }
        public double? PairedDeltaMaxK { get; set; }
        public bool IsArmstrongPositive { get; set; }

        [JsonIgnore] public string DisplayMin => PixelCount > 0 ? $"{TMinC:F1} °C" : "--";
        [JsonIgnore] public string DisplayMax => PixelCount > 0 ? $"{TMaxC:F1} °C" : "--";
        [JsonIgnore] public string DisplayMean => PixelCount > 0 ? $"{TMeanC:F2} °C" : "--";
        [JsonIgnore] public string DisplayMedianMad => PixelCount > 0 ? $"{TMedianC:F1} ± {MadC:F1} °C" : "--";
        [JsonIgnore] public string DisplayGeometry { get; set; } = "--";
        [JsonIgnore] public string DisplayDelta => PairedDeltaMeanK.HasValue ? $"{(PairedDeltaMeanK.Value >= 0 ? "+" : "")}{PairedDeltaMeanK.Value:F2} K" : "--";
        [JsonIgnore] public string DisplayStatus => IsArmstrongPositive ? "ALARM (>= 2,2 K)" : (PixelCount > 0 || LengthMm > 0 || AngleDegrees > 0 ? "Dokumentiert" : "--");
    }

    public class ClinicalRoi
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public RoiShapeType ShapeType { get; set; }
        public List<RoiPoint> Points { get; set; } = new();
        public double KernelRadiusPx { get; set; } = 4.0;
        public string ColorHex { get; set; } = "#1A73E8";
        public bool IsVisible { get; set; } = true;
        public bool IsContralateralMirror { get; set; } = false;
        public string? PairedRoiId { get; set; }
        public bool IncludedInReport { get; set; } = true;
        public string Notes { get; set; } = string.Empty;
        public RoiStatistics Stats { get; set; } = new();

        [JsonIgnore]
        public string DisplayType => ShapeType switch
        {
            RoiShapeType.Rectangle => "Rechteck-ROI",
            RoiShapeType.Ellipse => "Ellipsen-ROI",
            RoiShapeType.Polygon => "Polygon-ROI",
            RoiShapeType.Freehand => "Freihand-ROI",
            RoiShapeType.SpotKernel => "Punkt-Sonde",
            RoiShapeType.DistanceRuler => "Distanzlineal",
            RoiShapeType.Angle3Point => "3-Punkt-Winkel",
            RoiShapeType.CobbAngle4Point => "4-Punkt-Cobb-Winkel",
            _ => ShapeType.ToString()
        };

        [JsonIgnore] public string DisplayTMean => Stats.DisplayMean;
        [JsonIgnore] public string DisplayTMax => Stats.DisplayMax;
        [JsonIgnore] public string DisplayTMin => Stats.DisplayMin;
        [JsonIgnore] public string DisplayGeometry => Stats.DisplayGeometry;
        [JsonIgnore] public string DisplayDelta => Stats.DisplayDelta;
        [JsonIgnore] public string DisplayStatus => Stats.DisplayStatus;
    }

    public class RoiComparisonResult
    {
        public string RoiAId { get; set; } = string.Empty;
        public string RoiBId { get; set; } = string.Empty;
        public string RoiAName { get; set; } = string.Empty;
        public string RoiBName { get; set; } = string.Empty;
        public double DeltaMeanK { get; set; }
        public double DeltaMaxK { get; set; }
        public double DeltaMedianK { get; set; }
        public bool IsArmstrongPathologic { get; set; }
        public string ClinicalInterpretation { get; set; } = string.Empty;
    }

    public class PatientCaseRecord
    {
        public string PatientHash { get; set; } = string.Empty;
        public string DisplayName { get; set; } = "Anonymisiert (Lokal)";
        public int? BirthYear { get; set; }
        public string Sex { get; set; } = "--";
        public string AffectedSide { get; set; } = "Bilateral";
        public string ClinicalIndication { get; set; } = "Diabetisches Fußsyndrom (Screening)";
        public bool HasDiabetes { get; set; }
        public bool HasNeuropathy { get; set; }
        public bool HasPavk { get; set; }
        public int AcclimatizationMinutes { get; set; } = 15;
        public string PhysicianName { get; set; } = "Behandelnder Facharzt";
        public string ClinicName { get; set; } = "Klinische Thermografie-Workstation";
        public string ClinicalNotes { get; set; } = string.Empty;
        public DateTime ExamTimestamp { get; set; } = DateTime.Now;
    }

    public class StudyAnnotationBundle
    {
        public string ImageKey { get; set; } = string.Empty;
        public PatientCaseRecord Patient { get; set; } = new();
        public RadiometricCalibration Calibration { get; set; } = new();
        public List<ClinicalRoi> Rois { get; set; } = new();
        public string? BaselineImagePath { get; set; }
        public string ReportImpression { get; set; } = string.Empty;
        public DateTime SavedAt { get; set; } = DateTime.Now;
    }
}
