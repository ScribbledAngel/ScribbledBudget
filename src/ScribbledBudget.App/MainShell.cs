using ScribbledBudget.App.Pages;

namespace ScribbledBudget.App;

public class MainShell : Shell
{
    public MainShell()
    {
        FlyoutBehavior = FlyoutBehavior.Disabled;
        Colours();
        Application.Current!.RequestedThemeChanged += (_, _) => Colours();
        var bar = new TabBar();
        bar.Items.Add(Tab("Home", "tab_home.png", () => new HomePage()));
        bar.Items.Add(Tab("Activity", "tab_activity.png", () => new ActivityPage()));
        bar.Items.Add(Tab("Budget", "tab_budget.png", () => new BudgetPage()));
        bar.Items.Add(Tab("Goals", "tab_goals.png", () => new GoalsPage()));
        bar.Items.Add(Tab("Insights", "tab_insights.png", () => new InsightsPage()));
        Items.Add(bar);
    }

    void Colours()
    {
        SetTabBarBackgroundColor(this, Pal.Card); SetTabBarForegroundColor(this, Pal.Primary); SetTabBarTitleColor(this, Pal.Primary);
        SetTabBarUnselectedColor(this, Pal.Muted); SetBackgroundColor(this, Pal.Bg); SetForegroundColor(this, Pal.Ink); SetTitleColor(this, Pal.Ink);
    }

    static ShellContent Tab(string title, string icon, Func<Page> page) =>
        new() { Title = title, Icon = icon, Route = title.ToLowerInvariant(), ContentTemplate = new DataTemplate(page) };
}
