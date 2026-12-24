# Wake on LAN (WOL) - Windows Widget

**Deutsch** · [English](#english)

Ein Widget für das Windows-11-Widget-Board (Win + W), mit dem du Rechner im lokalen Netz per Wake on LAN startest, dazu eine Einstellungs-App im Windows-11-Design. Das Widget ist ein .NET-8-Widget-Anbieter, der als COM-Server in einem MSIX-Paket läuft.

<p>
  <img src="docs/screenshots/widget-dark.png" alt="Widget im dunklen Design" width="300">
  <img src="docs/screenshots/widget-light.png" alt="Widget im hellen Design" width="300">
</p>

<img src="docs/screenshots/app.png" alt="Einstellungs-App mit Geräteliste" width="620">

<p>
  <img src="docs/screenshots/network-search.png" alt="Netzwerk durchsuchen" width="480">
  <img src="docs/screenshots/device-dialog.png" alt="Gerät bearbeiten" width="400">
</p>

*Alle Screenshots zeigen Beispieldaten.*

## Funktionen

### Widget
- In den Größen klein, mittel und groß, mit 2, 4 oder 8 Geräten.
- Jedes Gerät zeigt Symbol (Computer, Laptop, Server, NAS), Namen und Status: online, wird gestartet oder offline.
- „Starten“ weckt ein Gerät. Den Text daneben kannst du ausblenden, dann bleibt nur das Symbol.
- Auf Wunsch „Neu starten“ und „Herunterfahren“ für eingeschaltete Windows-Rechner (über WinRM), mit Rückfrage im Widget.
- Über „Anpassen“ im Widget-Menü wählst du die Geräte. Eine Linie zeigt, welche angehakten Geräte nicht mehr ins Widget passen. Neue Geräte sind automatisch ausgewählt.
- Mehrere Widgets mit unterschiedlicher Auswahl sind möglich. Helles und dunkles Widget-Board werden unterstützt.

### Einstellungs-App
- Geräte anlegen, bearbeiten, entfernen, starten, neu starten und herunterfahren, auch per Rechtsklick.
- Reihenfolge ändern: ziehen, Rechtsklick „Nach oben“ / „Nach unten“ oder Alt+↑ / Alt+↓. Das Widget übernimmt die Reihenfolge.
- „MAC ermitteln“ liest alle Netzwerkkarten eines eingeschalteten Rechners aus.
- Ein Gerät kann mehrere MAC-Adressen haben. Beim Wecken bekommen alle Netzwerkkarten das Magic Packet.
- Geräte sichern und wiederherstellen (JSON-Datei).
- Folgt dem hellen oder dunklen Modus und der Akzentfarbe von Windows.

### Netzwerk durchsuchen
- Durchsucht standardmäßig das Netz, in dem der PC gerade ist. Weitere Netze trägst du ein, zum Beispiel `192.168.10.0/24` (/22 bis /30).
- Gefundene Geräte erscheinen sofort in der Liste, die Namen kommen nach und nach dazu: zuerst per DNS, sonst per NetBIOS.
- Findet über ARP auch Rechner, die Ping blockieren. Mehrere Netzwerkkarten eines Rechners werden zu einem Eintrag zusammengefasst.
- Server aus der [Hyper-V Serverliste](https://github.com/kulmi84/Hyper-V-Serverliste) erscheinen auch, wenn sie ausgeschaltet sind.

### Wecken und Status
- Das Magic Packet geht in drei Runden an die Broadcast-Adressen aller Netzwerkkarten, an 255.255.255.255 und an die Broadcast-Adresse des Geräts, auf Port 9, Port 7 und dem eingestellten Port.
- Der Online-Status kommt per Ping auf „Host / IP“. Antwortet ein Rechner nicht auf Ping, zählt er auch als online, wenn einer der Ports 445, 3389, 22, 80, 443, 139, 5000 oder 8006 antwortet.

## Voraussetzungen am Zielrechner
- Wake on LAN im BIOS/UEFI und „Wake on Magic Packet“ im Netzwerkadapter aktivieren.
- Unter Windows den Schnellstart abschalten, falls der Rechner aus dem heruntergefahrenen Zustand nicht aufwacht.
- Der Rechner muss im selben Netz hängen, Broadcasts gehen nicht über Router hinweg.
- Für Neu starten und Herunterfahren: WinRM eingeschaltet, und du bist dort Administrator.

## Bauen und lokal installieren

Voraussetzungen: .NET 8 SDK, Windows SDK (für `makeappx`) und der Entwicklermodus für die lokale Installation.

```powershell
.\Build-Msix.ps1 -Install
```

Der Befehl baut `artifacts\layout-x64`, erhöht die Versionsnummer und registriert das Paket. Deine Geräte bleiben erhalten. Danach Win + W drücken, auf **+** klicken und **Wake on LAN** hinzufügen.

Unsigniertes Paket für den Microsoft Store:

```powershell
.\Build-Msix.ps1 -IdentityName <Paketname aus Partner Center> -Publisher "CN=<Publisher-ID>" -PackageVersion 1.0.1.0
```

Selbsttest ohne Netzwerkzugriff:

```powershell
.\artifacts\layout-x64\WakeOnLanWidget.exe --self-test result.txt
```

Vorführmodus für Screenshots: Mit der Umgebungsvariablen `WOL_DEMO=<Ordner>` liest die App die Geräte aus `<Ordner>\devices.json`, und die Netzwerksuche zeigt erfundene Geräte statt des echten Netzes.

## Daten

Die Geräte stehen in `devices.json` unter `%LOCALAPPDATA%\Packages\WakeOnLanWidget_…\LocalCache\Local\WakeOnLanWidget\`. Daneben liegen das Diagnoseprotokoll `widget-diagnostics.log` und die eingestellten Suchnetze `scan-networks.txt`.

## Lizenzen

Gerätesymbole: [Material Design Icons](https://pictogrammers.com/library/mdi/), Apache License 2.0, siehe `MDI-LICENSE.txt` und `MDI-NOTICE.txt`.

---

<a id="english"></a>

# Wake on LAN (WOL) - Windows Widget

[Deutsch](#wake-on-lan-wol---windows-widget) · **English**

A widget for the Windows 11 widget board (Win + W) that wakes computers on your local network with Wake on LAN, plus a settings app in the Windows 11 style. The widget is a .NET 8 widget provider running as a COM server in an MSIX package. The user interface follows the Windows language (German or English). The screenshots above show the German interface with sample data.

## Features

### Widget
- Small, medium and large sizes showing 2, 4 or 8 devices.
- Each device shows its icon (computer, laptop, server, NAS), name and status: online, starting or offline.
- “Start” wakes a device. The text next to the symbol can be turned off.
- Optional “Restart” and “Shut down” for Windows computers that are on (via WinRM), confirmed in the widget.
- Choose the devices via “Customize” in the widget menu. A line marks ticked devices that no longer fit. New devices are selected automatically.
- Several widgets with different selections; light and dark widget board.

### Settings app
- Add, edit, remove, start, restart and shut down devices, also from the context menu.
- Change the order by dragging, “Move up” / “Move down” or Alt+↑ / Alt+↓. The widget uses the same order.
- “Find MAC” reads all network cards of a computer that is on.
- A device can have several MAC addresses; waking sends the magic packet to all of them.
- Back up and restore devices (JSON file).
- Follows the Windows light/dark mode and accent color.

### Network search
- Searches the network this PC is in by default. Add more networks such as `192.168.10.0/24` (/22 to /30).
- Devices appear as soon as they are found; names follow, from DNS first, otherwise NetBIOS.
- Finds computers that block ping through ARP. Several network cards of one computer become one entry.
- Servers from the [Hyper-V Serverliste](https://github.com/kulmi84/Hyper-V-Serverliste) are listed even when they are off.

### Waking and status
- The magic packet is sent in three rounds to the broadcast address of every network card, to 255.255.255.255 and to the device’s broadcast address, on port 9, port 7 and the configured port.
- Online status comes from a ping to “Host / IP”. A computer that does not answer ping still counts as online when one of the ports 445, 3389, 22, 80, 443, 139, 5000 or 8006 answers.

## Requirements on the target computer
- Enable Wake on LAN in BIOS/UEFI and “Wake on Magic Packet” in the network adapter.
- Turn off Windows Fast Startup if the computer does not wake from shutdown.
- The computer must be on the same network; broadcasts do not cross routers.
- For restart and shut down: WinRM enabled and administrator rights on that computer.

## Build and install locally

Requirements: .NET 8 SDK, Windows SDK (for `makeappx`) and Developer Mode for local installation.

```powershell
.\Build-Msix.ps1 -Install
```

This builds `artifacts\layout-x64`, raises the version number and registers the package; your devices are kept. Then press Win + W, click **+** and add **Wake on LAN**.

Unsigned package for the Microsoft Store:

```powershell
.\Build-Msix.ps1 -IdentityName <package name from Partner Center> -Publisher "CN=<publisher ID>" -PackageVersion 1.0.1.0
```

Self-test without network access:

```powershell
.\artifacts\layout-x64\WakeOnLanWidget.exe --self-test result.txt
```

Demo mode for screenshots: with the environment variable `WOL_DEMO=<folder>` the app reads its devices from `<folder>\devices.json`, and the network search shows made-up devices instead of the real network.

## Data

Devices are stored in `devices.json` under `%LOCALAPPDATA%\Packages\WakeOnLanWidget_…\LocalCache\Local\WakeOnLanWidget\`, next to the diagnostics log `widget-diagnostics.log` and the saved search networks `scan-networks.txt`.

## Licenses

Device icons: [Material Design Icons](https://pictogrammers.com/library/mdi/), Apache License 2.0, see `MDI-LICENSE.txt` and `MDI-NOTICE.txt`.
