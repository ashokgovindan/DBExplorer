using System.Collections.Concurrent;

namespace DBExplorer.Services;

/// <summary>
/// Executes COM/OLEDB work (such as Microsoft ACE OLEDB) on a dedicated, single-threaded STA background thread.
/// This prevents System.ExecutionEngineException / heap corruption caused by calling ACECORE.DLL from MTA ThreadPool threads
/// or concurrently across multiple threads, while keeping the WPF UI thread completely responsive.
/// </summary>
public sealed class StaTaskRunner
{
    public static StaTaskRunner Default { get; } = new("DBExplorer-OLEDB-STA");

    private readonly BlockingCollection<Action> _queue = new();

    public StaTaskRunner(string threadName)
    {
        var thread = new Thread(ProcessQueue)
        {
            IsBackground = true,
            Name = threadName
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    public Task<T> RunAsync<T>(Func<T> work, CancellationToken cancellationToken = default)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);

        if (cancellationToken.IsCancellationRequested)
        {
            tcs.TrySetCanceled(cancellationToken);
            return tcs.Task;
        }

        _queue.Add(() =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                tcs.TrySetCanceled(cancellationToken);
                return;
            }

            try
            {
                var result = work();
                tcs.TrySetResult(result);
            }
            catch (OperationCanceledException)
            {
                tcs.TrySetCanceled(cancellationToken);
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        });

        return tcs.Task;
    }

    private void ProcessQueue()
    {
        foreach (var workItem in _queue.GetConsumingEnumerable())
        {
            workItem();
        }
    }
}
