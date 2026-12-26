using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.App;
using AndroidX.RecyclerView.Widget;
using TdtOnline.Models;
using TdtOnline.Platform;
using TdtOnline.Services;

namespace TdtOnline;

/// <summary>
/// La parrilla: una fila por canal con lo que emite ahora y lo que viene despues. Con el mando se
/// baja de canal en canal y se recorre cada fila; OK sobre el canal o sobre un programa lo abre.
/// </summary>
/// <remarks>
/// Solo salen los canales que tienen guia (la de TDTChannels), en el orden de la lista y con los
/// favoritos delante (<see cref="GuidePresenter"/>, probado sin dispositivo). No es una rejilla a
/// escala de tiempo: en una tele a tres metros lo que se lee es «ahora» y «luego», y las tarjetas de
/// ancho fijo se recorren mejor con la cruceta.
/// </remarks>
[Activity(Label = "TDT Online", ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize)]
public sealed class GuideActivity : AppCompatActivity, IGuideView
{
    private const int ProgramsPerChannel = GuideLogic.ProgramsPerChannel;
    private const string ExtraRadio = "radio";

    private GuidePresenter _presenter = null!;
    private MediaKind _kind;

    private TextView _title = null!;
    private TextView _empty = null!;
    private TextView _clock = null!;
    private TextView _detail = null!;
    private RowAdapter _adapter = null!;

    /// <summary>La parrilla de la tele o la guia de la radio.</summary>
    public static Android.Content.Intent IntentFor(Android.Content.Context context, MediaKind kind) =>
        new Android.Content.Intent(context, typeof(GuideActivity)).PutExtra(ExtraRadio, kind == MediaKind.Radio);

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.activity_guide);

        var cache = CacheDir!.AbsolutePath;
        _kind = Intent?.GetBooleanExtra(ExtraRadio, false) == true ? MediaKind.Radio : MediaKind.Tv;
        var prefs = new UserPreferences(this, _kind);
        var epg = EpgService.Shared(cache, _kind);
        _presenter = new GuidePresenter(this, ChannelCatalog.For(_kind, cache, prefs), prefs, epg, ReminderScheduler.Store(this));

        _title = FindViewById<TextView>(Resource.Id.title)!;
        _clock = FindViewById<TextView>(Resource.Id.clock)!;
        _empty = FindViewById<TextView>(Resource.Id.empty)!;
        _detail = FindViewById<TextView>(Resource.Id.detail)!;
        var rows = FindViewById<RecyclerView>(Resource.Id.rows)!;
        rows.SetLayoutManager(new LinearLayoutManager(this));
        _adapter = new RowAdapter(new LogoLoader(cache), epg, _presenter);
        rows.SetAdapter(_adapter);

        _ = _presenter.StartAsync();
    }

    protected override void OnResume()
    {
        base.OnResume();
        _presenter.Resume(DateTime.Now);
    }

    // =====================================================================
    //  IGuideView
    // =====================================================================

    public void RunOnUi(Action action) => RunOnUiThread(action);

    public void SetClock(string text) => _clock.Text = text;

    public void ShowRows(IReadOnlyList<Channel> channels) => _adapter.Submit(channels);

    public void ShowEmpty(string? text)
    {
        _empty.Visibility = text is null ? ViewStates.Gone : ViewStates.Visible;
        if (text is not null)
            _empty.Text = text;
    }

    public void OpenPlayer(Channel channel, IReadOnlyList<Channel> playlist) => StartActivity(PlayerActivity.IntentFor(this, channel, _kind, playlist));

    public void SetTitle(string text) => _title.Text = text;

    public void ShowDetail(string? text)
    {
        _detail.Visibility = text is null ? ViewStates.Gone : ViewStates.Visible;
        if (text is not null)
            _detail.Text = text;
    }

    public void ShowMessage(string text) => Toast.MakeText(this, text, ToastLength.Short)?.Show();

    public void ScheduleReminder(ProgramReminder reminder, bool set)
    {
        if (!set)
        {
            ReminderScheduler.Cancel(this, reminder);
            return;
        }

        ReminderScheduler.Schedule(this, reminder);
        // Desde Android 13 hay que pedir permiso para avisar: se pide aqui, al poner el primero, nunca al arrancar.
        if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu
            && CheckSelfPermission(Android.Manifest.Permission.PostNotifications) != Permission.Granted)
        {
            RequestPermissions([Android.Manifest.Permission.PostNotifications], 1);
        }
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, [Android.Runtime.GeneratedEnum] Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (grantResults.Length > 0 && grantResults[0] != Permission.Granted)
            ShowMessage(Localization.Loc.Get("ReminderNoPermission"));
    }

    public void RefreshPrograms() => _adapter.NotifyDataSetChanged();

    // =====================================================================
    //  Adaptadores
    // =====================================================================

    /// <summary>
    /// Agranda una pieza de alto fijo (y, si se pide, de ancho fijo) en la proporcion de la letra del
    /// sistema, cuando es mayor del 100 %. Las filas de la parrilla miden 92dp para que el canal y
    /// sus programas queden alineados; con la letra al 145 % el titulo del programa no cabia y salia
    /// cortado por abajo (2026-09-29).
    /// </summary>
    private static void FitToFontScale(View view, bool width)
    {
        var scale = view.Resources?.Configuration?.FontScale ?? 1f;
        if (view.LayoutParameters is not { } lp)
            return;

        lp.Height = GuideLogic.FontScaled(lp.Height, scale);
        lp.Width = width ? GuideLogic.FontScaled(lp.Width, scale) : lp.Width;
        view.LayoutParameters = lp;
    }

    private sealed class RowAdapter(LogoLoader logos, EpgService epg, GuidePresenter presenter) : RecyclerView.Adapter
    {
        private IReadOnlyList<Channel> _items = [];

        // Las tarjetas de programa se reciclan entre todas las filas.
        private readonly RecyclerView.RecycledViewPool _pool = new();

        public void Submit(IReadOnlyList<Channel> items)
        {
            _items = items;
            NotifyDataSetChanged();
        }

        public override int ItemCount => _items.Count;

        public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
        {
            var view = LayoutInflater.From(parent.Context)!.Inflate(Resource.Layout.item_guide_row, parent, false)!;
            var holder = new Holder(view);
            FitToFontScale(holder.Channel, width: false);
            FitToFontScale(holder.Programs, width: false);
            holder.Programs.SetLayoutManager(new LinearLayoutManager(parent.Context, LinearLayoutManager.Horizontal, false));
            holder.Programs.SetRecycledViewPool(_pool);
            Channel? RowChannel() =>
                holder.BindingAdapterPosition != RecyclerView.NoPosition ? _items[holder.BindingAdapterPosition] : null;
            holder.Programs.SetAdapter(new ProgramAdapter(
                () => { if (RowChannel() is { } ch) presenter.Play(ch); },
                p => { if (RowChannel() is { } ch) presenter.Focus(ch, p, DateTimeOffset.UtcNow.ToUnixTimeSeconds()); },
                p => { if (RowChannel() is { } ch) presenter.ToggleReminder(ch, p); },
                p => RowChannel() is { } ch && presenter.HasReminder(ch, p)));
            holder.Channel.Click += (_, _) =>
            {
                if (RowChannel() is { } ch)
                    presenter.Play(ch);
            };
            holder.Channel.FocusChange += (_, args) =>
            {
                if (args.HasFocus)
                    presenter.ClearFocus();
            };
            return holder;
        }

        public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
        {
            var h = (Holder)holder;
            var channel = _items[position];
            h.Name.Text = channel.Name;
            logos.Load(h.Logo, channel.LogoUrl);
            ((ProgramAdapter)h.Programs.GetAdapter()!).Submit(epg.GetUpcoming(channel.EpgId, ProgramsPerChannel));
            h.Programs.ScrollToPosition(0);
        }

        private sealed class Holder : RecyclerView.ViewHolder
        {
            public Holder(View view) : base(view)
            {
                Channel = view.FindViewById<View>(Resource.Id.channel)!;
                Logo = view.FindViewById<ImageView>(Resource.Id.logo)!;
                Name = view.FindViewById<TextView>(Resource.Id.name)!;
                Programs = view.FindViewById<RecyclerView>(Resource.Id.programs)!;
            }

            public View Channel { get; }
            public ImageView Logo { get; }
            public TextView Name { get; }
            public RecyclerView Programs { get; }
        }
    }

    private sealed class ProgramAdapter(Action onPlay, Action<EpgProgram> onFocus, Action<EpgProgram> onRemind, Func<EpgProgram, bool> hasReminder) : RecyclerView.Adapter
    {
        private IReadOnlyList<EpgProgram> _items = [];

        public void Submit(IReadOnlyList<EpgProgram> items)
        {
            _items = items;
            NotifyDataSetChanged();
        }

        public override int ItemCount => _items.Count;

        public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
        {
            var view = LayoutInflater.From(parent.Context)!.Inflate(Resource.Layout.item_guide_program, parent, false)!;
            FitToFontScale(view, width: true);
            var holder = new Holder(view);
            view.Click += (_, _) => onPlay();
            // Pulsacion larga (OK mantenido en el mando): avisar cuando empiece. Despues, el detalle al dia.
            view.LongClick += (_, _) =>
            {
                var position = holder.BindingAdapterPosition;
                if (position == RecyclerView.NoPosition || position >= _items.Count)
                    return;
                onRemind(_items[position]);
                if (view.HasFocus)
                    onFocus(_items[position]);
            };
            // Con el foco (la cruceta en la tele) se lee debajo la hora, el titulo y la descripcion.
            view.FocusChange += (_, args) =>
            {
                var position = holder.BindingAdapterPosition;
                if (args.HasFocus && position != RecyclerView.NoPosition && position < _items.Count)
                    onFocus(_items[position]);
            };
            return holder;
        }

        public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
        {
            var h = (Holder)holder;
            var p = _items[position];
            var (time, current, progress) = GuideLogic.ProgramCell(p, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            h.Time.Text = time;
            h.Title.Text = p.Title;
            h.Bell.Visibility = hasReminder(p) ? ViewStates.Visible : ViewStates.Gone;
            h.Progress.Visibility = current ? ViewStates.Visible : ViewStates.Gone;
            if (current)
                h.Progress.Progress = progress;
        }

        private sealed class Holder : RecyclerView.ViewHolder
        {
            public Holder(View view) : base(view)
            {
                Time = view.FindViewById<TextView>(Resource.Id.time)!;
                Title = view.FindViewById<TextView>(Resource.Id.program_title)!;
                Progress = view.FindViewById<ProgressBar>(Resource.Id.progress)!;
                Bell = view.FindViewById<ImageView>(Resource.Id.reminder_bell)!;
            }

            public ImageView Bell { get; }

            public TextView Time { get; }
            public TextView Title { get; }
            public ProgressBar Progress { get; }
        }
    }
}
