using Android.App;
using Android.Content;
using ScribbledBudget.Core;

namespace ScribbledBudget.App;

/// <summary>
/// Wakes once a day, opens the encrypted book, posts anything worth saying and sets the next wake-up.
/// Nothing about your bills is stored outside the book.
/// </summary>
[BroadcastReceiver(Enabled = true, Exported = false)]
[IntentFilter([Intent.ActionBootCompleted, Intent.ActionMyPackageReplaced])]
public class DailyReminder : BroadcastReceiver
{
    const string Channel = "reminders", Wake = "nz.scribbled.budget.DAILY";

    static PendingIntent Alarm(Context c) => PendingIntent.GetBroadcast(c, 1, new Intent(c, typeof(DailyReminder)).SetAction(Wake),
        PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;

    public static void Schedule(bool on)
    {
        var c = global::Android.App.Application.Context;
        var alarms = (AlarmManager)c.GetSystemService(Context.AlarmService)!;
        if (!on) { alarms.Cancel(Alarm(c)); return; }
        var next = DateTime.Today.AddHours(9);
        if (next <= DateTime.Now) next = next.AddDays(1);
        alarms.SetAndAllowWhileIdle(AlarmType.RtcWakeup, new DateTimeOffset(next).ToUnixTimeMilliseconds(), Alarm(c));
    }

    public override async void OnReceive(Context? context, Intent? intent)
    {
        if (context is null) return;
        var pending = GoAsync();
        try
        {
            var ledger = App.Ledger ?? await Vault.Open();
            var s = ledger.Book.Settings;
            if (!s.RemindersEnabled) return;
            Schedule(true);
            if (intent?.Action == Wake) Post(context, ledger.Book);
        }
        catch (Exception e) { global::Android.Util.Log.Warn("ScribbledBudget", "Reminder skipped: " + e.GetType().Name); }
        finally { pending?.Finish(); }
    }

    static void Post(Context c, Book book)
    {
        var manager = (NotificationManager)c.GetSystemService(Context.NotificationService)!;
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
            manager.CreateNotificationChannel(new NotificationChannel(Channel, "Bills and weekly review", NotificationImportance.Default));
        var open = PendingIntent.GetActivity(c, 2, c.PackageManager!.GetLaunchIntentForPackage(c.PackageName!), PendingIntentFlags.Immutable);
        foreach (var r in Reminders.For(book, App.Today, book.Settings.LockEnabled))
        {
#pragma warning disable CA1422, CA1416 // the channel argument is ignored before Android 8
            var b = new Notification.Builder(c, Channel)
#pragma warning restore CA1422, CA1416
                .SetContentTitle(r.Title)!.SetContentText(r.Body)!.SetStyle(new Notification.BigTextStyle().BigText(r.Body))!
                .SetSmallIcon(c.Resources!.GetIdentifier("tab_budget", "drawable", c.PackageName))!
                .SetContentIntent(open)!.SetAutoCancel(true)!.SetVisibility(NotificationVisibility.Private)!;
            manager.Notify(r.Id, b.Build());
        }
    }
}
