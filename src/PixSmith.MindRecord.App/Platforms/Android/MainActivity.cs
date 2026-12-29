using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using PixSmith.MindRecord.App.Services;
using AUri = Android.Net.Uri;

namespace PixSmith.MindRecord.App;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter([Intent.ActionSend], Categories = [Intent.CategoryDefault], DataMimeType = "audio/*")]
[IntentFilter([Intent.ActionSendMultiple], Categories = [Intent.CategoryDefault], DataMimeType = "audio/*")]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        // After a restart Android hands back the old intent; it was handled the first time.
        if (savedInstanceState is null)
        {
            HandleShare(Intent);
        }
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        HandleShare(intent);
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        ActivityResults.Complete(requestCode, resultCode, data);
    }

    private void HandleShare(Intent? intent)
    {
        if (intent?.Action is not (Intent.ActionSend or Intent.ActionSendMultiple))
        {
            return;
        }

        var uris = SharedUris(intent);
        intent.SetAction(null);
        if (uris.Count == 0)
        {
            return;
        }

        var services = IPlatformApplication.Current?.Services;
        if (services is null)
        {
            return;
        }

        _ = ImportSharedAsync(uris, services);
    }

    private static async Task ImportSharedAsync(IReadOnlyList<AUri> uris, IServiceProvider services)
    {
        var storage = services.GetRequiredService<AndroidStorage>();
        var coordinator = services.GetRequiredService<ProcessingCoordinator>();
        try
        {
            await storage.ImportAsync(uris);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine($"MindRecord: could not copy the shared recording: {exception}");
            await MainThread.InvokeOnMainThreadAsync(async () =>
                await Shell.Current.DisplayAlertAsync("Couldn't add the recording", exception.Message, "OK"));
            return;
        }

        await coordinator.StartAsync();
        await coordinator.ProcessPendingAsync();
    }

    private static List<AUri> SharedUris(Intent intent)
    {
        var uris = new List<AUri>();
        if (intent.Action == Intent.ActionSendMultiple)
        {
            var list = OperatingSystem.IsAndroidVersionAtLeast(33)
                ? intent.GetParcelableArrayListExtra(Intent.ExtraStream, Java.Lang.Class.FromType(typeof(AUri)))
#pragma warning disable CA1422 // The typed overload only exists from API 33.
                : intent.GetParcelableArrayListExtra(Intent.ExtraStream);
#pragma warning restore CA1422
            if (list is not null)
            {
                uris.AddRange(list.OfType<AUri>());
            }
        }
        else
        {
            var uri = OperatingSystem.IsAndroidVersionAtLeast(33)
                ? intent.GetParcelableExtra(Intent.ExtraStream, Java.Lang.Class.FromType(typeof(AUri))) as AUri
#pragma warning disable CA1422
                : intent.GetParcelableExtra(Intent.ExtraStream) as AUri;
#pragma warning restore CA1422
            if (uri is not null)
            {
                uris.Add(uri);
            }
        }

        return uris;
    }
}
