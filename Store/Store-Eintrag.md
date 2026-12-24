# Store-Eintrag – Wake on LAN (WOL) - Windows Widget

Texte zum Einfügen ins Partner Center. Jede Sprache hat dieselben Felder.

## Allgemein (für beide Sprachen)

| Feld | Wert |
|---|---|
| App-Name (Reservierung) | Wake on LAN (WOL) - Windows Widget |
| Kategorie | Dienstprogramme & Tools (Utilities & tools) |
| Preis | kostenlos |
| Datenschutzerklärung (URL) | https://github.com/kulmi84/Wake-on-LAN-WOL-Windows-Widget/blob/main/PRIVACY.md |
| Website | https://github.com/kulmi84/Wake-on-LAN-WOL-Windows-Widget |
| Support-Kontakt | https://github.com/kulmi84/Wake-on-LAN-WOL-Windows-Widget/issues |
| Altersfreigabe | Fragebogen: keine Gewalt, keine Nutzerkommunikation, keine Käufe, keine Standortdaten → USK 0 / ab 3 |
| Screenshots | `Store/screenshots/de-DE` und `Store/screenshots/en-US`, je 4 Bilder, 1920 × 1080 |

### Begründung für eingeschränkte Funktion `runFullTrust`

**Deutsch:** Die App ist eine Desktop-App (.NET 8, Windows Forms) und zugleich ein Widget-Anbieter für das Windows-11-Widget-Board, der als COM-Server läuft. runFullTrust ist nötig, damit das Widget-Board den Anbieter starten kann und die App Wake-on-LAN-Pakete per UDP-Broadcast senden, Geräte per Ping und ARP im lokalen Netz finden und auf Wunsch Rechner über WinRM herunterfahren kann.

**English:** The app is a desktop app (.NET 8, Windows Forms) and a widget provider for the Windows 11 widget board that runs as a COM server. runFullTrust is required so the widget board can start the provider and so the app can send Wake on LAN packets as UDP broadcasts, find devices on the local network with ping and ARP, and optionally shut down computers over WinRM.

---

## Deutsch (de-DE)

### Kurzbeschreibung
Rechner im Netzwerk per Wake on LAN starten – direkt aus dem Windows-11-Widget-Board, mit Netzwerksuche und Geräteverwaltung im Windows-11-Design.

### Beschreibung
Starte deine Rechner, Server und NAS-Geräte mit einem Klick direkt aus dem Widget-Board von Windows 11 (Win + W).

Das Widget zeigt dir auf einen Blick, welche Geräte online sind, und weckt ausgeschaltete Geräte per Wake on LAN. Eingeschaltete Windows-Rechner kannst du auf Wunsch auch neu starten oder herunterfahren.

In der App verwaltest du deine Geräte im Windows-11-Design: hinzufügen, bearbeiten, sortieren, sichern und wiederherstellen. Die Netzwerksuche findet eingeschaltete Geräte in deinem Netz und übernimmt Name, IP- und MAC-Adresse mit einem Klick. Rechner mit mehreren Netzwerkkarten werden als ein Gerät geweckt.

Alle Daten bleiben auf deinem PC. Kein Konto, keine Cloud, keine Werbung.

### Produktfeatures (je Zeile ein Feature)
- Widget für das Windows-11-Widget-Board in klein, mittel und groß
- Online-Status aller Geräte auf einen Blick
- Wecken per Wake on LAN mit einem Klick
- Neu starten und Herunterfahren über WinRM (optional)
- Netzwerksuche mit Name, IP- und MAC-Adresse
- Mehrere MAC-Adressen pro Gerät
- Reihenfolge per Ziehen oder Tastatur ändern
- Geräte sichern und wiederherstellen
- Helles und dunkles Design, Windows-Akzentfarbe
- Keine Cloud, kein Konto, keine Werbung

### Suchbegriffe (max. 7)
Wake on LAN, WOL, Widget, Magic Packet, Netzwerk, Server starten, Fernstart

### Versionshinweise 1.0
Erste Version: Widget für das Widget-Board, Geräteverwaltung, Netzwerksuche, Neu starten und Herunterfahren über WinRM, Sichern und Wiederherstellen.

### Hinweise für die Zertifizierung (Notes for certification)
Zum Testen: App starten, „Hinzufügen“ wählen und ein Gerät mit beliebiger MAC-Adresse anlegen (zum Beispiel AA:BB:CC:DD:EE:FF). Danach mit Win + W das Widget-Board öffnen, auf „+“ klicken und „Wake on LAN“ hinzufügen. Für echtes Wecken wird ein Rechner mit aktiviertem Wake on LAN im selben Netz benötigt. Es ist kein Konto und keine Anmeldung nötig.

---

## English (en-US)

### Short description
Wake computers on your network with Wake on LAN – right from the Windows 11 widget board, with network search and device management in the Windows 11 style.

### Description
Start your computers, servers and NAS devices with one click right from the Windows 11 widget board (Win + W).

The widget shows at a glance which devices are online and wakes devices that are off with Wake on LAN. Windows computers that are on can optionally be restarted or shut down as well.

The app lets you manage your devices in the Windows 11 style: add, edit, sort, back up and restore. The network search finds devices that are on and takes over name, IP and MAC address with one click. Computers with several network cards are woken as one device.

All data stays on your PC. No account, no cloud, no ads.

### Product features (one per line)
- Widget for the Windows 11 widget board in small, medium and large
- Online status of all devices at a glance
- Wake devices with Wake on LAN in one click
- Restart and shut down over WinRM (optional)
- Network search with name, IP and MAC address
- Several MAC addresses per device
- Change the order by dragging or with the keyboard
- Back up and restore devices
- Light and dark mode, Windows accent color
- No cloud, no account, no ads

### Search terms (max. 7)
Wake on LAN, WOL, widget, magic packet, network, start server, remote wake

### Release notes 1.0
First version: widget for the widget board, device management, network search, restart and shut down over WinRM, back up and restore.

### Notes for certification
To test: start the app, choose “Add” and create a device with any MAC address (for example AA:BB:CC:DD:EE:FF). Then open the widget board with Win + W, click “+” and add “Wake on LAN”. Actually waking a computer requires a computer with Wake on LAN enabled on the same network. No account or sign-in is needed.
