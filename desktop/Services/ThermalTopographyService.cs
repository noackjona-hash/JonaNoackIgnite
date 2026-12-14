using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ignite.Desktop.Services
{
    public class ThermalHistogramData
    {
        public int[] Bins { get; set; } = new int[256];
        public int MaxBinCount { get; set; }
        public int TotalTissuePixels { get; set; }
        public double MinTemp { get; set; }
        public double MaxTemp { get; set; }
        public double MeanTemp { get; set; }
        public double MedianTemp { get; set; }
        public double MadTemp { get; set; }
        public double OutlierThresholdTemp { get; set; }
        public byte OutlierThresholdRaw { get; set; }
    }

    public class AnatomicalZoneMetric
    {
        public string ZoneName { get; set; } = string.Empty;
        public string AnatomicalLocation { get; set; } = string.Empty;
        public double MeanTempLeft { get; set; }
        public double MeanTempRight { get; set; }
        public double DeltaT { get; set; }
        public bool IsCritical { get; set; }
        public bool IsPathologic { get; set; }
        public string Status { get; set; } = string.Empty;
        public string RiskAssessment { get; set; } = string.Empty;

        public string DisplayMeanTempLeft => double.IsNaN(MeanTempLeft) ? "--" : $"{MeanTempLeft:F1}";
        public string DisplayMeanTempRight => double.IsNaN(MeanTempRight) ? "--" : $"{MeanTempRight:F1}";
        public string DisplayTempLeft => double.IsNaN(MeanTempLeft) ? "--" : $"{MeanTempLeft:F1} °C";
        public string DisplayTempRight => double.IsNaN(MeanTempRight) ? "--" : $"{MeanTempRight:F1} °C";
        public string DisplayDeltaT => (double.IsNaN(MeanTempLeft) || double.IsNaN(MeanTempRight) || double.IsNaN(DeltaT)) ? "--" : $"{DeltaT:F1}";
    }

    public static class ThermalTopographyService
    {
        public static ThermalHistogramData ComputeHistogram(byte[] rawGray, int width, int height, double kFactor = 3.0, double tMin = 20.0, double tMax = 42.0)
        {
            var data = new ThermalHistogramData();
            if (rawGray == null || rawGray.Length == 0) return data;

            int[] bins = new int[256];
            int tissuePixels = 0;
            long sumRaw = 0;
            byte minRaw = 255;
            byte maxRaw = 0;

            for (int i = 0; i < rawGray.Length; i++)
            {
                byte v = rawGray[i];
                if (v > 15) // Tissue threshold (exclude dark background)
                {
                    bins[v]++;
                    tissuePixels++;
                    sumRaw += v;
                    if (v < minRaw) minRaw = v;
                    if (v > maxRaw) maxRaw = v;
                }
            }

            data.Bins = bins;
            data.TotalTissuePixels = tissuePixels;

            int maxCount = 0;
            for (int i = 0; i < 256; i++)
            {
                if (bins[i] > maxCount) maxCount = bins[i];
            }
            data.MaxBinCount = maxCount;

            if (tissuePixels > 0)
            {
                data.MinTemp = ThermalAnalysisHelper.RawToTemperature(minRaw, tMin, tMax);
                data.MaxTemp = ThermalAnalysisHelper.RawToTemperature(maxRaw, tMin, tMax);
                double meanRaw = (double)sumRaw / tissuePixels;
                data.MeanTemp = ThermalAnalysisHelper.RawToTemperature((byte)Math.Clamp((int)Math.Round(meanRaw), 0, 255), tMin, tMax);

                // Compute Median
                int half = tissuePixels / 2;
                int accum = 0;
                byte medianRaw = minRaw;
                for (int i = minRaw; i <= maxRaw; i++)
                {
                    accum += bins[i];
                    if (accum >= half)
                    {
                        medianRaw = (byte)i;
                        break;
                    }
                }
                data.MedianTemp = ThermalAnalysisHelper.RawToTemperature(medianRaw, tMin, tMax);

                // Compute MAD (Median Absolute Deviation)
                int[] devBins = new int[256];
                for (int i = 0; i < rawGray.Length; i++)
                {
                    byte v = rawGray[i];
                    if (v > 15)
                    {
                        int dev = Math.Abs(v - medianRaw);
                        devBins[dev]++;
                    }
                }
                int devHalf = tissuePixels / 2;
                int devAccum = 0;
                int madRaw = 0;
                for (int d = 0; d < 256; d++)
                {
                    devAccum += devBins[d];
                    if (devAccum >= devHalf)
                    {
                        madRaw = d;
                        break;
                    }
                }

                double madScale = 1.4826 * madRaw;
                data.MadTemp = (madScale / 255.0) * (tMax - tMin);

                int cutoffRaw = (int)Math.Round(medianRaw + kFactor * madScale);
                data.OutlierThresholdRaw = (byte)Math.Clamp(cutoffRaw, 0, 255);
                data.OutlierThresholdTemp = ThermalAnalysisHelper.RawToTemperature(data.OutlierThresholdRaw, tMin, tMax);
            }

            return data;
        }

        // Generates an Isometric 2.5D Thermal Relief Topographic Map
        // Hot areas are projected upward with pseudo-3D hillshading and altitude color ramps
        public static BitmapSource Generate3DReliefMap(
            byte[] rawGray,
            int width,
            int height,
            ColorPalette palette,
            double elevationScale = 0.35,
            double windowWidth = 255.0,
            double windowCenter = 127.5,
            bool invertLut = false)
        {
            if (rawGray == null || width <= 0 || height <= 0 || rawGray.Length < width * height)
                throw new ArgumentException("Invalid raw pixel data");

            // Subsample for fast interactive rendering (step 2)
            int step = 2;
            int outW = width;
            int outH = height;

            uint[] outPixels = new uint[outW * outH];
            // Clear to dark obsidian
            for (int i = 0; i < outPixels.Length; i++) outPixels[i] = 0xFF080B12;

            // Shading directional light from top-left (dx = -1, dy = -1, dz = 1.5)
            for (int y = 1; y < height - 1; y += step)
            {
                int rowOff = y * width;
                for (int x = 1; x < width - 1; x += step)
                {
                    byte v = rawGray[rowOff + x];
                    if (v <= 15) continue; // Skip cold background

                    // Surface normal via central differences
                    double dzdx = (rawGray[rowOff + x + 1] - rawGray[rowOff + x - 1]) * 0.5;
                    double dzdy = (rawGray[(y + 1) * width + x] - rawGray[(y - 1) * width + x]) * 0.5;

                    // Diffuse lighting intensity
                    double nx = -dzdx * 0.15;
                    double ny = -dzdy * 0.15;
                    double nz = 1.0;
                    double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                    nx /= len; ny /= len; nz /= len;

                    // Light source (-0.57, -0.57, 0.57)
                    double dot = Math.Max(0.2, (nx * (-0.57) + ny * (-0.57) + nz * 0.57));

                    // Elevation offset
                    int elevation = (int)Math.Round((v - 15) * elevationScale);
                    int projX = x;
                    int projY = Math.Clamp(y - elevation, 0, outH - 1);

                    // Color from full LUT palette (supports all 7 palettes + Window/Level + Invert)
                    uint baseColor = PaletteService.GetBgraColorForValue(v, palette, windowWidth, windowCenter, invertLut);
                    byte r = (byte)((baseColor >> 16) & 0xFF);
                    byte g = (byte)((baseColor >> 8) & 0xFF);
                    byte b = (byte)(baseColor & 0xFF);

                    // Apply hillshading illumination
                    byte shadedR = (byte)Math.Clamp((int)(r * dot * 1.3), 0, 255);
                    byte shadedG = (byte)Math.Clamp((int)(g * dot * 1.3), 0, 255);
                    byte shadedB = (byte)Math.Clamp((int)(b * dot * 1.3), 0, 255);

                    uint shadedCol = (uint)((255 << 24) | (shadedR << 16) | (shadedG << 8) | shadedB);

                    // Draw a 2x2 footprint for smooth volume
                    for (int dy = 0; dy < step && (projY + dy) < outH; dy++)
                    {
                        int pRow = (projY + dy) * outW;
                        for (int dx = 0; dx < step && (projX + dx) < outW; dx++)
                        {
                            outPixels[pRow + projX + dx] = shadedCol;
                        }
                    }
                }
            }

            var bmp = new WriteableBitmap(outW, outH, 96, 96, PixelFormats.Bgra32, null);
            bmp.WritePixels(new Int32Rect(0, 0, outW, outH), outPixels, outW * 4, 0);
            bmp.Freeze();
            return bmp;
        }

        // Generates a true 3D Anatomical Surface Mesh projection
        // Reconstructs the limb's 3D curved surface from the anatomical depth map,
        // textures it with the Lambertian angle-compensated thermal matrix, and renders
        // isometric 3D lighting with CAD wireframe isocontours.
        public static BitmapSource GenerateAnatomical3DSurface(
            byte[] tempGray,
            byte[]? depthGray,
            int width,
            int height,
            ColorPalette palette,
            bool showWireframe = true,
            double elevationScale = 0.45,
            double windowWidth = 255.0,
            double windowCenter = 127.5,
            bool invertLut = false)
        {
            if (tempGray == null || width <= 0 || height <= 0 || tempGray.Length < width * height)
                throw new ArgumentException("Invalid temperature pixel data");

            int step = 2;
            int outW = width;
            int outH = height;

            uint[] outPixels = new uint[outW * outH];
            // Clear to dark deep space slate
            for (int i = 0; i < outPixels.Length; i++) outPixels[i] = 0xFF080B12;

            for (int y = 2; y < height - 2; y += step)
            {
                int rowOff = y * width;
                for (int x = 2; x < width - 2; x += step)
                {
                    byte tVal = tempGray[rowOff + x];
                    if (tVal <= 15) continue; // background

                    // True depth z from depth map (0..255), or fallback to distance inflation
                    byte zVal = (depthGray != null && depthGray.Length == tempGray.Length)
                        ? depthGray[rowOff + x]
                        : (byte)Math.Min(255, (tVal > 25 ? 120 : 0));

                    if (zVal == 0 && tVal <= 25) continue;

                    // Surface normal via central differences of depth
                    double dzdx, dzdy;
                    if (depthGray != null && depthGray.Length == tempGray.Length)
                    {
                        dzdx = (depthGray[rowOff + x + 1] - depthGray[rowOff + x - 1]) * 0.5;
                        dzdy = (depthGray[(y + 1) * width + x] - depthGray[(y - 1) * width + x]) * 0.5;
                    }
                    else
                    {
                        dzdx = (tempGray[rowOff + x + 1] - tempGray[rowOff + x - 1]) * 0.25;
                        dzdy = (tempGray[(y + 1) * width + x] - tempGray[(y - 1) * width + x]) * 0.25;
                    }

                    // Diffuse lighting vector
                    double nx = -dzdx * 0.3;
                    double ny = -dzdy * 0.3;
                    double nz = 1.0;
                    double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                    nx /= len; ny /= len; nz /= len;

                    // Light vector (-0.5, -0.6, 0.6)
                    double dot = Math.Max(0.25, (nx * (-0.5) + ny * (-0.6) + nz * 0.6));

                    // Elevation offset based on true anatomical depth
                    int elevation = (int)Math.Round(zVal * elevationScale);
                    int projX = x;
                    int projY = Math.Clamp(y - elevation, 0, outH - 1);

                    // Temperature color texture from full LUT palette
                    uint baseColor = PaletteService.GetBgraColorForValue(tVal, palette, windowWidth, windowCenter, invertLut);
                    byte r = (byte)((baseColor >> 16) & 0xFF);
                    byte g = (byte)((baseColor >> 8) & 0xFF);
                    byte b = (byte)(baseColor & 0xFF);

                    // Check wireframe grid lines (every 16 pixels)
                    bool isWire = showWireframe && ((x % 16 < step) || (y % 16 < step));
                    if (isWire)
                    {
                        // Add subtle cyan wireframe grid line
                        r = (byte)Math.Min(255, r / 2 + 30);
                        g = (byte)Math.Min(255, g / 2 + 100);
                        b = (byte)Math.Min(255, b / 2 + 120);
                    }

                    // Apply shading
                    byte shadedR = (byte)Math.Clamp((int)(r * dot * 1.25), 0, 255);
                    byte shadedG = (byte)Math.Clamp((int)(g * dot * 1.25), 0, 255);
                    byte shadedB = (byte)Math.Clamp((int)(b * dot * 1.25), 0, 255);

                    uint shadedCol = (uint)((255 << 24) | (shadedR << 16) | (shadedG << 8) | shadedB);

                    // 2x2 splatting
                    for (int dy = 0; dy < step && (projY + dy) < outH; dy++)
                    {
                        int pRow = (projY + dy) * outW;
                        for (int dx = 0; dx < step && (projX + dx) < outW; dx++)
                        {
                            outPixels[pRow + projX + dx] = shadedCol;
                        }
                    }
                }
            }

            var bmp = new WriteableBitmap(outW, outH, 96, 96, PixelFormats.Bgra32, null);
            bmp.WritePixels(new Int32Rect(0, 0, outW, outH), outPixels, outW * 4, 0);
            bmp.Freeze();
            return bmp;
        }

        // Computes Armstrong 5-Zone Clinical Anatomical Foot Breakdown
        public static List<AnatomicalZoneMetric> ComputeAnatomicalZones(
            byte[] rawGray,
            int width,
            int height,
            double tMin = 20.0,
            double tMax = 42.0)
        {
            var list = new List<AnatomicalZoneMetric>();
            if (rawGray == null || width <= 0 || height <= 0 || rawGray.Length < width * height) return list;

            int midX = width / 2;

            // Define 5 clinical zones along vertical axis:
            // 1. Hallux & Digiti (Top 0% - 22%)
            // 2. Metatarsal Heads I-II Medial (22% - 42%, Medial)
            // 3. Metatarsal Heads III-V Lateral (22% - 42%, Lateral)
            // 4. Plantar Arch / Midfoot (42% - 70%)
            // 5. Calcaneus / Heel (70% - 95%)
            // Note: xRel0..xRel1 are defined in Left-Limb coordinates (lateral = 0.0 -> medial = 1.0)
            // and mirrored to (1.0 - xRel1)..(1.0 - xRel0) on the Right-Limb half (medial = 0.0 -> lateral = 1.0).

            var zones = new (string Name, string Loc, double y0, double y1, double xRel0, double xRel1)[]
            {
                ("Zone 1: Hallux & Digiti", "Großzehe & Zehenkuppen (distal)", 0.05, 0.25, 0.1, 0.9),
                ("Zone 2: Metatarsale I-II", "Ballen medial (hohe Druckbelastung)", 0.25, 0.45, 0.4, 0.9),
                ("Zone 3: Metatarsale III-V", "Ballen lateral", 0.25, 0.45, 0.1, 0.45),
                ("Zone 4: Plantargewölbe", "Mittelfuß / Fußinnenwölbung", 0.45, 0.72, 0.15, 0.85),
                ("Zone 5: Calcaneus", "Fersenkissen (proximal)", 0.72, 0.95, 0.2, 0.8)
            };

            foreach (var z in zones)
            {
                int rY0 = Math.Clamp((int)(z.y0 * height), 0, height);
                int rY1 = Math.Clamp((int)(z.y1 * height), 0, height);

                // Sample Left Limb (x: 0 to midX)
                long leftSum = 0; int leftCount = 0;
                int leftX0 = Math.Clamp((int)(z.xRel0 * midX), 0, midX);
                int leftX1 = Math.Clamp((int)(z.xRel1 * midX), 0, midX);

                for (int y = rY0; y < rY1; y++)
                {
                    int off = y * width;
                    for (int x = leftX0; x < leftX1; x++)
                    {
                        byte v = rawGray[off + x];
                        if (v > 15) { leftSum += v; leftCount++; }
                    }
                }

                // Sample Right Limb (x: midX to width) — mirror medial/lateral horizontally
                long rightSum = 0; int rightCount = 0;
                int rightSpan = width - midX;
                double mirrorXRel0 = 1.0 - z.xRel1;
                double mirrorXRel1 = 1.0 - z.xRel0;
                int rightX0 = Math.Clamp(midX + (int)(mirrorXRel0 * rightSpan), midX, width);
                int rightX1 = Math.Clamp(midX + (int)(mirrorXRel1 * rightSpan), midX, width);

                for (int y = rY0; y < rY1; y++)
                {
                    int off = y * width;
                    for (int x = rightX0; x < rightX1; x++)
                    {
                        byte v = rawGray[off + x];
                        if (v > 15) { rightSum += v; rightCount++; }
                    }
                }

                double leftT = leftCount > 0 ? tMin + (((double)leftSum / leftCount) / 255.0) * (tMax - tMin) : double.NaN;
                double rightT = rightCount > 0 ? tMin + (((double)rightSum / rightCount) / 255.0) * (tMax - tMin) : double.NaN;

                bool hasBoth = leftCount > 0 && rightCount > 0;
                double dt = hasBoth ? Math.Round(Math.Abs(leftT - rightT), 1) : 0.0;
                bool crit = hasBoth && dt >= 2.2;

                string status;
                string assessment;
                if (!hasBoth)
                {
                    status = "Einseitig / k. A.";
                    assessment = (leftCount == 0 && rightCount == 0)
                        ? "Einseitig / k. A. (kein Gewebe im Zonenfenster)"
                        : "Einseitig / k. A. (kein kontralateraler Vergleich)";
                }
                else if (crit)
                {
                    status = "ARMSTRONG-ALARM";
                    assessment = "ARMSTRONG-ALARM (ΔT ≥ 2,2 K) — Hohes Ulkusrisiko";
                }
                else if (dt >= 1.2)
                {
                    status = "GRENZWERTIG";
                    assessment = "GRENZWERTIG (1,2–2,1 K) — Verlaufskontrolle";
                }
                else
                {
                    status = "SYMMETRISCH";
                    assessment = "SYMMETRISCH / PHYSIOLOGISCH";
                }

                list.Add(new AnatomicalZoneMetric
                {
                    ZoneName = z.Name,
                    AnatomicalLocation = z.Loc,
                    MeanTempLeft = double.IsNaN(leftT) ? double.NaN : Math.Round(leftT, 1),
                    MeanTempRight = double.IsNaN(rightT) ? double.NaN : Math.Round(rightT, 1),
                    DeltaT = dt,
                    IsCritical = crit,
                    IsPathologic = crit,
                    Status = status,
                    RiskAssessment = assessment
                });
            }

            return list;
        }
    }
}
