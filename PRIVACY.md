# Datenschutzerklärung – Wake on LAN (WOL) - Windows Widget

**Deutsch** · [English](#privacy-policy--wake-on-lan-wol---windows-widget)

Stand: 24. Dezember 2026

## Kurz gesagt
Die App sammelt keine personenbezogenen Daten und sendet nichts an den Entwickler oder an Dritte. Alles, was du eingibst, bleibt auf deinem PC.

## Welche Daten die App verarbeitet
- **Geräteliste:** Namen, MAC-Adressen, Host-Namen bzw. IP-Adressen, Broadcast-Adressen und Ports deiner Geräte. Sie werden nur lokal in `devices.json` im App-Datenordner gespeichert.
- **Suchnetze:** Die Netze, die du für die Netzwerksuche einträgst, in `scan-networks.txt`.
- **Diagnoseprotokoll:** Technische Meldungen des Widgets in `widget-diagnostics.log`, ebenfalls nur lokal.
- **Sicherungen:** Nur wenn du „Sichern“ wählst, schreibt die App eine JSON-Datei an den Ort, den du selbst auswählst.

## Netzwerkzugriffe
- **Wecken:** Die App sendet Wake-on-LAN-Pakete (UDP-Broadcast) in dein lokales Netz.
- **Online-Status:** Die App prüft per Ping und kurzer TCP-Verbindung, ob deine eingetragenen Geräte erreichbar sind.
- **Netzwerksuche:** Nur auf deinen Klick fragt die App die Adressen in deinem lokalen Netz per Ping und ARP ab und ermittelt Gerätenamen per DNS oder NetBIOS.
- **Herunterfahren und Neu starten:** Nur wenn du es einschaltest und auslöst, sendet die App den Befehl über WinRM an den gewählten Rechner, mit deinem Windows-Konto.
- Die App liest, falls vorhanden, die MAC-Adressliste der „Hyper-V Serverliste“ auf deinem PC.

Die App verbindet sich nur mit den Geräten und Netzen, die du einträgst oder durchsuchst. Sie hat keine Server des Entwicklers, nutzt keine Analyse- oder Werbedienste und hat kein Benutzerkonto.

## Löschen
Wenn du die App deinstallierst, entfernt Windows den App-Datenordner mit allen gespeicherten Daten. Selbst angelegte Sicherungsdateien löschst du bei Bedarf selbst.

## Kontakt
Fragen zum Datenschutz: über die Issues des Projekts auf GitHub, https://github.com/kulmi84/Wake-on-LAN-WOL-Windows-Widget/issues

---

# Privacy Policy – Wake on LAN (WOL) - Windows Widget

[Deutsch](#datenschutzerklärung--wake-on-lan-wol---windows-widget) · **English**

Last updated: December 24, 2026

## In short
The app does not collect personal data and sends nothing to the developer or to third parties. Everything you enter stays on your PC.

## Data the app processes
- **Device list:** names, MAC addresses, host names or IP addresses, broadcast addresses and ports of your devices, stored only locally in `devices.json` in the app data folder.
- **Search networks:** the networks you enter for the network search, in `scan-networks.txt`.
- **Diagnostics log:** technical messages of the widget in `widget-diagnostics.log`, also only locally.
- **Backups:** only when you choose “Back up”, the app writes a JSON file to the location you pick.

## Network access
- **Waking:** the app sends Wake on LAN packets (UDP broadcast) to your local network.
- **Online status:** the app checks with ping and a short TCP connection whether your devices are reachable.
- **Network search:** only when you click it, the app queries the addresses of your local network with ping and ARP and looks up device names via DNS or NetBIOS.
- **Shut down and restart:** only when you turn this on and trigger it, the app sends the command over WinRM to the chosen computer, using your Windows account.
- If present, the app reads the MAC address list of the “Hyper-V Serverliste” on your PC.

The app only connects to the devices and networks you enter or search. There are no developer servers, no analytics or advertising services and no user account.

## Deletion
When you uninstall the app, Windows removes the app data folder with all stored data. Backup files you created yourself can be deleted by you.

## Contact
Privacy questions: via the project’s GitHub issues, https://github.com/kulmi84/Wake-on-LAN-WOL-Windows-Widget/issues
