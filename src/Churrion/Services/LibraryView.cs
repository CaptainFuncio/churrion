using HandheldLauncher.Models;

namespace HandheldLauncher.Services;

public enum SortMode { LastPlayed, NameAsc, NameDesc, RecentlyAdded, MostLaunched, Store, MostPlayed }

public static class LibraryView
{
    public static string Name(SortMode m) => m switch
    {
        SortMode.LastPlayed => L.T("Jugados recientemente"),
        SortMode.NameAsc => L.T("De la A a la Z"),
        SortMode.NameDesc => L.T("De la Z a la A"),
        SortMode.RecentlyAdded => L.T("Instalados recientemente"),
        SortMode.MostLaunched => L.T("Los que más abres"),
        SortMode.MostPlayed => L.T("Más horas jugadas"),
        SortMode.Store => L.T("Por tienda"),
        _ => m.ToString()
    };

    public static string FilterName(GameSource? s) => s?.ToString() ?? L.T("Todas las tiendas");

    public static List<GameEntry> Apply(IEnumerable<GameEntry> games, SortMode sort, GameSource? filter)
    {
        var cmp = StringComparer.CurrentCultureIgnoreCase;
        var q = filter is null ? games : games.Where(g => g.Source == filter);

        IOrderedEnumerable<GameEntry> ordered = sort switch
        {
            SortMode.LastPlayed => q.OrderByDescending(g => g.LastPlayed ?? DateTime.MinValue),
            SortMode.NameAsc => q.OrderBy(g => g.Title, cmp),
            SortMode.NameDesc => q.OrderByDescending(g => g.Title, cmp),
            SortMode.RecentlyAdded => q.OrderByDescending(g => g.InstalledAt ?? DateTime.MinValue),
            SortMode.MostLaunched => q.OrderByDescending(g => g.Launches),
            SortMode.MostPlayed => q.OrderByDescending(g => g.PlayMinutes),
            SortMode.Store => q.OrderBy(g => g.Source),
            _ => q.OrderBy(g => g.Title, cmp)
        };
        return ordered.ThenBy(g => g.Title, cmp).ToList();
    }
}
