param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'bin'))
$ErrorActionPreference = 'Stop'
$swRoot = Get-ItemPropertyValue 'HKLM:\SOFTWARE\SolidWorks\SOLIDWORKS 2026\Setup' 'SolidWorks Folder'
$interop = Join-Path $swRoot 'api\redist'
$csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$bin = $OutputDirectory
New-Item -ItemType Directory -Force $bin | Out-Null
$refs = foreach ($lib in 'sldworks','swconst','swpublished') {
    $dll = "SolidWorks.Interop.$lib.dll"
    Copy-Item (Join-Path $interop $dll) $bin -Force
    "/reference:$bin\$dll"
}
function Compile($target, $name, $sources) {
    & $csc /nologo /platform:x64 /optimize+ "/target:$target" "/out:$bin\$name" @refs @sources
    if ($LASTEXITCODE) { throw "Compilation failed for $name" }
}
Compile library SolidWorksFreeCam.dll (Get-ChildItem "$PSScriptRoot\src\*.cs").FullName
Compile exe CameraProbe.exe @("$PSScriptRoot\tests\CameraProbe.cs", "$PSScriptRoot\src\Flight.cs", "$PSScriptRoot\src\Controls.cs")
if (!(Test-Path "$bin\FreeCam.ini")) { Copy-Item "$PSScriptRoot\FreeCam.ini" $bin }
