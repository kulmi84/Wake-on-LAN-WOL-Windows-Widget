# WolWidget.ps1 - kleines Wake-on-LAN-Desktop-Widget für Windows
# Run: powershell -ExecutionPolicy Bypass -WindowStyle Hidden -File WolWidget.ps1
param([switch]$SelfTest)

Set-StrictMode -Version 2

# ---------- core ----------
function ConvertTo-MacBytes([string]$Mac) {
    $hex = ($Mac -replace '[^0-9A-Fa-f]', '')
    if ($hex.Length -ne 12) { throw "Ungültige MAC-Adresse: '$Mac'" }
    $bytes = New-Object byte[] 6
    for ($i = 0; $i -lt 6; $i++) { $bytes[$i] = [Convert]::ToByte($hex.Substring($i * 2, 2), 16) }
    return ,$bytes
}

function New-MagicPacket([string]$Mac) {
    $macBytes = ConvertTo-MacBytes $Mac
    $packet = New-Object byte[] 102
    for ($i = 0; $i -lt 6; $i++) { $packet[$i] = 0xFF }
    for ($r = 0; $r -lt 16; $r++) { [Array]::Copy($macBytes, 0, $packet, 6 + $r * 6, 6) }
    return ,$packet
}

function Send-MagicPacket([string]$Mac, [string]$Broadcast = '255.255.255.255', [int]$Port = 9) {
    $packet = New-MagicPacket $Mac
    $udp = New-Object System.Net.Sockets.UdpClient
    try {
        $udp.EnableBroadcast = $true
        $targets = @($Broadcast)
        if ($Broadcast -ne '255.255.255.255') { $targets += '255.255.255.255' }
        foreach ($t in $targets) {
            foreach ($p in @($Port, 7) | Select-Object -Unique) {
                [void]$udp.Send($packet, $packet.Length, $t, $p)
            }
        }
    } finally { $udp.Close() }
}

if ($SelfTest) {
    $p = New-MagicPacket 'AA-BB-CC-DD-EE-FF'
    $ok = ($p.Length -eq 102) -and ($p[0] -eq 0xFF) -and ($p[5] -eq 0xFF) -and ($p[6] -eq 0xAA) -and ($p[11] -eq 0xFF) -and ($p[101] -eq 0xFF) -and ($p[96] -eq 0xAA)
    $bad = $false; try { New-MagicPacket 'xyz' | Out-Null } catch { $bad = $true }
    "packet ok: $ok; invalid MAC rejected: $bad"
    return
}

# ---------- storage ----------
$ConfigDir  = Join-Path $env:APPDATA 'WolWidget'
$ConfigFile = Join-Path $ConfigDir 'devices.json'

function Get-Devices {
    if (Test-Path $ConfigFile) {
        $data = Get-Content $ConfigFile -Raw | ConvertFrom-Json
        return @($data | ForEach-Object {
            [pscustomobject]@{ Name = $_.Name; Mac = $_.Mac; Host = $_.Host; Broadcast = $_.Broadcast; Port = [int]$_.Port }
        })
    }
    return @()
}

function Save-Devices($devices) {
    if (-not (Test-Path $ConfigDir)) { New-Item -ItemType Directory -Path $ConfigDir | Out-Null }
    ConvertTo-Json -InputObject @($devices) -Depth 3 | Set-Content -Path $ConfigFile -Encoding UTF8
}

# ---------- UI ----------
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
[System.Windows.Forms.Application]::EnableVisualStyles()

$script:Devices = [System.Collections.ArrayList]@(Get-Devices)

$form = New-Object System.Windows.Forms.Form
$form.Text = 'Wake-on-LAN'
$form.Size = New-Object System.Drawing.Size(500, 320)
$form.MinimumSize = New-Object System.Drawing.Size(380, 240)
$form.StartPosition = 'Manual'
$wa = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
$form.Location = New-Object System.Drawing.Point(($wa.Right - 520), ($wa.Bottom - 340))
$form.Font = New-Object System.Drawing.Font('Segoe UI', 9)
$form.TopMost = $true

$list = New-Object System.Windows.Forms.ListView
$list.View = 'Details'; $list.FullRowSelect = $true; $list.HideSelection = $false; $list.MultiSelect = $true
$list.Dock = 'Fill'
[void]$list.Columns.Add('', 26)
[void]$list.Columns.Add('Name', 130)
[void]$list.Columns.Add('MAC', 130)
[void]$list.Columns.Add('Host', 140)

$panel = New-Object System.Windows.Forms.FlowLayoutPanel
$panel.Dock = 'Bottom'; $panel.Height = 38; $panel.Padding = New-Object System.Windows.Forms.Padding(4)

function New-Button($text, $width = 82) {
    $b = New-Object System.Windows.Forms.Button
    $b.Text = $text; $b.Width = $width; $b.Height = 26
    [void]$panel.Controls.Add($b); return $b
}
$btnWake = New-Button 'Wecken'
$btnWake.Font = New-Object System.Drawing.Font('Segoe UI', 9, [System.Drawing.FontStyle]::Bold)
$btnAdd  = New-Button 'Hinzufügen'
$btnEdit = New-Button 'Bearbeiten'
$btnDel  = New-Button 'Entfernen'
$chkTop  = New-Object System.Windows.Forms.CheckBox
$chkTop.Text = 'Immer oben'; $chkTop.Checked = $true; $chkTop.AutoSize = $true
$chkTop.Margin = New-Object System.Windows.Forms.Padding(8, 7, 0, 0)
[void]$panel.Controls.Add($chkTop)

$status = New-Object System.Windows.Forms.StatusStrip
$statusLabel = New-Object System.Windows.Forms.ToolStripStatusLabel
$statusLabel.Text = 'Doppelklick auf ein Gerät, um es zu wecken.'
[void]$status.Items.Add($statusLabel)

$form.Controls.Add($list)
$form.Controls.Add($panel)
$form.Controls.Add($status)

function Refresh-List {
    $list.BeginUpdate(); $list.Items.Clear()
    foreach ($d in $script:Devices) {
        $item = New-Object System.Windows.Forms.ListViewItem('?')
        [void]$item.SubItems.Add($d.Name)
        [void]$item.SubItems.Add($d.Mac)
        [void]$item.SubItems.Add([string]$d.Host)
        $item.Tag = $d
        $item.ForeColor = [System.Drawing.Color]::Gray
        [void]$list.Items.Add($item)
    }
    $list.EndUpdate()
    Update-Status
}

function Show-DeviceDialog($device) {
    $dlg = New-Object System.Windows.Forms.Form
    $dlg.Text = $(if ($device) { 'Gerät bearbeiten' } else { 'Gerät hinzufügen' })
    $dlg.FormBorderStyle = 'FixedDialog'; $dlg.MaximizeBox = $false; $dlg.MinimizeBox = $false
    $dlg.StartPosition = 'CenterParent'; $dlg.ClientSize = New-Object System.Drawing.Size(330, 205)
    $dlg.Font = $form.Font; $dlg.TopMost = $form.TopMost

    $fields = [ordered]@{
        Name      = 'Name'
        Mac       = 'MAC-Adresse'
        Host      = 'Host / IP (optional)'
        Broadcast = 'Broadcast-Adresse'
        Port      = 'UDP-Port'
    }
    $defaults = @{ Name = ''; Mac = ''; Host = ''; Broadcast = '255.255.255.255'; Port = '9' }
    $boxes = @{}; $y = 12
    foreach ($k in $fields.Keys) {
        $lbl = New-Object System.Windows.Forms.Label
        $lbl.Text = $fields[$k]; $lbl.Location = New-Object System.Drawing.Point(10, ($y + 3)); $lbl.AutoSize = $true
        $tb = New-Object System.Windows.Forms.TextBox
        $tb.Location = New-Object System.Drawing.Point(140, $y); $tb.Width = 178
        $tb.Text = $(if ($device) { [string]$device.$k } else { $defaults[$k] })
        $dlg.Controls.Add($lbl); $dlg.Controls.Add($tb); $boxes[$k] = $tb; $y += 30
    }

    $ok = New-Object System.Windows.Forms.Button
    $ok.Text = 'Speichern'; $ok.Location = New-Object System.Drawing.Point(162, ($y + 4)); $ok.Width = 75
    $cancel = New-Object System.Windows.Forms.Button
    $cancel.Text = 'Abbrechen'; $cancel.DialogResult = 'Cancel'; $cancel.Location = New-Object System.Drawing.Point(243, ($y + 4)); $cancel.Width = 75
    $dlg.Controls.Add($ok); $dlg.Controls.Add($cancel)
    $dlg.AcceptButton = $ok; $dlg.CancelButton = $cancel

    $ok.Add_Click({
        try {
            if (-not $boxes.Name.Text.Trim()) { throw 'Name ist erforderlich.' }
            $hex = ConvertTo-MacBytes $boxes.Mac.Text
            $ip = $null
            if (-not [System.Net.IPAddress]::TryParse($boxes.Broadcast.Text.Trim(), [ref]$ip)) { throw 'Broadcast muss eine IPv4-Adresse sein.' }
            $port = 0
            if (-not [int]::TryParse($boxes.Port.Text, [ref]$port) -or $port -lt 1 -or $port -gt 65535) { throw 'Port muss zwischen 1 und 65535 liegen.' }
            $dlg.DialogResult = 'OK'
        } catch {
            [void][System.Windows.Forms.MessageBox]::Show($dlg, $_.Exception.Message, 'Ungültige Eingabe', 'OK', 'Warning')
        }
    })

    if ($dlg.ShowDialog($form) -ne 'OK') { return $null }
    $macHex = ($boxes.Mac.Text -replace '[^0-9A-Fa-f]', '').ToUpper()
    $mac = ($macHex -split '(..)' | Where-Object { $_ }) -join ':'
    return [pscustomobject]@{
        Name = $boxes.Name.Text.Trim(); Mac = $mac; Host = $boxes.Host.Text.Trim()
        Broadcast = $boxes.Broadcast.Text.Trim(); Port = [int]$boxes.Port.Text
    }
}

function Wake-Selected {
    $items = @($list.SelectedItems)
    if (-not $items) { $statusLabel.Text = 'Bitte zuerst ein Gerät auswählen.'; return }
    $names = @()
    foreach ($it in $items) {
        $d = $it.Tag
        try { Send-MagicPacket $d.Mac $d.Broadcast $d.Port; $names += $d.Name }
        catch { [void][System.Windows.Forms.MessageBox]::Show($form, "$($d.Name): $($_.Exception.Message)", 'Wecken fehlgeschlagen', 'OK', 'Error') }
    }
    if ($names) { $statusLabel.Text = "Magic Packet gesendet an $($names -join ', ') um $(Get-Date -Format HH:mm:ss)" }
}

$btnWake.Add_Click({ Wake-Selected })
$list.Add_DoubleClick({ Wake-Selected })
$list.Add_KeyDown({ if ($_.KeyCode -eq 'Enter') { Wake-Selected } elseif ($_.KeyCode -eq 'Delete') { $btnDel.PerformClick() } })

$btnAdd.Add_Click({
    $d = Show-DeviceDialog $null
    if ($d) { [void]$script:Devices.Add($d); Save-Devices $script:Devices; Refresh-List }
})
$btnEdit.Add_Click({
    if ($list.SelectedItems.Count -ne 1) { $statusLabel.Text = 'Bitte genau ein Gerät zum Bearbeiten auswählen.'; return }
    $old = $list.SelectedItems[0].Tag
    $d = Show-DeviceDialog $old
    if ($d) { $script:Devices[$script:Devices.IndexOf($old)] = $d; Save-Devices $script:Devices; Refresh-List }
})
$btnDel.Add_Click({
    $items = @($list.SelectedItems); if (-not $items) { return }
    $names = ($items | ForEach-Object { $_.Tag.Name }) -join ', '
    if ([System.Windows.Forms.MessageBox]::Show($form, "$names entfernen?", 'Entfernen', 'YesNo', 'Question') -eq 'Yes') {
        foreach ($it in $items) { $script:Devices.Remove($it.Tag) }
        Save-Devices $script:Devices; Refresh-List
    }
})
$chkTop.Add_CheckedChanged({ $form.TopMost = $chkTop.Checked })

# ---------- online status (ping every 10 s, non-blocking) ----------
$script:Pings = @{}
function Update-Status {
    foreach ($item in $list.Items) {
        $h = [string]$item.Tag.Host
        if (-not $h) { $item.Text = '-'; continue }
        if ($script:Pings.ContainsKey($item)) { continue }
        $ping = New-Object System.Net.NetworkInformation.Ping
        try { $script:Pings[$item] = @{ Ping = $ping; Task = $ping.SendPingAsync($h, 1000) } } catch { $item.Text = '?' }
    }
}
$pollTimer = New-Object System.Windows.Forms.Timer
$pollTimer.Interval = 250
$pollTimer.Add_Tick({
    foreach ($item in @($script:Pings.Keys)) {
        $p = $script:Pings[$item]
        if (-not $p.Task.IsCompleted) { continue }
        $online = (-not $p.Task.IsFaulted) -and ($p.Task.Result.Status -eq 'Success')
        if ($list.Items.Contains($item)) {
            $item.Text = $(if ($online) { [char]0x25CF } else { [char]0x25CB })
            $item.ForeColor = $(if ($online) { [System.Drawing.Color]::ForestGreen } else { [System.Drawing.Color]::Gray })
            $item.ToolTipText = $(if ($online) { 'Online' } else { 'Offline / keine Antwort' })
        }
        $p.Ping.Dispose(); $script:Pings.Remove($item)
    }
})
$refreshTimer = New-Object System.Windows.Forms.Timer
$refreshTimer.Interval = 10000
$refreshTimer.Add_Tick({ Update-Status })
$list.ShowItemToolTips = $true

$form.Add_Shown({ Refresh-List; $pollTimer.Start(); $refreshTimer.Start() })
$form.Add_FormClosed({ $pollTimer.Stop(); $refreshTimer.Stop() })

[void]$form.ShowDialog()
