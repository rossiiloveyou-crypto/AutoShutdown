$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$assembly = [Reflection.Assembly]::LoadFrom((Join-Path $PSScriptRoot 'AutoShutdown.exe'))
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$type = $assembly.GetType('AutoShutdown.ConfigForm')
$settings = Join-Path $env:LOCALAPPDATA 'AutoShutdown\settings.xml'
$hadSettings = Test-Path $settings
$backup = if ($hadSettings) { [IO.File]::ReadAllBytes($settings) } else { $null }
$marker = Join-Path $PSScriptRoot 'verification-result.txt'
$form = $null
function Field($object, $name) { $object.GetType().GetField($name, $flags).GetValue($object) }
function Pump($milliseconds) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while ($clock.ElapsedMilliseconds -lt $milliseconds) {
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 10
    }
}
function SaveView($window, $filename) {
    $bitmap = New-Object Drawing.Bitmap $window.Width, $window.Height
    try { $window.DrawToBitmap($bitmap, (New-Object Drawing.Rectangle 0,0,$window.Width,$window.Height)); $bitmap.Save((Join-Path $PSScriptRoot $filename)) }
    finally { $bitmap.Dispose() }
}
function Assert($ok, $message) { if (!$ok) { throw $message }; Write-Output ('PASS: ' + $message) }
try {
    $form = [Activator]::CreateInstance($type, $true)
    $form.Show()
    Pump 100
    SaveView $form 'configuration.png'
    (Field $form 'hours').Value = 0
    (Field $form 'minutes').Value = 0
    (Field $form 'seconds').Value = 59
    (Field $form 'command').Text = 'echo executed>>"' + $marker + '"'
    $start = $type.GetMethod('StartCountdown', $flags)
    $start.Invoke($form, @($null, [EventArgs]::Empty)) | Out-Null
    $countdown = Field $form 'countdown'
    if ($countdown) { (Field $countdown 'timer').Stop() }
    Assert ($null -ne $countdown) 'Countdown started'
    Assert ($countdown.TopMost -and $countdown.FormBorderStyle -eq 'None') 'Fullscreen is borderless and topmost'
    Pump 150
    # Avoid DrawToBitmap on the live fullscreen window: it pumps timer messages.
    Assert ((Field $countdown 'prompt').Font.Size -gt (Field $countdown 'clock').Font.Size) 'Fullscreen emphasizes prompt over clock'
    $watch = Field $countdown 'stopwatch'
    $before = $watch.ElapsedMilliseconds
    $msg = [Windows.Forms.Message]::Create($form.Handle, 0x0312, [IntPtr]0x4A17, [IntPtr]0)
    $type.GetMethod('WndProc', $flags).Invoke($form, @($msg)) | Out-Null
    Assert ($countdown.FormBorderStyle -eq 'Sizable') 'Alt+G handler switches to small window'
    Assert ((Field $countdown 'prompt').Font.Size -gt (Field $countdown 'clock').Font.Size) 'Small window emphasizes prompt over clock'
    Pump 200
    Assert ($watch.IsRunning -and $watch.ElapsedMilliseconds -gt $before) 'Countdown continues without resetting in small window'
    # Window transitions are verified through their live state.
    $countdown.GetType().GetMethod('ToggleMode', $flags).Invoke($countdown, @()) | Out-Null
    Assert ($countdown.FormBorderStyle -eq 'None') 'Can return to fullscreen'
    $countdown.GetType().GetMethod('ToggleMode', $flags).Invoke($countdown, @()) | Out-Null
    $countdown.GetType().GetField('duration', $flags).SetValue($countdown, [TimeSpan]::FromMilliseconds(1))
    [Windows.Forms.Timer].GetMethod('OnTick', $flags).Invoke((Field $countdown 'timer'), @([EventArgs]::Empty)) | Out-Null
    Pump 600
    Assert ($null -eq (Field $form 'countdown')) 'Deadline finishes task and returns to configuration'
    Assert ((Test-Path $marker) -and ([IO.File]::ReadAllLines($marker).Length -eq 1)) 'Harmless command executed exactly once, including path with spaces and Chinese characters'
    (Field $form 'seconds').Value = 1
    $start.Invoke($form, @($null, [EventArgs]::Empty)) | Out-Null
    $countdown = Field $form 'countdown'
    if ($countdown) { (Field $countdown 'timer').Stop() }
    $countdown.GetType().GetMethod('ToggleMode', $flags).Invoke($countdown, @()) | Out-Null
    (Field $countdown 'cancel').PerformClick()
    Pump 1400
    Assert ([IO.File]::ReadAllLines($marker).Length -eq 1) 'Cancel prevents command execution'
    Assert ($null -eq (Field $form 'countdown')) 'Cancel returns to configuration'
    Write-Output 'PASS: all integration checks; no shutdown command used.'
}
finally {
    if ($form) { $form.Dispose() }
    if ($hadSettings) { [IO.File]::WriteAllBytes($settings, $backup) }
    elseif (Test-Path $settings) { [IO.File]::Delete($settings) }
    if (Test-Path $marker) { [IO.File]::Delete($marker) }
}
