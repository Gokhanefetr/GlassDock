$ErrorActionPreference = 'Stop'
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$logFile = Join-Path $dir "glassdock.log"

try {
    $wpf = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
    Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase, System.Xaml, System.Drawing, System.Windows.Forms, System.Web.Extensions, System.Data, System.Runtime.WindowsRuntime

    $sources = @(
        (Join-Path $dir "NativeMethods.cs"),
        (Join-Path $dir "AudioHelper.cs"),
        (Join-Path $dir "MacExtras.cs"),
        (Join-Path $dir "AppModels.cs"),
        (Join-Path $dir "StageManagerWindow.cs"),
        (Join-Path $dir "StandByWindow.cs"),
        (Join-Path $dir "ControlCenterWindow.cs"),
        (Join-Path $dir "SettingsWindow.cs"),
        (Join-Path $dir "WindowPickerWindow.cs"),
        (Join-Path $dir "LaunchpadWindow.cs"),
        (Join-Path $dir "DockWindow.cs"),
        (Join-Path $dir "Program.cs")
    )

    $refs = @(
        "$wpf\PresentationCore.dll",
        "$wpf\PresentationFramework.dll",
        "$wpf\WindowsBase.dll",
        "System.Xaml.dll",
        "System.Drawing.dll",
        "System.Windows.Forms.dll",
        "System.Web.Extensions.dll",
        "System.Data.dll",
        "System.Xml.dll",
        "System.Core.dll",
        "Microsoft.CSharp.dll"
    )

    Add-Type -Path $sources -ReferencedAssemblies $refs -IgnoreWarnings

    # Wire Native Windows 11 GSMTC Live Media Bridge (for Control Center & StandBy)
    try {
        [Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager, Windows.Media.Control, ContentType=WindowsRuntime] | Out-Null
        [Windows.Storage.Streams.IRandomAccessStreamWithContentType, Windows.Storage.Streams, ContentType=WindowsRuntime] | Out-Null

        $script:asTaskGen = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
            $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'
        })[0]
        $script:asStreamMethod = ([System.IO.WindowsRuntimeStreamExtensions].GetMethods() | Where-Object {
            $_.Name -eq 'AsStreamForRead' -and $_.GetParameters().Count -eq 1
        })[0]

        function Invoke-WinRtAwait($winRtOp, $resType) {
            $t = $script:asTaskGen.MakeGenericMethod($resType).Invoke($null, @($winRtOp))
            $t.Wait(250) | Out-Null
            if ($t.IsCompleted -and -not $t.IsFaulted) { return $t.Result }
            return $null
        }

        $script:mediaMgr = Invoke-WinRtAwait ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager]::RequestAsync()) ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager])

        [GlassDock.SystemControls]::MediaPollFunc = [Func[string, GlassDock.LiveMediaInfo]] {
            param([string]$cachedTitle)
            $info = New-Object GlassDock.LiveMediaInfo
            if ($null -eq $script:mediaMgr) { return $info }
            try {
                $sess = $script:mediaMgr.GetCurrentSession()
                if ($null -eq $sess) { return $info }
                $pb = $sess.GetPlaybackInfo()
                $props = Invoke-WinRtAwait ($sess.TryGetMediaPropertiesAsync()) ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionMediaProperties])
                if ($null -eq $props) { return $info }

                $info.HasSession = $true
                $info.IsPlaying = ($pb.PlaybackStatus.ToString() -eq 'Playing')
                $info.Title = [string]$props.Title
                $info.Artist = [string]$props.Artist

                if ($props.Thumbnail -ne $null -and $info.Title -ne $cachedTitle -and -not [string]::IsNullOrWhiteSpace($info.Title)) {
                    $wStream = $null
                    $nStream = $null
                    $ms = $null
                    try {
                        $wStream = Invoke-WinRtAwait ($props.Thumbnail.OpenReadAsync()) ([Windows.Storage.Streams.IRandomAccessStreamWithContentType])
                        if ($wStream -ne $null) {
                            $nStream = $script:asStreamMethod.Invoke($null, @($wStream))
                            $ms = New-Object System.IO.MemoryStream
                            $nStream.CopyTo($ms)
                            $info.ThumbnailBytes = $ms.ToArray()
                        }
                    } catch {}
                    finally {
                        if ($ms -ne $null) { $ms.Dispose() }
                        if ($nStream -ne $null) { $nStream.Dispose() }
                        if ($wStream -ne $null) { $wStream.Dispose() }
                    }
                }
            } catch {}
            return $info
        }
    } catch {}

    $deskName = [GlassDock.NativeMethods]::GetCurrentDesktopName()
    "$(Get-Date -Format 's') GlassDock v6 starting on Desktop=$deskName ..." | Set-Content -LiteralPath $logFile -Encoding UTF8
    [GlassDock.Program]::RunHosted($dir)
} catch {
    "$(Get-Date -Format 's') ERROR: $($_.Exception.ToString())" | Add-Content -LiteralPath $logFile -Encoding UTF8
    throw
}
