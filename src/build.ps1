param([switch]$Tests)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    $framework = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
    $compiler = Join-Path $framework 'csc.exe'
    if (!(Test-Path -LiteralPath $compiler)) { throw 'Requires .NET Framework 4.8 x64.' }
    New-Item -ItemType Directory -Force -Path 'bin' | Out-Null
    $options = @('/nologo','/langversion:5','/optimize+','/platform:x64','/codepage:65001',
        '/r:System.dll','/r:System.Core.dll','/r:System.Xaml.dll','/r:System.Web.Extensions.dll','/r:System.Net.Http.dll',
        '/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:Microsoft.CSharp.dll',"/r:$framework\WPF\PresentationFramework.dll",
        "/r:$framework\WPF\PresentationCore.dll","/r:$framework\WPF\WindowsBase.dll",
        '/resource:src\app\Window.xaml,Window.xaml','/resource:src\app\Window.en.xaml,Window.en.xaml',
        '/resource:src\assets\codex.png,codex.png','/resource:src\assets\LICENSE-icon.txt,LICENSE-icon.txt',
        '/resource:src\assets\art\typing.gif,typing.gif','/resource:src\assets\art\thinking.gif,thinking.gif',
        '/resource:src\assets\art\sleeping.gif,sleeping.gif',
        '/win32icon:src\assets\app.ico','/win32manifest:src\app\app.manifest')
    $sources = @('src\app\*.cs','src\presence\*.cs','src\updates\*.cs')
    & $compiler @options /target:winexe /out:bin\CodexPresence.exe @sources
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    if ($Tests) {
        foreach ($test in @('PipeTest','DataTest','PreviewTest','StartupTest','FeedTest','ProofTest','UpgradeTest','ActivityTest')) {
            & $compiler @options /target:exe "/out:bin\$test.exe" "/main:$test" @sources "tests\$test.cs"
            if ($LASTEXITCODE -ne 0) { throw "Cannot compile $test." }
            & ".\bin\$test.exe"
            if ($LASTEXITCODE -ne 0) { throw "Test failed: $test" }
        }
    }
} finally { Pop-Location }
