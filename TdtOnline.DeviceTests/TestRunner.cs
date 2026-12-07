using System.Reflection;
using Android.App;
using Android.OS;
using Android.Runtime;
using Android.Util;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace TdtOnline.DeviceTests;

/// <summary>
/// Lanza el banco: <c>adb shell am instrument -w com.socratic.tdtonline.devicetests/tdtonline.devicetests.TestRunner</c>
/// (opcional <c>-e filtro Texto</c> para pasar solo las pruebas cuyo nombre lo contenga).
/// </summary>
/// <remarks>
/// Pasa las pruebas con el motor de xUnit (descubrir y ejecutar, sin paralelo) dentro del proceso de la
/// app de pruebas, en el hilo de la Instrumentation, y deja en <c>files/resultados</c> lo que recoge el PC:
/// <list type="bullet">
/// <item><c>resultados.txt</c>: una linea por prueba, con el error de las que fallan.</item>
/// <item><c>hits.bin</c> y <c>hits-path.txt</c>: los contadores de coverlet si el ensamblado va
///   instrumentado (en Android no llega ProcessExit, que es cuando coverlet los guarda: se leen aqui
///   por reflexion del rastreador que inyecta, como en el banco del dispositivo de Music Player).</item>
/// <item><c>fin.txt</c>: aprobadas, falladas y omitidas. Es lo ultimo que se escribe.</item>
/// </list>
/// </remarks>
[Instrumentation(Name = "tdtonline.devicetests.TestRunner", Label = "TDT Online pruebas", TargetPackage = "com.socratic.tdtonline.devicetests")]
public sealed class TestRunner : Instrumentation
{
    private const string Tag = "TdtOnlineTests";
    private string? _filter;

    public TestRunner(IntPtr handle, JniHandleOwnership transfer) : base(handle, transfer)
    {
    }

    public override void OnCreate(Bundle? arguments)
    {
        base.OnCreate(arguments);
        _filter = arguments?.GetString("filtro");
        Start();
    }

    public override void OnStart()
    {
        base.OnStart();
        var results = Path.Combine(TargetContext!.FilesDir!.AbsolutePath, "resultados");
        Directory.CreateDirectory(results);
        foreach (var old in Directory.GetFiles(results))
            File.Delete(old);

        Bench.Instrumentation = this;
        var summary = new Bundle();
        string text;
        try
        {
            var (passed, failed, skipped, lines) = Run(_filter);
            File.WriteAllLines(Path.Combine(results, "resultados.txt"), lines);
            text = $"aprobadas={passed} falladas={failed} omitidas={skipped}\n" +
                string.Join("\n", lines.Where(l => l.StartsWith("FALLA", StringComparison.Ordinal)));
        }
        catch (Exception ex)
        {
            text = "aprobadas=0 falladas=1 omitidas=0\nEL BANCO NO HA PODIDO EMPEZAR: " + ex;
        }

        try
        {
            FlushCoverage(results);
        }
        catch (Exception ex)
        {
            text += "\nCOBERTURA: " + ex;
        }

        File.WriteAllText(Path.Combine(results, "fin.txt"), text + "\n");
        Log.Info(Tag, text);
        summary.PutString("stream", text + "\n");
        Finish(Result.Ok, summary);
    }

    /// <summary>Descubre y pasa las pruebas de este ensamblado con xUnit, una detras de otra.</summary>
    private static (int Passed, int Failed, int Skipped, List<string> Lines) Run(string? filter)
    {
        var assembly = typeof(TestRunner).Assembly;
        var sink = new ResultSink();
        using var framework = new XunitTestFramework(new NullSink());
        using var discoverer = framework.GetDiscoverer(Reflector.Wrap(assembly));
        using var discovery = new Xunit.TestDiscoverySink();
        discoverer.Find(false, discovery, Xunit.TestFrameworkOptions.ForDiscovery());
        discovery.Finished.WaitOne();

        var cases = discovery.TestCases
            .Where(t => string.IsNullOrEmpty(filter) || t.DisplayName.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .ToList();
        Log.Info(Tag, $"{cases.Count} pruebas");

        var options = Xunit.TestFrameworkOptions.ForExecution();
        options.SetDisableParallelization(true);
        options.SetMaxParallelThreads(1);
        using var executor = framework.GetExecutor(assembly.GetName());
        executor.RunTests(cases, sink, options);
        sink.Finished.WaitOne();
        return (sink.Passed, sink.Failed, sink.Skipped, sink.Lines);
    }

    /// <summary>Los contadores del rastreador de coverlet, en el formato de su fichero de aciertos.</summary>
    private static void FlushCoverage(string folder)
    {
        var tracker = typeof(TestRunner).Assembly.GetTypes()
            .FirstOrDefault(t => t.Namespace?.StartsWith("Coverlet.Core.Instrumentation.Tracker", StringComparison.Ordinal) == true);
        if (tracker is null)
            return; // sin instrumentar (compilacion normal)

        const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        var hits = (int[]?)tracker.GetField("HitsArray", Static)?.GetValue(null) ?? [];
        var path = (string?)tracker.GetField("HitsFilePath", Static)?.GetValue(null) ?? string.Empty;

        using (var writer = new BinaryWriter(File.Create(Path.Combine(folder, "hits.bin"))))
        {
            writer.Write(hits.Length);
            foreach (var hit in hits)
                writer.Write(hit);
        }

        File.WriteAllText(Path.Combine(folder, "hits-path.txt"), path);
    }

    private sealed class NullSink : Xunit.Sdk.LongLivedMarshalByRefObject, IMessageSink
    {
        public bool OnMessage(IMessageSinkMessage message) => true;
    }

    /// <summary>Cuenta y apunta el resultado de cada prueba (tambien en logcat, etiqueta TdtOnlineTests).</summary>
    private sealed class ResultSink : Xunit.Sdk.LongLivedMarshalByRefObject, IMessageSink
    {
        public ManualResetEvent Finished { get; } = new(false);
        public List<string> Lines { get; } = [];
        public int Passed { get; private set; }
        public int Failed { get; private set; }
        public int Skipped { get; private set; }

        public bool OnMessage(IMessageSinkMessage message)
        {
            switch (message)
            {
                case ITestPassed passed:
                    Passed++;
                    Add($"bien  {passed.Test.DisplayName} ({passed.ExecutionTime:N1} s)");
                    break;
                case ITestFailed failed:
                    Failed++;
                    Add($"FALLA {failed.Test.DisplayName}: {string.Join(" | ", failed.Messages)}\n{string.Join("\n", failed.StackTraces)}");
                    break;
                case ITestSkipped skipped:
                    Skipped++;
                    Add($"omite {skipped.Test.DisplayName}: {skipped.Reason}");
                    break;
                case ITestAssemblyFinished:
                    Finished.Set();
                    break;
            }

            return true;
        }

        private void Add(string line)
        {
            lock (Lines)
                Lines.Add(line);
            Log.Info(Tag, line);
        }
    }
}
