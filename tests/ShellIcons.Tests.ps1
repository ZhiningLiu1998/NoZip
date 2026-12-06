param(
    [string]$Application = 'NoZip',
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\bin\validation\shell-icons')
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$work = Join-Path ([IO.Path]::GetFullPath($OutputDirectory)) ([Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path "$work\tree\sub", "$work\outside" -Force | Out-Null
$source = Join-Path $root 'assets\NoShellIcons.cs'
$icon = Join-Path $root "assets\icons\$($Application.ToLowerInvariant())-simple.ico"
if (!(Test-Path -LiteralPath $source)) {
    $source = Join-Path $root "src\$Application.App\Appearance\NoShellIcons.cs"
    $icon = Join-Path $root "src\$Application.App\Assets\AppIcons\$($Application.ToLowerInvariant())-simple.ico"
}
# The shared source also targets C# 5; only the nullable directive is specific to the .NET 10 projects.
$text = [IO.File]::ReadAllText($source).Replace("#nullable disable`n", '')
[IO.File]::WriteAllText("$work\NoShellIcons.cs", $text)
$application = 'NoShellIconTest-' + [Guid]::NewGuid().ToString('N')
$executable = "$work\$application.exe"
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 `
    "/out:$executable" "/win32icon:$icon" "$work\NoShellIcons.cs" "$PSScriptRoot\ShellIcons.Tests.cs"
if ($LASTEXITCODE) { throw 'Shell icon test compilation failed.' }
'fixture' | Set-Content "$work\tree\here.lnk", "$work\tree\sub\inside.lnk", "$work\outside\skip.lnk"
New-Item -ItemType Junction -Path "$work\redirected" -Target "$work\tree" | Out-Null
New-Item -ItemType Junction -Path "$work\tree\external" -Target "$work\outside" | Out-Null
New-Item -ItemType Junction -Path "$work\tree\sub\cycle" -Target "$work\tree" | Out-Null
$shell = New-Object -ComObject WScript.Shell
foreach ($name in 'owned', 'custom', 'other') {
    $link = $shell.CreateShortcut("$work\$name.lnk")
    $link.TargetPath = if ($name -eq 'other') { "$work\outside\skip.lnk" } else { $executable }
    $link.IconLocation = if ($name -eq 'custom') { "$icon,0" } else { "$executable,0" }
    $link.Save()
}
'not a shortcut' | Set-Content "$work\broken.lnk"
try {
    & $executable check $work
    $checkCode = $LASTEXITCODE
} finally {
    # Remove only the three fixture junctions, never their targets, before evidence is archived.
    foreach ($junction in "$work\redirected", "$work\tree\external", "$work\tree\sub\cycle") {
        if (([IO.File]::GetAttributes($junction) -band [IO.FileAttributes]::ReparsePoint) -eq 0) {
            throw "The fixture junction changed: $junction"
        }
        [IO.Directory]::Delete($junction)
    }
}
if ($checkCode) { throw "Shell icon traversal or refresh failed; fixtures remain at $work." }
$settings = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) $application
New-Item -ItemType Directory -Path $settings | Out-Null
$sentinel = '{"glassIntensity":45,"other":{"keep":true}}'
[IO.File]::WriteAllText("$settings\settings.json", $sentinel)
try {
    & $executable startup $executable
    if ($LASTEXITCODE) { throw 'The background startup refresh failed.' }
    if ([IO.File]::ReadAllText("$settings\settings.json") -ne $sentinel) {
        throw 'The icon refresh changed application settings.'
    }
    [ordered]@{passed=$true;checks=11;fixture=$work;settingsPreserved=$true} |
        ConvertTo-Json | Set-Content "$work\results.json" -Encoding UTF8
    'PASS 11 shell icon checks'
} finally {
    # This random test-only directory was created above; the child has exited before it is removed.
    Remove-Item -LiteralPath $settings -Recurse -Force
}
