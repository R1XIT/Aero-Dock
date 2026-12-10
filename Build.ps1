param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'bin'))

$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path (Join-Path $framework 'csc.exe'))) {
    $framework = Join-Path $env:windir 'Microsoft.NET\Framework\v4.0.30319'
}
$bin = $OutputDirectory
New-Item -ItemType Directory -Force $bin | Out-Null
$references = @('WindowsBase', 'PresentationCore', 'PresentationFramework') | ForEach-Object {
    '/reference:' + (Join-Path $framework "WPF\$_.dll")
}
$references += '/reference:' + (Join-Path $framework 'System.Xaml.dll')
$references += '/reference:System.Data.dll', '/reference:Microsoft.CSharp.dll'
$references += '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll'
$output = Join-Path $bin 'AeroDock.exe'
$iconCacheSource = Join-Path $PSScriptRoot 'ShortcutIconCache.cs'
$wifiSources = (Join-Path $PSScriptRoot 'NativeWifi.cs'), (Join-Path $PSScriptRoot 'WifiPanel.cs')
$codexIcon = Join-Path $PSScriptRoot 'assets\CodexSymbol.png'
& (Join-Path $framework 'csc.exe') /nologo /target:winexe /reference:System.Web.Extensions.dll "/resource:$codexIcon,AeroDock.CodexSymbol.png" /codepage:65001 "/out:$output" $references (Join-Path $PSScriptRoot 'AeroDock.cs') (Join-Path $PSScriptRoot 'Desktop.cs') (Join-Path $PSScriptRoot 'PopupMenu.cs') (Join-Path $PSScriptRoot 'PinnedLayout.cs') (Join-Path $PSScriptRoot 'StartSearch.cs') (Join-Path $PSScriptRoot 'ClosingAnimation.cs') (Join-Path $PSScriptRoot 'DockWidgets.cs') (Join-Path $PSScriptRoot 'CodexLimits.cs') (Join-Path $PSScriptRoot 'DockMotion.cs') (Join-Path $PSScriptRoot 'EverydayWidgets.cs') (Join-Path $PSScriptRoot 'SettingsAppearance.cs') (Join-Path $PSScriptRoot 'DockInstallation.cs') $iconCacheSource $wifiSources
if ($LASTEXITCODE -ne 0) { throw 'Aero Dock compilation failed.' }
Copy-Item -LiteralPath $output -Destination (Join-Path $bin 'AeroDock.Settings.exe') -Force
