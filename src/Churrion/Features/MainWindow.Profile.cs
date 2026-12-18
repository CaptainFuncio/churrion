using System.Windows;
using System.Windows.Media;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private async Task LoadProfileAsync()
    {
        await UserProfile.LoadAsync();
        if (UserProfile.Avatar is { } avatar)
        {
            ProfileAvatar.Fill = new ImageBrush(avatar) { Stretch = Stretch.UniformToFill };
            ProfileAvatar.Visibility = Visibility.Visible;
            ProfileInitial.Visibility = Visibility.Collapsed;
        }
        else if (UserProfile.Name.Length > 0)
            ProfileInitial.Text = UserProfile.Name[..1].ToUpperInvariant();
    }

    private void OpenProfile()
    {
        FocusTop(null);
        OpenPopup(PopupKind.Profile, centered: true);
    }

    private double RecentPlay(GameEntry g) => Math.Max(_library.RecentMinutes(g.Id, 14), g.SteamTwoWeeks);

    private string ProfileSummary()
    {
        double total = _all.Sum(g => g.PlayMinutes);
        int played = _all.Count(g => g.PlayMinutes >= 1);
        return total >= 1
            ? L.F("{0} jugadas en total  ·  {1} juegos", FormatPlaytime(total), played)
            : L.T("Aún no hay horas registradas");
    }

    private void LoadProfileBanner()
    {
        PopupBannerLogo.Source = null;
        PopupBannerLogo.Visibility = Visibility.Collapsed;
        PopupBannerTitle.Visibility = Visibility.Visible;
        PopupBannerArt.Background = null;
        if (UserProfile.Avatar is { } avatar)
            PopupBannerAvatar.Fill = new ImageBrush(avatar) { Stretch = Stretch.UniformToFill };
        var top = _all.Where(g => g.PlayMinutes >= 1).OrderByDescending(RecentPlay).ThenByDescending(g => g.PlayMinutes).FirstOrDefault();
        if (top != null) _ = LoadProfileArtAsync(top);
    }

    private async Task LoadProfileArtAsync(GameEntry g)
    {
        _bannerCts?.Cancel();
        var cts = _bannerCts = new CancellationTokenSource();
        try
        {
            var hero = await _art.GetAsync(g, ArtKind.Hero, cts.Token);
            if (cts.IsCancellationRequested || hero == null || _popupRoot != PopupKind.Profile) return;
            PopupBannerArt.Background = new ImageBrush(hero) { Stretch = Stretch.UniformToFill };
            PopupBannerArt.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.3, 1, Motion.T(300)));
        }
        catch (OperationCanceledException) { }
    }

    private void BuildProfileItems(List<MenuEntry> items)
    {
        double recent = _all.Sum(RecentPlay);
        var mostPlayed = _all.Where(g => g.PlayMinutes >= 1).OrderByDescending(g => g.PlayMinutes).FirstOrDefault();
        var last = _all.Where(g => g.LastPlayed != null).OrderByDescending(g => g.LastPlayed).FirstOrDefault();

        var tiles = new List<(string Icon, string Label, string State, bool On, Action Toggle)>
        {
            ("\uE916", L.T("Últimas 2 semanas"), recent >= 1 ? FormatPlaytime(recent) : "—", false, () => { })
        };
        if (mostPlayed != null)
            tiles.Add(("\uE735", L.T("Más jugado"), $"{mostPlayed.Title}  ·  {FormatPlaytime(mostPlayed.PlayMinutes)}", false, () => GoToGame(mostPlayed)));
        if (last != null)
            tiles.Add(("\uE823", L.T("Último jugado"), $"{last.Title}  ·  {LastPlayedShort(last.LastPlayed!.Value)}", false, () => GoToGame(last)));
        if (TileRow(tiles) is { } row) items.Add(row);

        var top = _all.Where(g => g.PlayMinutes >= 1).OrderByDescending(g => g.PlayMinutes).Take(5).ToList();
        if (top.Count == 0) return;
        items.Add(MenuEntry.Header(L.T("Tus más jugados")));
        foreach (var g in top)
        {
            var game = g;
            var recentText = RecentPlay(game) >= 1 ? L.F("{0} estas 2 semanas", FormatPlaytime(RecentPlay(game))) : SourceName(game.Source);
            items.Add(new("", game.Title, $"{FormatPlaytime(game.PlayMinutes)}  ·  {recentText}", () => GoToGame(game))
            {
                Image = game.Cover ?? game.SourceIcon
            });
        }
    }

    private void GoToGame(GameEntry g)
    {
        ClosePopup();
        if (!g.IsInstalled && g.DownloadProgress == null)
        {
            ShowInstallDetails(g);
            return;
        }
        if (_rowIndex != 0 && _rows.FindIndex(r => !r.Installables) is var home and >= 0) SwitchRow(home);
        _query = "";
        ApplyView(g.Id);
    }
}
