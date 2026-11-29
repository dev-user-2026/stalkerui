Optional: libmpv für das Video-Backend "mpv" (Menü -> Einstellungen -> Video-Player).

Windows: libmpv-2.dll (64 Bit) liegt hier bereits (x64, mit allen benoetigten Exporten geprueft); zum Aktualisieren ersetzen.
         Quellen: github.com/shinchiro/mpv-winbuild-cmake/releases -> Archiv mpv-dev-x86_64-....7z (mit 7-Zip entpacken),
         oder github.com/zhongfly/mpv-winbuild/releases, oder SourceForge "mpv-player-windows" -> libmpv.
         (github.com/mpv-player/mpv enthaelt nur den Quellcode, keine Windows-Dateien.)
         Sie wird beim Build neben StalkerUI.exe kopiert.
Linux:   Paket installieren (libmpv2 bzw. libmpv1), nichts kopieren.
macOS:   brew install mpv
