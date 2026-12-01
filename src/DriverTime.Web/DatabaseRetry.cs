using System.Data.Common;

namespace DriverTime.Web;

internal static class DatabaseRetry
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    public static async Task ExecuteAsync(
        Func<CancellationToken, Task> operation,
        ILogger logger,
        string operationName,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await operation(cancellationToken);
                return;
            }
            catch (Exception exception) when (IsTransient(exception) && attempt < MaxAttempts)
            {
                logger.LogWarning(
                    "{Operation} encountered a transient database failure ({FailureCategory}); retry {Attempt} of {MaxAttempts}.",
                    operationName,
                    exception.GetType().Name,
                    attempt,
                    MaxAttempts - 1);
                await Task.Delay(RetryDelay, cancellationToken);
            }
        }
    }

    public static bool IsTransient(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is DbException or TimeoutException or IOException)
            {
                return true;
            }
        }

        return false;
    }
}
