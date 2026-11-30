using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DesktopRightAlign.Models;
using DesktopRightAlign.Native;
using DesktopRightAlign.Services;

namespace DesktopRightAlign
{
    public partial class ZoneSelectorWindow : Window
    {
        private enum DragAction
        {
            None,
            NewDraw,
            Move,
            Left,
            Top,
            Right,
            Bottom,
            TopLeft,
            TopRight,
            BottomLeft,
            BottomRight
        }

        private readonly DesktopEnvironmentInfo _env;
        private readonly List<ExclusionZone> _existingZones;
        private readonly ExclusionZone _editingZone;
        private double _dpiScaleX = 1.0;
        private double _dpiScaleY = 1.0;

        private bool _isDragging;
        private DragAction _dragAction = DragAction.None;
        private Point _startDip;
        private Rect _editRect;
        private Rect _dragOriginRect;

        public ExclusionZone SelectedZone { get; private set; }

        public ZoneSelectorWindow(DesktopEnvironmentInfo env, List<ExclusionZone> existingZones, ExclusionZone editingZone)
        {
            InitializeComponent();
            _env = env;
            _existingZones = existingZones ?? new List<ExclusionZone>();
            _editingZone = editingZone;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            OverlayHintText.Text = _editingZone != null
                ? LocalizationService.F("OverlayEditHint", _editingZone.Name)
                : LocalizationService.T("OverlayHint");

            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                Win32Interop.SetWindowPos(
                    hwnd,
                    IntPtr.Zero,
                    _env.WorkAreaLeft,
                    _env.WorkAreaTop,
                    _env.WorkAreaWidth,
                    _env.WorkAreaHeight,
                    Win32Interop.SWP_NOZORDER);
                UpdateLayout();

                PresentationSource source = PresentationSource.FromVisual(this);
                if (source != null && source.CompositionTarget != null)
                {
                    _dpiScaleX = source.CompositionTarget.TransformToDevice.M11;
                    _dpiScaleY = source.CompositionTarget.TransformToDevice.M22;
                }
                else
                {
                    Win32Interop.GetWindowDpi(hwnd, out _dpiScaleX, out _dpiScaleY);
                }
            }
            else
            {
                PresentationSource source = PresentationSource.FromVisual(this);
                if (source != null && source.CompositionTarget != null)
                {
                    _dpiScaleX = source.CompositionTarget.TransformToDevice.M11;
                    _dpiScaleY = source.CompositionTarget.TransformToDevice.M22;
                }

                Left = _env.WorkAreaLeft / _dpiScaleX;
                Top = _env.WorkAreaTop / _dpiScaleY;
                Width = _env.WorkAreaWidth / _dpiScaleX;
                Height = _env.WorkAreaHeight / _dpiScaleY;
            }

            RenderExistingZones();
            InitializeEditBoxIfNeeded();
            Focus();
        }

        private void InitializeEditBoxIfNeeded()
        {
            if (_editingZone == null) return;

            BtnSaveEdit.Content = LocalizationService.T("BtnSave");
            BtnCancelEdit.Content = LocalizationService.T("BtnCancel");
            EditActionsPanel.Visibility = Visibility.Visible;
            ResizeHandlesGrid.Visibility = Visibility.Visible;

            int zl, zt, zr, zb;
            _editingZone.GetAdaptedBounds(_env, true, out zl, out zt, out zr, out zb);

            double x = Math.Max(0, (zl - _env.WorkAreaLeft) / _dpiScaleX);
            double y = Math.Max(0, (zt - _env.WorkAreaTop) / _dpiScaleY);
            double w = Math.Max(24.0 / _dpiScaleX, (zr - zl) / _dpiScaleX);
            double h = Math.Max(24.0 / _dpiScaleY, (zb - zt) / _dpiScaleY);

            double maxW = OverlayCanvas.ActualWidth > 0 ? OverlayCanvas.ActualWidth : _env.WorkAreaWidth / _dpiScaleX;
            double maxH = OverlayCanvas.ActualHeight > 0 ? OverlayCanvas.ActualHeight : _env.WorkAreaHeight / _dpiScaleY;
            if (x + w > maxW) x = Math.Max(0, maxW - w);
            if (y + h > maxH) y = Math.Max(0, maxH - h);
            w = Math.Min(w, maxW);
            h = Math.Min(h, maxH);

            _editRect = new Rect(x, y, w, h);
            ApplySelectionRectVisual(_editRect);
        }

        private void RenderExistingZones()
        {
            for (int i = 0; i < _existingZones.Count; i++)
            {
                ExclusionZone zone = _existingZones[i];
                if (zone == null || !zone.Enabled || !zone.HasValidGeometry()) continue;

                // In edit mode, the target zone is displayed interactively via SelectionRect
                if (_editingZone != null && string.Equals(zone.Id, _editingZone.Id, StringComparison.OrdinalIgnoreCase)) continue;
                if (!zone.MatchesEnvironment(_env)) continue;

                int zl, zt, zr, zb;
                zone.GetAdaptedBounds(_env, true, out zl, out zt, out zr, out zb);
                double x = (zl - _env.WorkAreaLeft) / _dpiScaleX;
                double y = (zt - _env.WorkAreaTop) / _dpiScaleY;
                double w = (zr - zl) / _dpiScaleX;
                double h = (zb - zt) / _dpiScaleY;
                Border b = new Border
                {
                    Width = w,
                    Height = h,
                    Background = new SolidColorBrush(Color.FromArgb(60, 232, 17, 35)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(200, 255, 90, 90)),
                    BorderThickness = new Thickness(1.5),
                    CornerRadius = new CornerRadius(2),
                    IsHitTestVisible = false,
                    Child = new TextBlock
                    {
                        Text = LocalizationService.F("OverlayExcludedTag", zone.Name),
                        Foreground = Brushes.White,
                        FontSize = 12,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(6, 5, 6, 5)
                    }
                };
                Canvas.SetLeft(b, x);
                Canvas.SetTop(b, y);
                OverlayCanvas.Children.Insert(0, b);
            }
        }

        private void ApplySelectionRectVisual(Rect rect)
        {
            Canvas.SetLeft(SelectionRect, rect.X);
            Canvas.SetTop(SelectionRect, rect.Y);
            SelectionRect.Width = rect.Width;
            SelectionRect.Height = rect.Height;
            SelectionRect.Visibility = Visibility.Visible;

            int physX = _env.WorkAreaLeft + (int)Math.Round(rect.X * _dpiScaleX);
            int physY = _env.WorkAreaTop + (int)Math.Round(rect.Y * _dpiScaleY);
            int physW = (int)Math.Round(rect.Width * _dpiScaleX);
            int physH = (int)Math.Round(rect.Height * _dpiScaleY);

            SelectionSizeText.Text = string.Format("{0}×{1} px ({2}, {3})", physW, physH, physX, physY);
        }

        private DragAction HitTestEditRect(Point p)
        {
            if (_editingZone == null || SelectionRect.Visibility != Visibility.Visible)
            {
                return DragAction.NewDraw;
            }

            const double handleMargin = 10.0;
            bool nearLeft = Math.Abs(p.X - _editRect.Left) <= handleMargin && p.Y >= _editRect.Top - handleMargin && p.Y <= _editRect.Bottom + handleMargin;
            bool nearRight = Math.Abs(p.X - _editRect.Right) <= handleMargin && p.Y >= _editRect.Top - handleMargin && p.Y <= _editRect.Bottom + handleMargin;
            bool nearTop = Math.Abs(p.Y - _editRect.Top) <= handleMargin && p.X >= _editRect.Left - handleMargin && p.X <= _editRect.Right + handleMargin;
            bool nearBottom = Math.Abs(p.Y - _editRect.Bottom) <= handleMargin && p.X >= _editRect.Left - handleMargin && p.X <= _editRect.Right + handleMargin;

            if (nearLeft && nearTop) return DragAction.TopLeft;
            if (nearRight && nearTop) return DragAction.TopRight;
            if (nearLeft && nearBottom) return DragAction.BottomLeft;
            if (nearRight && nearBottom) return DragAction.BottomRight;
            if (nearLeft) return DragAction.Left;
            if (nearRight) return DragAction.Right;
            if (nearTop) return DragAction.Top;
            if (nearBottom) return DragAction.Bottom;

            if (_editRect.Contains(p)) return DragAction.Move;
            return DragAction.NewDraw;
        }

        private static Cursor CursorForAction(DragAction action)
        {
            switch (action)
            {
                case DragAction.TopLeft:
                case DragAction.BottomRight:
                    return Cursors.SizeNWSE;
                case DragAction.TopRight:
                case DragAction.BottomLeft:
                    return Cursors.SizeNESW;
                case DragAction.Left:
                case DragAction.Right:
                    return Cursors.SizeWE;
                case DragAction.Top:
                case DragAction.Bottom:
                    return Cursors.SizeNS;
                case DragAction.Move:
                    return Cursors.SizeAll;
                default:
                    return Cursors.Cross;
            }
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                DialogResult = false;
                Close();
            }
            else if (e.Key == Key.Enter && _editingZone != null && SelectionRect.Visibility == Visibility.Visible)
            {
                CommitRectAndClose(_editRect);
            }
        }

        private void BtnSaveEdit_Click(object sender, RoutedEventArgs e)
        {
            if (SelectionRect.Visibility == Visibility.Visible)
            {
                CommitRectAndClose(_editRect);
            }
        }

        private void BtnCancelEdit_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void OverlayCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            Point p = e.GetPosition(OverlayCanvas);
            DragAction action = HitTestEditRect(p);

            if (e.ClickCount == 2 && _editingZone != null && action == DragAction.Move)
            {
                CommitRectAndClose(_editRect);
                return;
            }

            _isDragging = true;
            _dragAction = action;
            _startDip = p;
            _dragOriginRect = _editRect;
            OverlayCanvas.CaptureMouse();

            if (_dragAction == DragAction.NewDraw)
            {
                _editRect = new Rect(p.X, p.Y, 0, 0);
                ApplySelectionRectVisual(_editRect);
            }
        }

        private void OverlayCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            Point cur = e.GetPosition(OverlayCanvas);

            if (!_isDragging)
            {
                OverlayCanvas.Cursor = CursorForAction(HitTestEditRect(cur));
                return;
            }

            double canvasW = OverlayCanvas.ActualWidth > 0 ? OverlayCanvas.ActualWidth : _env.WorkAreaWidth / _dpiScaleX;
            double canvasH = OverlayCanvas.ActualHeight > 0 ? OverlayCanvas.ActualHeight : _env.WorkAreaHeight / _dpiScaleY;
            double minW = 24.0 / _dpiScaleX;
            double minH = 24.0 / _dpiScaleY;

            double clampedX = Math.Max(0, Math.Min(canvasW, cur.X));
            double clampedY = Math.Max(0, Math.Min(canvasH, cur.Y));

            if (_dragAction == DragAction.NewDraw)
            {
                double x = Math.Min(_startDip.X, clampedX);
                double y = Math.Min(_startDip.Y, clampedY);
                double w = Math.Abs(clampedX - _startDip.X);
                double h = Math.Abs(clampedY - _startDip.Y);
                _editRect = new Rect(x, y, w, h);
                ApplySelectionRectVisual(_editRect);
                return;
            }

            if (_dragAction == DragAction.Move)
            {
                double dx = cur.X - _startDip.X;
                double dy = cur.Y - _startDip.Y;
                double nx = Math.Max(0, Math.Min(canvasW - _dragOriginRect.Width, _dragOriginRect.X + dx));
                double ny = Math.Max(0, Math.Min(canvasH - _dragOriginRect.Height, _dragOriginRect.Y + dy));
                _editRect = new Rect(nx, ny, _dragOriginRect.Width, _dragOriginRect.Height);
                ApplySelectionRectVisual(_editRect);
                return;
            }

            double left = _dragOriginRect.Left;
            double top = _dragOriginRect.Top;
            double right = _dragOriginRect.Right;
            double bottom = _dragOriginRect.Bottom;

            if (_dragAction == DragAction.Left || _dragAction == DragAction.TopLeft || _dragAction == DragAction.BottomLeft)
            {
                left = Math.Min(right - minW, clampedX);
            }
            if (_dragAction == DragAction.Right || _dragAction == DragAction.TopRight || _dragAction == DragAction.BottomRight)
            {
                right = Math.Max(left + minW, clampedX);
            }
            if (_dragAction == DragAction.Top || _dragAction == DragAction.TopLeft || _dragAction == DragAction.TopRight)
            {
                top = Math.Min(bottom - minH, clampedY);
            }
            if (_dragAction == DragAction.Bottom || _dragAction == DragAction.BottomLeft || _dragAction == DragAction.BottomRight)
            {
                bottom = Math.Max(top + minH, clampedY);
            }

            _editRect = new Rect(left, top, Math.Max(minW, right - left), Math.Max(minH, bottom - top));
            ApplySelectionRectVisual(_editRect);
        }

        private void OverlayCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDragging) return;
            _isDragging = false;
            OverlayCanvas.ReleaseMouseCapture();

            int physW = (int)Math.Round(_editRect.Width * _dpiScaleX);
            int physH = (int)Math.Round(_editRect.Height * _dpiScaleY);

            if (_editingZone != null)
            {
                // In edit mode, keep previous box if an accidental tiny click occurred outside;
                // otherwise stay open so user can keep resizing edges/moving until clicking Save or pressing Enter.
                if (_dragAction == DragAction.NewDraw && (physW < 24 || physH < 24))
                {
                    _editRect = _dragOriginRect;
                    ApplySelectionRectVisual(_editRect);
                }
                _dragAction = DragAction.None;
                return;
            }

            _dragAction = DragAction.None;
            if (physW < 24 || physH < 24)
            {
                SelectionRect.Visibility = Visibility.Collapsed;
                return;
            }

            CommitRectAndClose(_editRect);
        }

        private void CommitRectAndClose(Rect rect)
        {
            int physW = Math.Max(24, (int)Math.Round(rect.Width * _dpiScaleX));
            int physH = Math.Max(24, (int)Math.Round(rect.Height * _dpiScaleY));

            SelectedZone = new ExclusionZone
            {
                Id = _editingZone != null ? _editingZone.Id : Guid.NewGuid().ToString("N"),
                Name = _editingZone != null ? _editingZone.Name : LocalizationService.F("ZoneNamePrefix", _existingZones.Count + 1),
                Left = _env.WorkAreaLeft + (int)Math.Round(rect.X * _dpiScaleX),
                Top = _env.WorkAreaTop + (int)Math.Round(rect.Y * _dpiScaleY),
                Width = physW,
                Height = physH,
                AspectRatioKey = _env.AspectRatioKey,
                AspectRatioValue = _env.AspectRatioValue,
                ReferenceMonitorWidth = _env.MonitorWidth,
                ReferenceMonitorHeight = _env.MonitorHeight,
                ReferenceWorkLeft = _env.WorkAreaLeft,
                ReferenceWorkTop = _env.WorkAreaTop,
                ReferenceWorkWidth = _env.WorkAreaWidth,
                ReferenceWorkHeight = _env.WorkAreaHeight,
                Enabled = _editingZone != null ? _editingZone.Enabled : true
            };
            SelectedZone.SyncNormalizedFromPixels();

            DialogResult = true;
            Close();
        }
    }
}
