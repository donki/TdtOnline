using TdtOnline.Services;

namespace TdtOnline.Tests;

/// <summary>El gestor global de excepciones sin Android (<see cref="ErrorReporter"/>).</summary>
public sealed class ErrorReporterTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly List<string> _logcat = [];
    private int _notices;

    public void Dispose() => _dir.Dispose();

    private ErrorReporter Reporter(ErrorLog? log) => new(log, _logcat.Add, () => _notices++);

    [Fact]
    public void Report_LogsWithTheTraceAndNoticesOnceInAWhile()
    {
        var log = new ErrorLog(_dir.File("errors.log"));
        var reporter = Reporter(log);

        reporter.Report(new InvalidOperationException("uno"), "android");
        reporter.Report(new InvalidOperationException("dos"), "android");

        Assert.Equal(2, _logcat.Count);
        Assert.StartsWith("Error no controlado (android): System.InvalidOperationException: uno", _logcat[0]);
        var text = File.ReadAllText(log.Path);
        Assert.Contains("(android) System.InvalidOperationException: uno", text);
        Assert.Contains("dos", text);
        // El segundo, enseguida: registrado pero sin otro aviso.
        Assert.Equal(1, _notices);
    }

    [Fact]
    public void Report_WithoutLogAlwaysNotices()
    {
        var reporter = Reporter(null);

        reporter.Report(new Exception("a"), "task");
        reporter.Report(new Exception("b"), "task");

        Assert.Equal(2, _notices);
    }

    [Fact]
    public void Report_NeverThrowsEvenIfLoggingOrNoticingFails()
    {
        var notices = 0;
        var failingLog = new ErrorReporter(null, _ => throw new IOException("logcat"), () => notices++);
        failingLog.Report(new Exception("x"), "android");
        Assert.Equal(1, notices);

        var failingNotice = new ErrorReporter(new ErrorLog(_dir.File("errors.log")), _logcat.Add, () => throw new InvalidOperationException("toast"));
        failingNotice.Report(new Exception("y"), "android");
        Assert.Single(_logcat);
    }

    [Fact]
    public void Hooks_AppDomainAndUnobservedTasks()
    {
        var reporter = Reporter(null);

        reporter.OnUnhandledException(this, new UnhandledExceptionEventArgs(new Exception("dominio"), false));
        reporter.OnUnhandledException(this, new UnhandledExceptionEventArgs("no es una excepcion", false));
        Assert.Single(_logcat);
        Assert.StartsWith("Error no controlado (appdomain)", _logcat[0]);

        var args = new UnobservedTaskExceptionEventArgs(new AggregateException(new Exception("tarea")));
        reporter.OnUnobservedTaskException(this, args);
        Assert.True(args.Observed);
        Assert.StartsWith("Error no controlado (task)", _logcat[1]);
    }
}
