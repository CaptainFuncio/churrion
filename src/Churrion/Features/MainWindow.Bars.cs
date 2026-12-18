using System.Windows;
using System.Windows.Input;
using HandheldLauncher.Models;

namespace HandheldLauncher;

public partial class MainWindow
{
    private Action<double>? _barSet;
    private double _barLeft, _barWidth;

    private void InitBars()
    {
        PreviewMouseMove += (_, e) =>
        {
            if (_barSet == null) return;
            if (e.LeftButton != MouseButtonState.Pressed) { EndBarDrag(); return; }
            UpdateBar(e.GetPosition(this));
            e.Handled = true;
        };
        PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (_barSet == null) return;
            EndBarDrag();
            e.Handled = true;
        };
        LostMouseCapture += (_, _) => _barSet = null;
    }

    private void Bar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: MenuEntry { SetBar: { } set } entry } el) return;
        var a = el.TranslatePoint(new Point(0, 0), this);
        var b = el.TranslatePoint(new Point(el.ActualWidth, 0), this);
        _barLeft = a.X;
        _barWidth = Math.Max(1, b.X - a.X);
        _barSet = set;
        if (_popupOpen) PopupList.SelectedItem = entry;
        else if (_menuOpen) MenuList.SelectedItem = entry;
        CaptureMouse();
        UpdateBar(e.GetPosition(this));
        e.Handled = true;
    }

    private void UpdateBar(Point p) => _barSet?.Invoke(Math.Clamp((p.X - _barLeft) / _barWidth, 0, 1));

    private void EndBarDrag()
    {
        _barSet = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
    }
}
