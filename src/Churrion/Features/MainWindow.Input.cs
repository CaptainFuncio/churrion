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
    private void OnPad(PadButton button)
    {
        if (TryGuideInput(button)) return;
        if (!IsActive || WindowState == WindowState.Minimized) return;
        if (WindowList.Foreground().Handle != new WindowInteropHelper(this).Handle) return;
        HandleInput(button);
    }

    private void HandleInput(PadButton b)
    {
        if (!_splashDone) return;
        _lastInput = DateTime.UtcNow;
        if (_saverOn) { ExitSaver(); return; }
        SoundService.Play(b switch
        {
            PadButton.A => UiSound.Select,
            PadButton.B => UiSound.Back,
            PadButton.Up or PadButton.Down or PadButton.Left or PadButton.Right => UiSound.Move,
            PadButton.LB or PadButton.RB => UiSound.Tab,
            _ => UiSound.Open
        });
        if (b == PadButton.A) Rumble(0.18, 40);
        else if (b == PadButton.B) Rumble(0.1, 30);
        if (b == PadButton.Guide)
        {
            if (!_tourOpen && !_confirmOpen && !_kbOpen && !SetupOpen) OpenQuickMenu();
            return;
        }
        if (_tourOpen) { HandleTourInput(b); return; }
        if (_confirmOpen) { HandleConfirmInput(b); return; }
        if (_toastFocus >= 0) { HandleToastInput(b); return; }
        if (b == PadButton.B && _toastShown && !_kbOpen) { CloseToast(_toasts[0]); return; }
        if (_detailsOpen) { HandleDetailsInput(b); return; }
        if (_launchOpen) { if (b == PadButton.B) HideLaunchScreen(); return; }
        if (_switcherOpen) { HandleSwitcherInput(b); return; }
        if (_kbOpen) { HandleKeyboardInput(b); return; }
        if (_artPickerOpen) { HandleArtInput(b); return; }

        if (_menuOpen)
        {
            switch (b)
            {
                case PadButton.Up: MoveList(MenuList, -1); break;
                case PadButton.Down: MoveList(MenuList, +1); break;
                case PadButton.LB: MoveList(MenuList, -5); break;
                case PadButton.RB: MoveList(MenuList, +5); break;
                case PadButton.Left: (MenuList.SelectedItem as MenuEntry)?.Adjust?.Invoke(-1); break;
                case PadButton.Right: (MenuList.SelectedItem as MenuEntry)?.Adjust?.Invoke(+1); break;
                case PadButton.A: ActivateMenu(); break;
                case PadButton.B: MenuBack(); break;
                case PadButton.Back: CloseMenu(); break;
                case PadButton.Start: CloseMenu(); OpenQuickMenu(); break;
            }
            return;
        }

        if (b == PadButton.A && !_popupOpen && TryToastAction()) return;
        if (_popupOpen) { HandlePopupInput(b); return; }
        if (_gridOpen) { HandleGridInput(b); return; }
        if (_topFocus != null) { HandleTopInput(b); return; }

        if (_infoFocus >= 0)
        {
            if (InfoButtonsAvailable) { HandleInfoInput(b); return; }
            SetInfoFocus(-1);
        }

        if (_shelfOpen) { HandleShelfInput(b); return; }

        bool store = ActiveRowInfo.Installables;
        if (store && _tabsFocused)
        {
            switch (b)
            {
                case PadButton.Left:
                case PadButton.LB: SelectTab(-1); break;
                case PadButton.Right:
                case PadButton.RB: SelectTab(+1); break;
                case PadButton.Down:
                case PadButton.A: FocusTabs(false); break;
                case PadButton.Up:
                    FocusTabs(false);
                    if (NextRow(-1) is int above) SwitchRow(above);
                    else FocusTop(_topLast);
                    break;
                case PadButton.B: GoHome(); break;
                case PadButton.Back: OpenMenu(); break;
                case PadButton.Start: OpenQuickMenu(); break;
                case PadButton.Y: OpenSearch(); break;
            }
            return;
        }

        switch (b)
        {
            case PadButton.Left: _heroDir = -1; ActiveRow.Move(-1); break;
            case PadButton.Right: _heroDir = 1; ActiveRow.Move(+1); break;
            case PadButton.LB: if (store) SelectTab(-1); break;
            case PadButton.RB: if (store) SelectTab(+1); else OpenStoreGrid(); break;
            case PadButton.Up:
                if (store && _groups.Count > 0) FocusTabs(true);
                else if (NextRow(-1) is int up) SwitchRow(up);
                else if (InfoButtonsAvailable && InfoExtra.Visibility == Visibility.Visible) SetInfoFocus(0);
                else FocusTop(_topLast);
                break;
            case PadButton.Down:
                if (NextRow(+1) is int down) SwitchRow(down);
                else if (!store && HomeEmpty.Visibility != Visibility.Visible) OpenShelf();
                break;
            case PadButton.A:
                if (HomeEmpty.Visibility == Visibility.Visible && HomeEmpty.Action is { } emptyAction) emptyAction();
                else PrimaryAction();
                break;
            case PadButton.X: OpenGameOptions(); break;
            case PadButton.Y: OpenSearch(); break;
            case PadButton.B:
                if (store) GoHome();
                else if (_query.Length > 0) { _query = ""; ApplyView(null); }
                else if (ActiveRow.SelectedIndex > 0) { _heroDir = -1; ActiveRow.Select(0, animate: true); }
                break;
            case PadButton.Back: OpenMenu(); break;
            case PadButton.Start: OpenQuickMenu(); break;
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_kbOpen)
        {
            switch (e.Key)
            {
                case Key.Back: PressKey("⌫"); break;
                case Key.Enter: CloseKeyboard(accept: true); break;
                case Key.Escape: CloseKeyboard(accept: _kbMode != KbMode.Text); break;
                case Key.Up: HandleKeyboardInput(PadButton.Up); break;
                case Key.Down: HandleKeyboardInput(PadButton.Down); break;
                case Key.Left: HandleKeyboardInput(PadButton.Left); break;
                case Key.Right: HandleKeyboardInput(PadButton.Right); break;
                default: return;
            }
            e.Handled = true;
            return;
        }

        PadButton? btn = e.Key switch
        {
            Key.Up => PadButton.Up,
            Key.Down => PadButton.Down,
            Key.Left => PadButton.Left,
            Key.Right => PadButton.Right,
            Key.PageUp => PadButton.LB,
            Key.PageDown => PadButton.RB,
            Key.Home => PadButton.LT,
            Key.End => PadButton.RT,
            Key.Enter or Key.Space => PadButton.A,
            Key.Escape or Key.Back => PadButton.B,
            Key.O => PadButton.X,
            Key.F or Key.F2 => PadButton.Y,
            Key.Tab or Key.F1 or Key.M => PadButton.Back,
            Key.Q or Key.F3 => PadButton.Start,
            _ => null
        };

        if (btn != null)
        {
            HandleInput(btn.Value);
            e.Handled = true;
        }
        else if (e.Key == Key.F5)
        {
            _ = RefreshAsync();
            e.Handled = true;
        }
    }

    private void Window_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (!_kbOpen || string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0])) return;
        InsertKbText(e.Text);
        e.Handled = true;
    }

    private void MenuDim_MouseDown(object sender, MouseButtonEventArgs e) => CloseMenu();
    private void PopupDim_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!SetupOpen) ClosePopup();
    }

    private void TopIcon_Click(object sender, MouseButtonEventArgs e)
    {
        var i = Array.IndexOf(_topIcons, sender);
        if (i < 0 || !_splashDone) return;
        e.Handled = true;
        if (_menuOpen) CloseMenu();
        FocusTop(i);
        ActivateTop(i);
    }

    private void RowHint_Click(object sender, MouseButtonEventArgs e)
    {
        if (_topFocus != null) FocusTop(null);
        if (RowHint.Tag is int t && t >= 0) SwitchRow(t);
        else if (RowHint.Tag is -2) OpenShelf();
    }

    private void MenuList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d &&
            ItemsControl.ContainerFromElement(MenuList, d) is ListBoxItem { DataContext: MenuEntry entry })
        {
            MenuList.SelectedItem = entry;
            ActivateMenu();
        }
    }

    private void PopupList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d &&
            ItemsControl.ContainerFromElement(PopupList, d) is ListBoxItem { DataContext: MenuEntry entry })
        {
            PopupList.SelectedItem = entry;
            if (entry.Tiles != null)
            {
                if (e.OriginalSource is FrameworkElement { DataContext: QuickTile tile }) tile.Toggle();
                return;
            }
            entry.Execute();
        }
    }
}
