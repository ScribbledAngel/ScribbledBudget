using System.Security.Cryptography;
using ScribbledBudget.Core;
using ScribbledBudget.Data;

namespace ScribbledBudget.App;

public static class Vault
{
    const string KeyName = "book-key";
    static string PathToBook => Path.Combine(FileSystem.AppDataDirectory, "book.db");

    /// <summary>Opens the encrypted book. Refuses to start afresh if a book exists but its key has gone, so nothing is overwritten.</summary>
    public static async Task<Ledger> Open()
    {
        var key = await SecureStorage.Default.GetAsync(KeyName);
        if (key is null)
        {
            if (File.Exists(PathToBook))
                throw new InvalidOperationException("Your data is here, but this device no longer has the key to open it.");
            key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            await SecureStorage.Default.SetAsync(KeyName, key);
        }
        return await Task.Run(() => new Ledger(new SqliteBookStore(PathToBook, key)));
    }
}

/// <summary>Fingerprint, face or device PIN, using the platform's own prompt.</summary>
public static partial class DeviceLock
{
#if ANDROID
    public static bool IsAvailable =>
        OperatingSystem.IsAndroidVersionAtLeast(30)
        && Platform.AppContext.GetSystemService(Android.Content.Context.BiometricService) is Android.Hardware.Biometrics.BiometricManager m
        && m.CanAuthenticate(Allowed) == Android.Hardware.Biometrics.BiometricCode.Success;

    const int Allowed = 0x00FF | 0x8000; // BIOMETRIC_WEAK | DEVICE_CREDENTIAL

    public static Task<bool> Ask(string reason)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(30)) return Task.FromResult(false);
        var activity = Platform.CurrentActivity!;
        var done = new TaskCompletionSource<bool>();
        new Android.Hardware.Biometrics.BiometricPrompt.Builder(activity)
            .SetTitle("ScribbledBudget").SetSubtitle(reason).SetAllowedAuthenticators(Allowed).Build()
            .Authenticate(new Android.OS.CancellationSignal(), activity.MainExecutor!, new Callback(done));
        return done.Task;
    }

    class Callback(TaskCompletionSource<bool> done) : Android.Hardware.Biometrics.BiometricPrompt.AuthenticationCallback
    {
        public override void OnAuthenticationSucceeded(Android.Hardware.Biometrics.BiometricPrompt.AuthenticationResult? result) => done.TrySetResult(true);
        public override void OnAuthenticationError(Android.Hardware.Biometrics.BiometricErrorCode errorCode, Java.Lang.ICharSequence? errString) => done.TrySetResult(false);
    }

    public static async Task<bool> AllowReminders() => !OperatingSystem.IsAndroidVersionAtLeast(33) || await Permissions.RequestAsync<Permissions.PostNotifications>() == PermissionStatus.Granted;
    public static void ScheduleReminders(bool on) => DailyReminder.Schedule(on);
    public static readonly bool HasReminders = true;

    /// <summary>Keeps balances out of screenshots and the recent-apps preview.</summary>
    public static void HideFromRecents(bool hide)
    {
        var w = Platform.CurrentActivity?.Window;
        if (hide) w?.AddFlags(Android.Views.WindowManagerFlags.Secure); else w?.ClearFlags(Android.Views.WindowManagerFlags.Secure);
    }
#else
    public static bool IsAvailable => false;
    public static Task<bool> Ask(string reason) => Task.FromResult(false);
    public static void HideFromRecents(bool hide) { }
    public static Task<bool> AllowReminders() => Task.FromResult(false);
    public static void ScheduleReminders(bool on) { }
    public static readonly bool HasReminders = false;
#endif
}
