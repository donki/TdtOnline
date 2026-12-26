using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.App;
using TdtOnline.Localization;
using TdtOnline.Services;

namespace TdtOnline;

/// <summary>
/// Ajustes: las listas de canales. Se pueden añadir direcciones (JSON de tdt-canales, JSON de
/// TDTChannels o M3U), quitarlas, volver a descargarlas ahora mismo o restaurar la lista por defecto.
/// </summary>
/// <remarks>
/// Lo que hace cada boton esta en <see cref="SettingsPresenter"/> (probado sin dispositivo); cualquier
/// cambio sube <see cref="UserPreferences.ListsVersion"/> y la pantalla principal recarga al volver.
/// Los botones son iconos, como manda la constitucion; la linea de ayuda de debajo dice que hace cada uno.
/// </remarks>
[Activity(Label = "TDT Online", ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize)]
public sealed class SettingsActivity : AppCompatActivity, ISettingsView
{
    private SettingsPresenter _presenter = null!;
    private LinearLayout _lists = null!;
    private EditText _newUrl = null!;
    private AndroidX.AppCompat.Widget.SwitchCompat _startWithLast = null!;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.activity_settings);

        var prefs = new UserPreferences(this);
        _presenter = new SettingsPresenter(this, new ChannelCatalog(CacheDir!.AbsolutePath, prefs), prefs, Platform.TvHomeChannel.IsTelevision(this));
        FindViewById<TextView>(Resource.Id.startup_title)!.Text = Loc.Get("StartupTitle");
        FindViewById<TextView>(Resource.Id.startup_hint)!.Text = Loc.Get("StartupHint");
        _startWithLast = FindViewById<AndroidX.AppCompat.Widget.SwitchCompat>(Resource.Id.start_with_last)!;
        _startWithLast.Text = Loc.Get("StartWithLast");
        _startWithLast.CheckedChange += (_, e) => _presenter.SetStartWithLast(e.IsChecked);
        FindViewById<TextView>(Resource.Id.preview_title)!.Text = Loc.Get("PreviewTitle");
        FindViewById<TextView>(Resource.Id.preview_hint)!.Text = Loc.Get("PreviewHint");
        foreach (var (id, mode, text) in PreviewOptions)
        {
            var option = FindViewById<RadioButton>(id)!;
            option.Text = Loc.Get(text);
            option.CheckedChange += (_, e) =>
            {
                if (e.IsChecked)
                    _presenter.SetPreview(mode);
            };
        }

        FindViewById<TextView>(Resource.Id.title)!.Text = Loc.Get("Settings");
        FindViewById<TextView>(Resource.Id.lists_title)!.Text = Loc.Get("ListsTitle");
        FindViewById<TextView>(Resource.Id.lists_hint)!.Text = Loc.Get("ListsHint");
        IconText.Set(FindViewById<TextView>(Resource.Id.actions_hint)!, Loc.Get("ActionsHint"));
        _lists = FindViewById<LinearLayout>(Resource.Id.lists)!;
        _newUrl = FindViewById<EditText>(Resource.Id.new_url)!;
        _newUrl.Hint = Loc.Get("ListUrlHint");
        _newUrl.EditorAction += (_, args) =>
        {
            if (args.ActionId == Android.Views.InputMethods.ImeAction.Done)
            {
                _presenter.Add(_newUrl.Text);
                args.Handled = true;
            }
        };

        FindViewById<ImageButton>(Resource.Id.btn_add)!.Click += (_, _) => _presenter.Add(_newUrl.Text);
        FindViewById<ImageButton>(Resource.Id.btn_refresh)!.Click += (_, _) => _presenter.Refresh();
        FindViewById<ImageButton>(Resource.Id.btn_restore)!.Click += (_, _) => _presenter.Restore();

        var close = FindViewById<Button>(Resource.Id.close_button)!;
        close.Text = Loc.Get("Close");
        close.Click += (_, _) => Finish();

        _presenter.Show();
    }

    public void ShowStartWithLast(bool on) => _startWithLast.Checked = on;

    private static readonly (int Id, PreviewMode Mode, string Text)[] PreviewOptions =
    [
        (Resource.Id.preview_off, PreviewMode.Off, "PreviewOff"),
        (Resource.Id.preview_focused, PreviewMode.Focused, "PreviewFocused"),
        (Resource.Id.preview_all, PreviewMode.All, "PreviewAll"),
    ];

    public void ShowPreview(PreviewMode? mode)
    {
        FindViewById(Resource.Id.preview_card)!.Visibility = mode is null ? ViewStates.Gone : ViewStates.Visible;
        if (mode is not null)
            FindViewById<RadioButton>(PreviewOptions.First(o => o.Mode == mode).Id)!.Checked = true;
    }

    public void ShowMessage(string text) => Toast.MakeText(this, text, ToastLength.Short)?.Show();

    public void ClearInput() => _newUrl.Text = string.Empty;

    public void ShowLists(IReadOnlyList<(string Url, string? Label)> lists)
    {
        _lists.RemoveAllViews();
        foreach (var (url, text) in lists)
        {
            var row = LayoutInflater.Inflate(Resource.Layout.item_list_url, _lists, false)!;
            row.FindViewById<TextView>(Resource.Id.url)!.Text = url;

            var label = row.FindViewById<TextView>(Resource.Id.label)!;
            if (text is not null)
            {
                label.Text = text;
                label.Visibility = ViewStates.Visible;
            }

            row.FindViewById<ImageButton>(Resource.Id.btn_remove)!.Click += (_, _) => _presenter.Remove(url);
            _lists.AddView(row);
        }
    }
}
