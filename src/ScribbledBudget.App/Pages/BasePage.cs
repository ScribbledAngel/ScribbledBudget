using ScribbledBudget.Core;

namespace ScribbledBudget.App.Pages;

/// <summary>A scrolling screen that redraws itself from the ledger whenever it appears or the data changes.</summary>
public abstract class BasePage : ContentPage
{
    readonly ScrollView _scroll = new();
    bool _visible;
    protected static Ledger Ledger => App.Ledger;
    protected static Book Book => App.Ledger.Book;
    protected static DateOnly Today => App.Today;

    protected BasePage(string title, bool isTab = false)
    {
        Title = title;
        SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.All);
        Shell.SetNavBarIsVisible(this, !isTab);
        Shell.SetTabBarIsVisible(this, isTab);
        Content = _scroll;
    }

    protected abstract IEnumerable<View?> Build();
    /// <summary>Forms return false so a background change can't wipe what is being typed.</summary>
    protected virtual bool Live => true;
    bool _built;

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _visible = true;
        Ledger.Changed += OnChanged;
        Application.Current!.RequestedThemeChanged += OnTheme;
        if (Live || !_built) Render();
    }
    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _visible = false;
        Ledger.Changed -= OnChanged;
        Application.Current!.RequestedThemeChanged -= OnTheme;
    }
    void OnChanged() { if (_visible && Live) MainThread.BeginInvokeOnMainThread(Render); }
    void OnTheme(object? s, AppThemeChangedEventArgs e) => Render();

    protected virtual void Render()
    {
        _built = true;
        BackgroundColor = Pal.Bg;
        var stack = Ui.Stack(12, Build().ToArray());
        stack.Padding = new(16, 12, 16, 28);
        _scroll.Content = stack;
    }

    protected void Go(Page page) => Try(() => Navigation.PushAsync(page));
    protected void Back() => Try(() => Navigation.PopAsync());
    protected Task Say(string title, string body) => DisplayAlertAsync(title, body, "OK");
    protected Task<bool> Sure(string title, string body, string yes) => DisplayAlertAsync(title, body, yes, "Cancel");

    /// <summary>Runs a UI action and shows a plain message if it fails, instead of closing the app.</summary>
    protected async void Try(Func<Task> act)
    {
        try { await act(); }
        catch (Exception e) { await Say("That didn't work", e.Message); }
    }
    protected void Try(Action act) => Try(() => { act(); return Task.CompletedTask; });
}
