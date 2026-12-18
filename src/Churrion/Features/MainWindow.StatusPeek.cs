using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private void ShowStatusPeek(bool show)
    {
        bool visible = StatusPeek.Visibility == Visibility.Visible;
        if (!show)
        {
            if (visible) StatusPeek.Visibility = Visibility.Collapsed;
            return;
        }
        StatusPeekRows.Children.Clear();
        bool online = SystemStatus.NetworkAvailable();
        if (_radios.HasWifi || online)
            AddPeekRow("\uE701", _radios.HasWifi ? (!_radios.WifiOn ? L.T("Desactivado") : RadioService.WifiName() ?? L.T("Sin conexión")) : L.T("Conectado por cable"), "Wi‑Fi");
        if (_radios.HasBluetooth)
            AddPeekRow("\uE702", _radios.BluetoothOn ? L.T("Activado") : L.T("Desactivado"), "Bluetooth");
        var (pct, charging, hasBattery) = SystemStatus.Battery();
        if (hasBattery && pct is int p)
        {
            string main = charging ? L.F("{0} % · cargando", p)
                : SystemStatus.FormatTimeLeft(SystemStatus.BatteryTimeLeft()) is { } left ? L.F("{0} % · quedan {1}", p, left)
                : $"{p} %";
            AddPeekRow(charging ? "\uE83E" : "\uE83F", main, L.T("Batería"));
        }
        StatusPeekRows.Children.Add(new Border { Height = 1, Background = ThemeService.Ink(0x22), Margin = new Thickness(0, 6, 0, 16) });
        StatusPeekRows.Children.Add(new TextBlock { Text = L.T("A abre el centro de control"), FontSize = TypeScale.Caption, Opacity = 0.72 });
        if (!visible)
        {
            StatusPeek.Visibility = Visibility.Visible;
            if (!Customization.ReducedMotion)
            {
                StatusPeek.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.Fast) { EasingFunction = Motion.Out });
            }
        }
    }

    private void AddPeekRow(string icon, string title, string sub)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(new TextBlock { Style = (Style)FindResource("Icon"), Text = icon, FontSize = 22, VerticalAlignment = VerticalAlignment.Center });
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = title, FontSize = TypeScale.Body, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock { Text = sub, FontSize = TypeScale.Caption, Opacity = 0.68, Margin = new Thickness(0, 2, 0, 0) });
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        StatusPeekRows.Children.Add(row);
    }
}
