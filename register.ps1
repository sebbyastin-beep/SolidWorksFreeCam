#Requires -RunAsAdministrator
param([switch]$Uninstall)
$ErrorActionPreference = 'Stop'
if (![Environment]::Is64BitProcess) { throw 'Use 64-bit Windows PowerShell.' }
$guid = '{648B2C25-9FBA-4A94-BD31-8C836EB79D05}'
$dll = Join-Path $PSScriptRoot 'bin\SolidWorksFreeCam.dll'
if (!(Test-Path -LiteralPath $dll)) { throw 'Build first. Keep the bin folder in place until unregistered.' }
$regasm = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe'
$key = "SOFTWARE\SolidWorks\Addins\$guid"
$machine = [Microsoft.Win32.Registry]::LocalMachine
$existing = $machine.OpenSubKey($key)
if ($existing) {
    try {
        if ($existing.GetValue('FreeCamAssembly') -ne $dll) {
            throw 'Another registration owns this GUID. Uninstall from its original folder first.'
        }
    } finally { $existing.Close() }
}
if ($Uninstall) {
    if (!$existing) { Write-Output 'Registration absent.'; return }
    & $regasm /nologo /unregister $dll
    if ($LASTEXITCODE) { throw 'COM unregistration failed.' }
    $machine.DeleteSubKey($key,$false)
    [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKey("Software\SolidWorks\AddInsStartup\$guid",$false)
    Write-Output 'Removed SolidWorksFreeCam registration.'
    return
}
& $regasm /nologo /codebase $dll
if ($LASTEXITCODE) { throw 'COM registration failed.' }
try {
    $addin = $machine.CreateSubKey($key)
    try {
        $addin.SetValue('FreeCamAssembly',$dll)
        $addin.SetValue('',0,[Microsoft.Win32.RegistryValueKind]::DWord)
        $addin.SetValue('Title','SolidWorksFreeCam')
        $addin.SetValue('Description','Xbox controller free camera for parts and assemblies')
    } finally { $addin.Close() }
} catch {
    if (!$existing) {
        & $regasm /nologo /unregister $dll
        $machine.DeleteSubKey($key,$false)
    }
    throw
}
Write-Output 'Registered. Enable SolidWorksFreeCam in Tools > Add-Ins.'
