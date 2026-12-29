using Microsoft.Maui.Controls.Shapes;
using ScribbledBudget.Core;

namespace ScribbledBudget.App;

/// <summary>The colour palette, chosen separately for light and dark.</summary>
public static class Pal
{
    static bool Dark => Application.Current?.RequestedTheme == AppTheme.Dark;
    static Color C(string light, string dark) => Color.FromArgb(Dark ? dark : light);
    public static Color Bg => C("#FBF7F2", "#17131F");
    public static Color Card => C("#FFFFFF", "#231D2F");
    public static Color Ink => C("#2A2140", "#F4F0FA");
    public static Color Muted => C("#6F6785", "#B3AAC4");
    public static Color Line => C("#ECE5DD", "#3A3249");
    public static Color Primary => C("#5B4FCF", "#A79CF5");
    public static Color OnPrimary => C("#FFFFFF", "#1E1733");
    public static Color Soft => C("#EEEBFB", "#322A4A");
    public static Color Good => C("#1F7A5C", "#6FD3AE");
    public static Color Warn => C("#B4491F", "#FF9C7A");
    public static Color SeriesIn => C("#5B4FCF", "#8F83EE");
    public static Color SeriesOut => C("#C46F1C", "#C9782A");
    public static readonly Color HeroText = Color.FromArgb("#FFFFFF"), HeroMuted = Color.FromArgb("#D9CFEA"), Butter = Color.FromArgb("#FFD66B");
    public static Brush Hero => new LinearGradientBrush([new(Color.FromArgb("#3B2A5C"), 0), new(Color.FromArgb("#6A3F7D"), 1)], new(0, 0), new(1, 1));
}

/// <summary>Small building blocks so every screen looks the same.</summary>
public static class Ui
{
    public const string Bold = "OpenSansSemibold";

    public static string Nz(decimal d, bool cents = false) => Analysis.Nz(d, cents);
    public static string When(DateOnly d)
    {
        var n = d.DayNumber - App.Today.DayNumber;
        return n switch { 0 => "Today", 1 => "Tomorrow", -1 => "Yesterday", < 0 => $"{d:d MMM}", < 7 => $"{d:dddd}", _ => $"{d:d MMM}" };
    }
    public static string Every(Frequency f) => f switch { Frequency.Weekly => "week", Frequency.Fortnightly => "fortnight", Frequency.Monthly => "month", Frequency.Quarterly => "quarter", _ => "year" };

    public static Label Text(string text, double size = 15, Color? color = null, bool bold = false, TextAlignment align = TextAlignment.Start) => new()
    {
        Text = text, FontSize = size, TextColor = color ?? Pal.Ink, FontFamily = bold ? Bold : "OpenSansRegular",
        HorizontalTextAlignment = align, VerticalOptions = LayoutOptions.Center
    };
    public static Label Small(string text, Color? color = null) => Text(text, 13, color ?? Pal.Muted);
    public static Label Head(string text)
    {
        var l = Text(text, 18, bold: true);
        l.Margin = new(4, 10, 0, 0);
        SemanticProperties.SetHeadingLevel(l, SemanticHeadingLevel.Level2);
        return l;
    }

    public static VerticalStackLayout Stack(double gap, params View?[] items) => Fill(new VerticalStackLayout { Spacing = gap }, items);
    static T Fill<T>(T layout, IEnumerable<View?> items) where T : Layout { foreach (var v in items) if (v is not null) layout.Add(v); return layout; }

    /// <summary>First item stretches, the rest hug the right edge.</summary>
    public static Grid Split(View left, params View[] right)
    {
        var g = new Grid { ColumnSpacing = 10 };
        g.ColumnDefinitions.Add(new(GridLength.Star));
        g.Add(left);
        for (var i = 0; i < right.Length; i++) { g.ColumnDefinitions.Add(new(GridLength.Auto)); g.Add(right[i], i + 1); }
        return g;
    }
    public static Grid Even(params View[] items)
    {
        var g = new Grid { ColumnSpacing = 10 };
        for (var i = 0; i < items.Length; i++) { g.ColumnDefinitions.Add(new(GridLength.Star)); g.Add(items[i], i); }
        return g;
    }

    public static Border Card(View content, Action? tap = null, string? describe = null, Color? fill = null)
    {
        var b = new Border { Content = content, Padding = 16, BackgroundColor = fill ?? Pal.Card, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 20 } };
        return tap is null ? b : Tap(b, tap, describe);
    }
    public static T Tap<T>(T v, Action act, string? describe = null) where T : View
    {
        var g = new TapGestureRecognizer();
        g.Tapped += (_, _) => act();
        v.GestureRecognizers.Add(g);
        if (describe is not null) SemanticProperties.SetDescription(v, describe);
        return v;
    }

    /// <summary>Emoji, two lines of text and a figure: the row used in every list.</summary>
    public static View Row(string emoji, string title, string? sub, string right = "", Color? rightColor = null, Action? tap = null, string? rightSub = null)
    {
        var bubble = new Border { WidthRequest = 42, HeightRequest = 42, StrokeThickness = 0, BackgroundColor = Pal.Soft, StrokeShape = new RoundRectangle { CornerRadius = 14 },
            Content = Text(emoji, 19, align: TextAlignment.Center) };
        var name = Text(title, bold: true); name.LineBreakMode = LineBreakMode.TailTruncation;
        var g = new Grid { ColumnSpacing = 12, Padding = new(0, 6), MinimumHeightRequest = 48, BackgroundColor = Colors.Transparent, ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)] };
        g.Add(bubble);
        g.Add(sub is null ? name : Stack(1, name, Small(sub)), 1);
        var amount = Text(right, 15, rightColor, true, TextAlignment.End);
        g.Add(rightSub is null ? amount : Stack(1, amount, new Label { Text = rightSub, FontSize = 12, TextColor = Pal.Muted, HorizontalTextAlignment = TextAlignment.End }), 2);
        return tap is null ? g : Tap(g, tap, $"{title}, {sub} {right}");
    }

    public static View Bar(decimal fraction, Color color, double height = 10, Color? track = null)
    {
        var f = (double)Math.Clamp(fraction, 0, 1);
        var g = new Grid { HeightRequest = height, ColumnDefinitions = [new(new GridLength(f, GridUnitType.Star)), new(new GridLength(1 - f, GridUnitType.Star))] };
        // Borders rather than BoxViews: Android leaves light specks in a BoxView's rounded corners.
        Border Pill(Color c) => new() { BackgroundColor = c, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = height / 2 } };
        var back = Pill(track ?? Pal.Soft);
        g.Add(back); Grid.SetColumnSpan(back, 2);
        if (f > 0) { var fill = Pill(color); fill.MinimumWidthRequest = height; g.Add(fill); }
        return g;
    }

    public static Button Btn(string text, Action act, bool quiet = false, Color? color = null)
    {
        var b = new Button { Text = text, FontFamily = Bold, FontSize = 15, CornerRadius = 16, MinimumHeightRequest = 48, Padding = new(16, 10), BorderWidth = 0,
            BackgroundColor = quiet ? Pal.Soft : color ?? Pal.Primary, TextColor = quiet ? color ?? Pal.Primary : Pal.OnPrimary };
        b.Clicked += (_, _) => act();
        return b;
    }

    public static View Empty(string emoji, string title, string body, string? action = null, Action? act = null) => Card(Stack(8,
        Text(emoji, 38, align: TextAlignment.Center), Text(title, 17, bold: true, align: TextAlignment.Center),
        Text(body, 14, Pal.Muted, align: TextAlignment.Center), action is null ? null : Btn(action, act!)));

    public static View Field(string label, View input, string? hint = null) => Stack(4, Small(label, Pal.Ink), Box(input), hint is null ? null : Small(hint));
    static Border Box(View v) => new() { Content = v, Padding = new(12, 2), BackgroundColor = Pal.Card, Stroke = Pal.Line, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 14 } };

    public static Entry Input(string value = "", string hint = "", bool money = false, bool secret = false) => new()
    {
        Text = value, Placeholder = hint, TextColor = Pal.Ink, PlaceholderColor = Pal.Muted, BackgroundColor = Colors.Transparent, FontSize = 16,
        Keyboard = money ? Keyboard.Numeric : Keyboard.Text, IsPassword = secret, MinimumHeightRequest = 46
    };
    public static Entry MoneyInput(decimal? value = null) => Input(value is { } v && v != 0 ? v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) : "", "0.00", money: true);
    public static bool Read(Entry e, out decimal value) => CsvImport.TryMoney(e.Text ?? "", out value);

    public static Picker Choose<T>(string title, IReadOnlyList<T> items, Func<T, string> name, T? selected)
    {
        var p = new Picker { Title = title, TextColor = Pal.Ink, TitleColor = Pal.Muted, BackgroundColor = Colors.Transparent, FontSize = 16, MinimumHeightRequest = 46 };
        foreach (var i in items) p.Items.Add(name(i));
        p.SelectedIndex = selected is null ? -1 : items.ToList().FindIndex(i => EqualityComparer<T>.Default.Equals(i, selected));
        return p;
    }
    public static DatePicker Day(DateOnly d) => new() { Date = d.ToDateTime(TimeOnly.MinValue), Format = "d MMM yyyy", TextColor = Pal.Ink, BackgroundColor = Colors.Transparent, FontSize = 16, MinimumHeightRequest = 46 };
    public static DateOnly Value(this DatePicker p) => p.Date is DateTime d ? DateOnly.FromDateTime(d) : App.Today;

    public static View Toggle(string label, bool on, Action<bool> changed, string? hint = null)
    {
        var s = new Switch { IsToggled = on, OnColor = Pal.Primary, VerticalOptions = LayoutOptions.Center };
        s.Toggled += (_, e) => changed(e.Value);
        SemanticProperties.SetDescription(s, label);
        return Split(hint is null ? Text(label) : Stack(1, Text(label), Small(hint)), s);
    }
}

/// <summary>Money in beside money out for each month, with the figures printed underneath.</summary>
public class MonthBars(IReadOnlyList<MonthTotal> months) : IDrawable
{
    public static View Create(IReadOnlyList<MonthTotal> months)
    {
        View Key(Color c, string name) => new HorizontalStackLayout { Spacing = 6, Children = { new BoxView { Color = c, WidthRequest = 12, HeightRequest = 12, CornerRadius = 3, VerticalOptions = LayoutOptions.Center }, Ui.Small(name) } };
        var chart = new GraphicsView { Drawable = new MonthBars(months), HeightRequest = 130, BackgroundColor = Colors.Transparent };
        SemanticProperties.SetDescription(chart, string.Join(". ", months.Select(m => $"{m.Month:MMMM}: in {Ui.Nz(m.Income)}, out {Ui.Nz(m.Spent)}")));
        var net = Ui.Even(months.Select(m => (View)Ui.Stack(0, Ui.Text($"{m.Month:MMM}", 12, Pal.Muted, align: TextAlignment.Center),
            Ui.Text(Ui.Nz(m.Left), 12, bold: true, align: TextAlignment.Center))).ToArray());
        net.ColumnSpacing = 0;
        return Ui.Stack(8, new HorizontalStackLayout { Spacing = 16, Children = { Key(Pal.SeriesIn, "Money in"), Key(Pal.SeriesOut, "Money out"), } }, chart, net, Ui.Small("Figures show what was left each month."));
    }

    public void Draw(ICanvas canvas, RectF r)
    {
        var max = (float)Math.Max(1, months.Max(m => Math.Max(m.Income, m.Spent)));
        float slot = r.Width / months.Count, bar = Math.Min(16, slot / 3), foot = r.Bottom - 1;
        for (var i = 0; i < months.Count; i++)
        {
            var mid = r.Left + slot * (i + .5f);
            Bar(mid - bar - 1, months[i].Income, Pal.SeriesIn);
            Bar(mid + 1, months[i].Spent, Pal.SeriesOut);
        }
        canvas.StrokeColor = Pal.Line; canvas.StrokeSize = 1; canvas.DrawLine(r.Left, foot, r.Right, foot);

        void Bar(float x, decimal value, Color c)
        {
            if (value <= 0) return;
            var h = Math.Max(3, (float)value / max * (r.Height - 6));
            canvas.FillColor = c;
            canvas.FillRoundedRectangle(x, foot - h, bar, h, 4, 4, 0, 0);
        }
    }
}
