using Windows.Foundation;

namespace DynamicBaba.App.Platform;

internal static class WinRtTasks
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// WinRT işlemini bekler ve havuzda devam eder. Doğrudan beklenirse devamı Windows'un kendi
    /// thread'inde sürebilir; orada yapılan sonraki çağrı RPC_E_WRONG_THREAD verir.
    /// </summary>
    public static Task<T> OnPool<T>(this IAsyncOperation<T> operation)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        operation.AsTask().ContinueWith(t =>
        {
            if (t.IsCompletedSuccessfully)
                result.TrySetResult(t.Result);
            else if (t.IsCanceled)
                result.TrySetCanceled();
            else
                result.TrySetException(t.Exception!.InnerExceptions);
        }, TaskScheduler.Default);
        return result.Task.WaitAsync(Timeout);
    }
}
