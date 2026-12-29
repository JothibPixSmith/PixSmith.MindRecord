using Android.App;
using Android.Content;

namespace PixSmith.MindRecord.App;

/// <summary>Turns startActivityForResult/onActivityResult into an awaitable call.</summary>
internal static class ActivityResults
{
    private static readonly Dictionary<int, TaskCompletionSource<Intent?>> Pending = new();

    public static async Task<Intent?> StartAsync(Intent intent, int requestCode)
    {
        var activity = Platform.CurrentActivity ?? throw new InvalidOperationException("No activity is showing.");
        var completion = new TaskCompletionSource<Intent?>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (Pending)
        {
            Pending[requestCode] = completion;
        }

        activity.StartActivityForResult(intent, requestCode);
        return await completion.Task;
    }

    /// <summary>Called from <see cref="MainActivity.OnActivityResult"/>.</summary>
    public static void Complete(int requestCode, Result resultCode, Intent? data)
    {
        TaskCompletionSource<Intent?>? completion;
        lock (Pending)
        {
            Pending.Remove(requestCode, out completion);
        }

        completion?.TrySetResult(resultCode == Result.Ok ? data : null);
    }
}
