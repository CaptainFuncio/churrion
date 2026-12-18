using System.Windows;
using System.Windows.Controls;

namespace HandheldLauncher.Controls;

public enum GlassLayer { Main, Menu }

public class GlassPanel : ContentControl
{
    public static readonly HashSet<GlassPanel> Live = new();
    public static event Action? Changed;

    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
        nameof(CornerRadius), typeof(CornerRadius), typeof(GlassPanel), new PropertyMetadata(new CornerRadius(24)));

    public static readonly DependencyProperty BackdropProperty = DependencyProperty.Register(
        nameof(Backdrop), typeof(bool), typeof(GlassPanel), new PropertyMetadata(true));

    public static readonly DependencyProperty ChromelessProperty = DependencyProperty.Register(
        nameof(Chromeless), typeof(bool), typeof(GlassPanel), new PropertyMetadata(false));

    public bool Chromeless
    {
        get => (bool)GetValue(ChromelessProperty);
        set => SetValue(ChromelessProperty, value);
    }

    public static readonly DependencyProperty LayerProperty = DependencyProperty.Register(
        nameof(Layer), typeof(GlassLayer), typeof(GlassPanel), new PropertyMetadata(GlassLayer.Main));

    public CornerRadius CornerRadius
    {
        get => (CornerRadius)GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    public bool Backdrop
    {
        get => (bool)GetValue(BackdropProperty);
        set => SetValue(BackdropProperty, value);
    }

    public GlassLayer Layer
    {
        get => (GlassLayer)GetValue(LayerProperty);
        set => SetValue(LayerProperty, value);
    }

    private bool Tracked => Backdrop && Layer == GlassLayer.Main;

    public GlassPanel()
    {
        SetResourceReference(CornerRadiusProperty, "PanelRadius");
        Loaded += (_, _) => { if (Tracked && Live.Add(this)) Changed?.Invoke(); };
        Unloaded += (_, _) => { if (Live.Remove(this)) Changed?.Invoke(); };
        SizeChanged += (_, _) => { if (Tracked) Changed?.Invoke(); };
        IsVisibleChanged += (_, _) => { if (Tracked) Changed?.Invoke(); };
    }
}
