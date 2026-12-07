# Shared with NoZip. The caller owns the application and backs up/restores its settings.
function Invoke-AppIconChecks {
    param(
        [Parameter(Mandatory)]$AutomationRoot,
        [Parameter(Mandatory)][ValidateSet('NoPlayer','NoZip')][string]$AppName,
        [Parameter(Mandatory)][string]$EvidenceDirectory,
        [Parameter(Mandatory)][scriptblock]$CaptureWindow
    )
    if (-not ('NoIconValidation' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class NoIconValidation {
    [DllImport("user32.dll", EntryPoint="SendMessageTimeoutW", SetLastError=true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr window, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
    public static IntPtr WindowIcon(IntPtr window, int kind) {
        IntPtr icon;
        if(SendMessageTimeout(window,0x007f,new IntPtr(kind),IntPtr.Zero,2,3000,out icon)==IntPtr.Zero ||
            icon==IntPtr.Zero)
            throw new InvalidOperationException("The native window did not provide its " + (kind == 0 ? "small" : "large") + " icon.");
        return icon;
    }
}
'@
    }
    Add-Type -AssemblyName System.Drawing
    New-Item -ItemType Directory -Force $EvidenceDirectory | Out-Null
    $settingsPath=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) "$AppName\settings.json"
    $windowHandle=[IntPtr]$AutomationRoot.Current.NativeWindowHandle
    $rows=[Collections.Generic.List[object]]::new()
    $readIcon={
        param([int]$Kind = 1)
        $handle=[NoIconValidation]::WindowIcon($windowHandle, $Kind)
        $icon=[Drawing.Icon]::FromHandle($handle)
        $bitmap=$icon.ToBitmap()
        $stream=[IO.MemoryStream]::new()
        $sha=[Security.Cryptography.SHA256]::Create()
        try {
            $bitmap.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
            $bytes=$stream.ToArray()
            [pscustomobject]@{
                bytes=$bytes
                width=$bitmap.Width
                height=$bitmap.Height
                sha256=([BitConverter]::ToString($sha.ComputeHash($bytes))).Replace('-','').ToLowerInvariant()
            }
        } finally {
            $sha.Dispose()
            $stream.Dispose()
            $bitmap.Dispose()
            $icon.Dispose()
        }
    }
    Use-BackdropSettings $AutomationRoot {
        param($backdrop)
        $advanced=Find-BackdropSettingsControl $AutomationRoot 'AdvancedButton'
        if ($null -eq $advanced) {throw 'Advanced is missing from Settings.'}
        $toggle=$advanced.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)
        if ($toggle.Current.ToggleState -ne [Windows.Automation.ToggleState]::Off) {
            throw 'Advanced must be collapsed when Settings opens.'
        }
        $toggle.Toggle()
        foreach ($style in @('Dot','Pixel','Simple')) {
            $key=$style.ToLowerInvariant()
            $timer=[Diagnostics.Stopwatch]::StartNew()
            do {
                $choice=Find-BackdropSettingsControl $AutomationRoot ("Icon"+$style+"Choice")
                if ($null -ne $choice) {break}
                Start-Sleep -Milliseconds 50
            } while ($timer.Elapsed.TotalSeconds -lt 5)
            if ($null -eq $choice) {throw "The $style icon choice did not appear."}
            $selection=$choice.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern)
            $wasSelected=$selection.Current.IsSelected
            $before=& $readIcon
            $beforeSmall=& $readIcon 0
            $selection.Select()
            $timer.Restart()
            do {
                $saved=if (Test-Path -LiteralPath $settingsPath) {
                    Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json
                } else {$null}
                $savedStyle=if ($null -ne $saved -and $saved.PSObject.Properties['iconStyle']) {$saved.iconStyle} else {'simple'}
                $native=& $readIcon
                $small=& $readIcon 0
                if ($savedStyle -eq $key -and ($wasSelected -or
                    ($native.sha256 -ne $before.sha256 -and $small.sha256 -ne $beforeSmall.sha256))) {break}
                Start-Sleep -Milliseconds 50
            } while ($timer.Elapsed.TotalSeconds -lt 5)
            if ($savedStyle -ne $key -or (!$wasSelected -and
                ($native.sha256 -eq $before.sha256 -or $small.sha256 -eq $beforeSmall.sha256))) {
                throw "Choosing $style did not persist and update both native window icon sizes."
            }
            if (!$selection.Current.IsSelected) {throw "The $style icon choice is not selected in the accessibility tree."}
            $nativePath=Join-Path $EvidenceDirectory "$key-native-icon.png"
            [IO.File]::WriteAllBytes($nativePath,$native.bytes)
            $smallPath=Join-Path $EvidenceDirectory "$key-native-small-icon.png"
            [IO.File]::WriteAllBytes($smallPath,$small.bytes)
            # UI Automation and WM_GETICON update before the compositor presents the new swatch.
            Start-Sleep -Milliseconds 200
            & $CaptureWindow ("icon-"+$key) | Out-Null
            $rows.Add([pscustomobject][ordered]@{
                style=$key;savedStyle=$savedStyle;nativeIconSha256=$native.sha256;nativeImage=$nativePath
                nativeSmallIconSha256=$small.sha256;nativeSmallImage=$smallPath
                nativeSmallWidth=$small.width;nativeSmallHeight=$small.height
            })
        }
    } | Out-Null
    if (@($rows | Select-Object -ExpandProperty nativeIconSha256 -Unique).Count -ne 3) {
        throw 'The three icon styles did not produce three different native window icons.'
    }
    if (@($rows | Select-Object -ExpandProperty nativeSmallIconSha256 -Unique).Count -ne 3) {
        throw 'The three icon styles did not update the small native window icon.'
    }
    $result=[ordered]@{passed=$true;app=$AppName;choices=$rows.ToArray()}
    $result | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $EvidenceDirectory 'icons.json') -Encoding UTF8
    return $result
}
