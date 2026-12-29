using PixSmith.MindRecord.App.Services;

namespace PixSmith.MindRecord.App;

public partial class App : Application
{
    private readonly ProcessingCoordinator _coordinator;

    public App(ProcessingCoordinator coordinator)
    {
        InitializeComponent();
        _coordinator = coordinator;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(new AppShell());
        window.Created += OnWindowActive;
        window.Resumed += OnWindowActive;
        return window;
    }

    private async void OnWindowActive(object? sender, EventArgs e)
    {
        try
        {
            await _coordinator.StartAsync();
            await _coordinator.ProcessPendingAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine($"MindRecord: could not start processing: {exception}");
        }
    }
}
