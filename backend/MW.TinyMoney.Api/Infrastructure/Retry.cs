using System;
using System.Threading;
using System.Threading.Tasks;

namespace MW.TinyMoney.Api.Infrastructure;

public static class Retry
{
    /// <summary>
    /// Runs <paramref name="action"/> up to <paramref name="maxAttempts"/> times, waiting <paramref name="delay"/> between attempts.
    /// Calls <paramref name="onRetry"/> after each failed attempt but the last and <paramref name="onGiveUp"/> after the last one.
    /// Cancellation is not retried and propagates.
    /// </summary>
    public static async Task Run(Func<Task> action, int maxAttempts, TimeSpan delay,
        Action<Exception> onRetry, Action<Exception> onGiveUp, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                await action();
                return;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                if (attempt < maxAttempts)
                {
                    onRetry(ex);
                    await Task.Delay(delay, ct);
                }
                else
                {
                    onGiveUp(ex);
                }
            }
        }
    }
}
