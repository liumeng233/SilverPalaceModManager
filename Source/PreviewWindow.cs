using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SilverPalaceModManager
{
    /// <summary>全屏模型预览窗口：滚轮缩放、拖拽平移、双击或 Esc 关闭。</summary>
    public class PreviewWindow : Window
    {
        private ScaleTransform _scale = new ScaleTransform(1, 1);
        private TranslateTransform _trans = new TranslateTransform(0, 0);
        private double _zoom = 1.0;
        private Point _pan = new Point(0, 0);
        private bool _dragging;
        private Point _dragStart;
        private Point _panStart;
        private FrameworkElement _root;

        public PreviewWindow(ImageSource source, string modName, Window owner)
        {
            Owner = owner;
            Title = modName + " · 模型预览";
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Background = new SolidColorBrush(Color.FromRgb(5, 7, 11));
            UseLayoutRounding = true;

            var grid = new Grid();
            grid.Background = Background;
            _root = grid;

            var img = new Image();
            img.Source = source;
            img.Stretch = Stretch.Uniform;
            img.RenderTransformOrigin = new Point(0.5, 0.5);
            var tg = new TransformGroup();
            tg.Children.Add(_scale);
            tg.Children.Add(_trans);
            img.RenderTransform = tg;
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            grid.Children.Add(img);

            var title = new TextBlock();
            title.Text = modName;
            title.FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
            title.FontSize = 17;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF5, 0xFA));
            title.HorizontalAlignment = HorizontalAlignment.Left;
            title.VerticalAlignment = VerticalAlignment.Top;
            title.Margin = new Thickness(30, 24, 0, 0);
            title.IsHitTestVisible = false;
            grid.Children.Add(title);

            var hintBorder = new Border();
            hintBorder.Background = new SolidColorBrush(Color.FromArgb(0xAA, 0x00, 0x00, 0x00));
            hintBorder.CornerRadius = new CornerRadius(12);
            hintBorder.Padding = new Thickness(14, 7, 14, 7);
            hintBorder.HorizontalAlignment = HorizontalAlignment.Center;
            hintBorder.VerticalAlignment = VerticalAlignment.Bottom;
            hintBorder.Margin = new Thickness(0, 0, 0, 26);
            hintBorder.IsHitTestVisible = false;
            var hintText = new TextBlock();
            hintText.Text = "滚轮缩放 · 拖拽平移 · 双击或按 Esc 关闭";
            hintText.FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
            hintText.FontSize = 12;
            hintText.Foreground = new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE5));
            hintBorder.Child = hintText;
            grid.Children.Add(hintBorder);

            var closeBorder = new Border();
            closeBorder.Width = 38;
            closeBorder.Height = 38;
            closeBorder.CornerRadius = new CornerRadius(11);
            closeBorder.Background = new SolidColorBrush(Color.FromArgb(0xAA, 0x00, 0x00, 0x00));
            closeBorder.HorizontalAlignment = HorizontalAlignment.Right;
            closeBorder.VerticalAlignment = VerticalAlignment.Top;
            closeBorder.Margin = new Thickness(0, 20, 24, 0);
            closeBorder.Cursor = Cursors.Hand;
            var closeGlyph = new TextBlock();
            closeGlyph.Text = "\uE8BB";
            closeGlyph.FontFamily = new FontFamily("Segoe MDL2 Assets");
            closeGlyph.FontSize = 12;
            closeGlyph.Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xEC, 0xF7));
            closeGlyph.HorizontalAlignment = HorizontalAlignment.Center;
            closeGlyph.VerticalAlignment = VerticalAlignment.Center;
            closeBorder.Child = closeGlyph;
            closeBorder.MouseLeftButtonDown += (s, e) => { e.Handled = true; Close(); };
            grid.Children.Add(closeBorder);

            grid.MouseWheel += OnWheel;
            grid.MouseLeftButtonDown += OnDown;
            grid.MouseMove += OnMove;
            grid.MouseLeftButtonUp += OnUp;
            grid.SizeChanged += (s, e) => ClampPan();
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
            Content = grid;
        }

        private void OnWheel(object sender, MouseWheelEventArgs e)
        {
            double factor = e.Delta > 0 ? 1.18 : 1.0 / 1.18;
            _zoom = Math.Max(1.0, Math.Min(8.0, _zoom * factor));
            if (_zoom <= 1.001) _pan = new Point(0, 0);
            Apply();
            e.Handled = true;
        }

        private void OnDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2) { Close(); return; }
            if (_zoom <= 1.001) return;
            _dragging = true;
            _dragStart = e.GetPosition(_root);
            _panStart = _pan;
            _root.CaptureMouse();
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            Point p = e.GetPosition(_root);
            _pan = new Point(_panStart.X + (p.X - _dragStart.X), _panStart.Y + (p.Y - _dragStart.Y));
            ClampPan();
            Apply();
        }

        private void OnUp(object sender, MouseButtonEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            _root.ReleaseMouseCapture();
        }

        private void ClampPan()
        {
            double w = ActualWidth > 0 ? ActualWidth : 1920;
            double h = ActualHeight > 0 ? ActualHeight : 1080;
            double maxX = w * (_zoom - 1.0) / 2.0;
            double maxY = h * (_zoom - 1.0) / 2.0;
            _pan.X = Math.Max(-maxX, Math.Min(maxX, _pan.X));
            _pan.Y = Math.Max(-maxY, Math.Min(maxY, _pan.Y));
        }

        private void Apply()
        {
            _scale.ScaleX = _zoom;
            _scale.ScaleY = _zoom;
            _trans.X = _pan.X;
            _trans.Y = _pan.Y;
        }
    }
}