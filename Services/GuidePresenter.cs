using TdtOnline.Localization;
using TdtOnline.Models;

namespace TdtOnline.Services;

/// <summary>Lo que la parrilla tiene que pintar o hacer en Android; lo implementa <c>GuideActivity</c>.</summary>
public interface IGuideView
{
    void RunOnUi(Action action);

    void SetClock(string text);

    void ShowRows(IReadOnlyList<Channel> channels);

    /// <summary>El aviso de parrilla vacia; null = oculto.</summary>
    void ShowEmpty(string? text);

    /// <param name="playlist">Los canales de la parrilla (para CANAL+ y CANAL- en el reproductor).</param>
    void OpenPlayer(Channel channel, IReadOnlyList<Channel> playlist);

    void SetTitle(string text);

    /// <summary>El programa con el foco, debajo de la parrilla; null = oculto.</summary>
    void ShowDetail(string? text);
}

/// <summary>
/// El estado de la parrilla sin Android, para probarlo (General 8.6): que canales salen (los que
/// tienen guia, favoritos delante) y que pasa al abrir uno.
/// </summary>
public sealed class GuidePresenter
{
    private readonly IGuideView _view;
    private readonly ChannelCatalog _catalog;
    private readonly UserPreferences _prefs;
    private readonly EpgService _epg;
    private readonly MediaKind _kind;

    private IReadOnlyList<Category> _categories = [];

    public GuidePresenter(IGuideView view, ChannelCatalog catalog, UserPreferences prefs, EpgService epg)
    {
        _view = view;
        _catalog = catalog;
        _prefs = prefs;
        _epg = epg;
        _kind = catalog.Kind;
        Loc.Override = prefs.Language;
    }

    /// <summary>Lo que se ve ahora en la parrilla.</summary>
    public IReadOnlyList<Channel> Rows { get; private set; } = [];

    /// <summary>Al crear la pantalla: avisos de la guia y de la lista, y la primera carga.</summary>
    public Task StartAsync()
    {
        _view.SetTitle(GuideLogic.Title(_kind));
        _epg.EpgLoaded += () => _view.RunOnUi(Rebuild);
        _catalog.Updated += categories => _view.RunOnUi(() =>
        {
            _categories = categories;
            Rebuild();
        });
        return LoadAsync();
    }

    public void Resume(DateTime now)
    {
        _view.SetClock(now.ToString("HH:mm"));
        if (_categories.Count > 0)
            Rebuild();
    }

    private async Task LoadAsync()
    {
        try
        {
            _categories = await _catalog.LoadAsync();
        }
        catch (Exception)
        {
            _categories = [];
        }

        Rebuild();
        await _epg.LoadAsync();
    }

    /// <summary>Canales con guia, sin repetir, favoritos delante.</summary>
    private void Rebuild()
    {
        Rows = GuideLogic.Rows(_categories, _prefs.GetFavorites(), _epg.Has);
        _view.ShowRows(Rows);
        _view.ShowEmpty(Rows.Count == 0 ? GuideLogic.EmptyText(_epg.Finished, _kind) : null);
    }

    /// <summary>Se posa el foco en un programa: su hora, titulo y descripcion debajo de la parrilla.</summary>
    public void Focus(Channel channel, EpgProgram program, long nowEpochSeconds) =>
        _view.ShowDetail(GuideLogic.DetailText(channel.Name, program, nowEpochSeconds));

    /// <summary>El foco esta en un canal, no en un programa: el detalle se oculta.</summary>
    public void ClearFocus() => _view.ShowDetail(null);

    public void Play(Channel channel)
    {
        _prefs.LastChannel = channel.Name;
        _view.OpenPlayer(channel, Rows);
    }
}
