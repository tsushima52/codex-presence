param([switch]$Tests)
$ErrorActionPreference = 'Stop'

# The application ID is public in the finished executable. Keep the staging
# file outside the source tree and grant access only to the current build user.
function New-CodexPresenceIdStream([string] $FilePath) {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    try { $sid = $identity.User } finally { $identity.Dispose() }
    $acl = [Security.AccessControl.FileSecurity]::new()
    $acl.SetAccessRuleProtection($true, $false)
    $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new(
        $sid, [Security.AccessControl.FileSystemRights]::FullControl,
        [Security.AccessControl.AccessControlType]::Allow))
    $rights = [Security.AccessControl.FileSystemRights]::Write
    if ($PSVersionTable.PSEdition -eq 'Core') {
        return [IO.FileSystemAclExtensions]::Create([IO.FileInfo]::new($FilePath),
            [IO.FileMode]::CreateNew, $rights, [IO.FileShare]::None, 4096,
            [IO.FileOptions]::None, $acl)
    }
    return [IO.FileStream]::new($FilePath, [IO.FileMode]::CreateNew, $rights,
        [IO.FileShare]::None, 4096, [IO.FileOptions]::None, $acl)
}

$applicationId = [Environment]::GetEnvironmentVariable('DISCORD_APPLICATION_ID', 'Process')
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    if ($null -ne $applicationId) {
        # Neither the compiler nor the test executables need this environment variable.
        $env:DISCORD_APPLICATION_ID = $null
        [uint64]$number = 0
        if (![regex]::IsMatch($applicationId, '\A[1-9][0-9]{16,19}\z') -or
            ![uint64]::TryParse($applicationId, [Globalization.NumberStyles]::None,
                [Globalization.CultureInfo]::InvariantCulture, [ref]$number)) {
            throw 'Invalid DISCORD_APPLICATION_ID. Expected 17-20 ASCII digits without a leading zero, in the UInt64 range.'
        }
    }
    $framework = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
    $compiler = Join-Path $framework 'csc.exe'
    if (!(Test-Path -LiteralPath $compiler)) { throw 'Requires .NET Framework 4.8 x64.' }
    New-Item -ItemType Directory -Force -Path 'bin' | Out-Null
    $options = @('/nologo','/langversion:5','/optimize+','/platform:x64','/codepage:65001',
        '/r:System.dll','/r:System.Core.dll','/r:System.Xaml.dll','/r:System.Web.Extensions.dll','/r:System.Net.Http.dll','/r:System.Security.dll',
        '/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:Microsoft.CSharp.dll',"/r:$framework\WPF\PresentationFramework.dll",
        "/r:$framework\WPF\PresentationCore.dll","/r:$framework\WPF\WindowsBase.dll",
        '/resource:src\app\Window.xaml,Window.xaml',
        '/resource:src\assets\codex.png,codex.png','/resource:src\assets\LICENSE-icon.txt,LICENSE-icon.txt',
        '/resource:src\assets\art\typing.gif,typing.gif','/resource:src\assets\art\thinking.gif,thinking.gif',
        '/resource:src\assets\art\sleeping.gif,sleeping.gif',
        '/win32icon:src\assets\app.ico','/win32manifest:src\app\app.manifest')
    $sources = @('src\app\*.cs','src\presence\*.cs','src\updates\*.cs')
    $appResources = @()
    $temporary = $null
    $guard = $null
    try {
        if ($null -ne $applicationId) {
            $path = [IO.Path]::Combine([IO.Path]::GetTempPath(), [IO.Path]::GetRandomFileName())
            $stream = New-CodexPresenceIdStream $path
            $temporary = $path
            try {
                $bytes = [Text.Encoding]::ASCII.GetBytes($applicationId)
                $stream.Write($bytes, 0, $bytes.Length)
            } finally { $stream.Dispose() }
            # Keep the verified bytes read-locked until csc has embedded them.
            $guard = [IO.File]::Open($temporary, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
            if ($guard.Length -ne $bytes.Length) { throw 'Unexpected resource size.' }
            foreach ($b in $bytes) {
                if ($guard.ReadByte() -ne $b) { throw 'Unexpected resource contents.' }
            }
            $appResources += "/resource:$temporary,DiscordApplicationId.txt"
        }
        & $compiler @options @appResources /target:winexe /out:bin\CodexPresence.exe @sources
        if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    } finally {
        try { if ($null -ne $guard) { $guard.Dispose() } }
        finally { if ($null -ne $temporary) { [IO.File]::Delete($temporary) } }
    }
    if ($Tests) {
        foreach ($test in @('PipeTest','DataTest','PreviewTest','StartupTest','FeedTest','ProofTest','UpgradeTest','ActivityTest','UsageTest')) {
            & $compiler @options /target:exe "/out:bin\$test.exe" "/main:$test" @sources "tests\$test.cs"
            if ($LASTEXITCODE -ne 0) { throw "Cannot compile $test." }
            & ".\bin\$test.exe"
            if ($LASTEXITCODE -ne 0) { throw "Test failed: $test" }
        }
    }
} finally {
    if ($null -ne $applicationId) { $env:DISCORD_APPLICATION_ID = $applicationId }
    Pop-Location
}
