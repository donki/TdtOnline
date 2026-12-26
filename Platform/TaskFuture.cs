using Google.Common.Util.Concurrent;
using Java.Lang;
using Java.Util.Concurrent;

namespace TdtOnline.Platform;

/// <summary>
/// Un <c>ListenableFuture</c> de Guava hecho con una tarea de .NET, que es lo que piden de vuelta las
/// llamadas de la sesion de medios. El enlace .NET de Guava no trae <c>Futures</c> ni
/// <c>SettableFuture</c>; la biblioteca de la radio contesta cuando ha cargado la lista.
/// </summary>
public sealed class TaskFuture : Java.Lang.Object, IListenableFuture
{
    private readonly Task<Java.Lang.Object?> _task;
    private readonly List<(IRunnable Listener, IExecutor Executor)> _listeners = [];

    private TaskFuture(Task<Java.Lang.Object?> task)
    {
        _task = task;
        _task.ContinueWith(_ => Fire(), TaskScheduler.Default);
    }

    /// <summary>Ya resuelto.</summary>
    public static TaskFuture Done(Java.Lang.Object? value) => new(Task.FromResult(value));

    /// <summary>Se resuelve al acabar la tarea (si falla, <c>get()</c> lanza ExecutionException).</summary>
    public static TaskFuture From(Task<Java.Lang.Object?> task) => new(task);

    private void Fire()
    {
        List<(IRunnable, IExecutor)> pending;
        lock (_listeners)
        {
            pending = [.. _listeners];
            _listeners.Clear();
        }

        foreach (var (listener, executor) in pending)
            executor.Execute(listener);
    }

    public void AddListener(IRunnable listener, IExecutor executor)
    {
        lock (_listeners)
        {
            if (!_task.IsCompleted)
            {
                _listeners.Add((listener, executor));
                return;
            }
        }

        executor.Execute(listener);
    }

    public bool Cancel(bool mayInterruptIfRunning) => false;

    public Java.Lang.Object? Get()
    {
        try
        {
            return _task.GetAwaiter().GetResult();
        }
        catch (System.Exception ex)
        {
            throw new ExecutionException(new Throwable(ex.Message));
        }
    }

    public Java.Lang.Object? Get(long timeout, TimeUnit? unit) => Get();

    public bool IsCancelled => false;

    public bool IsDone => _task.IsCompleted;
}
