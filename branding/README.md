# ThixCalendar – Logo

Ein Kalenderblatt mit Ringen, den Tagen einer Woche und dem markierten „Heute“ auf einer Kachel – oben rechts ein
**Erinnerungs-Badge mit Glocke** (um die Erinnerungen geht es). Hauptfarbe **#EA580C**, Kachel und Abstufungen nach dem Icon-System (Matthix.Apps `docs/ICONS.md`).
UI-Akzent **#AE410C** (weißer Text darauf ≥ 4,5 : 1), Akzenttext auf Hell **#CD4D0B**.

| Datei | Detailstufe | Einsatz |
|---|---|---|
| `logo-icon.svg` | voll (ab 48 px): Blatt mit Ringen, Woche, Heute, Badge mit Glocke | App-Icon (Windows .ico ab 48 px, macOS .icns), Fenster, Über-Seite |
| `logo-small.svg` | reduziert (16–32 px): dickes Blatt, Kopfband, ein „Heute“-Block, roter Punkt, Kachel randlos | Favicon, kleine .ico-Größen, Taskleiste, Windows-Tray |
| `logo-tray.svg` | einfarbig, ohne Kachel | macOS-Menüleiste (Template-Bild, das System färbt es); offene Erinnerungen / Pause zeichnet die App als Badge dazu |
| `logo-full.svg` | Icon + Wortmarke „Thix**Calendar**“ | README, Kopfzeilen, Über-Seiten |

`png/` enthält alle gerenderten Größen. Neu erzeugen (nach jeder Änderung an einer SVG):

```
cd tools && npm install && node render-icons.js
```

Das Skript rendert mit Playwrights Headless-Shell (nie Edge oder Chrome unter Windows) und schreibt zusätzlich `src/ThixCalendar/Assets/*`
(thixcalendar.ico, Tray-Icons, Logos). Die macOS-Varianten `png/thixcalendar-mac-*.png` halten Apples Rand um die Kachel
ein; `scripts/package-macos.sh` baut daraus das `.icns`.
