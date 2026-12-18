using System.ComponentModel;
using System.Windows.Media;

namespace HandheldLauncher.Models;

public enum GameSource { Steam, Epic, GOG, Xbox, Manual, EA, Ubisoft, BattleNet, GamePass }

public enum ArtLoad { None, Loading, Missing, Ready }

public class GameEntry : INotifyPropertyChanged
{
    public string Id { get; set; } = "";
    private string _title = "";
    public string Title
    {
        get => _title;
        set { if (_title != value) { _title = value; Raise(nameof(Title)); } }
    }

    public string? DetectedTitle { get; set; }

    public bool IsMoreCard { get; set; }

    public bool DownloadAssumed { get; set; }

    public static string Pretty(string title)
    {
        var t = title.Trim();
        if (t.Length < 6 || t.Contains(' ')) return t;
        t = t.Replace('_', ' ').Replace('-', ' ');
        if (t.Contains(' ')) return t.Trim();
        var sb = new System.Text.StringBuilder();
        int lowerRun = 0;
        for (int i = 0; i < t.Length; i++)
        {
            char c = t[i];
            if (i > 0 && char.IsUpper(c))
            {
                char prev = t[i - 1];
                bool nextLower = i + 1 < t.Length && char.IsLower(t[i + 1]);
                if ((char.IsLower(prev) && lowerRun >= 2) || (char.IsUpper(prev) && nextLower && i >= 2)) sb.Append(' ');
            }
            else if (i > 0 && char.IsDigit(c) && char.IsLetter(t[i - 1]) && lowerRun >= 2) sb.Append(' ');
            sb.Append(c);
            lowerRun = char.IsLower(c) ? lowerRun + 1 : 0;
        }
        return sb.ToString();
    }
    public GameSource Source { get; set; }
    public string LaunchTarget { get; set; } = "";
    public string? Arguments { get; set; }
    public string? WorkingDirectory { get; set; }
    public string? SteamAppId { get; set; }
    public string? EpicNamespace { get; set; }
    public string? EpicItemId { get; set; }
    public string? EpicAppName { get; set; }
    public string? GogId { get; set; }
    public string? XboxProductId { get; set; }
    public string? InstallPath { get; set; }
    public string? PackageFullName { get; set; }
    public string? UninstallCommand { get; set; }
    public DateTime? InstalledAt { get; set; }
    public DateTime? LastPlayed { get; set; }
    public int Launches { get; set; }
    public double TrackedMinutes { get; set; }
    public double SteamMinutes { get; set; }
    public double SteamTwoWeeks { get; set; }
    public double PlayMinutes => Math.Max(TrackedMinutes, SteamMinutes);
    public bool IsHidden { get; set; }

    private bool _isInstalled = true;
    public bool IsInstalled
    {
        get => _isInstalled;
        set { if (_isInstalled != value) { _isInstalled = value; Raise(nameof(IsInstalled)); } }
    }

    private double? _progress;
    public double? DownloadProgress
    {
        get => _progress;
        set
        {
            if (_progress == value) return;
            _progress = value;
            Raise(nameof(DownloadProgress));
            Raise(nameof(ProgressText));
        }
    }

    public string? ProgressText => _progress is double ? L.T("Descargando") : null;

    private ImageSource? _cover;
    public ImageSource? Cover
    {
        get => _cover;
        set { _cover = value; Raise(nameof(Cover)); }
    }
    public bool CoverRequested { get; set; }

    private ArtLoad _coverState;
    public ArtLoad CoverState
    {
        get => _coverState;
        set { if (_coverState != value) { _coverState = value; Raise(nameof(CoverState)); } }
    }

    private ImageSource? _banner;
    public ImageSource? Banner
    {
        get => _banner;
        set { _banner = value; Raise(nameof(Banner)); }
    }
    public bool BannerRequested { get; set; }

    private ArtLoad _bannerState;
    public ArtLoad BannerState
    {
        get => _bannerState;
        set { if (_bannerState != value) { _bannerState = value; Raise(nameof(BannerState)); } }
    }

    private ImageSource? _sourceIcon;
    public ImageSource? SourceIcon
    {
        get => _sourceIcon;
        set { if (!ReferenceEquals(_sourceIcon, value)) { _sourceIcon = value; Raise(nameof(SourceIcon)); } }
    }

    private bool _isFavorite;
    public bool IsFavorite
    {
        get => _isFavorite;
        set { if (_isFavorite != value) { _isFavorite = value; Raise(nameof(IsFavorite)); } }
    }

    public string SourceLabel => Source switch
    {
        GameSource.Epic => "Epic Games",
        GameSource.EA => "EA app",
        GameSource.Ubisoft => "Ubisoft Connect",
        GameSource.BattleNet => "Battle.net",
        GameSource.Manual => L.T("Añadido"),
        var s => s.ToString()
    };
    public string SourceLetter => SourceLabel.Substring(0, 1);

    public GameEntry Clone()
    {
        var c = new GameEntry();
        c.CopyFrom(this);
        return c;
    }

    public void CopyFrom(GameEntry o)
    {
        Id = o.Id;
        Title = o.Title;
        DetectedTitle = null;
        Source = o.Source;
        LaunchTarget = o.LaunchTarget;
        Arguments = o.Arguments;
        WorkingDirectory = o.WorkingDirectory;
        SteamAppId = o.SteamAppId;
        EpicNamespace = o.EpicNamespace ?? EpicNamespace;
        EpicItemId = o.EpicItemId ?? EpicItemId;
        EpicAppName = o.EpicAppName ?? EpicAppName;
        GogId = o.GogId ?? GogId;
        XboxProductId = o.XboxProductId ?? XboxProductId;
        InstallPath = o.InstallPath;
        PackageFullName = o.PackageFullName;
        UninstallCommand = o.UninstallCommand;
        InstalledAt = o.InstalledAt;
        if (o.LastPlayed != null) LastPlayed = o.LastPlayed;
        if (o.Launches > 0) Launches = o.Launches;
        if (o.TrackedMinutes > 0) TrackedMinutes = o.TrackedMinutes;
        if (o.SteamMinutes > 0) SteamMinutes = o.SteamMinutes;
        if (o.SteamTwoWeeks > 0) SteamTwoWeeks = o.SteamTwoWeeks;
        IsInstalled = o.IsInstalled;
        DownloadAssumed = false;
        DownloadProgress = !o.IsInstalled && o.DownloadProgress is double next && DownloadProgress is double current
            ? Math.Max(next, current)
            : o.DownloadProgress;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise(string p) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
}
