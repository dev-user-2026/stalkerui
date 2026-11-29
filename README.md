# StalkerUI

Plattformübergreifender IPTV-Client für **Stalker-Portale** und **M3U-Playlists** auf Basis von **Avalonia UI** (Windows, Linux/X11/Wayland und Android).

---

## Inhaltsverzeichnis
1. [Hauptfunktionen](#hauptfunktionen)
2. [Steuerung nach Kontext](#steuerung-nach-kontext)
   - [1. TV-Modus (Vollbild / Live-Bild)](#1-tv-modus-vollbild--live-bild)
   - [2. Kanalliste & Bouquets](#2-kanalliste--bouquets)
   - [3. EPG-Ansicht (Programmführer)](#3-epg-ansicht-programmführer)
   - [4. Hauptmenü & Einstellungen](#4-hauptmenü--einstellungen)
   - [5. Portalverwaltung](#5-portalverwaltung)
   - [6. Eigener Avalonia-Dateiauswahldialog](#6-eigener-avalonia-dateiauswahldialog)
   - [7. OpenATV Sat-Bouquets Import](#7-openatv-sat-bouquets-import)
   - [8. Globale Tastenkürzel](#8-globale-tastenkürzel)
3. [Konfigurationsdateien & Pfade](#konfigurationsdateien--pfade)

---

## Hauptfunktionen

- **Multi-Portal-Verwaltung (`portals.json`):** Beliebig viele Stalker-Portale aus `.txt`-Dateien importieren, verwalten, testen und nahtlos wechseln.
- **Zentrale & portal-spezifische M3U-Playlists:** Eine zentrale `playlist.m3u` für alle Portale oder optional eine eigene `.m3u` pro Portal, die für dieses Portal Vorrang hat.
- **EPG (Elektronischer Programmführer):** Kombiniert Portal-EPG und externe XMLTV-Quellen mit Hintergrund-Aktualisierung über alle gespeicherten Portale.
- **OpenATV Sat-Bouquets:** Import von Enigma2/OpenATV-Bouquets inklusive Zuordnung zu vorhandenen Portal-Streams.
- **Persistente Einstellungen:** Merkt sich automatisch letzten Sender, Bouquet, Lautstärke (`LastVolume`), Sprache, Transparenz, Anzeigedauer der Infobar und Uhrzeit-Anzeige.
- **Plattformübergreifendes UI:** Einheitliches dunkles Overlay-Design mit eigener Dateiauswahl (`AvaloniaFilePicker`) ohne native Betriebssystem-Dialoge sowie Screenshot-Funktion (`F12`).

---

## Steuerung nach Kontext

### 1. TV-Modus (Vollbild / Live-Bild)

#### Tastatur

| Taste | Aktion |
| :--- | :--- |
| `↑` / `↓` | Nächster / vorheriger Sender (Zapping) |
| `←` / `→` oder `+` / `-` | Lautstärke verringern / erhöhen (`±2 %`, wird gespeichert) |
| `Leertaste (Space)` | Ton stummschalten / wieder einschalten (Mute) |
| `Enter` | Kanalliste öffnen (bzw. eingegebene Kanalnummer sofort bestätigen) |
| `1` – `9` | Kanalnummer direkt eingeben (Ziffernblock erscheint, schaltet nach kurzer Pause um) |
| `0` | Zwischen den beiden letzten Sendern wechseln (Recall), sofern keine Zahleneingabe aktiv ist |
| `I` | Infobar (laufende & nächste Sendung + Sendungsdetails) ein-/ausblenden |
| `E` | EPG-Programmführer für den aktuellen Sender öffnen |
| `M` oder `Tab` | Hauptmenü öffnen |
| `Esc` | Aktive Zifferneingabe abbrechen; ohne Zifferneingabe: Anwendung beenden |

#### Maus & Touch

| Eingabe | Aktion |
| :--- | :--- |
| **Linksklick** auf TV-Bild | Kanalliste öffnen |
| **Doppelklick** auf TV-Bild | Vollbildmodus umschalten (`F11`) |
| **Rechtsklick** auf TV-Bild | Infobar ein-/ausblenden |
| **Mittelklick** auf TV-Bild | Hauptmenü öffnen |
| **Mausrad** auf TV-Bild / freier Fläche | Lautstärke erhöhen / verringern |
| **Mausbewegung** | Blendet die untere Hinweisleiste für 4 Sekunden ein |
---

### 2. Kanalliste & Bouquets

#### Tastatur

| Taste | Aktion |
| :--- | :--- |
| `↑` / `↓` | Vorherigen / nächsten Sender in der Liste markieren |
| `Bild ↑` / `Bild ↓` (`PageUp` / `PageDown`) | Eine Seite nach oben / unten blättern |
| `←` / `→` | Vorheriges / nächstes Bouquet wechseln |
| `Enter` | Markierten Sender einschalten und Kanalliste schließen |
| `F1` (Rot) | Zur Bouquet-Auswahl wechseln |
| `F2` (Grün) | Favoriten-Filter / Favoritenliste umschalten |
| `F3` (Gelb) | Sortierung umschalten (Standard / Alphabetisch) |
| `F4` (Blau) oder `E` | EPG für den markierten Sender öffnen |
| `Esc` oder `M` | Kanalliste schließen (zurück zum TV-Bild) |

#### Maus & Touch

| Eingabe | Aktion |
| :--- | :--- |
| **Mauszeiger über Senderzeile (Hover)** | Zeigt rechts sofort EPG-Vorschau und Sendungsdetails des überfahrenen Senders |
| **Linksklick** auf Senderzeile | Sender direkt einschalten |
| **Linksklick** auf Stern (`★`) | Sender zu Favoriten hinzufügen / entfernen |
| **Mausrad** über Kanalliste | Durch die Senderliste scrollen |
| **Mausrad** über EPG-Sendungsliste (rechts) | Durch die kommenden Sendungen des markierten/überfahrenen Senders scrollen |
| **Klick auf Navigationsbuttons (`▲▲`, `▲`, `▼`, `▼▼`)** | Seiten- oder zeilenweise durch die EPG-Sendungen blättern |
| **Klick auf Farbtasten (`F1`–`F4`)** | Entsprechende Farbtasten-Funktion auslösen |

---

### 3. EPG-Ansicht (Programmführer)

#### Tastatur

| Taste | Aktion |
| :--- | :--- |
| `↑` / `↓` | Vorherige / nächste Sendung auswählen |
| `Bild ↑` / `Bild ↓` (`PageUp` / `PageDown`) | Eine Seite nach oben / unten blättern |
| `←` / `→` | Zum vorherigen / nächsten Sender wechseln |
| `Esc` oder `E` | EPG schließen und zur vorherigen Ansicht zurückkehren |

#### Maus & Touch

| Eingabe | Aktion |
| :--- | :--- |
| **Mauszeiger über Sendung / Klick** | Sendungsbeschreibung anzeigen |
| **Mausrad** | Durch die Sendungsliste scrollen |
| **Klick auf `✕` oben rechts** | EPG-Ansicht schließen |
---

### 4. Hauptmenü & Einstellungen

Das Hauptmenü öffnet sich immer zentriert über dem Bild (ohne störende Infobar).

#### Tastatur

| Taste | Aktion |
| :--- | :--- |
| `↑` / `↓` | Menüpunkt auswählen |
| `Enter` | Gewählten Menüpunkt ausführen / Untermenü öffnen / Option weiterschalten |
| `→` (Pfeil rechts) | Untermenü öffnen (alle Zeilen mit `›`, z. B. *Einstellungen*, *Portale verwalten*, *Playlist auswählen*) oder Option weiterschalten |
| `←` (Pfeil links), `Backspace` oder `Esc` | Eine Menüebene zurück bzw. Hauptmenü schließen |
| `M` | Hauptmenü sofort schließen |
| `0` – `7` | Menüpunkt direkt über seine vorangestellte Ziffer ausführen |

#### Maus & Touch

| Eingabe | Aktion |
| :--- | :--- |
| **Linksklick** auf Menüzeile | Aktion ausführen / Untermenü öffnen / Einstellung umschalten |
| **Mausrad** | Durch die Menüeinträge scrollen |
| **Klick auf `✕` oben rechts** | Menü schließen |

#### Menüpunkte im Hauptmenü
1. **Einstellungen (`›`):** Anzeigedauer der Infobar, Transparenz der Overlays, Uhrzeit-Anzeige, Restlaufzeit-Anzeige, Sprache.
2. **Portale verwalten (`›`):** Öffnet die Portalverwaltung.
3. **Playlist auswählen (zentral) (`›`):** Öffnet den Avalonia-Dateiauswahldialog für die zentrale `.m3u` / `.m3u8` und lädt die Senderlisten neu.
4. **EPG aktualisieren (alle Portale):** Aktualisiert die EPG-Daten aller gespeicherten Portale im Hintergrund.
5. **Wiedergabe neu starten:** Baut den aktuellen Videostream neu auf.
6. **Senderlisten neu laden:** Lädt Bouquets und Sender vom Portal und der Playlist neu.
7. **Sat-Bouquets importieren (OpenATV):** Öffnet den OpenATV-Bouquet-Import.
0. **Beenden:** Beendet StalkerUI.

---

### 5. Portalverwaltung

Alle Aktions-Buttons sind unten rechts angeordnet, einfarbig weiß (monochrom) gestaltet, mit Tooltips versehen und werden abhängig vom Dialogstatus automatisch aktiviert oder gedimmt:

| Symbol (monochrom) | Tooltip / Funktion | Aktiv-Bedingung |
| :--- | :--- | :--- |
| **Info-Kreis** | **Portal-Info anzeigen** (Status, MAC, Ablaufdatum, URLs) | Aktiv, sobald eine Portalverbindung besteht |
| **Plus (`+`)** | **Neues Portal aus Datei laden** (`.txt` über `AvaloniaFilePicker`) | Immer aktiv |
| **Diskette** | **Portal speichern** (legt neues Profil an oder speichert Änderungen) | Aktiv, wenn gültige URL vorhanden und Änderungen vorliegen |
| **Papierkorb** | **Portal löschen** | Aktiv, wenn ein gespeichertes Portal ausgewählt ist |
| **Play (`▶`)** | **Aktivieren & Verbinden** (speichert ggf. Änderungen und verbindet) | Aktiv, wenn ein anderes Portal gewählt ist, Änderungen vorliegen oder noch nicht verbunden ist |
| **Kreuz (`✕`)** | **Schließen** | Immer aktiv |

#### Weitere Elemente in der Portalverwaltung
- **Linke Liste:** Zeigt alle gespeicherten Portale inklusive MAC-Anzahl; das aktuell aktive Portal ist mit `●` markiert.
- **Name:** Frei editierbarer Anzeigename des Portals.
- **Portal-URL / MAC-Adresse(n) / XMLTV EPG-URL:** Werden beim Laden einer Portal-`.txt`-Datei automatisch übernommen.
- **Eigene Playlist für dieses Portal (`…` / `✕`):** Optional kann per `…` eine eigene `.m3u` für dieses Portal gewählt werden, die die zentrale Playlist ersetzt. Mit `✕` wird wieder die zentrale Playlist verwendet.
---

### 6. Eigener Avalonia-Dateiauswahldialog

Einheitlicher, plattformunabhängiger Dateibrowser ohne native Betriebssystem-Dialoge:

- **Schnellzugriff (links):** *App-Daten*, *Downloads*, *Dokumente*, *Desktop* sowie alle verfügbaren Laufwerke/Speicher.
- **Filter-Button (oben rechts):** Schaltet zwischen dem Dateifilter (z. B. `*.txt` oder `*.m3u, *.m3u8`) und `Alle (*.*)` um.
- **Tastatur & Maus:**
  - `↑` / `↓`: Datei oder Ordner markieren
  - `Enter` oder **Doppelklick**: Ordner öffnen bzw. markierte Datei übernehmen
  - `Backspace`: In den übergeordneten Ordner wechseln
  - `Esc` oder **Abbrechen**: Dialog ohne Auswahl schließen
  - **Öffnen**: Markierte Datei übernehmen

---

### 7. OpenATV Sat-Bouquets Import

- Importiert Enigma2/OpenATV-Bouquet-Dateien (`bouquets.tv` / `userbouquet.*.tv`) aus einem Ordner und verknüpft die Sender anhand der Sendernamen mit den Streams des aktiven Portals.

---

### 8. Globale Tastenkürzel

Diese Tasten funktionieren **überall** in der Anwendung (auch bei geöffneten Dialogen):

| Taste | Aktion |
| :--- | :--- |
| `F11` | Vollbildmodus ein-/ausschalten |
| `F12` | Screenshot der aktuellen Ansicht (inklusive Overlays/Dialogen) als `screenshot.png` im App-Datenordner speichern |

---

## Konfigurationsdateien & Pfade

Alle Benutzerdaten liegen plattformabhängig im jeweiligen App-Datenverzeichnis (`AppPaths.DataDirectory`, unter Windows `%APPDATA%\StalkerUI`, unter Linux `~/.config/StalkerUI`):

- `settings.json` – Verbindungseinstellungen, letzte Lautstärke (`LastVolume`), letzter Sender, UI-Optionen.
- `portals.json` – Gespeicherte Portalprofile inklusive MAC-Listen, EPG-URL und optionalem `PlaylistPath`.
- `provider.txt` – Aktive Portal-URL und MAC-Adressen für die laufende Sitzung.
- `playlist.m3u` – Zentrale M3U-Playlist.
- `screenshot.png` – Zuletzt mit `F12` erstellter Screenshot.