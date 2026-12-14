using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;
using Ignite.Desktop.Models;
using Ignite.Desktop.Services;

namespace Ignite.Desktop
{
    public partial class MainWindow
    {
        private static readonly string[] RoiPaletteHexes =
        {
            "#0284C7", "#D97706", "#0D9488", "#7C3AED", "#DB2777", "#16A34A", "#2563EB", "#EA580C"
        };

        private RadiometricCalibration _calibration = new();
        private readonly List<ClinicalRoi> _clinicalRois = new();
        private ClinicalRoi? _selectedRoi = null;
        private int _roiSequenceCounter = 0;

        // Interactive creation & manipulation state (in image pixel coordinates)
        private ClinicalRoi? _inProgressRoi = null;
        private Point? _roiHoverPoint = null;
        private bool _isDraggingRoiShape = false;
        private bool _isMovingRoiBody = false;
        private int _draggingRoiHandleIdx = -1;
        private Point _roiDragLastImgPt;
        private bool _roiDragMutated = false;
        private bool _isSyncingRoiUi = false;

        private string NextRoiId(RoiShapeType shape)
        {
            _roiSequenceCounter++;
            string prefix = shape switch
            {
                RoiShapeType.DistanceRuler => "L",
                RoiShapeType.Angle3Point => "W",
                RoiShapeType.CobbAngle4Point => "C",
                RoiShapeType.SpotKernel => "S",
                _ => "R"
            };
            return $"{prefix}{_roiSequenceCounter}";
        }

        private string DefaultRoiName(RoiShapeType shape, string id)
        {
            return shape switch
            {
                RoiShapeType.Rectangle => $"Rechteck {id}",
                RoiShapeType.Ellipse => $"Ellipse {id}",
                RoiShapeType.Polygon => $"Polygon {id}",
                RoiShapeType.Freehand => $"Freihand {id}",
                RoiShapeType.SpotKernel => $"Spot {id}",
                RoiShapeType.DistanceRuler => $"Distanz {id}",
                RoiShapeType.Angle3Point => $"Winkel {id}",
                RoiShapeType.CobbAngle4Point => $"Cobb {id}",
                _ => $"ROI {id}"
            };
        }

        private string PickNextRoiColor()
        {
            return RoiPaletteHexes[_clinicalRois.Count % RoiPaletteHexes.Length];
        }

        private static bool IsNewRoiDrawingTool(ActiveCanvasTool tool)
        {
            return tool == ActiveCanvasTool.RoiRectangle ||
                   tool == ActiveCanvasTool.RoiEllipse ||
                   tool == ActiveCanvasTool.RoiPolygon ||
                   tool == ActiveCanvasTool.RoiFreehand ||
                   tool == ActiveCanvasTool.DistanceRuler ||
                   tool == ActiveCanvasTool.Angle3Point ||
                   tool == ActiveCanvasTool.CobbAngle4Point ||
                   tool == ActiveCanvasTool.ScaleCalibration2Pt;
        }

        private bool HandleRoiMouseDown(Grid canvas, Point imgPt, MouseButtonEventArgs e)
        {
            if (_rawGrayPixels == null || _rawWidth <= 0 || _rawHeight <= 0)
                return false;

            // Right-click while mid-polygon closes the polygon cleanly instead of panning
            if (e.RightButton == MouseButtonState.Pressed &&
                _inProgressRoi != null &&
                _inProgressRoi.ShapeType == RoiShapeType.Polygon &&
                _inProgressRoi.Points.Count >= 3)
            {
                CompleteInProgressRoi();
                return true;
            }

            if (e.LeftButton != MouseButtonState.Pressed)
                return false;

            // Continue active multi-click Polygon / Angle3Point / CobbAngle4Point drawing first
            if (_inProgressRoi != null)
            {
                if (_inProgressRoi.ShapeType == RoiShapeType.Polygon)
                {
                    if (e.ClickCount >= 2 && _inProgressRoi.Points.Count >= 3)
                    {
                        CompleteInProgressRoi();
                        return true;
                    }

                    // Close if clicking near starting vertex
                    if (_inProgressRoi.Points.Count >= 3)
                    {
                        var first = _inProgressRoi.Points[0];
                        double closeDist = Math.Sqrt(Math.Pow(imgPt.X - first.X, 2) + Math.Pow(imgPt.Y - first.Y, 2));
                        if (closeDist <= Math.Max(8.0, 10.0 / _currentZoom))
                        {
                            CompleteInProgressRoi();
                            return true;
                        }
                    }

                    _inProgressRoi.Points.Add(new RoiPoint(imgPt.X, imgPt.Y));
                    _roiHoverPoint = imgPt;
                    RedrawInteractiveOverlays();
                    return true;
                }

                if (_inProgressRoi.ShapeType == RoiShapeType.Angle3Point)
                {
                    _inProgressRoi.Points.Add(new RoiPoint(imgPt.X, imgPt.Y));
                    if (_inProgressRoi.Points.Count >= 3)
                    {
                        CompleteInProgressRoi();
                    }
                    else
                    {
                        _roiHoverPoint = imgPt;
                        RedrawInteractiveOverlays();
                    }
                    return true;
                }

                if (_inProgressRoi.ShapeType == RoiShapeType.CobbAngle4Point)
                {
                    _inProgressRoi.Points.Add(new RoiPoint(imgPt.X, imgPt.Y));
                    if (_inProgressRoi.Points.Count >= 4)
                    {
                        CompleteInProgressRoi();
                    }
                    else
                    {
                        _roiHoverPoint = imgPt;
                        RedrawInteractiveOverlays();
                    }
                    return true;
                }
            }

            // Hit-test existing visible ROIs (reverse Z-order) in PanZoom or any ROI tool (except when placing PointProbe)
            if (_activeTool == ActiveCanvasTool.PanZoom || IsNewRoiDrawingTool(_activeTool))
            {
                double hitRadius = Math.Max(7.0, 11.0 / Math.Max(0.25, _currentZoom));

                // 1. Check handles of selected ROI first (priority)
                if (_selectedRoi != null && _selectedRoi.IsVisible)
                {
                    int hIdx = ClinicalRoiService.HitTestHandle(_selectedRoi, imgPt, hitRadius);
                    if (hIdx >= 0)
                    {
                        PushUndoSnapshot($"Handle '{_selectedRoi.Name}' bearbeitet");
                        _draggingRoiHandleIdx = hIdx;
                        _isMovingRoiBody = false;
                        _roiDragLastImgPt = imgPt;
                        _roiDragMutated = false;
                        canvas.CaptureMouse();
                        return true;
                    }
                }

                // 2. Hit-test handles & bodies of all visible ROIs when in PanZoom or holding Ctrl or hitting handles directly
                for (int i = _clinicalRois.Count - 1; i >= 0; i--)
                {
                    var roi = _clinicalRois[i];
                    if (!roi.IsVisible) continue;

                    int hIdx = ClinicalRoiService.HitTestHandle(roi, imgPt, hitRadius);
                    if (hIdx >= 0)
                    {
                        SelectRoi(roi);
                        PushUndoSnapshot($"Handle '{roi.Name}' bearbeitet");
                        _draggingRoiHandleIdx = hIdx;
                        _isMovingRoiBody = false;
                        _roiDragLastImgPt = imgPt;
                        _roiDragMutated = false;
                        canvas.CaptureMouse();
                        return true;
                    }

                    bool canGrabBody = _activeTool == ActiveCanvasTool.PanZoom ||
                                       (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
                    if (canGrabBody && ClinicalRoiService.HitTestBody(roi, imgPt, hitRadius * 0.75))
                    {
                        SelectRoi(roi);
                        PushUndoSnapshot($"ROI '{roi.Name}' verschoben");
                        _draggingRoiHandleIdx = -1;
                        _isMovingRoiBody = true;
                        _roiDragLastImgPt = imgPt;
                        _roiDragMutated = false;
                        canvas.CaptureMouse();
                        return true;
                    }
                }
            }

            if (!IsNewRoiDrawingTool(_activeTool))
                return false;

            // Start creating a new ROI / Measurement shape
            switch (_activeTool)
            {
                case ActiveCanvasTool.RoiRectangle:
                case ActiveCanvasTool.RoiEllipse:
                case ActiveCanvasTool.DistanceRuler:
                case ActiveCanvasTool.ScaleCalibration2Pt:
                    {
                        var shape = _activeTool switch
                        {
                            ActiveCanvasTool.RoiEllipse => RoiShapeType.Ellipse,
                            ActiveCanvasTool.DistanceRuler => RoiShapeType.DistanceRuler,
                            ActiveCanvasTool.ScaleCalibration2Pt => RoiShapeType.DistanceRuler,
                            _ => RoiShapeType.Rectangle
                        };
                        string id = _activeTool == ActiveCanvasTool.ScaleCalibration2Pt ? "CAL" : NextRoiId(shape);
                        _inProgressRoi = new ClinicalRoi
                        {
                            Id = id,
                            Name = _activeTool == ActiveCanvasTool.ScaleCalibration2Pt ? "Maßstab-Kalibrierung" : DefaultRoiName(shape, id),
                            ShapeType = shape,
                            ColorHex = _activeTool == ActiveCanvasTool.ScaleCalibration2Pt ? "#10B981" : PickNextRoiColor(),
                            Points = new List<RoiPoint> { new(imgPt.X, imgPt.Y), new(imgPt.X, imgPt.Y) }
                        };
                        _isDraggingRoiShape = true;
                        canvas.CaptureMouse();
                        RedrawInteractiveOverlays();
                        return true;
                    }

                case ActiveCanvasTool.RoiFreehand:
                    {
                        string id = NextRoiId(RoiShapeType.Freehand);
                        _inProgressRoi = new ClinicalRoi
                        {
                            Id = id,
                            Name = DefaultRoiName(RoiShapeType.Freehand, id),
                            ShapeType = RoiShapeType.Freehand,
                            ColorHex = PickNextRoiColor(),
                            Points = new List<RoiPoint> { new(imgPt.X, imgPt.Y) }
                        };
                        _isDraggingRoiShape = true;
                        canvas.CaptureMouse();
                        RedrawInteractiveOverlays();
                        return true;
                    }

                case ActiveCanvasTool.RoiPolygon:
                case ActiveCanvasTool.Angle3Point:
                case ActiveCanvasTool.CobbAngle4Point:
                    {
                        var shape = _activeTool switch
                        {
                            ActiveCanvasTool.Angle3Point => RoiShapeType.Angle3Point,
                            ActiveCanvasTool.CobbAngle4Point => RoiShapeType.CobbAngle4Point,
                            _ => RoiShapeType.Polygon
                        };
                        string id = NextRoiId(shape);
                        _inProgressRoi = new ClinicalRoi
                        {
                            Id = id,
                            Name = DefaultRoiName(shape, id),
                            ShapeType = shape,
                            ColorHex = PickNextRoiColor(),
                            Points = new List<RoiPoint> { new(imgPt.X, imgPt.Y) }
                        };
                        _roiHoverPoint = imgPt;
                        RedrawInteractiveOverlays();
                        return true;
                    }
            }

            return false;
        }

        private bool HandleRoiMouseMove(Point imgPt)
        {
            if (_rawGrayPixels == null || _rawWidth <= 0 || _rawHeight <= 0)
                return false;

            if (_draggingRoiHandleIdx >= 0 && _selectedRoi != null)
            {
                ClinicalRoiService.MoveHandle(_selectedRoi, _draggingRoiHandleIdx, imgPt, _rawWidth, _rawHeight);
                ClinicalRoiService.UpdateAllRoiStatistics(_clinicalRois, _rawGrayPixels, _rawWidth, _rawHeight, _calibration);
                _roiDragMutated = true;
                RefreshSelectedRoiDetailsOnly();
                RedrawInteractiveOverlays();
                return true;
            }

            if (_isMovingRoiBody && _selectedRoi != null)
            {
                double dx = imgPt.X - _roiDragLastImgPt.X;
                double dy = imgPt.Y - _roiDragLastImgPt.Y;
                _roiDragLastImgPt = imgPt;
                ClinicalRoiService.TranslateRoi(_selectedRoi, dx, dy, _rawWidth, _rawHeight);
                ClinicalRoiService.UpdateAllRoiStatistics(_clinicalRois, _rawGrayPixels, _rawWidth, _rawHeight, _calibration);
                _roiDragMutated = true;
                RefreshSelectedRoiDetailsOnly();
                RedrawInteractiveOverlays();
                return true;
            }

            if (_isDraggingRoiShape && _inProgressRoi != null)
            {
                if (_inProgressRoi.ShapeType == RoiShapeType.Freehand)
                {
                    var last = _inProgressRoi.Points[_inProgressRoi.Points.Count - 1];
                    double dist = Math.Sqrt(Math.Pow(imgPt.X - last.X, 2) + Math.Pow(imgPt.Y - last.Y, 2));
                    if (dist >= 3.0)
                    {
                        _inProgressRoi.Points.Add(new RoiPoint(imgPt.X, imgPt.Y));
                    }
                }
                else if (_inProgressRoi.Points.Count >= 2)
                {
                    _inProgressRoi.Points[1] = new RoiPoint(imgPt.X, imgPt.Y);
                }

                _inProgressRoi.Stats = ClinicalRoiService.ComputeStatistics(_inProgressRoi, _rawGrayPixels, _rawWidth, _rawHeight, _calibration);
                _roiHoverPoint = imgPt;
                RedrawInteractiveOverlays();
                return true;
            }

            if (_inProgressRoi != null &&
                (_inProgressRoi.ShapeType == RoiShapeType.Polygon ||
                 _inProgressRoi.ShapeType == RoiShapeType.Angle3Point ||
                 _inProgressRoi.ShapeType == RoiShapeType.CobbAngle4Point))
            {
                _roiHoverPoint = imgPt;
                RedrawInteractiveOverlays();
                return true;
            }

            return false;
        }

        private bool HandleRoiMouseUp(Grid canvas)
        {
            if (_draggingRoiHandleIdx >= 0 || _isMovingRoiBody)
            {
                _draggingRoiHandleIdx = -1;
                _isMovingRoiBody = false;
                canvas.ReleaseMouseCapture();
                if (_roiDragMutated)
                {
                    RecomputeAllRoisAndRefreshUi();
                    SaveCurrentStudyAnnotations();
                }
                return true;
            }

            if (_isDraggingRoiShape && _inProgressRoi != null)
            {
                _isDraggingRoiShape = false;
                canvas.ReleaseMouseCapture();

                bool validSize = false;
                if (_inProgressRoi.ShapeType == RoiShapeType.Freehand)
                {
                    validSize = _inProgressRoi.Points.Count >= 5;
                }
                else if (_inProgressRoi.Points.Count >= 2)
                {
                    double dx = _inProgressRoi.Points[1].X - _inProgressRoi.Points[0].X;
                    double dy = _inProgressRoi.Points[1].Y - _inProgressRoi.Points[0].Y;
                    if (_inProgressRoi.ShapeType == RoiShapeType.DistanceRuler)
                    {
                        validSize = Math.Sqrt(dx * dx + dy * dy) >= 6.0;
                    }
                    else
                    {
                        validSize = Math.Abs(dx) >= 6.0 && Math.Abs(dy) >= 6.0;
                    }
                }

                if (validSize)
                {
                    if (_activeTool == ActiveCanvasTool.ScaleCalibration2Pt)
                    {
                        CompleteTwoPointScaleCalibration();
                    }
                    else
                    {
                        CompleteInProgressRoi();
                    }
                }
                else
                {
                    _inProgressRoi = null;
                    _roiHoverPoint = null;
                    RedrawInteractiveOverlays();
                }
                return true;
            }

            return false;
        }

        private void CompleteInProgressRoi()
        {
            if (_inProgressRoi == null || _rawGrayPixels == null || _rawWidth <= 0 || _rawHeight <= 0)
            {
                _inProgressRoi = null;
                _roiHoverPoint = null;
                return;
            }

            PushUndoSnapshot($"ROI '{_inProgressRoi.Name}' hinzugefügt");
            var created = _inProgressRoi;
            _inProgressRoi = null;
            _roiHoverPoint = null;

            _clinicalRois.Add(created);
            RecomputeAllRoisAndRefreshUi();
            SelectRoi(created);
            SelectInspectorTab(TabRoiMeasurements);
            SaveCurrentStudyAnnotations();

            if (StatusText != null)
            {
                StatusText.Text = $"{created.Name} ({created.DisplayType}) erfasst: {created.DisplayTMean} | {created.DisplayGeometry}";
            }
        }

        private void CompleteTwoPointScaleCalibration()
        {
            if (_inProgressRoi == null || _inProgressRoi.Points.Count < 2)
            {
                _inProgressRoi = null;
                return;
            }

            var p1 = _inProgressRoi.Points[0];
            var p2 = _inProgressRoi.Points[1];
            double distPx = Math.Sqrt(Math.Pow(p2.X - p1.X, 2) + Math.Pow(p2.Y - p1.Y, 2));
            _inProgressRoi = null;
            _roiHoverPoint = null;
            RedrawInteractiveOverlays();

            if (distPx < 5.0)
            {
                ShowToast("Kalibrierstrecke zu kurz — bitte mindestens 5 Pixel im Bild ziehen.", "warning");
                return;
            }

            double? knownMm = ShowKnownLengthPromptDialog(distPx);
            if (knownMm.HasValue && knownMm.Value > 0.1)
            {
                PushUndoSnapshot("2-Punkt-Maßstabskalibrierung");
                _calibration.PixelPitchMm = Math.Clamp(knownMm.Value / distPx, 0.02, 20.0);
                _calibration.IsSpatiallyCalibrated = true;

                RecomputeAllRoisAndRefreshUi();
                UpdateDynamicScaleBar();
                UpdateClinicalOsd();
                UpdateLiveReportTab();
                SaveCurrentStudyAnnotations();
                _dbService?.LogAuditAction("CALIBRATE_SCALE_2PT", $"2-Punkt-Kalibrierung: {knownMm.Value:F1} mm / {distPx:F1} px = {_calibration.PixelPitchMm:F3} mm/px");

                ShowToast($"Maßstab kalibriert: {_calibration.PixelPitchMm:F3} mm/px ({knownMm.Value:F1} mm).", "success");
            }

            if (RbToolPan != null) RbToolPan.IsChecked = true;
        }

        private double? ShowKnownLengthPromptDialog(double pixelDistance)
        {
            var dlg = new Window
            {
                Title = "2-Punkt Maßstabskalibrierung",
                Width = 390,
                Height = 220,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Background = SafeFindBrush("AppBgBrush", Brushes.WhiteSmoke)
            };

            var root = new Grid { Margin = new Thickness(16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var header = new TextBlock
            {
                Text = $"Gemessene Strecke im Bild: {pixelDistance:F1} px",
                FontWeight = FontWeights.Bold,
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 6)
            };
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            var desc = new TextBlock
            {
                Text = "Geben Sie die reale Referenzlänge dieser Strecke in Millimetern (mm) ein:",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11.5,
                Foreground = SafeFindBrush("TextSecondaryBrush", Brushes.DimGray),
                Margin = new Thickness(0, 0, 0, 10)
            };
            Grid.SetRow(desc, 1);
            root.Children.Add(desc);

            var inputBox = new TextBox
            {
                Text = "50.0",
                Height = 32,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Top
            };
            Grid.SetRow(inputBox, 2);
            root.Children.Add(inputBox);

            double? resultMm = null;
            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var btnCancel = new Button { Content = "Abbrechen", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 6, 0), IsCancel = true };
            var btnOk = new Button { Content = "Übernehmen", Padding = new Thickness(14, 5, 14, 5), IsDefault = true };
            if (TryFindResource("VoicemodPrimaryButtonStyle") is Style primStyle) btnOk.Style = primStyle;

            btnOk.Click += (_, _) =>
            {
                string raw = (inputBox.Text ?? string.Empty).Trim().Replace(',', '.');
                if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double mm) && mm > 0.1 && mm <= 5000.0)
                {
                    resultMm = mm;
                    dlg.DialogResult = true;
                }
                else
                {
                    inputBox.BorderBrush = SafeFindBrush("CriticalBrush", Brushes.Red);
                }
            };
            btnCancel.Click += (_, _) => dlg.DialogResult = false;

            btnRow.Children.Add(btnCancel);
            btnRow.Children.Add(btnOk);
            Grid.SetRow(btnRow, 3);
            root.Children.Add(btnRow);

            dlg.Content = root;
            inputBox.Focus();
            inputBox.SelectAll();
            return dlg.ShowDialog() == true ? resultMm : null;
        }

        private void AddSpotProbeAsRoi(Point imgPt)
        {
            if (_rawGrayPixels == null || _rawWidth <= 0 || _rawHeight <= 0) return;
            PushUndoSnapshot("Spot-Messsonde hinzugefügt");

            string id = NextRoiId(RoiShapeType.SpotKernel);
            var spot = new ClinicalRoi
            {
                Id = id,
                Name = $"Messpunkt {id}",
                ShapeType = RoiShapeType.SpotKernel,
                KernelRadiusPx = 4.0,
                ColorHex = PickNextRoiColor(),
                Points = new List<RoiPoint> { new(imgPt.X, imgPt.Y) }
            };
            _clinicalRois.Add(spot);
            RecomputeAllRoisAndRefreshUi();
            SelectRoi(spot);
            SaveCurrentStudyAnnotations();
        }

        private void CompleteOrCancelInProgressRoi(bool complete)
        {
            if (_inProgressRoi == null) return;

            if (complete && _inProgressRoi.ShapeType == RoiShapeType.Polygon && _inProgressRoi.Points.Count >= 3)
            {
                CompleteInProgressRoi();
                return;
            }

            _inProgressRoi = null;
            _roiHoverPoint = null;
            _isDraggingRoiShape = false;
            RedrawInteractiveOverlays();
            if (StatusText != null) StatusText.Text = "Zeichnen abgebrochen.";
        }

        private void RecomputeAllRoisAndRefreshUi()
        {
            if (_rawGrayPixels != null && _rawWidth > 0 && _rawHeight > 0)
            {
                ClinicalRoiService.UpdateAllRoiStatistics(_clinicalRois, _rawGrayPixels, _rawWidth, _rawHeight, _calibration);
            }

            RefreshRoiGridAndInspector();
            UpdateLiveReportTab();
            UpdateClinicalOsd();
            RefreshClinicalAlerts();
        }

        private void RefreshRoiGridAndInspector()
        {
            if (GridRois == null) return;

            _isSyncingRoiUi = true;
            try
            {
                var prevSel = _selectedRoi;
                GridRois.ItemsSource = null;
                GridRois.ItemsSource = _clinicalRois;
                if (prevSel != null && _clinicalRois.Contains(prevSel))
                {
                    GridRois.SelectedItem = prevSel;
                }

                if (TxtRoiTotalBadge != null)
                {
                    int alarms = _clinicalRois.Count(r => r.Stats.IsArmstrongPositive);
                    TxtRoiTotalBadge.Text = alarms > 0
                        ? $"{_clinicalRois.Count} Objekte ({alarms} Armstrong-Alarm)"
                        : $"{_clinicalRois.Count} Objekte";
                    TxtRoiTotalBadge.Foreground = alarms > 0
                        ? SafeFindBrush("CriticalBrush", Brushes.Red)
                        : SafeFindBrush("TextSecondaryBrush", Brushes.SlateGray);
                }

                // Populate inter-ROI comparator dropdowns
                var measRois = _clinicalRois.Where(r => r.Stats.PixelCount > 0).ToList();
                var prevA = ComboCompareRoiA?.SelectedItem as ClinicalRoi;
                var prevB = ComboCompareRoiB?.SelectedItem as ClinicalRoi;

                if (ComboCompareRoiA != null)
                {
                    ComboCompareRoiA.ItemsSource = measRois;
                    if (prevA != null && measRois.Contains(prevA)) ComboCompareRoiA.SelectedItem = prevA;
                    else if (measRois.Count >= 1) ComboCompareRoiA.SelectedIndex = 0;
                }
                if (ComboCompareRoiB != null)
                {
                    ComboCompareRoiB.ItemsSource = measRois;
                    if (prevB != null && measRois.Contains(prevB)) ComboCompareRoiB.SelectedItem = prevB;
                    else if (measRois.Count >= 2) ComboCompareRoiB.SelectedIndex = 1;
                }

                RefreshSelectedRoiDetailsOnly();
                UpdateInterRoiComparePanel();
            }
            finally
            {
                _isSyncingRoiUi = false;
            }
        }

        private void RefreshSelectedRoiDetailsOnly()
        {
            if (TxtSelectedRoiStats == null || TxtSelectedRoiName == null) return;

            bool prevSync = _isSyncingRoiUi;
            _isSyncingRoiUi = true;
            try
            {
                if (_selectedRoi == null)
                {
                    TxtSelectedRoiName.Text = "";
                    TxtSelectedRoiName.IsEnabled = false;
                    if (TxtSelectedRoiNotes != null) { TxtSelectedRoiNotes.Text = ""; TxtSelectedRoiNotes.IsEnabled = false; }
                    if (ChkSelectedRoiVisible != null) ChkSelectedRoiVisible.IsChecked = true;
                    if (ChkSelectedRoiReport != null) ChkSelectedRoiReport.IsChecked = true;
                    TxtSelectedRoiStats.Text = "Zeichnen oder wählen Sie eine ROI im Bild zur quantitativen Statistik (Min/Max/Mean/Median/MAD, Fläche mm²).";
                    return;
                }

                var s = _selectedRoi.Stats;
                TxtSelectedRoiName.IsEnabled = true;
                TxtSelectedRoiName.Text = _selectedRoi.Name;
                if (TxtSelectedRoiNotes != null)
                {
                    TxtSelectedRoiNotes.IsEnabled = true;
                    TxtSelectedRoiNotes.Text = _selectedRoi.Notes;
                }
                if (ChkSelectedRoiVisible != null) ChkSelectedRoiVisible.IsChecked = _selectedRoi.IsVisible;
                if (ChkSelectedRoiReport != null) ChkSelectedRoiReport.IsChecked = _selectedRoi.IncludedInReport;

                string pairing = !string.IsNullOrWhiteSpace(_selectedRoi.PairedRoiId)
                    ? $"\nPaar-Vergleich ({_selectedRoi.PairedRoiId}): ΔMean {s.DisplayDelta} · {(s.IsArmstrongPositive ? "ARMSTRONG ALARM (>= 2,2 K)" : "Symmetrisch (< 2,2 K)")}"
                    : "";

                if (s.PixelCount > 0)
                {
                    TxtSelectedRoiStats.Text =
                        $"Typ: {_selectedRoi.DisplayType} | Geometrie: {s.DisplayGeometry}\n" +
                        $"T_mean: {s.TMeanC:F2} °C | Median: {s.TMedianC:F2} °C | MAD: ±{s.MadC:F2} K | StdAbw: ±{s.StdDevC:F2} K\n" +
                        $"T_min: {s.TMinC:F1} °C ({s.MinX},{s.MinY}) | T_max: {s.TMaxC:F1} °C ({s.PeakX},{s.PeakY}) | P10–P90: {s.P10C:F1}–{s.P90C:F1} °C\n" +
                        $"Pixel: {s.PixelCount:N0} px | Fläche: {s.AreaMm2:F1} mm² ({s.AreaCm2:F2} cm²) | Umfang: {s.PerimeterMm:F1} mm{pairing}";
                }
                else
                {
                    TxtSelectedRoiStats.Text = $"Typ: {_selectedRoi.DisplayType} | Messwert: {s.DisplayGeometry}{pairing}";
                }
            }
            finally
            {
                _isSyncingRoiUi = prevSync;
            }
        }

        private void SelectRoi(ClinicalRoi? roi)
        {
            _selectedRoi = roi;
            if (GridRois != null && !_isSyncingRoiUi)
            {
                _isSyncingRoiUi = true;
                GridRois.SelectedItem = roi;
                _isSyncingRoiUi = false;
            }
            RefreshSelectedRoiDetailsOnly();
            RedrawInteractiveOverlays();
        }

        private void DeleteSelectedRoi()
        {
            if (_selectedRoi == null) return;
            PushUndoSnapshot($"ROI '{_selectedRoi.Name}' gelöscht");

            string deletedId = _selectedRoi.Id;
            _clinicalRois.Remove(_selectedRoi);
            foreach (var r in _clinicalRois)
            {
                if (r.PairedRoiId == deletedId)
                {
                    r.PairedRoiId = null;
                    r.Stats.PairedDeltaMeanK = null;
                    r.Stats.PairedDeltaMaxK = null;
                    r.Stats.IsArmstrongPositive = false;
                }
            }
            _selectedRoi = _clinicalRois.LastOrDefault();
            RecomputeAllRoisAndRefreshUi();
            RedrawInteractiveOverlays();
            SaveCurrentStudyAnnotations();
        }

        private void ClearAllClinicalRois()
        {
            if (_clinicalRois.Count == 0) return;
            PushUndoSnapshot("Alle ROIs gelöscht");
            _clinicalRois.Clear();
            _selectedRoi = null;
            _inProgressRoi = null;
            RecomputeAllRoisAndRefreshUi();
            RedrawInteractiveOverlays();
            SaveCurrentStudyAnnotations();
        }

        private void UpdateInterRoiComparePanel()
        {
            if (TxtRoiCompareResult == null || BorderRoiCompareBadge == null) return;
            if (ComboCompareRoiA?.SelectedItem is not ClinicalRoi a || ComboCompareRoiB?.SelectedItem is not ClinicalRoi b || ReferenceEquals(a, b))
            {
                TxtRoiCompareResult.Text = "Wählen Sie zwei unterschiedliche ROIs für den direkten ΔT-Vergleich.";
                BorderRoiCompareBadge.Background = new SolidColorBrush(Color.FromRgb(248, 250, 252));
                BorderRoiCompareBadge.BorderBrush = SafeFindBrush("BorderBrush", Brushes.LightGray);
                return;
            }

            var cmp = ClinicalRoiService.CompareRois(a, b);
            TxtRoiCompareResult.Text = cmp.ClinicalInterpretation;
            if (cmp.IsArmstrongPathologic)
            {
                BorderRoiCompareBadge.Background = SafeFindBrush("CriticalBgBrush", Brushes.MistyRose);
                BorderRoiCompareBadge.BorderBrush = SafeFindBrush("CriticalBrush", Brushes.Red);
            }
            else if (Math.Abs(cmp.DeltaMeanK) >= 1.5 || Math.Abs(cmp.DeltaMaxK) >= 1.5)
            {
                BorderRoiCompareBadge.Background = SafeFindBrush("WarningBgBrush", Brushes.LightYellow);
                BorderRoiCompareBadge.BorderBrush = SafeFindBrush("WarningBrush", Brushes.Orange);
            }
            else
            {
                BorderRoiCompareBadge.Background = SafeFindBrush("SuccessBgBrush", Brushes.Honeydew);
                BorderRoiCompareBadge.BorderBrush = SafeFindBrush("SuccessBrush", Brushes.Green);
            }
        }

        // =====================================================================
        // VECTOR OVERLAY RENDERER FOR CLINICAL ROIs & MEASUREMENTS
        // =====================================================================
        private void DrawAllClinicalRois(Canvas canvas)
        {
            if (canvas == null) return;

            foreach (var roi in _clinicalRois)
            {
                if (!roi.IsVisible || roi.Points.Count == 0) continue;
                bool isSelected = ReferenceEquals(roi, _selectedRoi);
                DrawSingleClinicalRoi(canvas, roi, isSelected, isPreview: false);
            }

            if (_inProgressRoi != null && _inProgressRoi.Points.Count > 0)
            {
                DrawSingleClinicalRoi(canvas, _inProgressRoi, isSelected: true, isPreview: true);
            }
        }

        private void DrawSingleClinicalRoi(Canvas canvas, ClinicalRoi roi, bool isSelected, bool isPreview)
        {
            Color baseColor = Color.FromRgb(2, 132, 199);
            try
            {
                string hex = roi.Stats.IsArmstrongPositive ? "#EF4444" : roi.ColorHex;
                if (ColorConverter.ConvertFromString(hex) is Color parsed)
                    baseColor = parsed;
            }
            catch { }

            var strokeBrush = new SolidColorBrush(baseColor);
            var fillBrush = new SolidColorBrush(Color.FromArgb(roi.Stats.IsArmstrongPositive ? (byte)42 : (byte)28, baseColor.R, baseColor.G, baseColor.B));
            double strokeWidth = isSelected ? 2.4 : 1.7;
            DoubleCollection? dash = roi.IsContralateralMirror || isPreview ? new DoubleCollection { 4, 3 } : null;

            Point anchor = roi.Points[0].WpfPoint;

            switch (roi.ShapeType)
            {
                case RoiShapeType.Rectangle:
                    if (roi.Points.Count >= 2)
                    {
                        double x0 = Math.Min(roi.Points[0].X, roi.Points[1].X);
                        double y0 = Math.Min(roi.Points[0].Y, roi.Points[1].Y);
                        double w = Math.Max(1, Math.Abs(roi.Points[1].X - roi.Points[0].X));
                        double h = Math.Max(1, Math.Abs(roi.Points[1].Y - roi.Points[0].Y));

                        var rect = new Rectangle
                        {
                            Width = w, Height = h, Stroke = strokeBrush, StrokeThickness = strokeWidth,
                            StrokeDashArray = dash, Fill = fillBrush
                        };
                        Canvas.SetLeft(rect, x0);
                        Canvas.SetTop(rect, y0);
                        canvas.Children.Add(rect);
                        anchor = new Point(x0, y0);
                    }
                    break;

                case RoiShapeType.Ellipse:
                    if (roi.Points.Count >= 2)
                    {
                        double x0 = Math.Min(roi.Points[0].X, roi.Points[1].X);
                        double y0 = Math.Min(roi.Points[0].Y, roi.Points[1].Y);
                        double w = Math.Max(1, Math.Abs(roi.Points[1].X - roi.Points[0].X));
                        double h = Math.Max(1, Math.Abs(roi.Points[1].Y - roi.Points[0].Y));

                        var ell = new Ellipse
                        {
                            Width = w, Height = h, Stroke = strokeBrush, StrokeThickness = strokeWidth,
                            StrokeDashArray = dash, Fill = fillBrush
                        };
                        Canvas.SetLeft(ell, x0);
                        Canvas.SetTop(ell, y0);
                        canvas.Children.Add(ell);
                        anchor = new Point(x0, y0);
                    }
                    break;

                case RoiShapeType.Polygon:
                case RoiShapeType.Freehand:
                    {
                        if (isPreview && roi.ShapeType == RoiShapeType.Polygon)
                        {
                            var polyLine = new Polyline { Stroke = strokeBrush, StrokeThickness = strokeWidth, StrokeDashArray = dash };
                            foreach (var pt in roi.Points) polyLine.Points.Add(pt.WpfPoint);
                            if (_roiHoverPoint.HasValue) polyLine.Points.Add(_roiHoverPoint.Value);
                            canvas.Children.Add(polyLine);
                        }
                        else
                        {
                            var poly = new Polygon
                            {
                                Stroke = strokeBrush, StrokeThickness = strokeWidth, StrokeDashArray = dash,
                                Fill = fillBrush, StrokeLineJoin = PenLineJoin.Round
                            };
                            foreach (var pt in roi.Points) poly.Points.Add(pt.WpfPoint);
                            canvas.Children.Add(poly);
                        }
                        anchor = new Point(roi.Points.Min(p => p.X), roi.Points.Min(p => p.Y));
                    }
                    break;

                case RoiShapeType.SpotKernel:
                    {
                        double r = Math.Max(4.0, roi.KernelRadiusPx);
                        var ell = new Ellipse
                        {
                            Width = r * 2, Height = r * 2, Stroke = strokeBrush, StrokeThickness = strokeWidth,
                            Fill = new SolidColorBrush(Color.FromArgb(65, baseColor.R, baseColor.G, baseColor.B))
                        };
                        Canvas.SetLeft(ell, roi.Points[0].X - r);
                        Canvas.SetTop(ell, roi.Points[0].Y - r);
                        canvas.Children.Add(ell);
                        anchor = new Point(roi.Points[0].X + r + 4, roi.Points[0].Y - 12);
                    }
                    break;

                case RoiShapeType.DistanceRuler:
                    if (roi.Points.Count >= 2)
                    {
                        var p1 = roi.Points[0].WpfPoint;
                        var p2 = roi.Points[1].WpfPoint;
                        canvas.Children.Add(new Line
                        {
                            X1 = p1.X, Y1 = p1.Y, X2 = p2.X, Y2 = p2.Y,
                            Stroke = strokeBrush, StrokeThickness = strokeWidth,
                            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
                        });
                        anchor = new Point((p1.X + p2.X) * 0.5, (p1.Y + p2.Y) * 0.5 - 16);
                    }
                    break;

                case RoiShapeType.Angle3Point:
                    {
                        var pts = roi.Points.Select(p => p.WpfPoint).ToList();
                        if (isPreview && _roiHoverPoint.HasValue && pts.Count < 3) pts.Add(_roiHoverPoint.Value);
                        for (int k = 0; k + 1 < pts.Count; k++)
                        {
                            canvas.Children.Add(new Line
                            {
                                X1 = pts[k].X, Y1 = pts[k].Y, X2 = pts[k + 1].X, Y2 = pts[k + 1].Y,
                                Stroke = strokeBrush, StrokeThickness = strokeWidth
                            });
                        }
                        if (pts.Count >= 2) anchor = new Point(pts[1].X + 10, pts[1].Y - 14);
                    }
                    break;

                case RoiShapeType.CobbAngle4Point:
                    {
                        var pts = roi.Points.Select(p => p.WpfPoint).ToList();
                        if (isPreview && _roiHoverPoint.HasValue && pts.Count < 4) pts.Add(_roiHoverPoint.Value);
                        if (pts.Count >= 2)
                        {
                            canvas.Children.Add(new Line { X1 = pts[0].X, Y1 = pts[0].Y, X2 = pts[1].X, Y2 = pts[1].Y, Stroke = strokeBrush, StrokeThickness = strokeWidth });
                        }
                        if (pts.Count >= 4)
                        {
                            canvas.Children.Add(new Line { X1 = pts[2].X, Y1 = pts[2].Y, X2 = pts[3].X, Y2 = pts[3].Y, Stroke = strokeBrush, StrokeThickness = strokeWidth });
                            anchor = new Point((pts[1].X + pts[3].X) * 0.5 + 8, (pts[1].Y + pts[3].Y) * 0.5 - 12);
                        }
                        else if (pts.Count >= 1)
                        {
                            anchor = pts[0];
                        }
                    }
                    break;
            }

            // Peak thermal marker inside area ROIs
            if (!isPreview && roi.Stats.PixelCount > 1 &&
                roi.ShapeType is RoiShapeType.Rectangle or RoiShapeType.Ellipse or RoiShapeType.Polygon or RoiShapeType.Freehand)
            {
                var pk = new Ellipse { Width = 6, Height = 6, Fill = Brushes.Red, Stroke = Brushes.White, StrokeThickness = 1 };
                Canvas.SetLeft(pk, roi.Stats.PeakX - 3);
                Canvas.SetTop(pk, roi.Stats.PeakY - 3);
                canvas.Children.Add(pk);
            }

            // Selected / preview handles
            if (isSelected || isPreview)
            {
                var handles = ClinicalRoiService.GetControlHandles(roi);
                foreach (var h in handles)
                {
                    var knob = new Rectangle
                    {
                        Width = 7, Height = 7, Fill = Brushes.White, Stroke = strokeBrush, StrokeThickness = 1.6,
                        RadiusX = 1.5, RadiusY = 1.5
                    };
                    Canvas.SetLeft(knob, h.X - 3.5);
                    Canvas.SetTop(knob, h.Y - 3.5);
                    canvas.Children.Add(knob);
                }
            }

            // Compact live telemetry label next to ROI
            string badgeText = BuildCanvasRoiBadgeText(roi, isPreview);
            if (!string.IsNullOrEmpty(badgeText))
            {
                var badge = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(228, 15, 23, 42)),
                    BorderBrush = strokeBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(5, 2, 5, 2)
                };
                badge.Child = new TextBlock
                {
                    Text = badgeText,
                    FontFamily = new FontFamily("Cascadia Mono, Consolas, Segoe UI"),
                    FontSize = 9,
                    FontWeight = FontWeights.Bold,
                    Foreground = roi.Stats.IsArmstrongPositive ? new SolidColorBrush(Color.FromRgb(254, 202, 202)) : Brushes.White
                };
                Canvas.SetLeft(badge, Math.Clamp(anchor.X, 4, Math.Max(4, _rawWidth - 150)));
                Canvas.SetTop(badge, Math.Max(4, anchor.Y - 22));
                canvas.Children.Add(badge);
            }
        }

        private static string BuildCanvasRoiBadgeText(ClinicalRoi roi, bool isPreview)
        {
            var s = roi.Stats;
            return roi.ShapeType switch
            {
                RoiShapeType.DistanceRuler => $"{roi.Id}: {s.LengthMm:F1} mm (Δ {s.TMaxC - s.TMinC:F1} K)",
                RoiShapeType.Angle3Point => isPreview ? $"{roi.Id}: Punkt {roi.Points.Count}/3" : $"{roi.Id}: {s.AngleDegrees:F1}°",
                RoiShapeType.CobbAngle4Point => isPreview ? $"{roi.Id}: Punkt {roi.Points.Count}/4" : $"{roi.Id}: Cobb {s.AngleDegrees:F1}°",
                RoiShapeType.SpotKernel => $"{roi.Id}: {s.TMeanC:F1} °C",
                _ => s.PixelCount > 0
                    ? (s.PairedDeltaMeanK.HasValue
                        ? $"{roi.Id}: Ø {s.TMeanC:F1}°C · Δ {s.PairedDeltaMeanK.Value:+0.0;-0.0}K{(s.IsArmstrongPositive ? "!" : "")}"
                        : $"{roi.Id}: Ø {s.TMeanC:F1}°C (Max {s.TMaxC:F1}°)")
                    : $"{roi.Id}..."
            };
        }

        // =====================================================================
        // TAB EVENTS & BUTTON HANDLERS (TabRoiMeasurements + Dock Mirror)
        // =====================================================================
        private void BtnQuickToolRect_Click(object sender, RoutedEventArgs e) { if (RbToolRoiRect != null) RbToolRoiRect.IsChecked = true; }
        private void BtnQuickToolEllipse_Click(object sender, RoutedEventArgs e) { if (RbToolRoiEllipse != null) RbToolRoiEllipse.IsChecked = true; }
        private void BtnQuickToolPolygon_Click(object sender, RoutedEventArgs e) { if (RbToolRoiPolygon != null) RbToolRoiPolygon.IsChecked = true; }
        private void BtnQuickToolRuler_Click(object sender, RoutedEventArgs e) { if (RbToolRuler != null) RbToolRuler.IsChecked = true; }
        private void BtnQuickToolCobb_Click(object sender, RoutedEventArgs e) { if (RbToolCobb != null) RbToolCobb.IsChecked = true; }

        private void BtnMirrorSelectedRoi_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedRoi == null || _rawGrayPixels == null || _rawWidth <= 0)
            {
                ShowToast("Bitte zuerst eine ROI zeichnen oder in der Tabelle auswählen.", "info");
                return;
            }

            PushUndoSnapshot($"Spiegel-ROI für '{_selectedRoi.Name}'");
            string mirrorId = NextRoiId(_selectedRoi.ShapeType);
            string colorHex = PickNextRoiColor();
            var mirror = ClinicalRoiService.CreateContralateralMirror(_selectedRoi, _rawWidth, null, mirrorId, colorHex);
            _clinicalRois.Add(mirror);
            RecomputeAllRoisAndRefreshUi();
            SelectRoi(mirror);
            SelectInspectorTab(TabRoiMeasurements);
            SaveCurrentStudyAnnotations();

            string msg = mirror.Stats.IsArmstrongPositive
                ? $"ARMSTRONG-ALARM nach Spiegelung: ΔT = {mirror.Stats.DisplayDelta} (≥ 2,2 K)!"
                : $"Kontralaterale Spiegel-ROI erstellt ({mirror.Name}, ΔT = {mirror.Stats.DisplayDelta}).";
            ShowToast(msg, mirror.Stats.IsArmstrongPositive ? "warning" : "success");
        }

        private void BtnDeleteSelectedRoi_Click(object sender, RoutedEventArgs e) => DeleteSelectedRoi();
        private void BtnClearAllRois_Click(object sender, RoutedEventArgs e) => ClearAllClinicalRois();

        private void BtnExportRoisCsv_Click(object sender, RoutedEventArgs e)
        {
            if (_clinicalRois.Count == 0)
            {
                ShowToast("Keine ROIs oder Messungen zum Exportieren vorhanden.", "info");
                return;
            }

            var dlg = new SaveFileDialog
            {
                Filter = "CSV Tabelle (*.csv)|*.csv",
                FileName = $"Ignite_ROIs_{_activePatientId}_{DateTime.Now:yyyyMMdd_HHmm}.csv",
                Title = "Klinische ROIs & Messungen exportieren"
            };
            if (dlg.ShowDialog() == true)
            {
                ClinicalRoiService.ExportRoisToCsv(_clinicalRois, dlg.FileName, _activePatientProfile, _calibration);
                _dbService?.LogAuditAction("EXPORT_ROIS_CSV", $"{_clinicalRois.Count} ROIs exportiert nach {dlg.FileName}");
                ShowToast($"{_clinicalRois.Count} ROIs nach {System.IO.Path.GetFileName(dlg.FileName)} exportiert.", "success");
            }
        }

        private void GridRois_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isSyncingRoiUi) return;
            SelectRoi(GridRois?.SelectedItem as ClinicalRoi);
        }

        private void TxtSelectedRoiMeta_LostFocus(object sender, RoutedEventArgs e)
        {
            if (_isSyncingRoiUi || _selectedRoi == null) return;
            _selectedRoi.Name = string.IsNullOrWhiteSpace(TxtSelectedRoiName?.Text) ? _selectedRoi.Name : TxtSelectedRoiName.Text.Trim();
            _selectedRoi.Notes = TxtSelectedRoiNotes?.Text ?? string.Empty;
            RefreshRoiGridAndInspector();
            UpdateLiveReportTab();
            RedrawInteractiveOverlays();
            SaveCurrentStudyAnnotations();
        }

        private void ChkSelectedRoiOption_Click(object sender, RoutedEventArgs e)
        {
            if (_isSyncingRoiUi || _selectedRoi == null) return;
            _selectedRoi.IsVisible = ChkSelectedRoiVisible?.IsChecked == true;
            _selectedRoi.IncludedInReport = ChkSelectedRoiReport?.IsChecked == true;
            UpdateLiveReportTab();
            RedrawInteractiveOverlays();
            SaveCurrentStudyAnnotations();
        }

        private void ComboCompareRoi_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isSyncingRoiUi) return;
            UpdateInterRoiComparePanel();
        }
    }
}
