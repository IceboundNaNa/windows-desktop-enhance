using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DesktopRightAlign.Models;
using DesktopRightAlign.Services;

namespace DesktopRightAlign
{
    public partial class ZoneEditorWindow : Window
    {
        private readonly ExclusionZone _editingZone;
        private readonly int _existingCount;
        private string _ratioKey;
        private double _ratioValue;

        private double _normLeft = 0.78;
        private double _normTop = 0.08;
        private double _normWidth = 0.20;
        private double _normHeight = 0.35;

        private bool _isUpdating;
        private bool _isDragging;
        private Point _dragStart;
        private Rect _frameRect;

        public ExclusionZone ResultZone { get; private set; }

        public ZoneEditorWindow(string initialRatioKey, double initialRatioValue, ExclusionZone editingZone, int existingCount)
        {
            InitializeComponent();
            _editingZone = editingZone;
            _existingCount = existingCount;

            _ratioKey = string.IsNullOrEmpty(initialRatioKey) ? "16:9" : initialRatioKey;
            _ratioValue = initialRatioValue > 0 ? initialRatioValue : 16.0 / 9.0;

            string initNormKey;
            double initNormVal;
            if (AspectRatioHelper.TryParseKey(_ratioKey, out initNormKey, out initNormVal))
            {
                _ratioKey = initNormKey;
                if (_ratioValue <= 0) _ratioValue = initNormVal;
            }

            if (editingZone != null)
            {
                if (!string.IsNullOrEmpty(editingZone.AspectRatioKey))
                {
                    string editNormKey;
                    double editNormVal;
                    if (AspectRatioHelper.TryParseKey(editingZone.AspectRatioKey, out editNormKey, out editNormVal))
                    {
                        _ratioKey = editNormKey;
                        _ratioValue = editingZone.AspectRatioValue > 0 ? editingZone.AspectRatioValue : editNormVal;
                    }
                    else
                    {
                        _ratioKey = editingZone.AspectRatioKey;
                    }
                }
                if (editingZone.AspectRatioValue > 0) _ratioValue = editingZone.AspectRatioValue;
                if (editingZone.NormWidth > 0 && editingZone.NormHeight > 0)
                {
                    _normLeft = editingZone.NormLeft;
                    _normTop = editingZone.NormTop;
                    _normWidth = editingZone.NormWidth;
                    _normHeight = editingZone.NormHeight;
                }
                else if (editingZone.ReferenceWorkWidth > 0 && editingZone.ReferenceWorkHeight > 0)
                {
                    _normLeft = Math.Max(0, Math.Min(1, (double)(editingZone.Left - editingZone.ReferenceWorkLeft) / editingZone.ReferenceWorkWidth));
                    _normTop = Math.Max(0, Math.Min(1, (double)(editingZone.Top - editingZone.ReferenceWorkTop) / editingZone.ReferenceWorkHeight));
                    _normWidth = Math.Max(0.02, Math.Min(1, (double)editingZone.Width / editingZone.ReferenceWorkWidth));
                    _normHeight = Math.Max(0.02, Math.Min(1, (double)editingZone.Height / editingZone.ReferenceWorkHeight));
                }
            }

            ApplyLocalization();
            _isUpdating = true;
            TxtCustomRatio.Text = _ratioKey;
            SyncPercentTextBoxes();
            _isUpdating = false;
        }

        private void ApplyLocalization()
        {
            Title = LocalizationService.T("ZoneEditorTitle");
            LblDialogTitle.Text = LocalizationService.T("ZoneEditorTitle");
            LblPickRatio.Text = LocalizationService.T("ZoneEditorPickRatio");
            LblCustomRatio.Text = LocalizationService.T("ZoneEditorCustom");
            LblDragHint.Text = LocalizationService.T("ZoneEditorHint");
            LblPctLeft.Text = LocalizationService.T("ZoneEditorLeft");
            LblPctTop.Text = LocalizationService.T("ZoneEditorTop");
            LblPctWidth.Text = LocalizationService.T("ZoneEditorWidth");
            LblPctHeight.Text = LocalizationService.T("ZoneEditorHeight");
            BtnCancel.Content = LocalizationService.T("BtnCancel");
            BtnSave.Content = LocalizationService.T("BtnSave");
        }

        private void EditorClipGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (EditorClipGrid.ActualWidth > 0 && EditorClipGrid.ActualHeight > 0)
            {
                EditorClipGrid.Clip = new RectangleGeometry(
                    new Rect(0, 0, EditorClipGrid.ActualWidth, EditorClipGrid.ActualHeight), 15, 15);
            }
        }

        private void RatioPreset_Checked(object sender, RoutedEventArgs e)
        {
            if (_isUpdating) return;
            RadioButton rb = sender as RadioButton;
            if (rb == null || rb.Tag == null) return;

            string key;
            double val;
            if (AspectRatioHelper.TryParseKey(rb.Tag.ToString(), out key, out val))
            {
                _ratioKey = key;
                _ratioValue = val;
                _isUpdating = true;
                TxtCustomRatio.Text = key;
                _isUpdating = false;
                RenderDrawCanvas();
            }
        }

        private void TxtCustomRatio_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_isUpdating) return;
            string key;
            double val;
            if (AspectRatioHelper.TryParseKey(TxtCustomRatio.Text, out key, out val))
            {
                _ratioKey = key;
                _ratioValue = val;
                RenderDrawCanvas();
            }
        }

        private void PctText_Changed(object sender, TextChangedEventArgs e)
        {
            if (_isUpdating) return;
            double l, t, w, h;
            if (double.TryParse(TxtPctLeft.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out l) &&
                double.TryParse(TxtPctTop.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out t) &&
                double.TryParse(TxtPctWidth.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out w) &&
                double.TryParse(TxtPctHeight.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out h))
            {
                _normLeft = Math.Max(0.0, Math.Min(0.98, l / 100.0));
                _normTop = Math.Max(0.0, Math.Min(0.98, t / 100.0));
                _normWidth = Math.Max(0.02, Math.Min(1.0 - _normLeft, w / 100.0));
                _normHeight = Math.Max(0.02, Math.Min(1.0 - _normTop, h / 100.0));
                RenderDrawCanvas();
            }
        }

        private void SyncPercentTextBoxes()
        {
            TxtPctLeft.Text = ((int)Math.Round(_normLeft * 100.0)).ToString(CultureInfo.InvariantCulture);
            TxtPctTop.Text = ((int)Math.Round(_normTop * 100.0)).ToString(CultureInfo.InvariantCulture);
            TxtPctWidth.Text = ((int)Math.Round(_normWidth * 100.0)).ToString(CultureInfo.InvariantCulture);
            TxtPctHeight.Text = ((int)Math.Round(_normHeight * 100.0)).ToString(CultureInfo.InvariantCulture);
        }

        private void DrawCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            RenderDrawCanvas();
        }

        private void RenderDrawCanvas()
        {
            if (DrawCanvas == null) return;
            DrawCanvas.Children.Clear();

            double cw = DrawCanvas.ActualWidth;
            double ch = DrawCanvas.ActualHeight;
            if (cw < 20 || ch < 20) return;

            double pad = 10;
            double availW = cw - pad * 2;
            double availH = ch - pad * 2;

            double r = _ratioValue > 0 ? _ratioValue : (16.0 / 9.0);
            double frameW, frameH;
            if (availW / availH > r)
            {
                frameH = availH;
                frameW = frameH * r;
            }
            else
            {
                frameW = availW;
                frameH = frameW / r;
            }

            double fx = (cw - frameW) / 2.0;
            double fy = (ch - frameH) / 2.0;
            _frameRect = new Rect(fx, fy, frameW, frameH);

            Border frame = new Border
            {
                Width = frameW,
                Height = frameH,
                CornerRadius = new CornerRadius(4),
                Background = (Brush)FindResource("WindowBgBrush"),
                BorderBrush = (Brush)FindResource("BorderBrushStrong"),
                BorderThickness = new Thickness(1)
            };
            Canvas.SetLeft(frame, fx);
            Canvas.SetTop(frame, fy);
            DrawCanvas.Children.Add(frame);

            TextBlock ratioLabel = new TextBlock
            {
                Text = _ratioKey,
                FontSize = 11,
                Foreground = (Brush)FindResource("TextSecondaryBrush"),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(ratioLabel, fx + 8);
            Canvas.SetTop(ratioLabel, fy + 6);
            DrawCanvas.Children.Add(ratioLabel);

            Border zoneRect = new Border
            {
                Width = Math.Max(4, _normWidth * frameW),
                Height = Math.Max(4, _normHeight * frameH),
                Background = new SolidColorBrush(Color.FromArgb(70, 232, 17, 35)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(220, 255, 95, 95)),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(3),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(zoneRect, fx + _normLeft * frameW);
            Canvas.SetTop(zoneRect, fy + _normTop * frameH);
            DrawCanvas.Children.Add(zoneRect);
        }

        private void DrawCanvas_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_frameRect.Width <= 0 || _frameRect.Height <= 0) return;
            _isDragging = true;
            _dragStart = ClampToFrame(e.GetPosition(DrawCanvas));
            DrawCanvas.CaptureMouse();
        }

        private void DrawCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDragging) return;
            UpdateDragSelection(e.GetPosition(DrawCanvas));
        }

        private void DrawCanvas_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDragging) return;
            _isDragging = false;
            DrawCanvas.ReleaseMouseCapture();
            UpdateDragSelection(e.GetPosition(DrawCanvas));
        }

        private Point ClampToFrame(Point p)
        {
            double x = Math.Max(_frameRect.Left, Math.Min(_frameRect.Right, p.X));
            double y = Math.Max(_frameRect.Top, Math.Min(_frameRect.Bottom, p.Y));
            return new Point(x, y);
        }

        private void UpdateDragSelection(Point raw)
        {
            Point cur = ClampToFrame(raw);
            double x = Math.Min(_dragStart.X, cur.X);
            double y = Math.Min(_dragStart.Y, cur.Y);
            double w = Math.Abs(cur.X - _dragStart.X);
            double h = Math.Abs(cur.Y - _dragStart.Y);

            if (w < 6 || h < 6) return;

            _normLeft = (x - _frameRect.Left) / _frameRect.Width;
            _normTop = (y - _frameRect.Top) / _frameRect.Height;
            _normWidth = Math.Max(0.02, w / _frameRect.Width);
            _normHeight = Math.Max(0.02, h / _frameRect.Height);

            _isUpdating = true;
            SyncPercentTextBoxes();
            _isUpdating = false;
            RenderDrawCanvas();
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            string key;
            double val;
            if (AspectRatioHelper.TryParseKey(TxtCustomRatio.Text, out key, out val))
            {
                _ratioKey = key;
                _ratioValue = val;
            }

            // Compute a representative reference work area for the target ratio so pixel displays stay meaningful
            int refH = 1000;
            int refW = Math.Max(200, (int)Math.Round(refH * _ratioValue));

            ResultZone = new ExclusionZone
            {
                Id = _editingZone != null ? _editingZone.Id : Guid.NewGuid().ToString("N"),
                Name = _editingZone != null ? _editingZone.Name : LocalizationService.F("ZoneNamePrefix", _existingCount + 1),
                AspectRatioKey = _ratioKey,
                AspectRatioValue = _ratioValue,
                ReferenceMonitorWidth = refW,
                ReferenceMonitorHeight = refH,
                ReferenceWorkLeft = 0,
                ReferenceWorkTop = 0,
                ReferenceWorkWidth = refW,
                ReferenceWorkHeight = refH,
                Left = (int)Math.Round(_normLeft * refW),
                Top = (int)Math.Round(_normTop * refH),
                Width = Math.Max(16, (int)Math.Round(_normWidth * refW)),
                Height = Math.Max(16, (int)Math.Round(_normHeight * refH)),
                NormLeft = _normLeft,
                NormTop = _normTop,
                NormWidth = _normWidth,
                NormHeight = _normHeight,
                Enabled = _editingZone != null ? _editingZone.Enabled : true
            };

            DialogResult = true;
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
