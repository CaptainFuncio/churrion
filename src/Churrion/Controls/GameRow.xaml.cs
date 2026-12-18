using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using HandheldLauncher.Models;

using HandheldLauncher.Services;
namespace HandheldLauncher.Controls;

public partial class GameRow : UserControl
{
    public const double GroupGap = 72;

    public static string ScrollStyle { get; set; } = "smooth";
    public static string TitleMode { get; set; } = "current";
    private static int Before => CardItem.CurrentFocusMode == "deck" ? 6 : 2;

    private CardLayout _layout = CardLayout.All[0];
    private IReadOnlyList<GameEntry> _games = Array.Empty<GameEntry>();
    private IReadOnlyList<int>? _starts;

    private List<CardItem> _items = new();
    private readonly Dictionary<int, CardItem> _loop = new();
    private bool _infinite;
    private readonly ObservableCollection<CardItem> _visible = new();
    private int _index = None;
    private bool _active;
    private string _chipsKey = "";

    private static readonly Brush ChipIdle = Frozen(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF));

    private static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    public event Action<GameRow, int>? ChipClicked;
    public event Action<GameRow, GameEntry>? SelectionChanged;
    public event Action<GameRow, int>? CardClicked;
    public event Action<GameRow, int>? Wheel;

    public GameRow()
    {
        InitializeComponent();
        Items.ItemsSource = _visible;
    }

    public CardLayout Layout => _layout;
    public const double Small = 0.78;
    public static bool ConsoleMode => CardItem.CurrentFocusMode == "console";
    private static bool CodeShaped => CardItem.CurrentFocusMode is "console" or "depth" or "curve" or "card3d" or "deck" or "wave";

    private readonly Dictionary<CardItem, CardParts> _cards = new();

    private sealed record CardParts(Grid Root, ScaleTransform Scale, SkewTransform Skew, RotateTransform Turn, TranslateTransform Push, FrameworkElement Ring, FrameworkElement Title, FrameworkElement? Small);

    public double Step => ConsoleMode ? Math.Round(_layout.Width * Small) + _layout.Gap : _layout.Step;
    private int After => (int)Math.Ceiling(1920 / Step) + 1;

    public void Rebuild()
    {
        if (_games.Count > 0) SetItems(_games, Selected?.Id, _starts);
    }

    public void ApplyLayout(CardLayout layout)
    {
        Height = layout.RowHeight;
        if (layout == _layout) return;
        _layout = layout;
        var id = Selected?.Id;
        if (_games.Count > 0) SetItems(_games, id, _starts);
    }

    public int Count => _items.Count;
    public int SelectedIndex => _index == None ? -1 : _index;
    public GameEntry? Selected => Has(_index) ? Item(_index).Game : null;

    public bool Infinite
    {
        get => _infinite;
        set
        {
            if (_infinite == value) return;
            _infinite = value;
            if (_games.Count > 0) SetItems(_games, Selected?.Id, _starts);
        }
    }

    private bool Looping => _infinite && _items.Count > 1;

    private int Wrap(int v) => ((v % _items.Count) + _items.Count) % _items.Count;

    private double Period => _items.Count == 0 ? 0 : _items[^1].X + Step;

    private const int None = int.MinValue;

    private bool Has(int v) => v != None && _items.Count > 0 && (Looping || (v >= 0 && v < _items.Count));

    private CardItem Item(int v)
    {
        if (!Looping) return _items[v];
        int b = Wrap(v);
        if (v == b) return _items[b];
        if (_loop.TryGetValue(v, out var c)) return c;
        int cycle = (int)Math.Floor(v / (double)_items.Count);
        var src = _items[b];
        c = new CardItem(src.Game, v, cycle * Period + src.X, src.W, src.H, src.Wide);
        _loop[v] = c;
        return c;
    }

    public void SetHeader(string title, string subtitle)
    {
        TitleText.Text = title;
        SubText.Text = subtitle;
        SubPanel.Visibility = string.IsNullOrEmpty(subtitle) ? Visibility.Collapsed : Visibility.Visible;
    }

    public void SetChips(IReadOnlyList<(ImageSource? Icon, string Text, bool Active)> chips, bool focused = false)
    {
        var key = string.Join("|", chips.Select(c => c.Text + c.Active + (c.Icon != null))) + focused;
        if (key == _chipsKey) return;
        _chipsKey = key;
        ChipsPanel.Children.Clear();
        for (int i = 0; i < chips.Count; i++)
        {
            var (icon, text, active) = chips[i];
            bool lit = active && focused;
            var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (icon != null)
                content.Children.Add(new Image { Source = icon, Width = 20, Height = 20, Margin = new Thickness(0, 0, 8, 0) });
            var label = new TextBlock
            {
                Text = text,
                FontSize = TypeScale.Caption,
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                Opacity = active ? 1 : 0.7,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (lit) label.SetResourceReference(TextBlock.ForegroundProperty, "FocusTextBrush");
            content.Children.Add(label);
            var chip = new Border
            {
                Height = 40,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(16, 0, 16, 0),
                Margin = new Thickness(0, 0, 8, 0),
                BorderThickness = new Thickness(1.5),
                Child = content,
                Cursor = Cursors.Hand,
                Tag = i
            };
            if (lit) chip.SetResourceReference(Border.BackgroundProperty, "FocusBrush");
            else chip.Background = active ? ChipIdle : Brushes.Transparent;
            FocusFx.Apply(chip, lit, "rowchips", i);
            if (active && !focused) chip.SetResourceReference(Border.BorderBrushProperty, "PanelEdgeBrush");
            chip.MouseLeftButtonUp += (s, e) => { if (s is Border { Tag: int n }) { e.Handled = true; ChipClicked?.Invoke(this, n); } };
            ChipsPanel.Children.Add(chip);
        }
        if (!focused) FocusFx.Forget("rowchips");
    }

    public void SetItems(IEnumerable<GameEntry> games, string? selectId, IEnumerable<int>? groupStarts = null)
    {
        _games = games as IReadOnlyList<GameEntry> ?? games.ToList();
        _starts = groupStarts?.ToList();
        var starts = _starts == null ? new HashSet<int>() : new HashSet<int>(_starts);
        double x = 0;
        var l = _layout;
        _items = _games.Select((g, i) =>
        {
            if (i > 0) x += Step + (starts.Contains(i) ? GroupGap : 0);
            return new CardItem(g, i, x, l.Width, l.Height, l.Wide);
        }).ToList();
        CountText.Text = _items.Count.ToString();
        CountBadge.Visibility = _items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _cards.Clear();
        _visible.Clear();
        _loop.Clear();
        _index = None;
        var i = selectId == null ? 0 : IndexOf(selectId);
        Select(Math.Max(0, i), animate: false);
    }

    public bool IsActive
    {
        get => _active;
        set
        {
            _active = value;
            foreach (var c in _visible) c.IsSelected = value && c.Index == _index;
            ShapeAll(true);
        }
    }

    public bool Move(int delta) => _items.Count > 0 && Select(_index + delta, animate: true);

    public bool Select(int index, bool animate)
    {
        if (_items.Count == 0) { _index = None; return false; }
        if (!Looping) index = Math.Clamp(index, 0, _items.Count - 1);
        if (index == _index) return false;

        if (Has(_index)) Item(_index).IsSelected = false;
        _index = index;
        UpdateWindow();
        Item(index).IsSelected = _active;
        ShapeAll(animate);
        if (animate && CardItem.CurrentFocusMode == "wave" && !Services.Customization.ReducedMotion) Wave();

        var x = -Item(index).X;
        if (animate && !Services.Customization.ReducedMotion && ScrollStyle != "none")
        {
            var (ms, ease) = ScrollStyle switch
            {
                "fast" => (120, (IEasingFunction)Motion.Out),
                "elastic" => (380, new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 }),
                "slow" => (380, Motion.InOut),
                "glide" => (440, new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 6 }),
                "spring" => (620, new ElasticEase { EasingMode = EasingMode.EaseOut, Oscillations = 1, Springiness = 6 }),
                "cinema" => (520, new SineEase { EasingMode = EasingMode.EaseInOut }),
                _ => (220, Motion.Out)
            };
            Shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, Motion.T(ms)) { EasingFunction = ease });
        }
        else
        {
            Shift.BeginAnimation(TranslateTransform.XProperty, null);
            Shift.X = x;
        }

        SelectionChanged?.Invoke(this, Item(index).Game);
        return true;
    }

    private double _dragBase;
    private bool _dragging;

    public bool IsDragging => _dragging;

    public void BeginDrag()
    {
        if (_items.Count == 0) return;
        var x = Shift.X;
        Shift.BeginAnimation(TranslateTransform.XProperty, null);
        Shift.X = x;
        _dragBase = x;
        _dragging = true;
    }

    public bool DragTo(double dx)
    {
        if (!_dragging || _items.Count == 0) return false;
        double min = -_items[^1].X, max = 0;
        double x = _dragBase + dx;
        if (!Looping)
        {
            if (x > max) x = max + (x - max) * 0.35;
            else if (x < min) x = min + (x - min) * 0.35;
        }
        Shift.X = x;
        return SetIndex(Nearest(-x), null);
    }

    public bool EndDrag(double velocity)
    {
        if (!_dragging) return false;
        _dragging = false;
        if (_items.Count == 0) return false;

        double from = Shift.X;
        double projected = from + Math.Clamp(velocity, -9000, 9000) * 0.32;
        int target = Nearest(-projected);
        double to = -Item(target).X;
        int start = Nearest(-from);
        bool changed = SetIndex(target, start);

        double dist = Math.Abs(to - from);
        var anim = new DoubleAnimation(from, to, Motion.T(Math.Clamp(240 + dist * 0.22, 260, 720)))
        {
            EasingFunction = Motion.Out
        };
        anim.Completed += (_, _) => { if (!_dragging) UpdateWindow(); };
        Shift.BeginAnimation(TranslateTransform.XProperty, anim);
        return changed;
    }

    private int Nearest(double pos)
    {
        if (Looping)
        {
            int cycle = (int)Math.Floor(pos / Period);
            int b = NearestBase(pos - cycle * Period);
            int v = cycle * _items.Count + b;
            double best = Math.Abs(Item(v).X - pos);
            foreach (var n in new[] { v - 1, v + 1 })
                if (Math.Abs(Item(n).X - pos) < best) { best = Math.Abs(Item(n).X - pos); v = n; }
            return v;
        }
        return NearestBase(pos);
    }

    private int NearestBase(double pos)
    {
        int lo = 0, hi = _items.Count - 1;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (_items[mid].X < pos) lo = mid + 1; else hi = mid;
        }
        if (lo > 0 && Math.Abs(_items[lo - 1].X - pos) < Math.Abs(_items[lo].X - pos)) lo--;
        return lo;
    }

    private bool SetIndex(int index, int? spanFrom)
    {
        if (!Looping) index = Math.Clamp(index, 0, _items.Count - 1);
        if (index == _index && spanFrom == null) return false;
        bool changed = index != _index;
        if (Has(_index)) Item(_index).IsSelected = false;
        _index = index;
        UpdateWindow(spanFrom);
        Item(index).IsSelected = _active;
        if (changed) ShapeAll(true);
        if (changed) SelectionChanged?.Invoke(this, Item(index).Game);
        return changed;
    }

    private const int Spare = 4;
    private bool _warmPending;

    private (int From, int To) Bounds(int from, int to) =>
        Looping ? (from, to) : (Math.Max(0, from), Math.Min(_items.Count - 1, to));

    private void UpdateWindow(int? spanFrom = null)
    {
        if (_index == None || _items.Count == 0) return;
        int lowIdx = spanFrom is int s ? Math.Min(s, _index) : _index;
        int highIdx = spanFrom is int e ? Math.Max(e, _index) : _index;
        var (from, to) = Bounds(lowIdx - Before, highIdx + After);
        var (keepFrom, keepTo) = Bounds(from - Spare * 2, to + Spare * 2);

        for (int k = _visible.Count - 1; k >= 0; k--)
        {
            var i = _visible[k].Index;
            if (i < keepFrom || i > keepTo) _visible.RemoveAt(k);
        }
        if (Looping)
            foreach (var key in _loop.Keys.Where(k => k < keepFrom || k > keepTo).ToList()) _loop.Remove(key);

        var present = new HashSet<int>();
        foreach (var c in _visible) present.Add(c.Index);
        for (int i = from; i <= to; i++)
            if (!present.Contains(i)) _visible.Add(Item(i));
        ScheduleWarm();
    }

    private void ScheduleWarm()
    {
        if (_warmPending) return;
        _warmPending = true;
        Dispatcher.BeginInvoke(() =>
        {
            _warmPending = false;
            if (_index == None || _items.Count == 0 || _dragging) return;
            var (from, to) = Bounds(_index - Before - Spare, _index + After + Spare);
            var present = new HashSet<int>();
            foreach (var c in _visible) present.Add(c.Index);
            for (int i = from; i <= to; i++)
                if (!present.Contains(i)) _visible.Add(Item(i));
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    public FrameworkElement? SelectedCard() =>
        Has(_index) && _cards.TryGetValue(Item(_index), out var p) && p.Root.IsLoaded ? p.Root : null;

    public int IndexOf(string gameId)
    {
        int b = _items.FindIndex(c => c.Game.Id == gameId);
        if (b < 0 || !Looping || _index == None) return b;
        int baseIdx = _index - Wrap(_index);
        int v = baseIdx + b;
        if (v - _index > _items.Count / 2) v -= _items.Count;
        else if (_index - v > _items.Count / 2) v += _items.Count;
        return v;
    }

    public IEnumerable<GameEntry> Range(int before, int after)
    {
        if (_index == None || _items.Count == 0) yield break;
        if (Looping)
        {
            var seen = new HashSet<int>();
            for (int k = _index - before; k <= _index + after; k++)
                if (seen.Add(Wrap(k))) yield return _items[Wrap(k)].Game;
            yield break;
        }
        int from = Math.Max(0, _index - before), to = Math.Min(_items.Count - 1, _index + after);
        for (int k = from; k <= to; k++) yield return _items[k].Game;
    }

    private void Card_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Grid { DataContext: CardItem c } root) return;
        var ring = root.Children.OfType<FrameworkElement>().FirstOrDefault(x => x.Name == "Ring");
        var title = root.Children.OfType<FrameworkElement>().FirstOrDefault(x => x.Name == "SelTitle");
        if (ring == null || title == null) return;
        var small = root.Children.OfType<FrameworkElement>().FirstOrDefault(x => x.Name == "CardTitle");
        var parts = new CardParts(root, new ScaleTransform(), new SkewTransform(), new RotateTransform(), new TranslateTransform(), ring, title, small);
        _cards[c] = parts;
        if (!CodeShaped)
        {
            Titles(c, parts, false);
            return;
        }
        root.RenderTransformOrigin = CardItem.CurrentFocusMode switch
        {
            "depth" or "card3d" or "deck" or "wave" => new Point(0, 1),
            "curve" => new Point(0, 0.5),
            _ => new Point(0, 0)
        };
        root.RenderTransform = new TransformGroup { Children = { parts.Scale, parts.Skew, parts.Turn, parts.Push } };
        Shape(c, parts, false);
    }

    private void Card_Unloaded(object sender, RoutedEventArgs e)
    {
        if (sender is Grid { DataContext: CardItem c } root && _cards.TryGetValue(c, out var p) && p.Root == root)
            _cards.Remove(c);
    }

    private void ShapeAll(bool animate)
    {
        foreach (var (c, p) in _cards)
            if (CodeShaped) Shape(c, p, animate);
            else Titles(c, p, animate);
    }

    private void Titles(CardItem c, CardParts p, bool animate)
    {
        bool sel = c.Index == _index;
        double big = TitleMode == "current" && sel ? 1 : 0;
        double small = CardItem.CurrentFocusMode == "deck" && !sel ? 0 : 0.85;
        bool motion = animate && !Services.Customization.ReducedMotion;
        void To(UIElement e, double v, int ms)
        {
            if (motion) e.BeginAnimation(OpacityProperty, new DoubleAnimation(v, Motion.T(ms)));
            else
            {
                e.BeginAnimation(OpacityProperty, null);
                e.Opacity = v;
            }
        }
        To(p.Title, big, big > 0 ? 360 : 120);
        if (p.Small != null) To(p.Small, small, 200);
    }

    private double DeckStep => Math.Max(16, 30 + _layout.Gap);

    private void Shape(CardItem c, CardParts p, bool animate)
    {
        bool sel = c.Index == _index;
        int d = c.Index - _index;
        double scaleX = sel ? 1 : Small, scaleY = scaleX, skew = 0, opacity = 1, turn = 0, lift = 0;
        double push = c.Index > _index ? Math.Round(c.W * (1 - Small)) : 0;
        switch (CardItem.CurrentFocusMode)
        {
            case "depth":
            {
                static double S(int k) => k == 0 ? 1.1 : Math.Max(0.8, 1 - 0.05 * Math.Abs(k));
                scaleX = scaleY = S(d);
                push = 0;
                if (d > 0)
                {
                    push = c.W * (S(0) - 1);
                    for (int j = 1; j < d; j++) push -= c.W * (1 - S(j));
                }
                opacity = sel ? 1 : Math.Max(0.4, 1 - 0.14 * Math.Abs(d));
                break;
            }
            case "curve":
            {
                static double A(int k) => Math.Min(60, 20 * Math.Abs(k)) * Math.PI / 180;
                static double Sx(int k) => k == 0 ? 1.08 : Math.Cos(A(k));
                scaleX = Sx(d);
                scaleY = sel ? 1.08 : Math.Max(0.82, 1 - 0.05 * Math.Abs(d));
                skew = sel ? 0 : -Math.Sign(d) * A(d) * 180 / Math.PI * 0.2;
                push = 0;
                if (d > 0)
                {
                    push = c.W * (Sx(0) - 1);
                    for (int j = 1; j < d; j++) push -= c.W * (1 - Sx(j));
                }
                else if (d < 0)
                    for (int j = d; j < 0; j++) push += c.W * (1 - Sx(j));
                opacity = sel ? 1 : Math.Max(0.45, 1 - 0.13 * Math.Abs(d));
                break;
            }
            case "deck":
            {
                double baseX = Has(_index) ? Item(_index).X : 0;
                double offset = c.X - baseX;
                int k = Math.Abs(d);
                double s = sel ? 1.1 : Math.Max(0.8, 1 - 0.04 * k);
                scaleX = scaleY = s;
                double center = 864 - c.W * 1.1 / 2;
                double left = d == 0 ? center
                    : d > 0 ? center + c.W * 1.1 * 0.45 + k * DeckStep
                    : center + c.W * 1.1 * 0.55 - k * DeckStep - c.W * s;
                push = left - offset;
                turn = Math.Sign(d) * Math.Min(k * 3, 12);
                lift = k * 6;
                opacity = sel ? 1 : k < 6 ? Math.Max(0.35, 1 - 0.12 * k) : 0;
                if (VisualTreeHelper.GetParent(p.Root) is UIElement holder) Panel.SetZIndex(holder, 100 - Math.Abs(d));
                break;
            }
            case "wave":
                scaleX = scaleY = sel ? 1.08 : 1;
                push = d > 0 ? Math.Round(c.W * 0.08) : 0;
                break;
            case "card3d":
                scaleX = sel ? 1.05 : 1;
                scaleY = sel ? 1.1 : 1;
                skew = sel ? -3 : 0;
                push = d > 0 ? Math.Round(c.W * 0.05) : 0;
                break;
        }
        bool motion = animate && !Services.Customization.ReducedMotion && ScrollStyle != "none";
        var ms = ScrollStyle switch { "fast" => 120, "slow" or "elastic" => 380, "glide" => 420, "cinema" => 480, "spring" => 520, _ => 240 };

        void To(DependencyObject target, DependencyProperty prop, double value, int duration, bool spring = false)
        {
            if (motion)
                ((IAnimatable)target).BeginAnimation(prop, new DoubleAnimation(value, Motion.T(duration))
                {
                    EasingFunction = spring ? new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 } : Motion.Out
                });
            else
            {
                ((IAnimatable)target).BeginAnimation(prop, null);
                target.SetValue(prop, value);
            }
        }

        To(p.Scale, ScaleTransform.ScaleXProperty, scaleX, sel ? ms + 80 : ms, sel);
        To(p.Scale, ScaleTransform.ScaleYProperty, scaleY, sel ? ms + 80 : ms, sel);
        To(p.Skew, SkewTransform.AngleYProperty, skew, sel ? ms + 80 : ms, sel);
        To(p.Push, TranslateTransform.XProperty, push, ms);
        To(p.Turn, RotateTransform.AngleProperty, turn, ms);
        if (CardItem.CurrentFocusMode != "wave") To(p.Push, TranslateTransform.YProperty, lift, ms);
        To(p.Root, OpacityProperty, opacity, ms);

        To(p.Ring, OpacityProperty, c.IsSelected ? 1 : 0, ms);
        Titles(c, p, motion);
    }

    private void Wave()
    {
        foreach (var (c, p) in _cards)
        {
            int d = Math.Abs(c.Index - _index);
            if (d > 8) continue;
            var hop = new DoubleAnimationUsingKeyFrames { BeginTime = Motion.T(d * 45), Duration = Motion.T(420) };
            hop.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(0)));
            hop.KeyFrames.Add(new EasingDoubleKeyFrame(d == 0 ? -12 : -22, KeyTime.FromPercent(0.4), new SineEase { EasingMode = EasingMode.EaseOut }));
            hop.KeyFrames.Add(new EasingDoubleKeyFrame(4, KeyTime.FromPercent(0.75), new SineEase { EasingMode = EasingMode.EaseIn }));
            hop.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(1), new SineEase { EasingMode = EasingMode.EaseOut }));
            p.Push.BeginAnimation(TranslateTransform.YProperty, hop);
        }
    }

    private void Card_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: CardItem c })
        {
            CardClicked?.Invoke(this, c.Index);
            e.Handled = true;
        }
    }

    private void Row_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        Wheel?.Invoke(this, e.Delta > 0 ? -1 : 1);
        e.Handled = true;
    }
}
