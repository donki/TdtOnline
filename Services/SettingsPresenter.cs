using TdtOnline.Localization;

namespace TdtOnline.Services;

/// <summary>Lo que Ajustes tiene que pintar en Android; lo implementa <c>SettingsActivity</c>.</summary>
public interface ISettingsView
{
    void ShowMessage(string text);

    /// <summary>Las listas, en orden; la etiqueta es null en las que no son la de por defecto.</summary>
    void ShowLists(IReadOnlyList<(string Url, string? Label)> lists);

    void ClearInput();

    /// <summary>El interruptor de «al abrir, poner el ultimo canal».</summary>
    void ShowStartWithLast(bool on);

    /// <summary>Que botones enseñan la emision; null = no se ofrece (solo es de la tele).</summary>
    void ShowPreview(PreviewMode? mode);
}

/// <summary>
/// Ajustes sin Android, para probarlo (General 8.6): añadir, quitar, volver a descargar y
/// restaurar las listas de canales. Cualquier cambio sube <see cref="UserPreferences.ListsVersion"/>
/// y la pantalla principal recarga al volver.
/// </summary>
public sealed class SettingsPresenter
{
    private readonly ISettingsView _view;
    private readonly ChannelCatalog _catalog;
    private readonly UserPreferences _prefs;
    private readonly bool _isTelevision;

    /// <summary>Las listas tal como se pintaron la ultima vez.</summary>
    private IReadOnlyList<string> _shown = [];

    /// <param name="isTelevision">En una tele, al abrir se pone el ultimo canal mientras no se cambie; en el movil, no.</param>
    public SettingsPresenter(ISettingsView view, ChannelCatalog catalog, UserPreferences prefs, bool isTelevision = false)
    {
        _isTelevision = isTelevision;
        _view = view;
        _catalog = catalog;
        _prefs = prefs;
        Loc.Override = prefs.Language;
    }

    /// <summary>Al abrir: el interruptor como este y las listas.</summary>
    public void Show()
    {
        _view.ShowStartWithLast(_prefs.StartWithLastChannel(_isTelevision));
        _view.ShowPreview(_isTelevision ? _prefs.Preview : null);
        ShowLists();
    }

    /// <summary>Se toca el interruptor de «al abrir, poner el ultimo canal».</summary>
    public void SetStartWithLast(bool on) => _prefs.SetStartWithLastChannel(on);

    /// <summary>Se elige que botones enseñan la emision.</summary>
    public void SetPreview(PreviewMode mode) => _prefs.Preview = mode;

    public void ShowLists()
    {
        _shown = _prefs.ListUrls;
        _view.ShowLists(_shown.Select(url => (url, SettingsLogic.Label(url))).ToList());
    }

    /// <summary>Volver a descargar: fuera las copias y la principal recarga.</summary>
    public void Refresh()
    {
        _catalog.ClearCache();
        _prefs.BumpListsVersion();
        _view.ShowMessage(Loc.Get("RefreshDone"));
    }

    /// <summary>Solo la lista por defecto, y bajada de nuevo.</summary>
    public void Restore()
    {
        _prefs.ListUrls = [ChannelCatalog.DefaultListUrl];
        _catalog.ClearCache();
        _view.ShowMessage(Loc.Get("ListsRestored"));
        ShowLists();
    }

    public void Remove(string url)
    {
        _prefs.ListUrls = SettingsLogic.Remove(_shown, url);
        _view.ShowMessage(Loc.Get("ListRemoved"));
        ShowLists();
    }

    public void Add(string? text)
    {
        var (message, urls) = SettingsLogic.Add(text, _prefs.ListUrls);
        _view.ShowMessage(Loc.Get(message));
        if (urls is null)
            return;

        _prefs.ListUrls = urls;
        _view.ClearInput();
        ShowLists();
    }
}
