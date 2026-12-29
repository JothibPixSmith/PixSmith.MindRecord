using PixSmith.MindRecord.App.Pages;
using PixSmith.MindRecord.App.Services;

namespace PixSmith.MindRecord.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        builder.Services.AddSingleton(TimeProvider.System);

        // One client for the app. Transcribing a long recording on a home server can be slow.
        builder.Services.AddSingleton(new HttpClient { Timeout = TimeSpan.FromMinutes(30) });

        builder.Services.AddSingleton<AppSettings>();
        builder.Services.AddSingleton<Inbox>();
        builder.Services.AddSingleton<AndroidStorage>();
        builder.Services.AddSingleton<IAndroidStorage>(services => services.GetRequiredService<AndroidStorage>());
        builder.Services.AddSingleton<ProcessingCoordinator>();

        builder.Services.AddTransient<RecordingsPage>();
        builder.Services.AddTransient<SettingsPage>();

        return builder.Build();
    }
}
