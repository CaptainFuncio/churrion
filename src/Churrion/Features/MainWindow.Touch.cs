using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HandheldLauncher.Controls;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private Point _touchStart;
    private DateTime _touchTime;
    private DateTime _swipeUntil;
    private int _touchId = -1;
    private GameRow? _dragRow;
    private readonly List<(DateTime Time, double X)> _dragSamples = new();

    private double TouchScale => Math.Max(0.1, ActualWidth / 1920.0);

    private bool CanDragRows =>
        _splashDone && !_menuOpen && !_popupOpen && !_kbOpen && !_artPickerOpen && !_switcherOpen && !_tourOpen && !_shelfOpen &&
        !_launchOpen && !_gridOpen && !_confirmOpen && !_detailsOpen;

    private bool RecentlySwiped => DateTime.UtcNow < _swipeUntil;

    private void Window_PreviewTouchDown(object sender, TouchEventArgs e)
    {
        if (_touchId != -1) return;
        _touchId = e.TouchDevice.Id;
        _touchStart = e.GetTouchPoint(this).Position;
        _touchTime = DateTime.UtcNow;
        _dragRow = null;
        _dragSamples.Clear();
    }

    private void Window_PreviewTouchMove(object sender, TouchEventArgs e)
    {
        if (TouchBarMove(e) || ShelfTouchMove(e)) return;
        if (e.TouchDevice.Id != _touchId) return;
        var p = e.GetTouchPoint(this).Position;
        double dx = p.X - _touchStart.X, dy = p.Y - _touchStart.Y, scale = TouchScale;

        if (_dragRow == null)
        {
            if (!CanDragRows || Math.Abs(dx) < 14 * scale || Math.Abs(dx) < Math.Abs(dy) * 1.2) return;
            if (_touchStart.Y < 130 * scale) return;
            if (_topFocus != null) FocusTop(null);
            _dragRow = ActiveRow;
            _dragRow.BeginDrag();
            _touchStart = p;
            dx = 0;
            e.TouchDevice.Capture(this);
        }

        MarkSwipe();
        _dragSamples.Add((DateTime.UtcNow, p.X));
        if (_dragSamples.Count > 8) _dragSamples.RemoveAt(0);
        if (_dragRow.DragTo(dx / scale)) SoundService.Play(UiSound.Move);
        e.Handled = true;
    }

    private void Window_LostTouchCapture(object sender, TouchEventArgs e)
    {
        if (_dragRow == null || e.TouchDevice.Id != _touchId) return;
        var row = _dragRow;
        _dragRow = null;
        _touchId = -1;
        row.EndDrag(0);
    }

    private double DragVelocity()
    {
        if (_dragSamples.Count < 2) return 0;
        var last = _dragSamples[^1];
        var first = _dragSamples.FirstOrDefault(s => (last.Time - s.Time).TotalMilliseconds <= 120);
        if (first.Time == default || first.Time == last.Time) first = _dragSamples[^2];
        var secs = (last.Time - first.Time).TotalSeconds;
        if (secs <= 0 || (DateTime.UtcNow - last.Time).TotalMilliseconds > 90) return 0;
        return (last.X - first.X) / secs / TouchScale;
    }

    private void Window_PreviewTouchUp(object sender, TouchEventArgs e)
    {
        if (TouchBarUp(e) || ShelfTouchUp(e)) { if (e.TouchDevice.Id == _touchId) _touchId = -1; return; }
        if (e.TouchDevice.Id != _touchId) return;
        _touchId = -1;
        if (_dragRow != null)
        {
            var row = _dragRow;
            _dragRow = null;
            e.TouchDevice.Capture(null);
            MarkSwipe();
            if (row.EndDrag(DragVelocity())) SoundService.Play(UiSound.Move);
            e.Handled = true;
            return;
        }
        var end = e.GetTouchPoint(this).Position;
        double dx = end.X - _touchStart.X, dy = end.Y - _touchStart.Y;
        double scale = Math.Max(0.1, ActualWidth / 1920.0);
        var elapsed = DateTime.UtcNow - _touchTime;
        if (elapsed > TimeSpan.FromMilliseconds(900)) return;

        if (_touchStart.Y > ActualHeight - 70 * scale && -dy > 110 * scale && Math.Abs(dy) > Math.Abs(dx))
        {
            MarkSwipe();
            if (_switcherOpen) CloseSwitcher();
            else OpenSwitcher();
            return;
        }

        if (!_splashDone || _menuOpen || _popupOpen || _kbOpen || _artPickerOpen || _switcherOpen || _tourOpen || _launchOpen ||
            _gridOpen || _confirmOpen || _detailsOpen || _shelfOpen) return;

        if (Math.Abs(dy) > 90 * scale && Math.Abs(dy) > Math.Abs(dx) * 1.4)
        {
            MarkSwipe();
            if (NextRow(dy < 0 ? +1 : -1) is int target) SwitchRow(target);
            else if (dy < 0) OpenStoreGrid();
            SoundService.Play(UiSound.Move);
        }
    }

    private void MarkSwipe() => _swipeUntil = DateTime.UtcNow.AddMilliseconds(450);
}
