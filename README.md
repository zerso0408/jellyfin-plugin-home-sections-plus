# Home Sections Plus (Jellyfin-Plugin)

Zusätzliche Sections für das Plugin **Home Screen Sections** (HSS), in drei Modulen, die man
einzeln ein- und ausschalten kann:

| Modul | Was es macht | Ersetzt |
|---|---|---|
| **Saisonal** | Zeigt den *Inhalt* einer Collection als eigene Section, aber nur in einem Zeitraum (z. B. Weihnachten) | neu |
| **Zuletzt hinzugefügt** | Eine „Zuletzt hinzugefügt in …“-Section pro ausgewählter Bibliothek | `recently-added-picker` |
| **Zuletzt gesehen** | Was der Benutzer zuletzt abgespielt hat; Serien als eine Karte pro Serie | neu |
| **Streamystats** | Persönliche Film- und Serienempfehlungen aus Streamystats | `streamystats-sections` |

* Ziel: **Jellyfin 12.0** (ABI `12.0.0.0`), **.NET 10**
* Benötigt: **Home Screen Sections** ≥ 3.0.0.0
* Kein Harmony, kein Patching. Die Anbindung an HSS läuft rein über Reflection.

---

## Saisonal

Jede Saison wird eine eigene Section in HSS mit eigenem Titel. Sie liefert die Filme und Serien
aus der gewählten Collection, solange das heutige Datum (Serverzeit) im Zeitraum liegt. Außerhalb
des Zeitraums liefert sie nichts. HSS blendet leere Sections aus, die Saison ist dann also
unsichtbar. Du aktivierst jede Saison **einmal** in HSS und lässt sie an.

### Eingebaute Vorlagen (Deutschland)

| Saison | Zeitraum | Standard |
|---|---|---|
| 🎭 Karneval & Fasching | Weiberfastnacht bis Aschermittwoch (Ostern −52 bis −46) | an |
| ❤️ Valentinstag | 07.02. – 14.02. | an |
| 🐣 Ostern | zwei Wochen vor Ostern bis Ostermontag (Ostern −14 bis +1) | an |
| 💐 Muttertag | die Woche bis zum Muttertag (2. Sonntag im Mai) | an |
| 🎃 Halloween | 01.10. – 31.10. | an |
| 🎄 Weihnachten | 1. Advent bis 26.12. | an |
| 🎆 Silvester & Neujahr | 27.12. – 01.01. | an |
| 🌷 Frühling / ☀️ Sommer / 🍂 Herbst / ❄️ Winter | astronomische Jahreszeiten | aus |

Die Jahreszeiten sind standardmäßig aus, weil sie das ganze Jahr über etwas anzeigen würden.

### Fan-Tage (alle standardmäßig aus)

Ein einzelner Tag ist kurz, deshalb läuft jeder Fan-Tag ein paar Tage.

| Saison | Zeitraum | Sucht nach |
|---|---|---|
| 👽 Alien Day | 24.04. – 26.04. | Alien |
| 💥 Free Comic Book Day | Fr–So um den 1. Samstag im Mai | MCU, Avengers, DC, Superhelden, Comic |
| ⚔️ Star Wars Day | 03.05. – 05.05. | Star Wars |
| 👻 Ghostbusters Day | 06.06. – 08.06. | Ghostbusters |
| 🦸 Superman Day | 10.06. – 12.06. | Superman |
| ⚡ Harry Potters Geburtstag | 29.07. – 31.07. | Harry Potter, Phantastische Tierwesen |
| 🖖 Star Trek Day | 06.09. – 08.09. | Star Trek |
| 🦇 Batman Day | Fr–So um den 3. Samstag im September | Batman |
| 💍 Hobbit Day | 20.09. – 22.09. | Herr der Ringe, Hobbit |
| 🍸 James Bond Day | 03.10. – 05.10. | James Bond, 007 |
| 🚗 Back to the Future Day | 19.10. – 21.10. | Zurück in die Zukunft |
| 🟦 Doctor Who Day | 21.11. – 23.11. | Doctor Who |
| 🛡️ Marvel: Stan Lees Geburtstag | 26.12. – 28.12. | MCU, Marvel, Avengers |

Einen offiziellen Marvel-Tag gibt es nicht, deshalb Stan Lees Geburtstag. Den Batman Day legt DC
jedes Jahr neu fest, meist auf den 3. Samstag im September. Bitte jährlich kurz prüfen.

### Zeiträume

Beginn und Ende sind jeweils entweder ein **festes Datum** (TT.MM.) oder ein **beweglicher Tag ± X
Tage**: Ostersonntag, 1. Advent, Muttertag oder ein **Wochentag im Monat** (z. B. „1. Samstag im
Mai“ oder „letzter Freitag im November“). Ein Zeitraum darf über den Jahreswechsel gehen
(z. B. 21.12. – 19.03.). Überschneiden sich zwei Saisons, erscheinen beide.

### Collection finden

Pro Saison wählst du eine Collection aus der Liste. Bleibt sie auf **„Automatisch über
Suchbegriffe“**, sucht das Plugin eine Collection, deren Name zu den Suchbegriffen passt. Für
Film-Reihen findet es auch die Collections, die Jellyfin selbst anlegt („Star Wars Collection“,
„Harry Potter Filmreihe“). Die Feiertags-Vorlagen sind auf die saisonalen Collections von
[acdb.tv](https://acdb.tv/collections) abgestimmt,
z. B. `Christmas`, `Season: EASTER`, `Seasonal - Halloween`, `Valentine's Day`, `Season: NEW YEAR`,
`Season: Mother's Day`, `Season - Summer`. Ein genauer Namenstreffer schlägt einen Teiltreffer.
Bei Gleichstand gewinnt der kürzeste Name, also `Christmas` vor `Christmas Horror`.

Die Konfigurationsseite zeigt pro Saison den aktuellen bzw. nächsten Zeitraum und die gefundene
Collection. Mit „Kalender prüfen für Datum“ kannst du ein beliebiges Datum durchspielen. „Inhalt
ansehen“ zeigt, was die Section liefern würde, unabhängig vom Datum.

### Sortierung

Zufällig (für jeden Benutzer einmal pro Tag neu gemischt, damit die Reihe nicht bei jedem Laden
springt), neueste zuerst, beste Bewertung, alphabetisch oder wie in der Collection.

---

## Zuletzt gesehen

Eine Section (`hsp-recently-played`) mit dem, was der jeweilige Benutzer zuletzt abgespielt hat,
das Neueste zuerst. Episoden werden zu ihrer **Serie** zusammengefasst: eine Karte pro Serie,
einsortiert nach der zuletzt gesehenen Episode. Einstellbar: Titel, Anzahl, Filme ja/nein, Serien
ja/nein und ob angefangene Titel mitzählen (standardmäßig ja).

---

## Umstieg von den alten Plugins

* **Section-IDs sind gleich geblieben** (`streamystats-movies`, `streamystats-series`, `rap-<id>`).
  HSS behält deshalb Aktivierung und Reihenfolge.
* **Die alten Plugins vorher deinstallieren.** Sonst melden zwei Plugins dieselben IDs an.
* **Einstellungen neu eintragen** (Streamystats-Adresse und Token, Bibliotheken). Sie werden
  nicht automatisch übernommen.

---

## Für alle Benutzer einschalten

Home Screen Sections zeigt eine Section nur, wenn sie (1) in seiner Section-Tabelle steht und (2)
in den persönlichen Startseiten-Einstellungen des Benutzers an ist. Wer seine Einstellungen einmal
gespeichert hat, bekommt neue Sections dort nicht automatisch. Das gilt besonders, wenn die
persönliche Einstellungsseite ausgeblendet ist (z. B. durch Server Defaults).

Deshalb ist **„Sections automatisch für alle Benutzer einschalten“** standardmäßig an. Wie das
umgesetzt wird, hängt von der Version von Home Screen Sections ab:

* **Mit Section-Schnittstelle** (dein Fork ab 3.0.4.3, `PluginInterface.ApiVersion` 2): Das Plugin
  meldet seine Sections mit `enabledByDefault` und `lockForUsers` an. Home Screen Sections legt
  dann **einmal pro Section** eine eingeschaltete Zeile mit „Allow User Override“ aus an und leert
  seinen Cache selbst. Danach gehört die Zeile dir: Änderungen oder Entfernen bleiben bestehen.
  Ausgeschaltete Sections meldet das Plugin über `UnregisterSection` sofort ab, sie verschwinden
  ohne Neustart aus der Liste.
* **Ältere Versionen:** Das Plugin passt die Tabelle von Home Screen Sections bei jedem Speichern
  und Start selbst an (fehlende Zeilen hinten an, einschalten, „Allow User Override“ aus) und
  leert den Cache. Reihenfolge und Ansicht bestehender Zeilen bleiben unverändert.

Wer das selbst steuern will, schaltet die Option aus. Die Statusanzeige zeigt, welcher Weg
benutzt wird.

Im Statuskasten der Konfigurationsseite zeigt **„Sichtbarkeit für dich prüfen“** pro Section, ob
Home Screen Sections sie dir anzeigt, und falls nicht, warum.

## Wann Änderungen greifen

Beim **Speichern** meldet das Plugin alle eingeschalteten Sections sofort neu bei HSS an. Neue
Saisons, Bibliotheken und geänderte Titel sind also ohne Neustart da. HSS kann Sections nicht
abmelden. Eine ausgeschaltete Section bleibt deshalb bis zum nächsten Neustart in der Liste von
HSS, liefert aber nichts und ist damit auf der Startseite unsichtbar.

Beim Speichern werden außerdem die **Caches geleert**:

* **Eigener Cache:** Streamystats-Empfehlungen pro Benutzer und die Streamystats-Server-ID.
  Saisonal, Zuletzt hinzugefügt und Zuletzt gesehen lesen bei jedem Aufruf frisch.
* **Section-Cache von Home Screen Sections:** Home Screen Sections merkt sich pro Benutzer die
  Liste der Sections und verlängert sie bei jedem Aufruf der Startseite um eine Stunde. Eine Liste,
  die vor der Anmeldung dieses Plugins entstanden ist (z. B. direkt nach einem Neustart), würde
  die Plugin-Sections sonst dauerhaft weglassen. Das Plugin leert diesen Cache deshalb nach jeder
  Anmeldung, beim Start wie beim Speichern, über die Funktion, die Home Screen Sections selbst
  dafür nutzt. Alte Listen verschwinden dabei mit bis zu zwei Minuten Verzögerung.

---

## Diagnose (nur Admins)

```
GET /HomeSectionsPlus/Status
GET /HomeSectionsPlus/Seasonal/Status?date=2026-12-24
GET /HomeSectionsPlus/Seasonal/Preview?seasonId=weihnachten&userId=<guid>
GET /HomeSectionsPlus/Streamystats/Debug?userId=<guid>&type=Movie
GET /HomeSectionsPlus/RecentlyAdded/Debug?userId=<guid>&libraryId=<id>
GET /HomeSectionsPlus/RecentlyPlayed/Debug?userId=<guid>
```

---

## Installieren

In Jellyfin unter Dashboard → Plugins → Repositories verwalten diese Adresse eintragen (eine für alle
Plugins aus [jellyfin-plugins](https://github.com/zerso0408/jellyfin-plugins)):

```
https://raw.githubusercontent.com/zerso0408/jellyfin-plugins/main/manifest.json
```

Danach steht **Home Sections Plus** im Katalog, und Jellyfin hält es über die geplante Aufgabe „Plugins aktualisieren“
aktuell. Neue Versionen werden nach einem Neustart des Servers aktiv.

## Bauen

```bash
python build/release.py --build-only
```

Benötigt das .NET 10 SDK. In `dist/` liegen danach ein Ordner zum Kopieren ins Plugin-Verzeichnis und
das ZIP.

## Neue Version veröffentlichen

`version` und `changelog` in `src/Jellyfin.Plugin.HomeSectionsPlus/meta.json` ändern und auf `main` pushen. GitHub Actions baut das Plugin, legt
das Release an und trägt es in `manifest.json` ein.

## Aufbau

```
src/Jellyfin.Plugin.HomeSectionsPlus/
  Plugin.cs, PluginServiceRegistrator.cs
  Configuration/        Einstellungen + Konfigurationsseite (configPage.html)
  HomeScreen/           Anbindung an HSS: finden, anmelden, neu anmelden beim Speichern
  Modules/Seasonal/     Kalender, Vorlagen, Collection-Suche, Section
  Modules/RecentlyAdded/
  Modules/Streamystats/
  Api/                  Status- und Diagnose-Endpunkte
```
