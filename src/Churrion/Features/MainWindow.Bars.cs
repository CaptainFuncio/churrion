using System.Windows;
using System.Windows.Input;
using HandheldLauncher.Models;

namespace HandheldLauncher;

public partial class MainWindow
{
    private Action<double>? _barSet;
    private double _barLeft, _barWidth;
    private int _barTouch = -1;

    private void InitBars()
    {
        PreviewMouseMove += (_, e) =>
        {
            if (_barSet == null || _barTouch != -1) return;
            if (e.LeftButton != MouseButtonState.Pressed) { EndBarDrag(); return; }
            UpdateBar(e.GetPosition(this));
            e.Handled = true;
        };
        PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (_barSet == null || _barTouch != -1) return;
            EndBarDrag();
            e.Handled = true;
        };
        LostMouseCapture += (_, _) => { if (_barTouch == -1) _barSet = null; };
    }

    private void Bar_TouchDown(object sender, TouchEventArgs e)
    {
        if (!StartBar(sender)) return;
        _barTouch = e.TouchDevice.Id;
        e.TouchDevice.Capture(this);
        UpdateBar(e.GetTouchPoint(this).Position);
        e.Handled = true;
    }

    private bool TouchBarMove(TouchEventArgs e)
    {
        if (_barTouch != e.TouchDevice.Id || _barSet == null) return false;
        UpdateBar(e.GetTouchPoint(this).Position);
        e.Handled = true;
        return true;
    }

    private bool TouchBarUp(TouchEventArgs e)
    {
        if (_barTouch != e.TouchDevice.Id) return false;
        _barTouch = -1;
        _barSet = null;
        e.TouchDevice.Capture(null);
        e.Handled = true;
        return true;
    }

    private bool StartBar(object sender)
    {
        if (sender is not FrameworkElement { DataContext: MenuEntry { SetBar: { } set } entry } el) return false;
        var a = el.TranslatePoint(new Point(0, 0), this);
        var b = el.TranslatePoint(new Point(el.ActualWidth, 0), this);
        _barLeft = a.X;
        _barWidth = Math.Max(1, b.X - a.X);
        _barSet = set;
        if (_popupOpen) PopupList.SelectedItem = entry;
        else if (_menuOpen) { FocusMenuContent(); MenuList.SelectedItem = entry; }
        return true;
    }

    private void Bar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.StylusDevice != null || _barTouch != -1) { e.Handled = true; return; }
        if (sender is not FrameworkElement { DataContext: MenuEntry { SetBar: { } set } entry } el) return;
        var a = el.TranslatePoint(new Point(0, 0), this);
        var b = el.TranslatePoint(new Point(el.ActualWidth, 0), this);
        _barLeft = a.X;
        _barWidth = Math.Max(1, b.X - a.X);
        _barSet = set;
        if (_popupOpen) PopupList.SelectedItem = entry;
        else if (_menuOpen) { FocusMenuContent(); MenuList.SelectedItem = entry; }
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
