$ErrorActionPreference = 'Stop'
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpf = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
$outExe = Join-Path $dir "GlassDock.exe"

& $csc /nologo /target:winexe /optimize+ /platform:x64 `
    /win32manifest:"$dir\app.manifest" `
    /out:"$outExe" `
    /r:"$wpf\PresentationCore.dll" `
    /r:"$wpf\PresentationFramework.dll" `
    /r:"$wpf\WindowsBase.dll" `
    /r:"System.Xaml.dll" `
    /r:"System.Drawing.dll" `
    /r:"System.Windows.Forms.dll" `
    /r:"System.Web.Extensions.dll" `
    /r:"System.Core.dll" `
    /r:"Microsoft.CSharp.dll" `
    "$dir\NativeMethods.cs" `
    "$dir\AppModels.cs" `
    "$dir\LaunchpadWindow.cs" `
    "$dir\DockWindow.cs" `
    "$dir\Program.cs"

if ($LASTEXITCODE -eq 0) {
    $fi = Get-Item $outExe
    Write-Output "BUILD OK -> $outExe ($([math]::Round($fi.Length/1KB, 1)) KB)"
} else {
    throw "Build failed with exit code $LASTEXITCODE"
}
