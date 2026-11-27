namespace TdtOnline.Services;

/// <summary>
/// El gestor global de excepciones (constitucion General 6.12) sin Android, para probarlo
/// (General 8.6): registra el error con su traza (logcat y <see cref="ErrorLog"/>), avisa sin cerrar
/// y nunca lanza. <c>TdtApplication</c> lo engancha y le da el logcat y el aviso breve.
/// </summary>
public sealed class ErrorReporter(ErrorLog? log, Action<string> logcat, Action notify)
{
    /// <summary>Registra el error y avisa (si no se acaba de avisar). Nunca lanza.</summary>
    public void Report(Exception ex, string source)
    {
        try
        {
            logcat($"Error no controlado ({source}): {ex}");
            log?.Write(ex, source, DateTime.Now);
        }
        catch
        {
            // Registrar no puede ser otra fuente de errores.
        }

        try
        {
            // Un error en bucle no debe llenar la pantalla de avisos.
            if (log is not null && !log.ShouldNotify(DateTime.UtcNow))
                return;

            notify();
        }
        catch
        {
        }
    }

    /// <summary>Gancho de <see cref="AppDomain.UnhandledException"/>: solo se puede registrar.</summary>
    public void OnUnhandledException(object? sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
            Report(ex, "appdomain");
    }

    /// <summary>Gancho de <see cref="TaskScheduler.UnobservedTaskException"/>: un <c>_ = TareaAsync()</c> que falla.</summary>
    public void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        e.SetObserved();
        Report(e.Exception, "task");
    }
}
