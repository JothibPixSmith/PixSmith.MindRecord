using PixSmith.MindRecord.App.Services;

namespace PixSmith.MindRecord.App.Pages;

public partial class RecordingsPage : ContentPage
{
    private readonly ProcessingCoordinator _coordinator;
    private readonly IAndroidStorage _storage;

    public RecordingsPage(ProcessingCoordinator coordinator, IAndroidStorage storage)
    {
        InitializeComponent();
        _coordinator = coordinator;
        _storage = storage;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _coordinator.Changed += OnCoordinatorChanged;
        ShowEgress();
        await RefreshAsync();
    }

    protected override void OnDisappearing()
    {
        _coordinator.Changed -= OnCoordinatorChanged;
        base.OnDisappearing();
    }

    private void OnCoordinatorChanged(object? sender, EventArgs e)
    {
        MainThread.BeginInvokeOnMainThread(async () => await RefreshAsync());
    }

    private async Task RefreshAsync()
    {
        try
        {
            RecordingsList.ItemsSource = await _coordinator.GetRowsAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine($"MindRecord: could not list recordings: {exception}");
        }

        ActivityPanel.IsVisible = _coordinator.Activity is not null;
        ActivityLabel.Text = _coordinator.Activity;
        var egress = _coordinator.ActivityEgress;
        ActivityEgressLabel.Text = egress?.Label;
        ActivityEgressLabel.IsVisible = egress is not null;
        ActivityWarningLabel.Text = egress?.Warning is null ? null : $"⚠ Not encrypted. {egress.Warning}";
        ActivityWarningLabel.IsVisible = egress?.Warning is not null;
    }

    private void ShowEgress()
    {
        EgressList.Children.Clear();
        var steps = _coordinator.DescribeDataEgress();
        if (steps.Count == 0)
        {
            EgressList.Children.Add(new Label { Text = "Set up the services in Settings to see where your recordings will go." });
            return;
        }

        foreach (var step in steps)
        {
            EgressList.Children.Add(new Label { Text = $"• {step.Label}" });
            if (step.Warning is not null)
            {
                EgressList.Children.Add(new Label { Text = "  ⚠ Not encrypted (http://).", TextColor = (Color)Application.Current!.Resources["Warning"] });
            }
        }

        EgressList.Children.Add(new Label { Text = "Nothing else is sent anywhere. No telemetry.", FontSize = 12 });
    }

    private async void OnAddClicked(object? sender, EventArgs e)
    {
        try
        {
            var added = await _storage.PickRecordingsAsync();
            if (added.Count > 0)
            {
                await RefreshAsync();
                await _coordinator.ProcessPendingAsync();
            }
        }
        catch (Exception exception)
        {
            await DisplayAlertAsync("Couldn't add the recording", exception.Message, "OK");
        }
    }

    private async void OnRetryClicked(object? sender, EventArgs e)
    {
        if ((sender as BindableObject)?.BindingContext is RecordingRow { InboxId: { } id })
        {
            await _coordinator.RetryAsync(id);
        }
    }

    private async void OnRemoveClicked(object? sender, EventArgs e)
    {
        if ((sender as BindableObject)?.BindingContext is RecordingRow { InboxId: { } id } row)
        {
            var confirmed = await DisplayAlertAsync("Remove recording?", $"This deletes MindRecord's copy of \"{row.Title}\". The original file isn't touched.", "Remove", "Cancel");
            if (confirmed)
            {
                await _coordinator.RemoveAsync(id);
            }
        }
    }
}
