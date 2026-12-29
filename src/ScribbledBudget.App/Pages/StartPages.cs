using ScribbledBudget.Core;

namespace ScribbledBudget.App.Pages;

/// <summary>Opens the encrypted book, asks for the device lock if it's on, then shows the app.</summary>
public class StartPage : ContentPage
{
    bool _started;
    public StartPage()
    {
        BackgroundColor = Pal.Bg;
        Content = new ActivityIndicator { IsRunning = true, Color = Pal.Primary, WidthRequest = 40, HeightRequest = 40, VerticalOptions = LayoutOptions.Center };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_started) return;
        _started = true;
        try
        {
            App.Ledger ??= await Vault.Open();
            App.Ledger.Upgrade();
        }
        catch (Exception e)
        {
            Content = new VerticalStackLayout { Padding = 28, Spacing = 12, VerticalOptions = LayoutOptions.Center, Children = {
                Ui.Text("🔐", 44, align: TextAlignment.Center), Ui.Text("Couldn't open your budget", 20, bold: true, align: TextAlignment.Center),
                Ui.Text(e.Message + " Nothing has been deleted. If you have a backup, reinstall the app and restore it.", 15, Pal.Muted, align: TextAlignment.Center) } };
            return;
        }
        if (App.Ledger.Book.Settings.LockEnabled) Window!.Page = new LockPage(() => { Enter(); return Task.CompletedTask; });
        else Enter();
    }

    static void Enter()
    {
        DeviceLock.HideFromRecents(App.Ledger.Book.Settings.LockEnabled);
        Application.Current!.Windows[0].Page = new MainShell();
    }
}

public class LockPage : ContentPage
{
    readonly Func<Task> _unlocked;
    bool _asking, _asked;
    public LockPage(Func<Task> unlocked)
    {
        _unlocked = unlocked;
        BackgroundColor = Pal.Bg;
        Content = new VerticalStackLayout { Padding = 28, Spacing = 16, VerticalOptions = LayoutOptions.Center, Children = {
            Ui.Text("🔒", 48, align: TextAlignment.Center), Ui.Text("ScribbledBudget is locked", 20, bold: true, align: TextAlignment.Center), Ui.Btn("Unlock", Ask) } };
    }
    protected override void OnAppearing() { base.OnAppearing(); if (!_asked) { _asked = true; Ask(); } }
    protected override bool OnBackButtonPressed() => true;
    async void Ask()
    {
        if (_asking) return;
        _asking = true;
        try { if (await DeviceLock.Ask("Unlock your budget")) await _unlocked(); }
        catch (Exception e) { await DisplayAlertAsync("Couldn't unlock", e.Message, "OK"); }
        finally { _asking = false; }
    }
}
