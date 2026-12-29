using ScribbledBudget.Core;
using ScribbledBudget.Data;

namespace ScribbledBudget.App.Pages;

public class SettingsPage() : BasePage("Settings")
{
    protected override bool Live => false;
    protected override IEnumerable<View?> Build()
    {
        var s = Book.Settings;
        Frequency[] freqs = [Frequency.Weekly, Frequency.Fortnightly, Frequency.Monthly];
        var day = Ui.Day(s.Payday ?? Today);
        var freq = Ui.Choose("How often", freqs, f => $"Every {Ui.Every(f)}", s.PayFrequency);
        yield return Ui.Head("Payday");
        yield return Ui.Field("Your most recent or next payday", day);
        yield return Ui.Field("You're paid", freq);
        yield return Ui.Btn("Save payday", () => Try(async () =>
        {
            s.Payday = day.Value(); s.PayFrequency = freqs[Math.Max(0, freq.SelectedIndex)]; Ledger.Save(s);
            await Say("Saved", $"Next payday: {PayCycle.For(s, Today).NextPayday:dddd d MMMM}.");
        }));

        yield return Ui.Head("My own money");
        yield return Ui.Card(Ui.Text("🪪  My accounts and names ›", 15, Pal.Primary, true), () => Go(new OwnershipPage()), "My accounts and names");

        if (DeviceLock.HasReminders)
        {
            yield return Ui.Head("Reminders");
            yield return Ui.Card(Ui.Toggle("Bills and weekly review", s.RemindersEnabled, v => Try(async () =>
            {
                if (v == s.RemindersEnabled) return;
                if (v && !await DeviceLock.AllowReminders()) { await Say("Notifications are off", "Allow notifications for ScribbledBudget in your phone's settings, then try again."); Render(); return; }
                s.RemindersEnabled = v; Ledger.Save(s); DeviceLock.ScheduleReminders(v);
            }), "Around 9am, the day before a bill is due, and on Sundays"));
        }

        yield return Ui.Head("Privacy");
        if (DeviceLock.IsAvailable)
            yield return Ui.Card(Ui.Toggle("Lock the app", s.LockEnabled, v => Try(async () =>
            {
                if (v == s.LockEnabled) return;
                // Prove it works before relying on it, and don't let someone else switch it off.
                if (await DeviceLock.Ask(v ? "Turn on the app lock" : "Turn off the app lock")) { s.LockEnabled = v; Ledger.Save(s); DeviceLock.HideFromRecents(v); }
                else Render();
            }), "Fingerprint, face or PIN. Also hides balances in recent apps."));
        else yield return Ui.Card(Ui.Small("Set up a screen lock on this device to be able to lock the app."));
        yield return Ui.Small("Your budget is encrypted on this device. The app has no internet access, and never asks for bank passwords.");

        yield return Ui.Head("Backup");
        var pass = Ui.Input("", "At least 8 characters", secret: true);
        yield return Ui.Field("Backup passphrase", pass, "You'll need it to restore. It can't be recovered if you forget it.");
        yield return Ui.Btn("Save an encrypted backup", () => Try(async () =>
        {
            if ((pass.Text ?? "").Length < 8) { await Say("Longer passphrase needed", "Use at least 8 characters."); return; }
            var (book, phrase) = (Book, pass.Text!);
            var bytes = await Task.Run(() => Backup.Create(book, phrase));
            var path = Path.Combine(FileSystem.CacheDirectory, $"ScribbledBudget-{Today:yyyy-MM-dd}.sbbackup");
            await File.WriteAllBytesAsync(path, bytes);
            await Share.Default.RequestAsync(new ShareFileRequest("Save your backup", new ShareFile(path, "application/octet-stream")));
        }), true);
        yield return Ui.Btn("Restore a backup", () => Try(async () =>
        {
            if (string.IsNullOrEmpty(pass.Text)) { await Say("Passphrase needed", "Enter the backup's passphrase above first."); return; }
            var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Choose a backup" });
            if (file is null) return;
            using var ms = new MemoryStream();
            using (var f = await file.OpenReadAsync()) await f.CopyToAsync(ms);
            var phrase = pass.Text;
            var book = await Task.Run(() => Backup.Open(ms.ToArray(), phrase));
            if (!await Sure("Replace everything?", $"The backup has {book.Accounts.Count} accounts and {book.Transactions.Count} transactions. It replaces what's in the app now.", "Replace")) return;
            book.Settings.LockEnabled = Book.Settings.LockEnabled; // the lock belongs to this device, not the backup
            Ledger.Replace(book);
            Ledger.Upgrade();
            DeviceLock.ScheduleReminders(book.Settings.RemindersEnabled);
            await Navigation.PopAsync();
        }), true);

        yield return Ui.Head("Things I've learned");
        yield return Ui.Btn("Load a keyword list", () => Try(async () =>
        {
            var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Choose a CSV of keywords and categories" });
            if (file is null) return;
            string text;
            using (var reader = new StreamReader(await file.OpenReadAsync())) text = await reader.ReadToEndAsync();
            var list = RuleList.Parse(text);
            if (list.Rules.Count == 0) { await Say("Nothing to load", "The file needs a keyword and a category on each line."); return; }
            var skipped = list.UnknownCategories.Count > 0 ? $" I don't know these categories, so I'll skip them: {string.Join(", ", list.UnknownCategories)}." : "";
            if (!await Sure($"Load {list.Rules.Count} keywords?", "They'll sort your transactions from now on. Anything you sorted by hand stays put." + skipped, "Load")) return;
            var changed = Ledger.AddRules(list.Rules);
            Render();
            await Say("Loaded", $"{changed} transaction{(changed == 1 ? "" : "s")} sorted differently.");
        }), true);
        yield return Ui.Small("A CSV with a keyword and a category on each line, like a lookup sheet.");
        if (Book.Rules.Count > 0)
        {
            yield return Ui.Card(Ui.Stack(2, Book.Rules.OrderBy(r => r.Contains).Select(r => (View?)Ui.Split(
                Ui.Row(Categories.Get(r.CategoryId).Emoji, r.Contains, $"{(r.Direction == Direction.In ? "Money in" : "Money out")} · {Categories.Get(r.CategoryId).Name}"),
                Ui.Btn("Forget", () => Try(() => { Ledger.Delete(r); Render(); }), true, Pal.Warn))).ToArray()));
        }
        yield return Ui.Small($"ScribbledBudget {AppInfo.Current.VersionString}");
    }
}
