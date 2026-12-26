using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.App;
using AndroidX.RecyclerView.Widget;
using TdtOnline.Localization;
using TdtOnline.Models;
using TdtOnline.Platform;
using TdtOnline.Services;

namespace TdtOnline;

/// <summary>
/// La pantalla principal: una fila de categorias y la rejilla de canales de la elegida.
/// </summary>
/// <remarks>
/// Es la misma pantalla en el movil y en la tele. En la tele se navega con la cruceta: las
/// pastillas y las tarjetas son <c>focusable</c> y el foco se pinta con el borde de marca
/// (<c>card_background.xml</c>). En el movil se toca. No hay dos interfaces que mantener.
///
/// El estado (categorias, busqueda, ultimo canal, atras, teclas) vive en <see cref="HomePresenter"/>,
/// que se prueba sin dispositivo; aqui solo se pinta y se pasan los toques.
///
/// El <c>LEANBACK_LAUNCHER</c> es lo que hace que la aplicacion salga en el lanzador de Android
/// TV; el <c>LAUNCHER</c> normal, en el del movil.
///
/// La radio es esta misma pantalla (<see cref="RadioActivity"/>) con otra lista, otra guia y sus
/// propios favoritos: la cruceta, el buscador y las pastillas funcionan igual.
/// </remarks>
[Activity(
    Label = "TDT Online",
    MainLauncher = true,
    Exported = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden)]
[IntentFilter([Intent.ActionMain], Categories = [Intent.CategoryLauncher, Intent.CategoryLeanbackLauncher])]
// Los enlaces que abren un canal desde fuera: la fila de la pantalla de inicio de la tele, el
// widget, los accesos directos del icono y los avisos de la parrilla (DeepLink).
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault], DataScheme = DeepLink.Scheme, DataHost = DeepLink.Host)]
public class MainActivity : AppCompatActivity, IHomeView
{
    private const int VoiceRequest = 41;

    /// <summary>Television o radio (<see cref="RadioActivity"/>).</summary>
    protected virtual MediaKind Kind => MediaKind.Tv;

    private HomePresenter _presenter = null!;

    private RecyclerView _categoriesView = null!;
    private RecyclerView _channelsView = null!;
    private TextView _title = null!;
    private TextView _status = null!;
    private ImageButton _filterButton = null!;
    private TextView _emptyHint = null!;
    private EditText _search = null!;
    private TextView _lastChannelView = null!;
    private TextView _numberEntry = null!;
    private readonly Android.OS.Handler _handler = new(Android.OS.Looper.MainLooper!);
    private Java.Lang.Runnable _numberTimeout = null!;

    private ChannelAdapter _channels = null!;
    private CardPreviews _preview = null!;
    private CategoryAdapter _categories = null!;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.activity_main);

        var cache = CacheDir!.AbsolutePath;
        var radio = Kind == MediaKind.Radio;
        var prefs = new UserPreferences(this, Kind);
        _presenter = new HomePresenter(this, ChannelCatalog.For(Kind, cache, prefs), prefs, EpgService.Shared(cache, Kind));

        _title = FindViewById<TextView>(Resource.Id.title)!;
        _status = FindViewById<TextView>(Resource.Id.status)!;
        _emptyHint = FindViewById<TextView>(Resource.Id.empty_hint)!;
        _search = FindViewById<EditText>(Resource.Id.search)!;
        _search.TextChanged += (_, _) => _presenter.ApplySearch();
        _search.EditorAction += (_, args) =>
        {
            // «Buscar» en el teclado: cerrar el teclado y pasar el foco a los resultados.
            if (args.ActionId == Android.Views.InputMethods.ImeAction.Search)
            {
                HideKeyboard();
                _channelsView.RequestFocus();
                args.Handled = true;
            }
        };
        _lastChannelView = FindViewById<TextView>(Resource.Id.last_channel)!;
        _numberEntry = FindViewById<TextView>(Resource.Id.number_entry)!;
        _numberTimeout = new Java.Lang.Runnable(() => _presenter.NumberTimeout());
        FindViewById<ImageButton>(Resource.Id.btn_voice)!.Click += (_, _) => _presenter.VoiceSearch();

        FindViewById<ImageButton>(Resource.Id.btn_about)!.Click += (_, _) => OpenAbout();
        FindViewById<ImageButton>(Resource.Id.btn_guide)!.Click += (_, _) => OpenGuide();
        var settings = FindViewById<ImageButton>(Resource.Id.btn_settings)!;
        settings.Click += (_, _) => StartActivity(new Intent(this, typeof(SettingsActivity)));
        // Las listas de Ajustes son de la tele: en la radio no se enseña.
        settings.Visibility = radio ? ViewStates.Gone : ViewStates.Visible;
        _filterButton = FindViewById<ImageButton>(Resource.Id.btn_filter)!;
        _filterButton.Click += (_, _) => _presenter.OpenFilter();
        var switchMedia = FindViewById<ImageButton>(Resource.Id.btn_radio)!;
        switchMedia.SetImageResource(radio ? Resource.Drawable.ic_tv : Resource.Drawable.ic_radio);
        switchMedia.Click += (_, _) => _presenter.SwitchMedia();
        _lastChannelView.Click += (_, _) => _presenter.PlayLastChannel();

        _categoriesView = FindViewById<RecyclerView>(Resource.Id.categories)!;
        _categoriesView.SetLayoutManager(new LinearLayoutManager(this, LinearLayoutManager.Horizontal, false));
        _categories = new CategoryAdapter(_presenter.ShowCategory, FocusFirstVisibleCard);
        _categoriesView.SetAdapter(_categories);

        // Sin la animacion de «cambiado»: con ella, al marcar la pastilla elegida la RecyclerView
        // pinta una copia nueva de la pastilla y la que tenia el foco desaparece; en la tele el foco
        // saltaba solo a la rejilla y no se podia recorrer la fila de categorias con la cruceta.
        if (_categoriesView.GetItemAnimator() is SimpleItemAnimator animator)
            animator.SupportsChangeAnimations = false;

        _channelsView = FindViewById<RecyclerView>(Resource.Id.channels)!;
        var metrics = Resources!.DisplayMetrics!;
        _channelsView.SetLayoutManager(new GridLayoutManager(this, HomeLogic.Columns(metrics.WidthPixels, metrics.Density)));
        _preview = new CardPreviews(this, VisibleCards);
        _channels = new ChannelAdapter(new LogoLoader(cache), _presenter, CardKey, Kind, _preview);
        _channelsView.SetAdapter(_channels);

        OnBackPressedDispatcher.AddCallback(this, new BackCallback(_presenter));

        // Un canal que abrir nada mas llegar la lista: el de un enlace de fuera o, al encender la app
        // en frio (en la tele, si asi esta en Ajustes), el ultimo que se vio.
        var link = OpenLink(Intent);
        var coldStart = savedInstanceState is null && Kind == MediaKind.Tv && Intent?.Action == Intent.ActionMain;
        var startWith = HomeLogic.StartupChannel(link, coldStart, prefs.StartWithLastChannel(TvHomeChannel.IsTelevision(this)), prefs.LastChannel);
        if (startWith is not null)
            _presenter.Open(startWith);

        _ = _presenter.StartAsync();
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        if (OpenLink(intent) is { } name)
            _presenter.Open(name);
    }

    /// <summary>
    /// El canal del enlace, si es de esta pantalla. Uno de la radio que llega a la de la tele se pasa
    /// a la radio (null aqui).
    /// </summary>
    private string? OpenLink(Intent? intent)
    {
        if (DeepLink.Parse(intent?.DataString) is not { } link)
            return null;

        if (link.Kind == Kind)
            return link.Name;

        if (link.Kind == MediaKind.Radio)
            StartActivity(new Intent(this, typeof(RadioActivity)).SetData(intent!.Data));
        return null;
    }

    public override bool OnSearchRequested()
    {
        _presenter.VoiceSearch();
        return true;
    }

    protected override void OnActivityResult(int requestCode, [Android.Runtime.GeneratedEnum] Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != VoiceRequest || resultCode != Result.Ok)
            return;

        var heard = data?.GetStringArrayListExtra(Android.Speech.RecognizerIntent.ExtraResults)?.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(heard))
            return;

        // Lo oido, en el buscador: filtra solo (TextChanged) y el foco pasa a los resultados.
        _search.Text = heard;
        LeaveSearch();
    }

    private sealed class BackCallback(HomePresenter presenter) : AndroidX.Activity.OnBackPressedCallback(true)
    {
        public override void HandleOnBackPressed() => presenter.Back();
    }

    protected override void OnResume()
    {
        base.OnResume();
        _ = _presenter.ResumeAsync();

        // La emision en los botones: solo en la tele, donde hay un boton con el foco.
        var mode = Kind == MediaKind.Tv && TvHomeChannel.IsTelevision(this) ? new UserPreferences(this, Kind).Preview : PreviewMode.Off;
        if (_preview.Start(mode))
            _channels.RefreshAll();
        if (_channelsView.FocusedChild is { } card)
            _preview.Focus(card);
    }

    private List<(View Card, Channel Channel)> VisibleCards()
    {
        var cards = new List<(View, Channel)>();
        for (var i = 0; i < _channelsView.ChildCount; i++)
        {
            var card = _channelsView.GetChildAt(i)!;
            if (_channels.ChannelAt(_channelsView.GetChildAdapterPosition(card)) is { } channel)
                cards.Add((card, channel));
        }

        return cards;
    }

    /// <summary>Suelta los decodificadores antes de que los pida el reproductor: las teles tienen uno o dos.</summary>
    protected override void OnPause()
    {
        _preview.Release();
        base.OnPause();
    }

    public override bool OnKeyDown([Android.Runtime.GeneratedEnum] Keycode keyCode, KeyEvent? e) =>
        _presenter.KeyDown((int)keyCode, (int)Build.VERSION.SdkInt) || base.OnKeyDown(keyCode, e);

    // =====================================================================
    //  IHomeView
    // =====================================================================

    public string SearchText => _search.Text ?? string.Empty;

    public bool SearchHasFocus => _search.HasFocus;

    public bool IsComputingLayout => _categoriesView.IsComputingLayout || _channelsView.IsComputingLayout;

    public void RunOnUi(Action action) => RunOnUiThread(action);

    public void Post(Action action) => _categoriesView.Post(action);

    public void SetTexts(string title, string searchHint)
    {
        _title.Text = title;
        _search.Hint = searchHint;
    }

    public void SetStatus(string text) => _status.Text = text;

    public void ShowMessage(string text, bool longDuration) =>
        Toast.MakeText(this, text, longDuration ? ToastLength.Long : ToastLength.Short)?.Show();

    public void ShowCategories(IReadOnlyList<Category> categories) => _categories.Submit(categories);

    public void MarkCategory(int index) => _categories.Select(index);

    public void MarkFilter(bool active)
    {
        _filterButton.Selected = active;
        _filterButton.ContentDescription = Loc.Get("FilterTitle");
    }

    /// <summary>
    /// La ventana del filtro: tele o radio arriba y los idiomas debajo. Tocar cualquiera lo aplica y
    /// cierra; con la cruceta, el foco empieza en lo que esta elegido.
    /// </summary>
    public void ShowFilter(MediaKind kind, IReadOnlyList<LanguageOption> languages, int selected)
    {
        var view = LayoutInflater.Inflate(Resource.Layout.dialog_filter, null)!;
        view.FindViewById<TextView>(Resource.Id.filter_title)!.Text = Loc.Get("FilterTitle");
        view.FindViewById<TextView>(Resource.Id.filter_kind_label)!.Text = Loc.Get("FilterWhat");
        view.FindViewById<TextView>(Resource.Id.filter_language_label)!.Text = Loc.Get("FilterLanguage");
        var tv = view.FindViewById<TextView>(Resource.Id.filter_tv)!;
        var radio = view.FindViewById<TextView>(Resource.Id.filter_radio)!;
        tv.Text = Loc.Get("Tv");
        radio.Text = Loc.Get("Radio");
        tv.Selected = kind == MediaKind.Tv;
        radio.Selected = kind == MediaKind.Radio;
        var list = view.FindViewById<ListView>(Resource.Id.filter_languages)!;
        list.Adapter = new LanguageAdapter(this, languages);

        var dialog = new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetView(view)!.Create()!;
        var language = languages[selected].Code;
        tv.Click += (_, _) => { dialog.Dismiss(); _presenter.ChooseFilter(MediaKind.Tv, language); };
        radio.Click += (_, _) => { dialog.Dismiss(); _presenter.ChooseFilter(MediaKind.Radio, language); };
        list.ItemClick += (_, e) => { dialog.Dismiss(); _presenter.ChooseFilter(kind, languages[e.Position].Code); };
        dialog.Window?.SetBackgroundDrawableResource(Android.Resource.Color.Transparent);
        dialog.Show();
        list.SetItemChecked(selected, true);
        list.SetSelection(selected);
        list.RequestFocus();
    }

    /// <summary>Las lineas del filtro de idioma (la elegida la marca la lista: SetItemChecked).</summary>
    private sealed class LanguageAdapter(Context context, IReadOnlyList<LanguageOption> options) : BaseAdapter<LanguageOption>
    {
        public override LanguageOption this[int position] => options[position];

        public override int Count => options.Count;

        public override long GetItemId(int position) => position;

        public override View GetView(int position, View? convertView, ViewGroup? parent)
        {
            var view = (TextView)(convertView ?? LayoutInflater.From(context)!.Inflate(Resource.Layout.item_filter_language, parent, false)!);
            view.Text = LanguageFilter.Line(options[position]);
            return view;
        }
    }

    public void ShowChannels(IReadOnlyList<Channel> channels)
    {
        // La lista puede rehacerse mientras se recorre (a los segundos de abrir entran los canales
        // comprobados despues): el boton con el foco desaparecia y Android lo mandaba al primero de la
        // cabecera (2026-12-26). Se sigue en el mismo canal, o en el primero si ya no esta.
        var focused = _channelsView.FocusedChild is { } card
            ? _channels.ChannelAt(_channelsView.GetChildAdapterPosition(card))?.Name ?? string.Empty
            : null;
        _channels.Submit(channels);
        if (focused is null || channels.Count == 0)
            _channelsView.ScrollToPosition(0);
        else
            FocusCardAt(Math.Max(0, HomeLogic.IndexOf(channels, focused)));
    }

    public void RefreshCards() => _channels.RefreshTexts();

    public void ShowHint(string? hint)
    {
        _emptyHint.Visibility = hint is null ? ViewStates.Gone : ViewStates.Visible;
        if (hint is not null)
            _emptyHint.Text = hint;
    }

    public void ShowLastChannel(string? text)
    {
        // Invisible y no Gone: asi el recuento de canales se queda a la derecha de su fila.
        _lastChannelView.Visibility = text is null ? ViewStates.Invisible : ViewStates.Visible;
        if (text is not null)
            _lastChannelView.Text = text;
    }

    /// <summary>
    /// Devuelve el foco a la tarjeta del canal que se acaba de ver.
    /// </summary>
    /// <remarks>
    /// Al volver del reproductor la rejilla se reconstruye (por si cambiaron los favoritos) y eso
    /// deja el foco en la primera tarjeta: en la tele habia que volver a buscar con la cruceta el
    /// canal en el que se estaba (2026-09-13). Se hace con Post, despues de que la lista haya
    /// colocado sus tarjetas, y con un segundo intento por si aun no estaba la de ese canal.
    /// </remarks>
    public void FocusCardAt(int position)
    {
        _channelsView.ScrollToPosition(position);
        _channelsView.Post(() =>
        {
            if (!FocusCard(position))
                _channelsView.PostDelayed(() => FocusCard(position), 150);
        });
    }

    public void ClearSearch() => _search.Text = string.Empty;

    public void LeaveSearch()
    {
        HideKeyboard();
        _search.ClearFocus();
        _channelsView.RequestFocus();
    }

    public void HideApp() => MoveTaskToBack(true);

    public void OpenPlayer(Channel channel, IReadOnlyList<Channel> playlist) => StartActivity(PlayerActivity.IntentFor(this, channel, Kind, playlist));

    public void OpenAbout() => StartActivity(new Intent(this, typeof(AboutActivity)));

    public void OpenGuide() => StartActivity(GuideActivity.IntentFor(this, Kind));

    public void OpenRadio() => StartActivity(new Intent(this, typeof(RadioActivity)));

    public void Close() => Finish();

    public void ShowNumberEntry(string? typed)
    {
        _numberEntry.Visibility = typed is null ? ViewStates.Gone : ViewStates.Visible;
        if (typed is not null)
            _numberEntry.Text = typed;
    }

    public void ScheduleNumberTimeout(TimeSpan after)
    {
        _handler.RemoveCallbacks(_numberTimeout);
        _handler.PostDelayed(_numberTimeout, (long)after.TotalMilliseconds);
    }

    public bool StartVoiceSearch()
    {
        var intent = new Intent(Android.Speech.RecognizerIntent.ActionRecognizeSpeech)
            .PutExtra(Android.Speech.RecognizerIntent.ExtraLanguageModel, Android.Speech.RecognizerIntent.LanguageModelFreeForm)!
            .PutExtra(Android.Speech.RecognizerIntent.ExtraLanguage, Loc.Language == "es" ? "es-ES" : "en-US")!
            .PutExtra(Android.Speech.RecognizerIntent.ExtraPrompt, Loc.Get(Loc.For("SearchHint", Kind)))!;
        if (intent.ResolveActivity(PackageManager!) is null)
            return false;

        try
        {
            StartActivityForResult(intent, VoiceRequest);
            return true;
        }
        catch (ActivityNotFoundException)
        {
            return false;
        }
    }

    public void FocusSearch()
    {
        _search.RequestFocus();
        var imm = (Android.Views.InputMethods.InputMethodManager?)GetSystemService(InputMethodService);
        imm?.ShowSoftInput(_search, Android.Views.InputMethods.ShowFlags.Implicit);
    }

    public void SurfacesChanged(IReadOnlyList<Category> raw) => AppSurfaces.UpdateInBackground(this, raw);

    // =====================================================================
    //  Foco de la cruceta
    // =====================================================================

    /// <summary>
    /// Abajo desde una pastilla de categoria: a la primera tarjeta que se ve. Sin esto, la cruceta
    /// solo bajaba si justo debajo de la pastilla habia una tarjeta; desde una pastilla de la
    /// derecha con pocos canales (Cantabria, cuatro) no pasaba nada (2026-09-29).
    /// </summary>
    private bool FocusFirstVisibleCard()
    {
        if (_channels.ItemCount == 0)
            return false;

        var layout = (GridLayoutManager)_channelsView.GetLayoutManager()!;
        var first = Math.Max(0, layout.FindFirstCompletelyVisibleItemPosition());
        if (FocusCard(first))
            return true;

        _channelsView.ScrollToPosition(0);
        _channelsView.Post(() => FocusCard(0));
        return true;
    }

    /// <summary>
    /// La cruceta en una tarjeta. En los bordes de la rejilla Android buscaba el foco fuera de ella y
    /// lo mandaba a una pastilla cualquiera, que al recibirlo abria otra categoria: derecha en la
    /// ultima columna saltaba de Andalucia a Canarias (2026-09-29). Ahora a los lados el foco se
    /// queda en la rejilla y arriba, desde la primera fila, vuelve a la pastilla de la categoria
    /// que se esta viendo.
    /// </summary>
    private bool CardKey(int position, Keycode key)
    {
        var span = ((GridLayoutManager)_channelsView.GetLayoutManager()!).SpanCount;
        switch (_presenter.CardKey(position, span, (int)key))
        {
            case CardKeyAction.Stay:
                return true;
            case CardKeyAction.FocusCategory:
                var selected = _presenter.SelectedCategory;
                var chip = _categoriesView.GetLayoutManager()?.FindViewByPosition(selected);
                if (chip is not null)
                    return chip.RequestFocus();
                _categoriesView.ScrollToPosition(selected);
                return false;
            default:
                return false;
        }
    }

    private bool FocusCard(int position)
    {
        var holder = _channelsView.FindViewHolderForAdapterPosition(position);
        return holder is not null && holder.ItemView.RequestFocus();
    }

    private void HideKeyboard()
    {
        var imm = (Android.Views.InputMethods.InputMethodManager?)GetSystemService(InputMethodService);
        imm?.HideSoftInputFromWindow(_search.WindowToken, 0);
    }

    /// <summary>Escucha las teclas al pulsarlas (no al soltarlas); true = tecla atendida.</summary>
    private sealed class KeyListener(Func<Keycode, KeyEvent, bool> onKeyDown) : Java.Lang.Object, View.IOnKeyListener
    {
        public bool OnKey(View? v, [Android.Runtime.GeneratedEnum] Keycode keyCode, KeyEvent? e) =>
            e is not null && e.Action == KeyEventActions.Down && onKeyDown(keyCode, e);
    }

    // =====================================================================
    //  Adaptadores
    // =====================================================================

    private sealed class CategoryAdapter(Action<int> onSelect, Func<bool> onDown) : RecyclerView.Adapter
    {
        private IReadOnlyList<Category> _items = [];
        private int _selected;

        public void Submit(IReadOnlyList<Category> items)
        {
            _items = items;
            _selected = 0;
            NotifyDataSetChanged();
        }

        public void Select(int index)
        {
            var previous = _selected;
            _selected = index;
            NotifyItemChanged(previous);
            NotifyItemChanged(index);
        }

        public override int ItemCount => _items.Count;

        public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
        {
            var view = LayoutInflater.From(parent.Context)!.Inflate(Resource.Layout.item_category, parent, false)!;
            var holder = new Holder(view);
            view.SetOnKeyListener(new KeyListener((key, _) => key == Keycode.DpadDown && onDown()));
            view.Click += (_, _) => onSelect(holder.BindingAdapterPosition);

            // En la tele basta con posarse encima: pasar por las categorias ya las abre.
            //
            // APLAZADO con Post: el cambio de foco llega en mitad del recorrido de foco de la
            // propia RecyclerView (que es un pase de layout/scroll), y abrir la categoria ahi
            // dentro llama a NotifyItemChanged sobre esa misma lista. Android lo prohibe y tira
            // la aplicacion: «Cannot call this method while RecyclerView is computing a layout
            // or scrolling». Era el «peta al navegar con el mando» de la tele Xiaomi (2026-09-13).
            view.FocusChange += (_, args) =>
            {
                if (!args.HasFocus)
                    return;

                view.Post(() =>
                {
                    var position = holder.BindingAdapterPosition;
                    if (view.HasFocus && position != RecyclerView.NoPosition)
                        onSelect(position);
                });
            };
            return holder;
        }

        public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
        {
            var chip = (TextView)holder.ItemView;
            var category = _items[position];
            // Favoritos lleva la estrella dibujada, no un emoji (General 6.2): el mismo TextView
            // enfocable de siempre, asi que la cruceta recorre las pastillas igual.
            if (category.IsFavorites)
                IconText.SetWithIcon(chip, "star", category.Name);
            else
                IconText.Set(chip, category.Name);
            chip.Selected = position == _selected;
        }

        private sealed class Holder(View view) : RecyclerView.ViewHolder(view);
    }

    private sealed class ChannelAdapter(LogoLoader logos, HomePresenter presenter, Func<int, Keycode, bool> onKey, MediaKind kind, CardPreviews preview) : RecyclerView.Adapter
    {
        private IReadOnlyList<Channel> _items = [];

        public void Submit(IReadOnlyList<Channel> items)
        {
            _items = items;
            NotifyDataSetChanged();
        }

        // Con «payload» la lista repinta los mismos botones: con NotifyDataSetChanged los quita y los
        // vuelve a poner, y el que tenia el foco lo perdia al llegar la guia (2026-12-26).
        private static readonly Java.Lang.String TextsOnly = new("texts");
        private static readonly Java.Lang.String Everything = new("all");

        /// <summary>Los textos (la guia, el numero, la estrella), sin tocar el logotipo ni la emision.</summary>
        public void RefreshTexts() => NotifyItemRangeChanged(0, _items.Count, TextsOnly);

        public void RefreshAll() => NotifyItemRangeChanged(0, _items.Count, Everything);

        public override int ItemCount => _items.Count;

        public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
        {
            var view = LayoutInflater.From(parent.Context)!.Inflate(Resource.Layout.item_channel, parent, false)!;
            var holder = new Holder(view);
            view.FindViewById<ImageView>(Resource.Id.kind_badge)!
                .SetImageResource(kind == MediaKind.Radio ? Resource.Drawable.ic_radio : Resource.Drawable.ic_tv);
            view.SetOnKeyListener(new KeyListener((key, _) =>
                holder.BindingAdapterPosition != RecyclerView.NoPosition && onKey(holder.BindingAdapterPosition, key)));
            view.Click += (_, _) => WithChannel(holder, presenter.Play);
            view.LongClick += (_, _) => WithChannel(holder, presenter.ToggleFavorite);
            holder.FavoriteBadge.Click += (_, _) => WithChannel(holder, presenter.ToggleFavorite);
            view.FocusChange += (_, args) =>
            {
                if (args.HasFocus)
                    preview.Focus(view);
                else
                    preview.Unfocus(view);
            };
            return holder;
        }

        public Channel? ChannelAt(int position) => position >= 0 && position < _items.Count ? _items[position] : null;

        public override void OnViewRecycled(Java.Lang.Object holder)
        {
            preview.Recycle(((RecyclerView.ViewHolder)holder).ItemView);
            base.OnViewRecycled(holder);
        }

        private void WithChannel(Holder holder, Action<Channel> action)
        {
            if (holder.BindingAdapterPosition != RecyclerView.NoPosition)
                action(_items[holder.BindingAdapterPosition]);
        }

        public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position, IList<Java.Lang.Object> payloads)
        {
            if (payloads.Count > 0 && payloads.All(p => p.ToString() == "texts"))
                BindTexts((Holder)holder, _items[position]);
            else
                OnBindViewHolder(holder, position);
        }

        public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
        {
            var h = (Holder)holder;
            var channel = _items[position];
            logos.Load(h.Logo, channel.LogoUrl);
            preview.Bind(h.ItemView, channel);
            BindTexts(h, channel);
        }

        private void BindTexts(Holder h, Channel channel)
        {
            // Nombre con su numero, estado de favorito y programa en emision segun la guia.
            var (isFav, program, name) = presenter.Card(channel);
            h.Name.Text = name;
            h.FavoriteBadge.SetImageResource(isFav ? Resource.Drawable.ic_star_filled : Resource.Drawable.ic_star_outline);
            h.FavoriteBadge.Alpha = isFav ? 1f : 0.55f;
            h.EpgProgram.Visibility = program is null ? ViewStates.Gone : ViewStates.Visible;
            if (program is not null)
                h.EpgProgram.Text = program;
        }

        private sealed class Holder : RecyclerView.ViewHolder
        {
            public Holder(View view) : base(view)
            {
                Logo = view.FindViewById<ImageView>(Resource.Id.logo)!;
                Name = view.FindViewById<TextView>(Resource.Id.name)!;
                FavoriteBadge = view.FindViewById<ImageView>(Resource.Id.favorite_badge)!;
                EpgProgram = view.FindViewById<TextView>(Resource.Id.epg_program)!;
            }

            public ImageView Logo { get; }
            public TextView Name { get; }
            public ImageView FavoriteBadge { get; }
            public TextView EpgProgram { get; }
        }
    }
}
