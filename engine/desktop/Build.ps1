param([switch]$RunDesktopTests)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw '.NET Framework 4.8 compiler not found.' }
$references = Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
if (-not (Test-Path -LiteralPath (Join-Path $references 'mscorlib.dll'))) { $references = $framework }
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$python = Join-Path $root 'runtime\python.exe'
$resourceTool = Join-Path $PSScriptRoot 'native_resources.py'
$resources = Join-Path ([IO.Path]::GetTempPath()) ('AppBridge-' + [Guid]::NewGuid() + '.res')
try {
& $python $resourceTool build $resources
if ($LASTEXITCODE -ne 0) { throw 'Resource generation failed.' }
$arguments = @('/nologo','/codepage:65001','/noconfig','/nostdlib+','/target:winexe','/platform:x64','/optimize+','/warnaserror+')
foreach ($name in @('mscorlib','System','System.Core','System.Windows.Forms','System.Drawing','System.Web.Extensions','Accessibility','Microsoft.CSharp','System.Xml')) {
    $arguments += ('/reference:{0}' -f (Join-Path $references ($name + '.dll')))
}
$arguments += @(
    ('/win32res:{0}' -f $resources),
    ('/resource:{0},AppBridge.ico' -f (Join-Path $PSScriptRoot 'AppBridge.ico')),
    ('/resource:{0},AppBridgeOff.ico' -f (Join-Path $PSScriptRoot 'AppBridgeOff.ico')),
    ('/out:{0}' -f (Join-Path $root 'AppBridge.exe')),
    (Join-Path $PSScriptRoot 'AppBridge.cs'),
    (Join-Path $PSScriptRoot 'WindowLayout.cs'),
    (Join-Path $PSScriptRoot 'Pages.cs'),
    (Join-Path $PSScriptRoot 'ChatGPTLauncher.cs'),
    (Join-Path $PSScriptRoot 'SoftCheckBox.cs'),
    (Join-Path $PSScriptRoot 'StartupManager.cs')
)
& $csc @arguments
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
& $python $resourceTool verify (Join-Path $root 'AppBridge.exe')
if ($LASTEXITCODE -ne 0) { throw 'PE resource verification failed.' }
Write-Host (Join-Path $root 'AppBridge.exe')
if ($RunDesktopTests) {
    $testExe = Join-Path $root 'DesktopTests.exe'
    try {
        # Load the actual release assembly: tests must not compile another copy of the UI.
        $testArguments = @('/nologo','/codepage:65001','/noconfig','/nostdlib+','/target:exe','/platform:x64','/warnaserror+',('/out:{0}' -f $testExe))
        $testArguments += @($arguments | Where-Object { $_ -like '/reference:*' })
        $testArguments += @(('/reference:{0}' -f (Join-Path $root 'AppBridge.exe')),(Join-Path $PSScriptRoot 'tests\DesktopTests.cs'))
        Copy-Item -LiteralPath (Join-Path $root 'AppBridge.exe.config') -Destination ($testExe + '.config')
        & $csc @testArguments
        if ($LASTEXITCODE -ne 0) { throw 'Desktop test compilation failed.' }
        & $testExe (Join-Path $root 'ui-checks')
        if ($LASTEXITCODE -ne 0) { throw 'Desktop tests failed.' }
    } finally { Remove-Item -LiteralPath $testExe,($testExe + '.config') -Force -ErrorAction SilentlyContinue }
}
} finally {
    Remove-Item -LiteralPath $resources -Force -ErrorAction SilentlyContinue
}
