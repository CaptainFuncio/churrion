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
    private static readonly string[] NumberRow = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0" };

    private static readonly string[][] LetterLayout =
    {
        NumberRow,
        new[] { "q", "w", "e", "r", "t", "y", "u", "i", "o", "p" },
        new[] { "a", "s", "d", "f", "g", "h", "j", "k", "l", "ñ" },
        new[] { "⇧", "z", "x", "c", "v", "b", "n", "m", "⌫" },
        new[] { "?#", ",", "Espacio", ".", "Listo" },
    };

    private static readonly string[][] SymbolLayout =
    {
        NumberRow,
        new[] { "!", "@", "#", "$", "%", "&", "*", "(", ")", "=" },
        new[] { "-", "_", "+", "/", "\\", ":", ";", "'", "\"", "?" },
        new[] { "€", "<", ">", "[", "]", "{", "}", "~", "⌫" },
        new[] { "ABC", ",", "Espacio", ".", "Listo" },
    };

    private const double KeySize = 88;
    private const double KeyWide = 138;
    private const double KeySpace = 416;
    private const double KeyDone = 210;

    private bool _kbCaps;
    private DateTime _kbShiftAt;

    private bool KbUpper => (_kbShift || _kbCaps) && !_kbSymbols;

    private bool InlineKeyboard => _kbMode is KbMode.Search or KbMode.GridSearch;

    private void OpenKeyboard(KbMode mode, string title, string initial, bool mask, Action<string>? done)
    {
        HookKeyboardGuard();
        _kbOpen = true;
        _kbMode = mode;
        _kbDone = done;
        _kbText = initial;
        _kbCaret = initial.Length;
        _kbMask = mask;
        _kbReveal = false;
        _kbShift = false;
        _kbCaps = false;
        _kbSymbols = false;
        _keyRow = 1;
        _keyCol = 0;
        KeyboardTitle.Text = title;
        bool inline = InlineKeyboard;
        KeyboardBack.Visibility = inline ? Visibility.Collapsed : Visibility.Visible;
        KeyboardTop.Visibility = inline ? Visibility.Collapsed : Visibility.Visible;
        KeyboardUpHint.Visibility = inline ? Visibility.Visible : Visibility.Collapsed;
        KeyboardAHint.Visibility = inline ? Visibility.Collapsed : Visibility.Visible;
        KeyboardIcon.Text = mode != KbMode.Text ? "\uE721" : mask ? "\uE72E" : "\uE70F";
        KeyboardRevealHint.Visibility = mask ? Visibility.Visible : Visibility.Collapsed;
        KeyboardCaret.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, Motion.T(530)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
        KeyboardBHint.Text = inline ? L.T("Cerrar") : L.T("Cancelar");
        KeyboardRtHint.Text = DoneLabel;
        BuildKeyboard();
        KeyboardLayer.Visibility = Visibility.Visible;
        KeyboardLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.Fast));
        if (!Customization.ReducedMotion)
            KeyboardDockShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(420, 0, Motion.Slow) { EasingFunction = Motion.Out });
        if (inline && _gridOpen)
        {
            SearchCaret.Visibility = Visibility.Visible;
            SearchCaret.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, Motion.T(530))
            {
                AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever
            });
            UpdateGridFocus(false);
        }
    }

    private DateTime _kbClosedAt;
    private bool _kbGuardHooked;

    private void HookKeyboardGuard()
    {
        if (_kbGuardHooked) return;
        _kbGuardHooked = true;
        MouseButtonEventHandler mouse = (_, e) => { if (KbJustClosed) e.Handled = true; };
        EventHandler<TouchEventArgs> touch = (_, e) => { if (KbJustClosed) e.Handled = true; };
        PreviewMouseLeftButtonDown += mouse;
        PreviewMouseLeftButtonUp += mouse;
        PreviewTouchDown += touch;
        PreviewTouchUp += touch;
    }

    private bool KbJustClosed => !_kbOpen && DateTime.Now - _kbClosedAt < TimeSpan.FromMilliseconds(450);

    private System.Windows.Threading.DispatcherTimer? _gridSearchTimer;

    private void ScheduleGridSearch()
    {
        if (_gridSearchTimer == null)
        {
            _gridSearchTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _gridSearchTimer.Tick += (_, _) => { _gridSearchTimer.Stop(); RefreshGrid(0); };
        }
        _gridSearchTimer.Stop();
        _gridSearchTimer.Start();
    }

    private void FlushGridSearch()
    {
        if (_gridSearchTimer?.IsEnabled != true) return;
        _gridSearchTimer.Stop();
        RefreshGrid(0);
    }

    private void CloseKeyboard(bool accept, bool toResults = false)
    {
        if (!_kbOpen) return;
        FlushGridSearch();
        _kbClosedAt = DateTime.Now;
        if (_kbMode == KbMode.Search) RememberSearch(_kbText);
        bool inline = InlineKeyboard;
        _kbOpen = false;
        KeyboardLayer.Visibility = Visibility.Collapsed;
        SearchCaret.BeginAnimation(OpacityProperty, null);
        KeyboardCaret.BeginAnimation(OpacityProperty, null);
        SearchCaret.Visibility = Visibility.Collapsed;
        var done = _kbDone;
        _kbDone = null;
        if (accept && _kbMode == KbMode.Text) done?.Invoke(_kbText);
        if (inline && _gridOpen)
        {
            SetGridSearchText();
            if (toResults && _gridCells.Count > 0) _gridZone = 2;
            else if (_gridSearchMode) { _gridZone = 3; _searchFieldFocus = true; }
            UpdateGridFocus(toResults);
            UpdateMainHints();
        }
    }

    private void BuildKeyboard()
    {
        KeyboardHost.Children.Clear();
        _keys.Clear();
        var layout = _kbSymbols ? SymbolLayout : LetterLayout;
        var iconFont = (FontFamily)FindResource("IconFont");
        var sheen = new LinearGradientBrush(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 90);
        sheen.Freeze();
        var edge = new SolidColorBrush(Color.FromArgb(0x55, 0x00, 0x00, 0x00));
        edge.Freeze();

        foreach (var row in layout)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var keys = new List<(Border, string)>();
            foreach (var k in row)
            {
                var value = k;
                double width = k switch { "Espacio" => KeySpace, "Listo" => KeyDone, "⇧" or "⌫" or "?#" or "ABC" or "€" => KeyWide, _ => KeySize };

                string? glyph = k switch { "⌫" => "\uE750", "⇧" => "\uE752", "Listo" => InlineKeyboard ? "\uE721" : "\uE73E", _ => null };
                var label = k.Length == 1 && KbUpper ? k.ToUpperInvariant()
                          : k == "Espacio" ? L.T("espacio")
                          : k == "Listo" ? DoneLabel
                          : k is "⌫" or "⇧" ? ""
                          : k;
                var content = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                if (glyph != null)
                    content.Children.Add(new TextBlock
                    {
                        Text = glyph, FontFamily = iconFont, FontSize = k == "Listo" ? 20 : 24, Foreground = LightText,
                        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, label.Length > 0 ? 12 : 0, 0)
                    });
                if (label.Length > 0)
                    content.Children.Add(new TextBlock
                    {
                        Text = label,
                        FontSize = label.Length > 1 ? TypeScale.Body : 32,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = LightText,
                        VerticalAlignment = VerticalAlignment.Center
                    });

                var face = new Grid();
                face.Children.Add(new Border { CornerRadius = new CornerRadius(14), Background = sheen, IsHitTestVisible = false, Height = 38, VerticalAlignment = VerticalAlignment.Top });
                var flash = new Border { CornerRadius = new CornerRadius(14), Opacity = 0, IsHitTestVisible = false, Tag = "flash" };
                flash.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
                face.Children.Add(flash);
                face.Children.Add(content);
                string? badge = k switch { "⌫" => "X", "⇧" => "LT", "?#" or "ABC" => "View", "Espacio" => "Y", "Listo" => "RT", _ => null };
                if (badge != null)
                    face.Children.Add(new TextBlock
                    {
                        Text = badge, FontSize = 12, FontWeight = FontWeights.Bold, Opacity = 0.55, Foreground = LightText,
                        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 7, 8, 0),
                        Visibility = _settings.ShowHints ? Visibility.Visible : Visibility.Collapsed
                    });

                var cap = new Border
                {
                    CornerRadius = new CornerRadius(14),
                    BorderThickness = new Thickness(0, 0, 0, 3),
                    BorderBrush = edge,
                    Background = KeyFill(value),
                    Child = face,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = new ScaleTransform(1, 1)
                };
                if (value == "⇧")
                    face.Children.Add(new Border
                    {
                        Width = 22, Height = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromRgb(0x0B, 0x0C, 0x10)), Tag = "lock",
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 12),
                        Visibility = _kbCaps ? Visibility.Visible : Visibility.Collapsed, IsHitTestVisible = false
                    });
                var key = new Border
                {
                    Width = width,
                    Height = KeySize,
                    Margin = new Thickness(6),
                    Padding = new Thickness(0),
                    CornerRadius = new CornerRadius(17),
                    Background = Brushes.Transparent,
                    Cursor = Cursors.Hand,
                    Child = cap
                };
                Stylus.SetIsPressAndHoldEnabled(key, false);
                Stylus.SetIsTapFeedbackEnabled(key, false);
                Stylus.SetIsFlicksEnabled(key, false);
                key.TouchDown += (_, e) =>
                {
                    e.Handled = true;
                    key.CaptureTouch(e.TouchDevice);
                    if (value == "Listo") { SoundService.Play(UiSound.Move); FlashKey(value); }
                    else TouchKey(value);
                };
                key.TouchUp += (_, e) =>
                {
                    e.Handled = true;
                    key.ReleaseTouchCapture(e.TouchDevice);
                    StopKeyRepeat();
                    if (value == "Listo" && key.InputHitTest(e.GetTouchPoint(key).Position) != null) PressKey(value);
                };
                key.LostTouchCapture += (_, _) => StopKeyRepeat();
                key.MouseLeftButtonUp += (_, e) => { if (e.StylusDevice == null) PressKey(value); };
                panel.Children.Add(key);
                keys.Add((key, value));
            }
            KeyboardHost.Children.Add(panel);
            _keys.Add(keys);
        }
        KeyboardRtHint.Text = DoneLabel;
        _keyRow = Math.Clamp(_keyRow, 0, _keys.Count - 1);
        _keyCol = Math.Clamp(_keyCol, 0, _keys[_keyRow].Count - 1);
        UpdateKeyboardUi();
    }

    private string DoneLabel => InlineKeyboard ? L.T("Buscar") : L.T("Listo");

    private static bool FunctionKey(string value) => value is "⇧" or "⌫" or "?#" or "ABC" or "Espacio" or "," or ".";

    private Brush KeyFill(string value) =>
        value == "Listo" ? (Brush)FindResource("AccentBrush") : FunctionKey(value) ? ThemeService.Ink(0x12) : ThemeService.Ink(0x1F);

    private static Border KeyCapOf(Border key) => (Border)key.Child;

    private void UpdateKeyboardUi()
    {
        bool empty = _kbText.Length == 0;
        var (before, after) = KbSplit();
        KeyboardText.Text = before;
        KeyboardAfter.Text = empty ? (_kbMode != KbMode.Text ? L.T("Buscar juegos…") : "") : after;
        KeyboardAfter.Opacity = empty ? 0.5 : 1;
        ShowCaretInGrid();
        var accentInk = new SolidColorBrush(Color.FromRgb(0x0B, 0x0C, 0x10));
        for (int r = 0; r < _keys.Count; r++)
            for (int c = 0; c < _keys[r].Count; c++)
            {
                bool focused = r == _keyRow && c == _keyCol;
                var (key, value) = _keys[r][c];
                var cap = KeyCapOf(key);
                bool shift = value == "⇧" && (_kbShift || _kbCaps);
                bool accent = value == "Listo" || shift;
                cap.Background = focused ? FocusFill : accent ? (Brush)FindResource("AccentBrush") : KeyFill(value);
                FocusFx.Apply(key, focused);
                var ink = focused ? FocusInk : accent ? accentInk : LightText;
                foreach (var t in Texts(cap)) t.Foreground = ink;
            }
    }

    private static IEnumerable<TextBlock> Texts(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is TextBlock t) yield return t;
            foreach (var inner in Texts(child)) yield return inner;
        }
    }

    private void FlashKey(string value)
    {
        foreach (var row in _keys)
            foreach (var (key, v) in row)
            {
                if (v != value) continue;
                var cap = KeyCapOf(key);
                var flash = ((Grid)cap.Child).Children.OfType<Border>().FirstOrDefault(x => Equals(x.Tag, "flash"));
                flash?.BeginAnimation(OpacityProperty, new DoubleAnimation(0.55, 0, Motion.T(260)) { EasingFunction = Motion.Out });
                if (Customization.ReducedMotion || cap.RenderTransform is not ScaleTransform sc) return;
                var press = new DoubleAnimation(0.88, 1, Motion.T(220)) { EasingFunction = Motion.Spring };
                sc.BeginAnimation(ScaleTransform.ScaleXProperty, press);
                sc.BeginAnimation(ScaleTransform.ScaleYProperty, press);
                return;
            }
    }

    private int _kbCaret;

    private (string Before, string After) KbSplit()
    {
        _kbCaret = Math.Clamp(_kbCaret, 0, _kbText.Length);
        var shown = _kbMask && !_kbReveal ? new string('\u2022', _kbText.Length) : _kbText;
        var before = shown[.._kbCaret];
        if (before.Length > 44) before = "\u2026" + before[^44..];
        return (before, shown[_kbCaret..]);
    }

    private void ShowCaretInGrid()
    {
        if (!_gridOpen || !_kbOpen) return;
        if (_kbMode == KbMode.Search) UpdateSearchField();
        else if (_kbMode == KbMode.GridSearch)
        {
            var (before, after) = KbSplit();
            GridSearchText.Text = before + "\u258F" + after;
            GridSearchText.Opacity = 1;
        }
    }

    private void SetKbText(string text, int caret)
    {
        _kbText = text;
        _kbCaret = Math.Clamp(caret, 0, text.Length);
        if (InlineKeyboard)
        {
            _gridQuery = text.Trim();
            ScheduleGridSearch();
        }
        UpdateKeyboardUi();
    }

    private void InsertKbText(string value)
    {
        _kbCaret = Math.Clamp(_kbCaret, 0, _kbText.Length);
        SetKbText(_kbText.Insert(_kbCaret, value), _kbCaret + value.Length);
    }

    private void MoveKbCaret(int dir)
    {
        int next = Math.Clamp(_kbCaret + dir, 0, _kbText.Length);
        if (next == _kbCaret) return;
        _kbCaret = next;
        SoundService.Play(UiSound.Move);
        UpdateKeyboardUi();
    }

    private DispatcherTimer? _keyRepeat;

    private void TouchKey(string value)
    {
        SoundService.Play(UiSound.Move);
        PressKey(value);
        if (value != "⌫") return;
        StopKeyRepeat();
        int ticks = 0;
        _keyRepeat = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        _keyRepeat.Tick += (_, _) =>
        {
            if (++ticks < 8 || !_kbOpen) return;
            PressKey("⌫");
        };
        _keyRepeat.Start();
    }

    private void StopKeyRepeat()
    {
        _keyRepeat?.Stop();
        _keyRepeat = null;
    }

    private void PressKey(string value)
    {
        switch (value)
        {
            case "⌫":
                _kbCaret = Math.Clamp(_kbCaret, 0, _kbText.Length);
                if (_kbCaret > 0) SetKbText(_kbText.Remove(_kbCaret - 1, 1), _kbCaret - 1);
                break;
            case "Espacio": InsertKbText(" "); break;
            case "Listo": CloseKeyboard(accept: true, toResults: true); return;
            case "⇧": ToggleShift(); break;
            case "?#": _kbSymbols = true; BuildKeyboard(); FlashKey("ABC"); return;
            case "ABC": _kbSymbols = false; BuildKeyboard(); FlashKey("?#"); return;
            default:
                InsertKbText(KbUpper ? value.ToUpperInvariant() : value);
                if (_kbShift && !_kbCaps) { _kbShift = false; BuildKeyboard(); }
                break;
        }
        FlashKey(value);
    }

    private void ToggleShift()
    {
        var now = DateTime.Now;
        if (_kbSymbols) { _kbSymbols = false; _kbShift = true; }
        else if (_kbCaps) { _kbCaps = false; _kbShift = false; }
        else if (_kbShift && now - _kbShiftAt < TimeSpan.FromMilliseconds(450)) { _kbCaps = true; _kbShift = false; }
        else _kbShift = !_kbShift;
        _kbShiftAt = now;
        BuildKeyboard();
    }

    private void RememberSearch(string text)
    {
        var q = text.Trim();
        if (q.Length < 2) return;
        _settings.RecentSearches.RemoveAll(r => string.Equals(r, q, StringComparison.CurrentCultureIgnoreCase));
        _settings.RecentSearches.Insert(0, q);
        if (_settings.RecentSearches.Count > 6) _settings.RecentSearches.RemoveRange(6, _settings.RecentSearches.Count - 6);
        SettingsService.Save(_settings);
    }

    private void HandleKeyboardInput(PadButton b)
    {
        if (b == PadButton.Up && InlineKeyboard && _keyRow == 0)
        {
            CloseKeyboard(accept: true, toResults: true);
            return;
        }
        switch (b)
        {
            case PadButton.Left: _keyCol = Math.Max(0, _keyCol - 1); break;
            case PadButton.Right: _keyCol = Math.Min(_keys[_keyRow].Count - 1, _keyCol + 1); break;
            case PadButton.Up:
            case PadButton.Down:
                int nr = Math.Clamp(_keyRow + (b == PadButton.Up ? -1 : 1), 0, _keys.Count - 1);
                if (nr == _keyRow) break;
                double rel = _keys[_keyRow].Count > 1 ? _keyCol / (double)(_keys[_keyRow].Count - 1) : 0;
                _keyRow = nr;
                _keyCol = (int)Math.Round(rel * (_keys[nr].Count - 1));
                break;
            case PadButton.A: PressKey(_keys[_keyRow][_keyCol].Value); return;
            case PadButton.X: PressKey("⌫"); return;
            case PadButton.Y: PressKey("Espacio"); return;
            case PadButton.LB: MoveKbCaret(-1); return;
            case PadButton.RB: MoveKbCaret(1); return;
            case PadButton.LT: PressKey("⇧"); return;
            case PadButton.RT: PressKey("Listo"); return;
            case PadButton.Back: PressKey(_kbSymbols ? "ABC" : "?#"); return;
            case PadButton.Start:
                if (_kbMask) { _kbReveal = !_kbReveal; break; }
                PressKey("Listo");
                return;
            case PadButton.B: CloseKeyboard(accept: _kbMode != KbMode.Text); return;
        }
        UpdateKeyboardUi();
    }
}
