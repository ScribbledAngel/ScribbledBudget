using ScribbledBudget.App.Pages;
using ScribbledBudget.Core;

namespace ScribbledBudget.App;

public partial class App : Application
{
    static readonly TimeSpan Grace = TimeSpan.FromSeconds(60);
    DateTime? _left;
    bool _locking;

    /// <summary>Set once the encrypted book has been opened.</summary>
    public static Ledger Ledger { get; set; } = null!;
    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    public App() => InitializeComponent();

    protected override Window CreateWindow(IActivationState? activationState)
    {
        // Android can rebuild the window while the app is alive; the start page handles both cases.
        var w = new Window(new StartPage()) { Title = "ScribbledBudget" };
        if (OperatingSystem.IsWindows()) { w.Width = 430; w.Height = 900; }
        w.Stopped += (_, _) => _left = DateTime.UtcNow;
        w.Resumed += async (_, _) =>
        {
            var away = _left is { } t ? DateTime.UtcNow - t : TimeSpan.Zero;
            _left = null;
            if (away < Grace || _locking || w.Page is not MainShell shell || !Ledger.Book.Settings.LockEnabled) return;
            _locking = true;
            try { await shell.Navigation.PushModalAsync(new LockPage(() => shell.Navigation.PopModalAsync(false)), false); }
            finally { _locking = false; }
        };
        return w;
    }
}
