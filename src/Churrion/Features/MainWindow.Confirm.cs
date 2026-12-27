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
    private bool _confirmOpen, _confirmSkip, _confirmAllowSkip;
    private int _confirmFocus;
    private string _confirmId = "";
    private Action? _confirmAction, _confirmClosed, _confirmAlt;

    private void AskConfirm(string id, string icon, string title, string text, string ok, Action action, bool allowSkip,
        UIElement? extra = null, Action? closed = null, (string Label, Action Run)? alt = null)
    {
        if (allowSkip && _settings.SkipConfirm.Contains(id)) { action(); return; }
        _confirmId = id;
        _confirmAction = action;
        _confirmAllowSkip = allowSkip;
        _confirmSkip = false;
        _confirmFocus = 2;
        ConfirmIcon.Text = icon;
        ConfirmTitle.Text = title;
        ConfirmText.Text = text;
        ConfirmText.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        ConfirmOkText.Text = ok;
        ConfirmExtra.Content = extra;
        ConfirmExtra.Visibility = extra == null ? Visibility.Collapsed : Visibility.Visible;
        _confirmClosed = closed;
        _confirmAlt = alt?.Run;
        ConfirmAltText.Text = alt?.Label ?? "";
        ConfirmAlt.Visibility = alt == null ? Visibility.Collapsed : Visibility.Visible;
        ConfirmSkipRow.Visibility = allowSkip ? Visibility.Visible : Visibility.Collapsed;
        _confirmOpen = true;
        UpdateConfirmUi();
        ConfirmLayer.Visibility = Visibility.Visible;
        BackdropConfirm.Visibility = _settings.BlurMenus ? Visibility.Visible : Visibility.Collapsed;
        if (_settings.BlurMenus)
        {
            ConfirmAmbient.Source = _ambientShown;
            ConfirmSoft.Source = _softShown;
            ConfirmLayer.UpdateLayout();
            ClipBackdrop(BackdropConfirm, ConfirmPanel, ConfirmScale, null);
        }
        ConfirmLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.T(150)));
        var pop = new DoubleAnimation(0.94, 1, Motion.T(200)) { EasingFunction = Motion.Out };
        ConfirmScale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        ConfirmScale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
        SoundService.Play(UiSound.Open);
    }

    private void CloseConfirm()
    {
        if (!_confirmOpen) return;
        _confirmOpen = false;
        var closed = _confirmClosed;
        _confirmClosed = null;
        closed?.Invoke();
        var fade = new DoubleAnimation(0, Motion.T(120));
        fade.Completed += (_, _) => { if (!_confirmOpen) ConfirmLayer.Visibility = Visibility.Collapsed; };
        ConfirmLayer.BeginAnimation(OpacityProperty, fade);
    }

    private void AcceptConfirm()
    {
        if (!_confirmOpen) return;
        if (_confirmAllowSkip && _confirmSkip && !_settings.SkipConfirm.Contains(_confirmId))
        {
            _settings.SkipConfirm.Add(_confirmId);
            SettingsService.Save(_settings);
        }
        var action = _confirmAction;
        _confirmAction = null;
        _confirmClosed = null;
        CloseConfirm();
        action?.Invoke();
    }

    private void UpdateConfirmUi()
    {
        void Paint(Border b, bool focused, bool primary)
        {
            FocusFx.Apply(b, focused);
            if (focused)
            {
                b.SetResourceReference(Border.BackgroundProperty, "FocusBrush");
                b.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "FocusTextBrush");
            }
            else
            {
                b.Background = ThemeService.Ink(primary ? (byte)0x2E : (byte)0x14);
                b.ClearValue(System.Windows.Documents.TextElement.ForegroundProperty);
            }
        }
        Paint(ConfirmCancel, _confirmFocus == 1, false);
        Paint(ConfirmOk, _confirmFocus == 2, true);
        if (_confirmAlt != null) Paint(ConfirmAlt, _confirmFocus == 3, false);
        ConfirmSkipRow.Background = _confirmFocus == 0 ? ThemeService.Ink(0x26) : Brushes.Transparent;
        ConfirmCheck.Visibility = _confirmSkip ? Visibility.Visible : Visibility.Collapsed;
        if (_confirmSkip) ConfirmBox.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        else ConfirmBox.Background = Brushes.Transparent;
    }

    private void HandleConfirmInput(PadButton b)
    {
        switch (b)
        {
            case PadButton.Left: if (_confirmFocus == 2) _confirmFocus = 1; break;
            case PadButton.Right: if (_confirmFocus == 1) _confirmFocus = 2; break;
            case PadButton.Up:
                if (_confirmAlt != null && _confirmFocus is 1 or 2) _confirmFocus = 3;
                else if (_confirmAllowSkip) _confirmFocus = 0;
                break;
            case PadButton.Down: if (_confirmFocus is 0 or 3) _confirmFocus = 2; break;
            case PadButton.Y: _confirmAlt?.Invoke(); break;
            case PadButton.A:
                if (_confirmFocus == 0) _confirmSkip = !_confirmSkip;
                else if (_confirmFocus == 1) { CloseConfirm(); return; }
                else if (_confirmFocus == 3) _confirmAlt?.Invoke();
                else { AcceptConfirm(); return; }
                break;
            case PadButton.X:
                if (_confirmAllowSkip) _confirmSkip = !_confirmSkip;
                break;
            case PadButton.B: CloseConfirm(); return;
            default: return;
        }
        UpdateConfirmUi();
    }

    private void ConfirmDim_MouseDown(object sender, MouseButtonEventArgs e) => CloseConfirm();
    private void ConfirmCancel_Click(object sender, MouseButtonEventArgs e) { e.Handled = true; CloseConfirm(); }
    private void ConfirmOk_Click(object sender, MouseButtonEventArgs e) { e.Handled = true; AcceptConfirm(); }
    private void ConfirmAlt_Click(object sender, MouseButtonEventArgs e) { e.Handled = true; _confirmAlt?.Invoke(); }

    private void ConfirmSkip_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _confirmSkip = !_confirmSkip;
        UpdateConfirmUi();
    }
}
