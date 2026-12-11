using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Provider;
using Android.Views;
using Android.Widget;
using Avalonia;
using Avalonia.Android;

namespace StalkerUI.Android;

[Activity(
    Label = "StalkerUI",
    Theme = "@style/MyTheme.NoActionBar",
    MainLauncher = true,
    ScreenOrientation = ScreenOrientation.SensorLandscape,   // TV-Bild: immer quer
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden)]
public class MainActivity : AvaloniaMainActivity<App>
{
    protected override void OnCreate(global::Android.OS.Bundle? savedInstanceState)
    {
        // Daten (Einstellungen, Senderlisten-Kopie, Log, Sprachdateien): öffentlicher Ordner Documents/StalkerUI, sobald der
        // Speicherzugriff freigegeben ist; bis dahin der app-spezifische externe Ordner (Android/data/<App-ID>/files/StalkerUI)
        var publicDir = System.IO.Path.Combine(
            global::Android.OS.Environment.GetExternalStoragePublicDirectory(global::Android.OS.Environment.DirectoryDocuments)!.AbsolutePath, "StalkerUI");
        var appDir = System.IO.Path.Combine(GetExternalFilesDir(null)?.AbsolutePath ?? FilesDir!.AbsolutePath, "StalkerUI");

        if (HasPublicStorageAccess())
        {
            AppPaths.UseDirectory(publicDir, appDir);          // übernimmt vorhandene Einstellungen aus dem app-spezifischen Ordner
            if (AppPaths.DataDirectory != publicDir) AppPaths.UseDirectory(appDir);
        }
        else
        {
            AppPaths.UseDirectory(appDir);
            _needsPublicAccess = true;
        }

        Window?.AddFlags(WindowManagerFlags.KeepScreenOn);   // Bildschirm während des Fernsehens nicht abschalten
        base.OnCreate(savedInstanceState);
        RequestPublicStorageAccessOnce();
    }

    bool _needsPublicAccess;

    /// <summary>Android 11+: „Zugriff auf alle Dateien“; bis Android 10: Speicherberechtigung.</summary>
    bool HasPublicStorageAccess() =>
        OperatingSystem.IsAndroidVersionAtLeast(30)
            ? global::Android.OS.Environment.IsExternalStorageManager
            : CheckSelfPermission(Manifest.Permission.WriteExternalStorage) == Permission.Granted;

    /// <summary>Fragt einmal je Installation nach dem Speicherzugriff (danach nur noch manuell in den Android-Einstellungen).</summary>
    void RequestPublicStorageAccessOnce()
    {
        if (!_needsPublicAccess) return;
        var prefs = GetSharedPreferences("stalkerui", FileCreationMode.Private)!;
        if (prefs.GetBoolean("storage_asked", false)) return;
        prefs.Edit()!.PutBoolean("storage_asked", true)!.Apply();

        try
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
                StartActivity(new Intent(Settings.ActionManageAppAllFilesAccessPermission, global::Android.Net.Uri.Parse("package:" + PackageName)));
            else
                RequestPermissions(new[] { Manifest.Permission.WriteExternalStorage, Manifest.Permission.ReadExternalStorage }, 4711);
        }
        catch (Exception ex) { AppLog.Write(ex); }
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        App.MainViewFactory = () => new MobileMainView(exit: Finish);
        return base.CustomizeAppBuilder(builder);
    }

    // Hintergrund/Vordergrund: Wiedergabe beenden bzw. neu starten, sonst bleibt auf Android TV häufig der Ton weg
    protected override void OnPause()
    {
        MobileMainView.Current?.OnAppPause();
        base.OnPause();
    }

    protected override void OnResume()
    {
        base.OnResume();
        if (_needsPublicAccess && HasPublicStorageAccess())
        {
            _needsPublicAccess = false;       // Zugriff wurde erteilt: der öffentliche Ordner gilt ab dem nächsten Start
            Toast.MakeText(this, Loc.T("android_storage_granted"), ToastLength.Long)?.Show();
        }
        MobileMainView.Current?.OnAppResume();
    }

    public override bool DispatchKeyEvent(KeyEvent? e)
    {
        if (e != null && e.Action == KeyEventActions.Down)
        {
            var mapped = e.KeyCode switch
            {
                Keycode.ProgRed => Avalonia.Input.Key.F1,
                Keycode.ProgGreen => Avalonia.Input.Key.F2,
                Keycode.ProgYellow => Avalonia.Input.Key.F3,
                Keycode.ProgBlue => Avalonia.Input.Key.F4,
                Keycode.Guide => Avalonia.Input.Key.E,
                Keycode.Info => Avalonia.Input.Key.I,
                Keycode.Menu => Avalonia.Input.Key.M,
                _ => Avalonia.Input.Key.None
            };
            if (mapped != Avalonia.Input.Key.None && MobileMainView.Current != null)
            {
                MobileMainView.Current.SendMappedKey(mapped);
                return true;
            }
        }
        return base.DispatchKeyEvent(e);
    }

    // Zurück: erst Dialog/Menü/Liste schließen, im TV-Bild die App beenden
#pragma warning disable CA1422
    public override void OnBackPressed()
    {
        if (MobileMainView.Current?.HandleBack() == true) return;
        base.OnBackPressed();
    }
#pragma warning restore CA1422
}
