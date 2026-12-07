using Android.Runtime;
using Android.Text;
using Android.Text.Style;
using Android.Widget;
using TdtOnline.Localization;
using TdtOnline.Services;
using static TdtOnline.DeviceTests.Bench;

namespace TdtOnline.DeviceTests;

/// <summary>
/// Las piezas de Android sin pantalla propia: los iconos dentro del texto (IconText), los logotipos
/// (LogoLoader), las SharedPreferences y el gestor global de excepciones de TdtApplication.
/// </summary>
[Collection(DeviceCollection.Name)]
[TestCaseOrderer("TdtOnline.DeviceTests.ByNameOrderer", "TdtOnline.DeviceTests")]
public sealed class PlatformTests : IDisposable
{
    public PlatformTests() => Reset();

    public void Dispose() => CloseAll();

    [Fact]
    public void IconText_CambiaLasMarcasPorIconos_YSinMarcasEsTextoNormal()
    {
        OnMain(() =>
        {
            var view = new TextView(Ctx) { TextSize = 20 };
            IconText.Set(view, "{icon:star} Favoritos {icon:flag_es}{icon:warning}{icon:refresh}{icon:restore}{icon:flag_us}");
            var spans = view.TextFormatted!.JavaCast<ISpanned>().GetSpans(0, view.Text!.Length, Java.Lang.Class.FromType(typeof(ImageSpan)))!;
            Assert.Equal(6, spans.Length);
            Assert.Equal("Favoritos", view.ContentDescription?.Trim());

            // Una marca de un icono que no existe se queda como texto, para que se vea el fallo.
            IconText.Set(view, "{icon:no_existe} hola");
            Assert.Equal("{icon:no_existe} hola", view.Text);
            Assert.Null(view.ContentDescription);

            // Sin marcas: el texto tal cual y sin descripcion de la vista reciclada.
            IconText.Set(view, "Solo texto");
            Assert.Equal("Solo texto", view.Text);
            Assert.Null(view.ContentDescription);

            IconText.SetWithIcon(view, "star", "Favoritos");
            Assert.Equal("Favoritos", view.ContentDescription?.Trim());
        });
    }

    [Fact]
    public async Task LogoLoader_DelServidor_DeMemoria_YSinDireccion()
    {
        var loader = new LogoLoader(Ctx.CacheDir!.AbsolutePath);
        // Las vistas van en una pantalla de verdad: una vista suelta no ejecuta lo que se le manda con Post.
        var screen = Start<AboutActivity>();
        ImageView NewImage() => OnMain(() =>
        {
            var view = new ImageView(screen);
            screen.AddContentView(view, new Android.Views.ViewGroup.LayoutParams(64, 64));
            return view;
        });
        var image = NewImage();

        OnMain(() => loader.Load(image, null));
        Assert.Null(OnMain(() => image.Drawable));

        OnMain(() => loader.Load(image, LogoUrl)); // se baja y se decodifica aparte
        WaitFor(() => image.Drawable is not null, "el logotipo bajado");

        var other = NewImage();
        OnMain(() => loader.Load(other, LogoUrl)); // ya en memoria: al momento
        Assert.NotNull(OnMain(() => other.Drawable));

        var bitmap = await loader.GetAsync(LogoUrl);
        Assert.Equal(64, bitmap!.Width);
        Assert.Null(await loader.GetAsync(Server.Url("/no-esta.png")));

        // Una tarjeta reciclada que ya espera otro logotipo no se queda con el que llega tarde.
        var recycled = NewImage();
        OnMain(() => { loader.Load(recycled, Server.Url("/logo.png?otro")); recycled.Tag = "otro canal"; });
        Thread.Sleep(1500);
        Assert.Null(OnMain(() => recycled.Drawable));
    }

    [Fact]
    public async Task LogoLoader_UnLogotipoEnorme_SeDecodificaReducido()
    {
        // 3000 x 3000: entero seria un Bitmap que Android no deja pintar en una tarjeta.
        var bitmap = await new LogoLoader(Ctx.CacheDir!.AbsolutePath).GetAsync(Server.Url("/logo-enorme.png"));
        Assert.NotNull(bitmap);
        Assert.True(bitmap.Width <= LogoStore.MaxSide && bitmap.Height <= LogoStore.MaxSide, $"{bitmap.Width} x {bitmap.Height}");
        Assert.True(bitmap.Width >= LogoStore.MaxSide / 2);

        // Bytes que no son una imagen: sin logotipo, sin error.
        Assert.Null(LogoLoader.Decode("no es una imagen"u8.ToArray()));
    }

    [Fact]
    public void SharedPreferencesStore_GuardaLeeYBorra()
    {
        var store = new SharedPreferencesStore(Ctx, "pruebas_dispositivo");
        store.PutString("a", "uno");
        store.PutInt("n", 7);
        store.PutStringSet("s", ["x", "y"]);
        Assert.Equal("uno", store.GetString("a", null));
        Assert.Equal(7, store.GetInt("n", 0));
        Assert.Equal(["x", "y"], store.GetStringSet("s")!.Order());
        store.Remove("a");
        Assert.Equal("nada", store.GetString("a", "nada"));
        Assert.Null(store.GetStringSet("no-esta"));

        // Las preferencias de la app sobre ellas: tele y radio, cada una con sus favoritos.
        var tv = new UserPreferences(Ctx);
        var radio = new UserPreferences(Ctx, Models.MediaKind.Radio);
        tv.ToggleFavorite("La 1");
        Assert.True(tv.IsFavorite("La 1"));
        Assert.False(radio.IsFavorite("La 1"));
    }

    [Fact]
    public void TdtApplication_UnErrorEnUnToque_NoCierraLaApp_YQuedaRegistrado()
    {
        var log = Path.Combine(Ctx.FilesDir!.AbsolutePath, "errors.log");
        File.Delete(log);

        // Un error en un manejador de Android (como un Click): lo recoge el gancho y se sigue.
        OnMain(() =>
        {
            var button = new Button(Ctx);
            button.Click += (_, _) => throw new InvalidOperationException("error de prueba del banco");
            button.PerformClick();
        });
        WaitFor(() => File.Exists(log) && File.ReadAllText(log).Contains("error de prueba del banco"), "el error en errors.log");

        // Una tarea que falla y nadie mira.
        FailInTheBackground();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!File.ReadAllText(log).Contains("tarea de prueba del banco") && watch.ElapsedMilliseconds < 10000)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            Thread.Sleep(200);
        }
        Assert.Contains("tarea de prueba del banco", File.ReadAllText(log));
        Assert.False(string.IsNullOrEmpty(Loc.Get("UnexpectedError")));
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void FailInTheBackground()
    {
        var task = Task.Run(() => throw new InvalidOperationException("tarea de prueba del banco"));
        ((IAsyncResult)task).AsyncWaitHandle.WaitOne();
    }
}
