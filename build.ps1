param([switch]$Tests)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $framework = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
    $compiler = Join-Path $framework 'csc.exe'
    if (!(Test-Path -LiteralPath $compiler)) { throw 'Requires .NET Framework 4.8 x64.' }
    $options = @('/nologo','/langversion:5','/optimize+','/platform:x64','/codepage:65001',
        '/r:System.dll','/r:System.Core.dll','/r:System.Xaml.dll','/r:System.Web.Extensions.dll','/r:System.Net.Http.dll',
        '/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:Microsoft.CSharp.dll',"/r:$framework\WPF\PresentationFramework.dll",
        "/r:$framework\WPF\PresentationCore.dll","/r:$framework\WPF\WindowsBase.dll",
        '/resource:Window.xaml,Window.xaml','/resource:Window.en.xaml,Window.en.xaml','/resource:codex.png,codex.png',
        '/resource:art\typing.gif,typing.gif','/resource:art\thinking.gif,thinking.gif','/resource:art\sleeping.gif,sleeping.gif',
        '/resource:LICENSE-icon.txt,LICENSE-icon.txt','/win32icon:app.ico','/win32manifest:app.manifest')
    $sources = @('App.cs','Presence.cs','Telemetry.cs','DiscordPipe.cs','Startup.cs','Language.cs',
        'UpdateFeed.cs','ReleaseProof.cs','Upgrade.cs','Updates.cs','Activity.cs','ActivityPanel.cs','AnimatedIcon.cs')
    & $compiler @options /target:winexe /out:CodexPresence.exe @sources
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    if ($Tests) {
        foreach ($test in @('PipeTest','DataTest','PreviewTest','StartupTest','FeedTest','ProofTest','UpgradeTest','ActivityTest')) {
            & $compiler @options /target:exe "/out:$test.exe" "/main:$test" @sources "tests\$test.cs"
            if ($LASTEXITCODE -ne 0) { throw "Cannot compile $test." }
            & ".\$test.exe"
            if ($LASTEXITCODE -ne 0) { throw "Test failed: $test" }
        }
    }
} finally { Pop-Location }
