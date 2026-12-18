using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private bool _detailsGallery;
    private bool _shotOpen;
    private int _shotIndex;

    private void ScrollShotIntoView(int index)
    {
        if (index < 0 || index >= _detailsShots.Count) return;
        var thumb = _detailsShots[index].Thumb;
        double step = thumb.Width + thumb.Margin.Right;
        if (DetailsShotsScroll.ViewportWidth < 1) DetailsShotsScroll.UpdateLayout();
        double target = index * step - (DetailsShotsScroll.ViewportWidth - thumb.Width) / 2;
        target = Math.Clamp(target, 0, Math.Max(0, DetailsShotsScroll.ExtentWidth - DetailsShotsScroll.ViewportWidth));
        DetailsShotsScroll.ScrollToHorizontalOffset(target);
        DetailsShotCount.Text = $"{index + 1} / {_detailsShots.Count}";
    }

    private void OpenShotViewer(int index)
    {
        if (index < 0 || index >= _detailsShots.Count) return;
        _shotOpen = true;
        ShotLayer.Visibility = Visibility.Visible;
        ShotLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.T(Customization.ReducedMotion ? 1 : 200)));
        ShowShot(index, 0);
        SoundService.Play(UiSound.Open);
    }

    private void ShowShot(int index, int dir)
    {
        if (_detailsShots.Count == 0) return;
        _shotIndex = (index + _detailsShots.Count) % _detailsShots.Count;
        ShotCounter.Text = $"{_shotIndex + 1} / {_detailsShots.Count}";
        ShotPrev.Visibility = ShotNext.Visibility = _detailsShots.Count > 1 ? Visibility.Visible : Visibility.Hidden;
        ShotImage.Source = _detailsShots[_shotIndex].Thumb.Background is ImageBrush { ImageSource: { } thumb } ? thumb : null;
        try
        {
            var full = new BitmapImage();
            full.BeginInit();
            full.UriSource = new Uri(_detailsShots[_shotIndex].Full);
            full.DecodePixelWidth = 1920;
            full.CacheOption = BitmapCacheOption.OnLoad;
            full.EndInit();
            int shown = _shotIndex;
            if (full.IsDownloading) full.DownloadCompleted += (_, _) => { if (_shotOpen && _shotIndex == shown) ShotImage.Source = full; };
            else ShotImage.Source = full;
        }
        catch (Exception ex) { Diagnostics.Write($"Captura: {ex.Message}"); }
        if (dir != 0 && !Customization.ReducedMotion)
            ShotShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(dir * 60, 0, Motion.T(260))
            {
                EasingFunction = Motion.Out
            });
        if (_detailsShot != _shotIndex) ShowDetailsShot(_shotIndex);
    }

    private void CloseShotViewer()
    {
        if (!_shotOpen) return;
        _shotOpen = false;
        var fade = new DoubleAnimation(0, Motion.T(Customization.ReducedMotion ? 1 : 160));
        fade.Completed += (_, _) =>
        {
            if (_shotOpen) return;
            ShotLayer.Visibility = Visibility.Collapsed;
            ShotImage.Source = null;
        };
        ShotLayer.BeginAnimation(OpacityProperty, fade);
    }

    private void HandleShotInput(PadButton b)
    {
        switch (b)
        {
            case PadButton.Left:
            case PadButton.LB: ShowShot(_shotIndex - 1, -1); return;
            case PadButton.Right:
            case PadButton.RB: ShowShot(_shotIndex + 1, 1); return;
            case PadButton.A:
            case PadButton.B:
            case PadButton.Up:
            case PadButton.Back: CloseShotViewer(); return;
        }
    }

    private void ShotPrev_Click(object sender, MouseButtonEventArgs e) { e.Handled = true; ShowShot(_shotIndex - 1, -1); }
    private void ShotNext_Click(object sender, MouseButtonEventArgs e) { e.Handled = true; ShowShot(_shotIndex + 1, 1); }
    private void ShotLayer_Click(object sender, MouseButtonEventArgs e) { e.Handled = true; CloseShotViewer(); }
}
