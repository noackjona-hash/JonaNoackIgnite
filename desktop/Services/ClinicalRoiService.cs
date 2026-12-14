using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using Ignite.Desktop.Models;

namespace Ignite.Desktop.Services
{
    /// <summary>
    /// Deterministischer Dienst für klinische ROI-Rasterisierung, Thermometrie-Statistik,
    /// kontralaterale Spiegelung nach Armstrong/IWGDF sowie geometrische Interaktion (Hit-Testing &amp; Handles).
    /// </summary>
    public static class ClinicalRoiService
    {
        public const double ArmstrongThresholdK = 2.2;

        private sealed class SampleAccumulator
        {
            public readonly List<double> Temps = new();
            public double Sum;
            public double MinT = double.MaxValue;
            public double MaxT = double.MinValue;
            public int PeakX;
            public int PeakY;
            public int MinX;
            public int MinY;

            // Koordinatenmomente für Kovarianz-Hauptachsenanalyse
            public double SumX;
            public double SumY;
            public double SumXX;
            public double SumYY;
            public double SumXY;

            public void Add(int px, int py, double tempC)
            {
                Temps.Add(tempC);
                Sum += tempC;
                if (tempC < MinT)
                {
                    MinT = tempC;
                    MinX = px;
                    MinY = py;
                }
                if (tempC > MaxT)
                {
                    MaxT = tempC;
                    PeakX = px;
                    PeakY = py;
                }

                SumX += px;
                SumY += py;
                SumXX += (double)px * px;
                SumYY += (double)py * py;
                SumXY += (double)px * py;
            }
        }

        public static RoiStatistics ComputeStatistics(
            ClinicalRoi roi,
            byte[] rawGray,
            int width,
            int height,
            RadiometricCalibration cal)
        {
            var stats = new RoiStatistics();
            if (roi == null || roi.Points == null || roi.Points.Count == 0)
                return stats;

            cal ??= new RadiometricCalibration();
            bool hasImage = rawGray != null && width > 0 && height > 0 && rawGray.Length >= width * height;
            var acc = new SampleAccumulator();

            switch (roi.ShapeType)
            {
                case RoiShapeType.Rectangle:
                    if (roi.Points.Count >= 2)
                    {
                        var (x0, y0, x1, y1) = GetPairBounds(roi.Points[0], roi.Points[1]);
                        double wPx = Math.Max(0.0, x1 - x0);
                        double hPx = Math.Max(0.0, y1 - y0);

                        stats.AreaMm2 = cal.SquarePixelsToMm2(wPx * hPx);
                        stats.AreaCm2 = stats.AreaMm2 / 100.0;
                        stats.PerimeterMm = 2.0 * cal.PixelsToMm(wPx + hPx);
                        stats.MajorAxisMm = cal.PixelsToMm(Math.Max(wPx, hPx));
                        stats.MinorAxisMm = cal.PixelsToMm(Math.Min(wPx, hPx));

                        if (hasImage)
                        {
                            SampleBox(acc, rawGray!, width, height, cal, x0, y0, x1, y1, ellipseOnly: false);
                        }
                        stats.DisplayGeometry = $"{stats.AreaMm2:F1} mm² ({stats.MajorAxisMm:F1}×{stats.MinorAxisMm:F1} mm)";
                    }
                    break;

                case RoiShapeType.Ellipse:
                    if (roi.Points.Count >= 2)
                    {
                        var (x0, y0, x1, y1) = GetPairBounds(roi.Points[0], roi.Points[1]);
                        double wPx = Math.Max(0.0, x1 - x0);
                        double hPx = Math.Max(0.0, y1 - y0);
                        double rx = wPx * 0.5;
                        double ry = hPx * 0.5;

                        stats.AreaMm2 = cal.SquarePixelsToMm2(Math.PI * rx * ry);
                        stats.AreaCm2 = stats.AreaMm2 / 100.0;
                        double aMm = cal.PixelsToMm(rx);
                        double bMm = cal.PixelsToMm(ry);
                        if (aMm + bMm > 0.0)
                        {
                            stats.PerimeterMm = Math.PI * (3.0 * (aMm + bMm) - Math.Sqrt(Math.Max(0.0, (3.0 * aMm + bMm) * (aMm + 3.0 * bMm))));
                        }
                        stats.MajorAxisMm = cal.PixelsToMm(Math.Max(wPx, hPx));
                        stats.MinorAxisMm = cal.PixelsToMm(Math.Min(wPx, hPx));

                        if (hasImage)
                        {
                            SampleBox(acc, rawGray!, width, height, cal, x0, y0, x1, y1, ellipseOnly: true);
                        }
                        stats.DisplayGeometry = $"{stats.AreaMm2:F1} mm² ({stats.MajorAxisMm:F1}×{stats.MinorAxisMm:F1} mm)";
                    }
                    break;

                case RoiShapeType.Polygon:
                case RoiShapeType.Freehand:
                    if (roi.Points.Count >= 3)
                    {
                        var (minX, minY, maxX, maxY) = ComputeBounds(roi.Points);
                        double shoelacePx2 = ComputeShoelaceAreaPx2(roi.Points);
                        double perimPx = ComputePolygonPerimeterPx(roi.Points);

                        stats.AreaMm2 = cal.SquarePixelsToMm2(shoelacePx2);
                        stats.AreaCm2 = stats.AreaMm2 / 100.0;
                        stats.PerimeterMm = cal.PixelsToMm(perimPx);

                        if (hasImage)
                        {
                            int ix0 = Math.Max(0, (int)Math.Ceiling(minX));
                            int ix1 = Math.Min(width - 1, (int)Math.Floor(maxX));
                            int iy0 = Math.Max(0, (int)Math.Ceiling(minY));
                            int iy1 = Math.Min(height - 1, (int)Math.Floor(maxY));

                            for (int py = iy0; py <= iy1; py++)
                            {
                                int rowOff = py * width;
                                for (int px = ix0; px <= ix1; px++)
                                {
                                    if (IsPointInPolygon(px, py, roi.Points))
                                    {
                                        double tempC = cal.RawToCelsius(rawGray![rowOff + px]);
                                        acc.Add(px, py, tempC);
                                    }
                                }
                            }

                            if (acc.Temps.Count == 0)
                            {
                                // Fallback bei sehr schmalem Polygon ohne ganzzahlige Pixelzentren
                                for (int i = 0; i < roi.Points.Count; i++)
                                {
                                    var a = roi.Points[i];
                                    var b = roi.Points[(i + 1) % roi.Points.Count];
                                    SampleLineSegment(acc, rawGray!, width, height, cal, a, b);
                                }
                            }
                        }

                        if (shoelacePx2 < 1e-6 && acc.Temps.Count > 0)
                        {
                            stats.AreaMm2 = cal.SquarePixelsToMm2(acc.Temps.Count);
                            stats.AreaCm2 = stats.AreaMm2 / 100.0;
                        }

                        ComputeCovarianceAxes(acc, roi.Points, cal, out double majorMm, out double minorMm);
                        stats.MajorAxisMm = majorMm;
                        stats.MinorAxisMm = minorMm;
                        stats.DisplayGeometry = $"{stats.AreaMm2:F1} mm² ({stats.AreaCm2:F2} cm²)";
                    }
                    break;

                case RoiShapeType.SpotKernel:
                    {
                        var center = roi.Points[0];
                        double r = roi.KernelRadiusPx;
                        double effR = Math.Max(0.5, r);
                        double areaPx2 = r >= 1.0 ? Math.PI * r * r : 1.0;

                        stats.AreaMm2 = cal.SquarePixelsToMm2(areaPx2);
                        stats.AreaCm2 = stats.AreaMm2 / 100.0;
                        stats.PerimeterMm = cal.PixelsToMm(2.0 * Math.PI * effR);
                        stats.MajorAxisMm = cal.PixelsToMm(2.0 * effR);
                        stats.MinorAxisMm = stats.MajorAxisMm;

                        if (hasImage)
                        {
                            SampleDisc(acc, rawGray!, width, height, cal, center.X, center.Y, r);
                        }
                        stats.DisplayGeometry = $"{stats.AreaMm2:F1} mm² (Ø {stats.MajorAxisMm:F1} mm)";
                    }
                    break;

                case RoiShapeType.DistanceRuler:
                    if (roi.Points.Count >= 2)
                    {
                        var p0 = roi.Points[0];
                        var p1 = roi.Points[1];
                        double distPx = Hypot(p1.X - p0.X, p1.Y - p0.Y);
                        stats.LengthMm = cal.PixelsToMm(distPx);
                        stats.MajorAxisMm = stats.LengthMm;
                        stats.PerimeterMm = stats.LengthMm;

                        if (hasImage)
                        {
                            SampleLineSegment(acc, rawGray!, width, height, cal, p0, p1);
                        }
                        stats.DisplayGeometry = $"{stats.LengthMm:F1} mm";
                    }
                    break;

                case RoiShapeType.Angle3Point:
                    if (roi.Points.Count >= 3)
                    {
                        var p1 = roi.Points[0];
                        var p2 = roi.Points[1]; // Scheitelpunkt
                        var p3 = roi.Points[2];

                        double ux = p1.X - p2.X;
                        double uy = p1.Y - p2.Y;
                        double vx = p3.X - p2.X;
                        double vy = p3.Y - p2.Y;
                        double lenU = Hypot(ux, uy);
                        double lenV = Hypot(vx, vy);

                        if (lenU > 1e-6 && lenV > 1e-6)
                        {
                            double cosTheta = Math.Clamp((ux * vx + uy * vy) / (lenU * lenV), -1.0, 1.0);
                            stats.AngleDegrees = Math.Acos(cosTheta) * (180.0 / Math.PI);
                        }

                        // HVA-Komplementwinkel zur klinischen Referenz (180° - Innenwinkel)
                        _ = Math.Abs(180.0 - stats.AngleDegrees);

                        if (hasImage)
                        {
                            double discR = Math.Clamp(roi.KernelRadiusPx, 2.0, 6.0);
                            SampleDisc(acc, rawGray!, width, height, cal, p2.X, p2.Y, discR);
                        }
                        stats.DisplayGeometry = $"{stats.AngleDegrees:F1}°";
                    }
                    break;

                case RoiShapeType.CobbAngle4Point:
                    if (roi.Points.Count >= 4)
                    {
                        var p1 = roi.Points[0];
                        var p2 = roi.Points[1];
                        var p3 = roi.Points[2];
                        var p4 = roi.Points[3];

                        double v1x = p2.X - p1.X;
                        double v1y = p2.Y - p1.Y;
                        double v2x = p4.X - p3.X;
                        double v2y = p4.Y - p3.Y;
                        double len1 = Hypot(v1x, v1y);
                        double len2 = Hypot(v2x, v2y);

                        if (len1 > 1e-6 && len2 > 1e-6)
                        {
                            double absDot = Math.Clamp(Math.Abs(v1x * v2x + v1y * v2y) / (len1 * len2), 0.0, 1.0);
                            stats.AngleDegrees = Math.Acos(absDot) * (180.0 / Math.PI);
                        }

                        if (hasImage)
                        {
                            SampleLineSegment(acc, rawGray!, width, height, cal, p1, p2);
                            SampleLineSegment(acc, rawGray!, width, height, cal, p3, p4);
                        }
                        stats.DisplayGeometry = $"{stats.AngleDegrees:F1}° (Cobb)";
                    }
                    break;
            }

            FinalizeTemperatureStats(acc, stats);
            return stats;
        }

        public static ClinicalRoi CreateContralateralMirror(
            ClinicalRoi source,
            int imageWidth,
            double? midlineX = null,
            string? newId = null,
            string? newColorHex = null)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));

            if (string.IsNullOrWhiteSpace(source.Id))
            {
                source.Id = $"ROI-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
            }

            string mirrorId = !string.IsNullOrWhiteSpace(newId)
                ? newId
                : $"ROI-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";

            double mid = midlineX ?? (imageWidth * 0.5);
            double maxW = Math.Max(0.0, imageWidth - 1.0);

            var mirroredPoints = new List<RoiPoint>(source.Points.Count);
            foreach (var pt in source.Points)
            {
                double mx = Math.Clamp(2.0 * mid - pt.X, 0.0, maxW);
                mirroredPoints.Add(new RoiPoint(mx, pt.Y));
            }

            string baseName = string.IsNullOrWhiteSpace(source.Name) ? "ROI" : source.Name.Trim();
            string mirrorName = baseName.EndsWith("(Kontralateral)", StringComparison.OrdinalIgnoreCase)
                ? baseName
                : $"{baseName} (Kontralateral)";

            string mirrorColor = !string.IsNullOrWhiteSpace(newColorHex)
                ? newColorHex
                : (string.Equals(source.ColorHex, "#7C3AED", StringComparison.OrdinalIgnoreCase) ? "#0284C7" : "#7C3AED");

            var mirror = new ClinicalRoi
            {
                Id = mirrorId,
                Name = mirrorName,
                ShapeType = source.ShapeType,
                Points = mirroredPoints,
                KernelRadiusPx = source.KernelRadiusPx,
                ColorHex = mirrorColor,
                IsVisible = source.IsVisible,
                IsContralateralMirror = true,
                PairedRoiId = source.Id,
                IncludedInReport = source.IncludedInReport,
                Notes = source.Notes,
                Stats = new RoiStatistics()
            };

            source.PairedRoiId = mirror.Id;
            return mirror;
        }

        public static RoiComparisonResult CompareRois(ClinicalRoi a, ClinicalRoi b)
        {
            var res = new RoiComparisonResult
            {
                RoiAId = a?.Id ?? string.Empty,
                RoiBId = b?.Id ?? string.Empty,
                RoiAName = a?.Name ?? string.Empty,
                RoiBName = b?.Name ?? string.Empty
            };

            if (a == null || b == null || a.Stats.PixelCount <= 0 || b.Stats.PixelCount <= 0)
            {
                res.ClinicalInterpretation = "Unzureichende Messdaten in mindestens einer ROI für den Seitenvergleich.";
                return res;
            }

            res.DeltaMeanK = a.Stats.TMeanC - b.Stats.TMeanC;
            res.DeltaMaxK = a.Stats.TMaxC - b.Stats.TMaxC;
            res.DeltaMedianK = a.Stats.TMedianC - b.Stats.TMedianC;

            double absMean = Math.Abs(res.DeltaMeanK);
            double absMax = Math.Abs(res.DeltaMaxK);
            res.IsArmstrongPathologic = absMean >= ArmstrongThresholdK || absMax >= ArmstrongThresholdK;

            if (absMean >= ArmstrongThresholdK)
            {
                string warmer = res.DeltaMeanK >= 0 ? a.Name : b.Name;
                res.ClinicalInterpretation =
                    $"ARMSTRONG-ALARM (≥ 2,2 K): Mittlere Differenz |ΔT_mean| = {absMean:F2} K (Peak-Δ = {absMax:F2} K) zugunsten '{warmer}'. " +
                    "Signifikanter Prädiktor für subklinische Entzündung / drohendes Ulkus (IWGDF).";
            }
            else if (absMax >= ArmstrongThresholdK)
            {
                string warmer = res.DeltaMaxK >= 0 ? a.Name : b.Name;
                res.ClinicalInterpretation =
                    $"ARMSTRONG-ALARM (Peak ≥ 2,2 K): Fokal-maximale Differenz |ΔT_max| = {absMax:F2} K (Mean-Δ = {absMean:F2} K) bei '{warmer}'. " +
                    "Gezielte Druckentlastung und klinische Inspektion empfohlen.";
            }
            else if (absMean >= 1.5 || absMax >= 1.5)
            {
                res.ClinicalInterpretation =
                    $"GRENZWERTIG (1,5–2,1 K): |ΔT_mean| = {absMean:F2} K, |ΔT_max| = {absMax:F2} K. " +
                    "Engmaschige thermografische Verlaufskontrolle innerhalb von 48–72 h empfohlen.";
            }
            else
            {
                res.ClinicalInterpretation =
                    $"PHYSIOLOGISCH SYMMETRISCH (< 1,5 K): |ΔT_mean| = {absMean:F2} K, |ΔT_max| = {absMax:F2} K. " +
                    "Kein Hinweis auf fokale pathologische Hyperthermie nach Armstrong/IWGDF.";
            }

            return res;
        }

        public static void UpdateAllRoiStatistics(
            IList<ClinicalRoi> rois,
            byte[] rawGray,
            int width,
            int height,
            RadiometricCalibration cal)
        {
            if (rois == null) return;

            var byId = new Dictionary<string, ClinicalRoi>(rois.Count, StringComparer.Ordinal);
            foreach (var roi in rois)
            {
                if (roi == null) continue;
                roi.Stats = ComputeStatistics(roi, rawGray, width, height, cal);
                if (!string.IsNullOrWhiteSpace(roi.Id))
                {
                    byId[roi.Id] = roi;
                }
            }

            foreach (var roi in rois)
            {
                if (roi == null || string.IsNullOrWhiteSpace(roi.PairedRoiId))
                    continue;

                if (!byId.TryGetValue(roi.PairedRoiId, out var paired) || ReferenceEquals(roi, paired))
                    continue;

                if (roi.Stats.PixelCount > 0 && paired.Stats.PixelCount > 0)
                {
                    double dMean = roi.Stats.TMeanC - paired.Stats.TMeanC;
                    double dMax = roi.Stats.TMaxC - paired.Stats.TMaxC;
                    roi.Stats.PairedDeltaMeanK = dMean;
                    roi.Stats.PairedDeltaMaxK = dMax;
                    roi.Stats.IsArmstrongPositive =
                        Math.Abs(dMean) >= ArmstrongThresholdK ||
                        Math.Abs(dMax) >= ArmstrongThresholdK;
                }
            }
        }

        public static List<Point> GetControlHandles(ClinicalRoi roi)
        {
            var handles = new List<Point>();
            if (roi == null || roi.Points == null || roi.Points.Count == 0)
                return handles;

            switch (roi.ShapeType)
            {
                case RoiShapeType.Rectangle:
                case RoiShapeType.Ellipse:
                    if (roi.Points.Count >= 2)
                    {
                        var (minX, minY, maxX, maxY) = GetPairBounds(roi.Points[0], roi.Points[1]);
                        handles.Add(new Point(minX, minY));
                        handles.Add(new Point(maxX, minY));
                        handles.Add(new Point(maxX, maxY));
                        handles.Add(new Point(minX, maxY));
                        handles.Add(new Point((minX + maxX) * 0.5, (minY + maxY) * 0.5));
                    }
                    else
                    {
                        handles.Add(roi.Points[0].WpfPoint);
                    }
                    break;

                case RoiShapeType.Freehand:
                    if (roi.Points.Count >= 2)
                    {
                        var (minX, minY, maxX, maxY) = ComputeBounds(roi.Points);
                        handles.Add(new Point(minX, minY));
                        handles.Add(new Point(maxX, minY));
                        handles.Add(new Point(maxX, maxY));
                        handles.Add(new Point(minX, maxY));
                    }
                    else
                    {
                        handles.Add(roi.Points[0].WpfPoint);
                    }
                    break;

                default:
                    foreach (var pt in roi.Points)
                    {
                        handles.Add(pt.WpfPoint);
                    }
                    break;
            }

            return handles;
        }

        public static int HitTestHandle(ClinicalRoi roi, Point imgPt, double radiusPx = 10.0)
        {
            var handles = GetControlHandles(roi);
            if (handles.Count == 0) return -1;

            int bestIdx = -1;
            double bestDist = radiusPx;

            for (int i = 0; i < handles.Count; i++)
            {
                double dist = Hypot(imgPt.X - handles[i].X, imgPt.Y - handles[i].Y);
                if (dist <= bestDist)
                {
                    bestDist = dist;
                    bestIdx = i;
                }
            }

            return bestIdx;
        }

        public static bool HitTestBody(ClinicalRoi roi, Point imgPt, double lineTolerancePx = 8.0)
        {
            if (roi == null || roi.Points == null || roi.Points.Count == 0)
                return false;

            double tol = Math.Max(1.0, lineTolerancePx);

            switch (roi.ShapeType)
            {
                case RoiShapeType.Rectangle:
                    if (roi.Points.Count < 2) return false;
                    {
                        var (minX, minY, maxX, maxY) = GetPairBounds(roi.Points[0], roi.Points[1]);
                        double pad = tol * 0.5;
                        return imgPt.X >= minX - pad && imgPt.X <= maxX + pad &&
                               imgPt.Y >= minY - pad && imgPt.Y <= maxY + pad;
                    }

                case RoiShapeType.Ellipse:
                    if (roi.Points.Count < 2) return false;
                    {
                        var (minX, minY, maxX, maxY) = GetPairBounds(roi.Points[0], roi.Points[1]);
                        double cx = (minX + maxX) * 0.5;
                        double cy = (minY + maxY) * 0.5;
                        double rx = Math.Max(1.0, (maxX - minX) * 0.5 + tol * 0.5);
                        double ry = Math.Max(1.0, (maxY - minY) * 0.5 + tol * 0.5);
                        double nx = (imgPt.X - cx) / rx;
                        double ny = (imgPt.Y - cy) / ry;
                        return (nx * nx + ny * ny) <= 1.0;
                    }

                case RoiShapeType.Polygon:
                case RoiShapeType.Freehand:
                    if (roi.Points.Count >= 3)
                    {
                        if (IsPointInPolygon(imgPt.X, imgPt.Y, roi.Points))
                            return true;

                        for (int i = 0; i < roi.Points.Count; i++)
                        {
                            var a = roi.Points[i].WpfPoint;
                            var b = roi.Points[(i + 1) % roi.Points.Count].WpfPoint;
                            if (DistancePointToSegment(imgPt, a, b) <= tol)
                                return true;
                        }
                        return false;
                    }
                    if (roi.Points.Count == 2)
                    {
                        return DistancePointToSegment(imgPt, roi.Points[0].WpfPoint, roi.Points[1].WpfPoint) <= tol;
                    }
                    return false;

                case RoiShapeType.SpotKernel:
                    {
                        double hitR = Math.Max(roi.KernelRadiusPx, tol);
                        return Hypot(imgPt.X - roi.Points[0].X, imgPt.Y - roi.Points[0].Y) <= hitR;
                    }

                case RoiShapeType.DistanceRuler:
                    return roi.Points.Count >= 2 &&
                           DistancePointToSegment(imgPt, roi.Points[0].WpfPoint, roi.Points[1].WpfPoint) <= tol;

                case RoiShapeType.Angle3Point:
                    if (roi.Points.Count < 3) return false;
                    return DistancePointToSegment(imgPt, roi.Points[0].WpfPoint, roi.Points[1].WpfPoint) <= tol ||
                           DistancePointToSegment(imgPt, roi.Points[1].WpfPoint, roi.Points[2].WpfPoint) <= tol;

                case RoiShapeType.CobbAngle4Point:
                    if (roi.Points.Count >= 4)
                    {
                        return DistancePointToSegment(imgPt, roi.Points[0].WpfPoint, roi.Points[1].WpfPoint) <= tol ||
                               DistancePointToSegment(imgPt, roi.Points[2].WpfPoint, roi.Points[3].WpfPoint) <= tol;
                    }
                    if (roi.Points.Count >= 2)
                    {
                        return DistancePointToSegment(imgPt, roi.Points[0].WpfPoint, roi.Points[1].WpfPoint) <= tol;
                    }
                    return false;

                default:
                    return false;
            }
        }

        public static void TranslateRoi(ClinicalRoi roi, double dx, double dy, int imgW, int imgH)
        {
            if (roi == null || roi.Points == null || roi.Points.Count == 0 || imgW <= 0 || imgH <= 0)
                return;

            var (minX, minY, maxX, maxY) = ComputeBounds(roi.Points);
            double minAllowedDx = -minX;
            double maxAllowedDx = (imgW - 1.0) - maxX;
            double minAllowedDy = -minY;
            double maxAllowedDy = (imgH - 1.0) - maxY;

            double clampedDx = minAllowedDx <= maxAllowedDx ? Math.Clamp(dx, minAllowedDx, maxAllowedDx) : 0.0;
            double clampedDy = minAllowedDy <= maxAllowedDy ? Math.Clamp(dy, minAllowedDy, maxAllowedDy) : 0.0;

            foreach (var pt in roi.Points)
            {
                pt.X += clampedDx;
                pt.Y += clampedDy;
            }
        }

        public static void MoveHandle(ClinicalRoi roi, int handleIndex, Point newPt, int imgW, int imgH)
        {
            if (roi == null || roi.Points == null || roi.Points.Count == 0 || handleIndex < 0 || imgW <= 0 || imgH <= 0)
                return;

            double nx = Math.Clamp(newPt.X, 0.0, imgW - 1.0);
            double ny = Math.Clamp(newPt.Y, 0.0, imgH - 1.0);

            if ((roi.ShapeType == RoiShapeType.Rectangle || roi.ShapeType == RoiShapeType.Ellipse) && roi.Points.Count >= 2)
            {
                var (minX, minY, maxX, maxY) = GetPairBounds(roi.Points[0], roi.Points[1]);
                if (handleIndex == 4)
                {
                    double cx = (minX + maxX) * 0.5;
                    double cy = (minY + maxY) * 0.5;
                    TranslateRoi(roi, nx - cx, ny - cy, imgW, imgH);
                    return;
                }

                if (!ResizeCornerBounds(handleIndex, nx, ny, imgW, imgH, ref minX, ref minY, ref maxX, ref maxY))
                    return;

                roi.Points[0].X = minX;
                roi.Points[0].Y = minY;
                roi.Points[1].X = maxX;
                roi.Points[1].Y = maxY;
                return;
            }

            if (roi.ShapeType == RoiShapeType.Freehand && roi.Points.Count >= 2)
            {
                var (oldMinX, oldMinY, oldMaxX, oldMaxY) = ComputeBounds(roi.Points);
                double newMinX = oldMinX, newMinY = oldMinY, newMaxX = oldMaxX, newMaxY = oldMaxY;

                if (!ResizeCornerBounds(handleIndex, nx, ny, imgW, imgH, ref newMinX, ref newMinY, ref newMaxX, ref newMaxY))
                    return;

                double oldW = oldMaxX - oldMinX;
                double oldH = oldMaxY - oldMinY;
                double newW = newMaxX - newMinX;
                double newH = newMaxY - newMinY;

                foreach (var pt in roi.Points)
                {
                    double tx = oldW > 1e-6 ? (pt.X - oldMinX) / oldW : 0.5;
                    double ty = oldH > 1e-6 ? (pt.Y - oldMinY) / oldH : 0.5;
                    pt.X = newMinX + tx * newW;
                    pt.Y = newMinY + ty * newH;
                }
                return;
            }

            if (handleIndex < roi.Points.Count)
            {
                roi.Points[handleIndex].X = nx;
                roi.Points[handleIndex].Y = ny;
            }
        }

        public static void ExportRoisToCsv(
            IEnumerable<ClinicalRoi> rois,
            string filePath,
            PatientCaseRecord? patient,
            RadiometricCalibration cal)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("Zielpfad darf nicht leer sein.", nameof(filePath));

            cal ??= new RadiometricCalibration();
            var list = rois?.ToList() ?? new List<ClinicalRoi>();
            var inv = CultureInfo.InvariantCulture;

            var sb = new StringBuilder();
            sb.AppendLine("# IGNITE Medical Imaging Suite - Klinischer ROI-Thermometrie-Export (DIN EN ISO 13485)");
            if (patient != null)
            {
                sb.AppendLine($"# Patient-Hash;{EscapeCsv(patient.PatientHash)};Anzeige;{EscapeCsv(patient.DisplayName)};Geburtsjahr;{patient.BirthYear?.ToString(inv) ?? "--"};Untersuchung;{patient.ExamTimestamp.ToString("yyyy-MM-dd HH:mm:ss", inv)}");
            }
            sb.AppendLine(string.Format(inv,
                "# Kalibrierung;TMin_C={0:F2};TMax_C={1:F2};Emissivitaet={2:F3};Ambient_C={3:F2};Refl_C={4:F2};Pitch_mm={5:F3};Kamera={6}",
                cal.TMinC, cal.TMaxC, cal.Emissivity, cal.AmbientTempC, cal.ReflectedTempC, cal.PixelPitchMm, cal.CameraModel));

            sb.AppendLine("ID;Name;Typ;Sichtbar;Im_Bericht;Kontralateral;Gepaarte_ROI_ID;Pixelanzahl;Flaeche_mm2;Flaeche_cm2;Umfang_mm;Laenge_mm;Hauptachse_mm;Nebenachse_mm;Winkel_deg;T_Min_C;T_Max_C;T_Mean_C;T_Median_C;MAD_C;StdDev_C;P10_C;P90_C;Peak_X;Peak_Y;Delta_Mean_K;Delta_Max_K;Armstrong_Alarm;Geometrie_Anzeige;Notizen");

            foreach (var r in list)
            {
                if (r == null) continue;
                var s = r.Stats ?? new RoiStatistics();
                sb.AppendLine(string.Join(";",
                    EscapeCsv(r.Id),
                    EscapeCsv(r.Name),
                    EscapeCsv(r.DisplayType),
                    r.IsVisible ? "true" : "false",
                    r.IncludedInReport ? "true" : "false",
                    r.IsContralateralMirror ? "true" : "false",
                    EscapeCsv(r.PairedRoiId ?? string.Empty),
                    s.PixelCount.ToString(inv),
                    s.AreaMm2.ToString("F2", inv),
                    s.AreaCm2.ToString("F3", inv),
                    s.PerimeterMm.ToString("F2", inv),
                    s.LengthMm.ToString("F2", inv),
                    s.MajorAxisMm.ToString("F2", inv),
                    s.MinorAxisMm.ToString("F2", inv),
                    s.AngleDegrees.ToString("F2", inv),
                    s.TMinC.ToString("F2", inv),
                    s.TMaxC.ToString("F2", inv),
                    s.TMeanC.ToString("F2", inv),
                    s.TMedianC.ToString("F2", inv),
                    s.MadC.ToString("F2", inv),
                    s.StdDevC.ToString("F2", inv),
                    s.P10C.ToString("F2", inv),
                    s.P90C.ToString("F2", inv),
                    s.PeakX.ToString(inv),
                    s.PeakY.ToString(inv),
                    s.PairedDeltaMeanK.HasValue ? s.PairedDeltaMeanK.Value.ToString("F2", inv) : string.Empty,
                    s.PairedDeltaMaxK.HasValue ? s.PairedDeltaMaxK.Value.ToString("F2", inv) : string.Empty,
                    s.IsArmstrongPositive ? "true" : "false",
                    EscapeCsv(s.DisplayGeometry),
                    EscapeCsv(r.Notes)
                ));
            }

            string? dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }
            // UTF-8 mit BOM für verlustfreie Darstellung von Umlauten und °C in Excel
            File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        }

        // =====================================================================
        // Interne Geometrie- und Statistik-Helfer
        // =====================================================================

        private static (double MinX, double MinY, double MaxX, double MaxY) GetPairBounds(RoiPoint a, RoiPoint b)
        {
            return (Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        }

        private static (double MinX, double MinY, double MaxX, double MaxY) ComputeBounds(IReadOnlyList<RoiPoint> pts)
        {
            double minX = double.MaxValue, minY = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue;
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                if (p.X < minX) minX = p.X;
                if (p.X > maxX) maxX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.Y > maxY) maxY = p.Y;
            }
            return (minX, minY, maxX, maxY);
        }

        private static bool ResizeCornerBounds(
            int cornerIndex,
            double nx,
            double ny,
            int imgW,
            int imgH,
            ref double minX,
            ref double minY,
            ref double maxX,
            ref double maxY)
        {
            const double minSize = 2.0;
            switch (cornerIndex)
            {
                case 0:
                    minX = Math.Min(nx, Math.Max(0.0, maxX - minSize));
                    minY = Math.Min(ny, Math.Max(0.0, maxY - minSize));
                    return true;
                case 1:
                    maxX = Math.Max(nx, Math.Min(imgW - 1.0, minX + minSize));
                    minY = Math.Min(ny, Math.Max(0.0, maxY - minSize));
                    return true;
                case 2:
                    maxX = Math.Max(nx, Math.Min(imgW - 1.0, minX + minSize));
                    maxY = Math.Max(ny, Math.Min(imgH - 1.0, minY + minSize));
                    return true;
                case 3:
                    minX = Math.Min(nx, Math.Max(0.0, maxX - minSize));
                    maxY = Math.Max(ny, Math.Min(imgH - 1.0, minY + minSize));
                    return true;
                default:
                    return false;
            }
        }

        private static void SampleBox(
            SampleAccumulator acc,
            byte[] rawGray,
            int width,
            int height,
            RadiometricCalibration cal,
            double x0,
            double y0,
            double x1,
            double y1,
            bool ellipseOnly)
        {
            int ix0 = Math.Max(0, (int)Math.Ceiling(x0));
            int ix1 = Math.Min(width - 1, (int)Math.Floor(x1));
            int iy0 = Math.Max(0, (int)Math.Ceiling(y0));
            int iy1 = Math.Min(height - 1, (int)Math.Floor(y1));

            double cx = (x0 + x1) * 0.5;
            double cy = (y0 + y1) * 0.5;

            if (ix0 <= ix1 && iy0 <= iy1)
            {
                if (!ellipseOnly)
                {
                    for (int py = iy0; py <= iy1; py++)
                    {
                        int rowOff = py * width;
                        for (int px = ix0; px <= ix1; px++)
                        {
                            acc.Add(px, py, cal.RawToCelsius(rawGray[rowOff + px]));
                        }
                    }
                }
                else
                {
                    double rx = (x1 - x0) * 0.5;
                    double ry = (y1 - y0) * 0.5;
                    if (rx > 1e-6 && ry > 1e-6)
                    {
                        double invRx2 = 1.0 / (rx * rx);
                        double invRy2 = 1.0 / (ry * ry);
                        for (int py = iy0; py <= iy1; py++)
                        {
                            double dy = py - cy;
                            double dyTerm = dy * dy * invRy2;
                            if (dyTerm > 1.0) continue;

                            int rowOff = py * width;
                            for (int px = ix0; px <= ix1; px++)
                            {
                                double dx = px - cx;
                                if ((dx * dx * invRx2 + dyTerm) <= 1.0)
                                {
                                    acc.Add(px, py, cal.RawToCelsius(rawGray[rowOff + px]));
                                }
                            }
                        }
                    }
                }
            }

            if (acc.Temps.Count == 0 && (x1 - x0) < 2.0 && (y1 - y0) < 2.0)
            {
                int px = (int)Math.Round(cx);
                int py = (int)Math.Round(cy);
                if (px >= 0 && px < width && py >= 0 && py < height)
                {
                    acc.Add(px, py, cal.RawToCelsius(rawGray[py * width + px]));
                }
            }
        }

        private static void SampleDisc(
            SampleAccumulator acc,
            byte[] rawGray,
            int width,
            int height,
            RadiometricCalibration cal,
            double cx,
            double cy,
            double radius)
        {
            if (radius < 1.0)
            {
                int px = (int)Math.Round(cx);
                int py = (int)Math.Round(cy);
                if (px >= 0 && px < width && py >= 0 && py < height)
                {
                    acc.Add(px, py, cal.RawToCelsius(rawGray[py * width + px]));
                }
                return;
            }

            double r2 = radius * radius;
            int ix0 = Math.Max(0, (int)Math.Ceiling(cx - radius));
            int ix1 = Math.Min(width - 1, (int)Math.Floor(cx + radius));
            int iy0 = Math.Max(0, (int)Math.Ceiling(cy - radius));
            int iy1 = Math.Min(height - 1, (int)Math.Floor(cy + radius));

            for (int py = iy0; py <= iy1; py++)
            {
                double dy = py - cy;
                double dy2 = dy * dy;
                int rowOff = py * width;
                for (int px = ix0; px <= ix1; px++)
                {
                    double dx = px - cx;
                    if (dx * dx + dy2 <= r2)
                    {
                        acc.Add(px, py, cal.RawToCelsius(rawGray[rowOff + px]));
                    }
                }
            }

            if (acc.Temps.Count == 0)
            {
                int px = (int)Math.Round(cx);
                int py = (int)Math.Round(cy);
                if (px >= 0 && px < width && py >= 0 && py < height)
                {
                    acc.Add(px, py, cal.RawToCelsius(rawGray[py * width + px]));
                }
            }
        }

        private static void SampleLineSegment(
            SampleAccumulator acc,
            byte[] rawGray,
            int width,
            int height,
            RadiometricCalibration cal,
            RoiPoint p0,
            RoiPoint p1)
        {
            double dx = p1.X - p0.X;
            double dy = p1.Y - p0.Y;
            int steps = Math.Max(1, (int)Math.Ceiling(Math.Max(Math.Abs(dx), Math.Abs(dy))));
            if (Math.Abs(dx) < 1e-6 && Math.Abs(dy) < 1e-6)
            {
                steps = 0;
            }

            for (int i = 0; i <= steps; i++)
            {
                double t = steps == 0 ? 0.0 : i / (double)steps;
                double x = p0.X + t * dx;
                double y = p0.Y + t * dy;

                if (x < -0.5 || x > width - 0.5 || y < -0.5 || y > height - 0.5)
                    continue;

                double raw = SampleBilinearRaw(rawGray, width, height, x, y);
                int px = Math.Clamp((int)Math.Round(x), 0, width - 1);
                int py = Math.Clamp((int)Math.Round(y), 0, height - 1);
                acc.Add(px, py, cal.RawToCelsius(raw));
            }
        }

        private static double SampleBilinearRaw(byte[] rawGray, int width, int height, double x, double y)
        {
            double cx = Math.Clamp(x, 0.0, width - 1.0);
            double cy = Math.Clamp(y, 0.0, height - 1.0);
            int x0 = (int)Math.Floor(cx);
            int y0 = (int)Math.Floor(cy);
            int x1 = Math.Min(x0 + 1, width - 1);
            int y1 = Math.Min(y0 + 1, height - 1);

            double fx = cx - x0;
            double fy = cy - y0;

            double v00 = rawGray[y0 * width + x0];
            double v10 = rawGray[y0 * width + x1];
            double v01 = rawGray[y1 * width + x0];
            double v11 = rawGray[y1 * width + x1];

            double top = v00 + (v10 - v00) * fx;
            double bot = v01 + (v11 - v01) * fx;
            return top + (bot - top) * fy;
        }

        private static bool IsPointInPolygon(double px, double py, IReadOnlyList<RoiPoint> pts)
        {
            bool inside = false;
            int n = pts.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double xi = pts[i].X, yi = pts[i].Y;
                double xj = pts[j].X, yj = pts[j].Y;
                bool intersect = ((yi > py) != (yj > py)) &&
                                 (px < (xj - xi) * (py - yi) / (yj - yi) + xi);
                if (intersect)
                {
                    inside = !inside;
                }
            }
            return inside;
        }

        private static double ComputeShoelaceAreaPx2(IReadOnlyList<RoiPoint> pts)
        {
            double sum = 0.0;
            int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                var a = pts[i];
                var b = pts[(i + 1) % n];
                sum += (a.X * b.Y) - (b.X * a.Y);
            }
            return Math.Abs(sum) * 0.5;
        }

        private static double ComputePolygonPerimeterPx(IReadOnlyList<RoiPoint> pts)
        {
            double perim = 0.0;
            int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                var a = pts[i];
                var b = pts[(i + 1) % n];
                perim += Hypot(b.X - a.X, b.Y - a.Y);
            }
            return perim;
        }

        private static void ComputeCovarianceAxes(
            SampleAccumulator acc,
            IReadOnlyList<RoiPoint> fallbackPts,
            RadiometricCalibration cal,
            out double majorMm,
            out double minorMm)
        {
            double n = acc.Temps.Count;
            double cxx, cyy, cxy;

            if (n >= 2)
            {
                double mx = acc.SumX / n;
                double my = acc.SumY / n;
                cxx = Math.Max(0.0, (acc.SumXX / n) - (mx * mx));
                cyy = Math.Max(0.0, (acc.SumYY / n) - (my * my));
                cxy = (acc.SumXY / n) - (mx * my);
            }
            else if (fallbackPts.Count >= 2)
            {
                double fn = fallbackPts.Count;
                double sx = 0, sy = 0, sxx = 0, syy = 0, sxy = 0;
                for (int i = 0; i < fallbackPts.Count; i++)
                {
                    double x = fallbackPts[i].X;
                    double y = fallbackPts[i].Y;
                    sx += x; sy += y;
                    sxx += x * x; syy += y * y; sxy += x * y;
                }
                double mx = sx / fn;
                double my = sy / fn;
                cxx = Math.Max(0.0, (sxx / fn) - (mx * mx));
                cyy = Math.Max(0.0, (syy / fn) - (my * my));
                cxy = (sxy / fn) - (mx * my);
            }
            else
            {
                majorMm = cal.PixelsToMm(1.0);
                minorMm = cal.PixelsToMm(1.0);
                return;
            }

            double trace = cxx + cyy;
            double diff = cxx - cyy;
            double disc = Math.Sqrt(diff * diff + 4.0 * cxy * cxy);
            double lambda1 = Math.Max(0.0, 0.5 * (trace + disc));
            double lambda2 = Math.Max(0.0, 0.5 * (trace - disc));

            majorMm = cal.PixelsToMm(4.0 * Math.Sqrt(lambda1));
            minorMm = cal.PixelsToMm(4.0 * Math.Sqrt(lambda2));
        }

        private static void FinalizeTemperatureStats(SampleAccumulator acc, RoiStatistics stats)
        {
            int n = acc.Temps.Count;
            stats.PixelCount = n;
            if (n == 0)
                return;

            stats.TMinC = acc.MinT;
            stats.TMaxC = acc.MaxT;
            stats.TMeanC = acc.Sum / n;
            stats.PeakX = acc.PeakX;
            stats.PeakY = acc.PeakY;
            stats.MinX = acc.MinX;
            stats.MinY = acc.MinY;

            double varSum = 0.0;
            for (int i = 0; i < n; i++)
            {
                double d = acc.Temps[i] - stats.TMeanC;
                varSum += d * d;
            }
            stats.StdDevC = n > 1 ? Math.Sqrt(varSum / n) : 0.0;

            var sorted = new List<double>(acc.Temps);
            sorted.Sort();

            stats.TMedianC = PercentileSorted(sorted, 0.50);
            stats.P10C = PercentileSorted(sorted, 0.10);
            stats.P90C = PercentileSorted(sorted, 0.90);

            var absDevs = new List<double>(n);
            for (int i = 0; i < n; i++)
            {
                absDevs.Add(Math.Abs(sorted[i] - stats.TMedianC));
            }
            absDevs.Sort();
            stats.MadC = 1.4826 * PercentileSorted(absDevs, 0.50);
        }

        private static double PercentileSorted(IReadOnlyList<double> sorted, double p)
        {
            int n = sorted.Count;
            if (n == 0) return 0.0;
            if (n == 1) return sorted[0];

            double idx = Math.Clamp(p, 0.0, 1.0) * (n - 1);
            int lo = (int)Math.Floor(idx);
            int hi = (int)Math.Ceiling(idx);
            double frac = idx - lo;
            return sorted[lo] * (1.0 - frac) + sorted[hi] * frac;
        }

        private static double Hypot(double dx, double dy) => Math.Sqrt(dx * dx + dy * dy);

        private static double DistancePointToSegment(Point p, Point a, Point b)
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double len2 = dx * dx + dy * dy;
            if (len2 < 1e-9)
                return Hypot(p.X - a.X, p.Y - a.Y);

            double t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2, 0.0, 1.0);
            double projX = a.X + t * dx;
            double projY = a.Y + t * dy;
            return Hypot(p.X - projX, p.Y - projY);
        }

        private static string EscapeCsv(string? value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            if (value.IndexOfAny(new[] { ';', '"', '\r', '\n' }) >= 0)
            {
                return $"\"{value.Replace("\"", "\"\"")}\"";
            }
            return value;
        }
    }
}
