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
    private bool _switcherOpen;
    private int _switcherIndex;
    private readonly List<(Border Card, OpenWindow? Window)> _switcherCards = new();

    private void OpenSwitcher()
    {
        if (_menuOpen) CloseMenu();
        if (_popupOpen) ClosePopup();
        _switcherOpen = true;
        _switcherIndex = 0;
        BuildSwitcher(0);
        SwitcherLayer.Visibility = Visibility.Visible;
        SwitcherLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.T(180)));
        SoundService.Play(UiSound.Open);
    }

    private void CloseSwitcher()
    {
        if (!_switcherOpen) return;
        _switcherOpen = false;
        var fade = new DoubleAnimation(0, Motion.T(150));
        fade.Completed += (_, _) => { if (!_switcherOpen) SwitcherLayer.Visibility = Visibility.Collapsed; };
        SwitcherLayer.BeginAnimation(OpacityProperty, fade);
    }

    private void BuildSwitcher(int select)
    {
        SwitcherStrip.Children.Clear();
        _switcherCards.Clear();
        var windows = WindowList.List(Environment.ProcessId);
        SwitcherTitle.Text = windows.Count == 0 ? L.T("No hay otras aplicaciones abiertas") : windows.Count == 1 ? L.T("1 aplicación") : L.F("{0} aplicaciones", windows.Count);

        foreach (var w in windows)
            AddSwitcherCard(w, w.Title, w.Process, w.ExePath == null ? null : StoreIcons.FromExe(w.ExePath, 96));

        _switcherIndex = _switcherCards.Count == 0 ? 0 : Math.Clamp(select, 0, _switcherCards.Count - 1);
        UpdateSwitcherFocus();
    }

    private void AddSwitcherCard(OpenWindow? w, string title, string sub, ImageSource? icon)
    {
        var stack = new StackPanel { Margin = new Thickness(24, 24, 24, 24) };
        if (icon != null)
            stack.Children.Add(new Image { Source = icon, Width = 72, Height = 72, HorizontalAlignment = HorizontalAlignment.Left });
        else
            stack.Children.Add(new TextBlock
            {
                Style = (Style)FindResource("Icon"), Text = w == null ? "\uE7F4" : "\uE737", FontSize = 56,
                HorizontalAlignment = HorizontalAlignment.Left, Height = 72
            });
        stack.Children.Add(new TextBlock
        {
            Text = title, FontSize = TypeScale.Body, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 24, 0, 6),
            TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 58
        });
        stack.Children.Add(new TextBlock { Text = sub, FontSize = TypeScale.Caption, Opacity = 0.6, TextTrimming = TextTrimming.CharacterEllipsis });

        var card = new Border
        {
            Width = 300, Height = 290, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 24, 0),
            BorderThickness = new Thickness(3), Child = stack, Cursor = Cursors.Hand,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1)
        };
        card.SetResourceReference(Border.BackgroundProperty, "PanelBrush");
        int index = _switcherCards.Count;
        card.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            _switcherIndex = index;
            UpdateSwitcherFocus();
            ActivateSwitcherItem();
        };
        _switcherCards.Add((card, w));
        SwitcherStrip.Children.Add(card);
    }

    private void UpdateSwitcherFocus()
    {
        for (int i = 0; i < _switcherCards.Count; i++)
        {
            var card = _switcherCards[i].Card;
            bool on = i == _switcherIndex;
            if (on) card.SetResourceReference(Border.BorderBrushProperty, "RingBrush");
            else card.BorderBrush = Brushes.Transparent;
            var s = on ? 1.06 : 1.0;
            ((ScaleTransform)card.RenderTransform).BeginAnimation(ScaleTransform.ScaleXProperty, Anim(s, 160));
            ((ScaleTransform)card.RenderTransform).BeginAnimation(ScaleTransform.ScaleYProperty, Anim(s, 160));
        }
        if (_switcherIndex < _switcherCards.Count)
        {
            var target = Math.Max(0, _switcherIndex * 326 - 652);
            SwitcherScroll.ScrollToHorizontalOffset(target);
        }
    }

    private void ActivateSwitcherItem()
    {
        if (_switcherIndex >= _switcherCards.Count) return;
        var w = _switcherCards[_switcherIndex].Window;
        CloseSwitcher();
        if (w == null) return;
        WindowList.Activate(w.Handle);
    }

    private async Task CloseSwitcherItemAsync()
    {
        if (_switcherIndex >= _switcherCards.Count || _switcherCards[_switcherIndex].Window is not { } w) return;
        WindowList.Close(w.Handle);
        ShowToast(L.F("Cerrando {0}…", w.Title));
        await Task.Delay(700);
        if (_switcherOpen) BuildSwitcher(_switcherIndex);
    }

    private void HandleSwitcherInput(PadButton b)
    {
        switch (b)
        {
            case PadButton.Left:
                _switcherIndex = Math.Max(0, _switcherIndex - 1);
                UpdateSwitcherFocus();
                break;
            case PadButton.Right:
                _switcherIndex = Math.Min(_switcherCards.Count - 1, _switcherIndex + 1);
                UpdateSwitcherFocus();
                break;
            case PadButton.A: ActivateSwitcherItem(); break;
            case PadButton.X: _ = CloseSwitcherItemAsync(); break;
            case PadButton.B:
            case PadButton.Back:
            case PadButton.Start: CloseSwitcher(); break;
        }
    }

    private void SwitcherDim_MouseDown(object sender, MouseButtonEventArgs e) => CloseSwitcher();
}
