param([switch]$Test,[string]$OutputFile='GPUDesk.exe')
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = @('PresentationCore','PresentationFramework','WindowsBase') | ForEach-Object { "/reference:$fx\WPF\$_.dll" }
$argsList = @('/nologo','/optimize+','/codepage:65001','/platform:x64','/reference:System.Drawing.dll','/reference:System.Windows.Forms.dll','/reference:System.Xaml.dll','/reference:System.Web.Extensions.dll','/reference:System.Security.dll','/resource:src\probe.sh,probe.sh') + $refs
$argsList += @('/resource:src\terminal.html,terminal.html','/reference:vendor\Microsoft.Web.WebView2.Core.dll','/reference:vendor\Microsoft.Web.WebView2.Wpf.dll')
foreach($file in Get-ChildItem -File vendor) {
    $argsList += "/resource:$($file.FullName),vendor.$($file.Name)"
}
if ($Test) {
    & "$fx\csc.exe" @argsList /define:TEST /target:exe /main:GPUDesk.Check /out:test\Check.exe src\*.cs test\Check.cs
} else {
    & "$fx\csc.exe" @argsList /target:winexe "/out:$OutputFile" /win32manifest:src\manifest.xml /win32icon:src\GPUDesk.ico src\*.cs
}
if ($LASTEXITCODE -ne 0) { throw "Build failed" }

