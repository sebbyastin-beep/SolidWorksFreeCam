# Build a self-contained Windows Installer database using Windows' MSI APIs.
[CmdletBinding()]
param([string]$OutputDirectory = (Join-Path $PSScriptRoot '..\release'))
$ErrorActionPreference = 'Stop'
if (![Environment]::Is64BitProcess) { throw 'Run this build in 64-bit Windows PowerShell.' }
$root = Split-Path $PSScriptRoot
$work = Join-Path ([IO.Path]::GetTempPath()) ('FreeCamPackage-' + [Guid]::NewGuid())
$payload = Join-Path $work 'payload'
$null = New-Item -ItemType Directory -Path $work
$null = New-Item -ItemType Directory -Force -Path $OutputDirectory
$msi = Join-Path $work 'SolidWorksFreeCam-1.0.2-x64.msi'
$clsid = '{648B2C25-9FBA-4A94-BD31-8C836EB79D05}'
$product = '{AD3C1C19-72CB-45E9-8A14-AD50D5D06301}'
$component = '{5C18840C-D260-44D9-A988-6CAB46ACB290}'
$com = "Software\Classes\CLSID\$clsid"
$swKey = "SOFTWARE\SolidWorks\Addins\$clsid"

function Table($name, $columns, $types, $keys, [string[]]$rows) {
    $lines = @($columns, $types, "$name|$keys") + $rows
    $idt = "$name.idt"
    [IO.File]::WriteAllLines((Join-Path $work $idt), [string[]]($lines -replace '\|', "`t"), [Text.Encoding]::ASCII)
    try { $db.Import($work,$idt) } catch { throw "MSI table $name failed to import: $_" }
}

& "$root\build.ps1" -OutputDirectory $payload
Copy-Item "$PSScriptRoot\QuickStart.txt" $payload
$files = 'SolidWorksFreeCam.dll','FreeCam.ini','QuickStart.txt'
$cab = Join-Path $work 'Payload.cab'
$ddf = @('.OPTION EXPLICIT','.Set Cabinet=on','.Set Compress=on','.Set CompressionType=MSZIP',
    '.Set CabinetNameTemplate=Payload.cab','.Set DiskDirectory1=.') +
    @($files | ForEach-Object { '"payload\' + $_ + '" ' + $_ })
Push-Location $work
try {
    [IO.File]::WriteAllLines("$work\payload.ddf",[string[]]$ddf)
    & makecab.exe /F payload.ddf | Out-Null
    if ($LASTEXITCODE -or !(Test-Path $cab)) { throw 'Cabinet creation failed.' }
} finally { Pop-Location }

$wi = New-Object -ComObject WindowsInstaller.Installer
$db = $wi.OpenDatabase($msi,3)
$summary = $db.SummaryInformation(20)
$summary.Property(2)='Installation Database'
$summary.Property(3)='SolidWorksFreeCam'
$summary.Property(4)='SolidWorksFreeCam project'
$summary.Property(7)='x64;1033'
$summary.Property(9)=[Guid]::NewGuid().ToString('B').ToUpperInvariant()
$summary.Property(14)=500
$summary.Property(15)=2
$summary.Persist()

Table Property 'Property|Value' 's72|l0' Property @(
    "ProductCode|$product",'ProductVersion|1.0.2','ProductLanguage|1033',
    'UpgradeCode|{F08D1FB4-568B-4153-8D0A-5FDC894D63CB}','ProductName|SolidWorksFreeCam',
    'Manufacturer|SolidWorksFreeCam project','ALLUSERS|1','INSTALLLEVEL|1',
    'DefaultUIFont|Normal','SecureCustomProperties|SWROOT;SWAPI;SWENUM;SWADDIN;EXISTINGCOM;EXISTINGADDIN')
Table Directory 'Directory|Directory_Parent|DefaultDir' 's72|S72|l255' Directory @(
    'TARGETDIR||SourceDir','ProgramFiles64Folder|TARGETDIR|.',
    'INSTALLDIR|ProgramFiles64Folder|SWFCAM~1')
# Long destination name uses MSI short|long syntax, so patch that field using a parameter.
$view=$db.OpenView('UPDATE `Directory` SET `DefaultDir`=? WHERE `Directory`=''INSTALLDIR''')
$record=$wi.CreateRecord(1)
$record.StringData(1)='SWFCAM~1|SolidWorksFreeCam'
$view.Execute($record)
$view.Close()
Table Component 'Component|ComponentId|Directory_|Attributes|Condition|KeyPath' 's72|S38|s72|i2|S255|S72' Component @(
    "FreeCam|$component|INSTALLDIR|256||SolidWorksFreeCam.dll")
Table CreateFolder 'Directory_|Component_' 's72|s72' 'Directory_|Component_' @('INSTALLDIR|FreeCam')
Table Feature 'Feature|Feature_Parent|Title|Description|Display|Level|Directory_|Attributes' 's38|S38|L64|L255|I2|i2|S72|i2' Feature @(
    'Main||SolidWorksFreeCam|Controller navigation|1|1|INSTALLDIR|0')
Table FeatureComponents 'Feature_|Component_' 's38|s72' 'Feature_|Component_' @('Main|FreeCam')
$i=0
$fileRows = foreach ($f in $files) {
    $i++
    "$f|FreeCam|$f|$((Get-Item "$payload\$f").Length)|||512|$i"
}
Table File 'File|Component_|FileName|FileSize|Version|Language|Attributes|Sequence' 's72|s72|l255|i4|S72|S20|I2|i2' File $fileRows
Table Media 'DiskId|LastSequence|DiskPrompt|Cabinet|VolumeLabel|Source' 'i2|i4|L64|S255|S32|S72' DiskId @(
    '1|3||#Payload.cab||')
$view=$db.OpenView('INSERT INTO `_Streams` (`Name`,`Data`) VALUES (?,?)')
$record=$wi.CreateRecord(2)
$record.StringData(1)='Payload.cab'
$record.SetStream(2,$cab)
$view.Execute($record)
$view.Close()

$assembly=[Reflection.AssemblyName]::GetAssemblyName("$payload\SolidWorksFreeCam.dll").FullName
$registry=@(
    "SwTitle|2|$swKey|Title|SolidWorksFreeCam|FreeCam",
    "SwDescription|2|$swKey|Description|Xbox controller free camera|FreeCam",
    "SwDefault|2|$swKey||#0|FreeCam",
    "ClassName|2|$com||SolidWorksFreeCam.Addin|FreeCam",
    "ProgName|2|$com\ProgId||SolidWorksFreeCam.Addin|FreeCam",
    "ProgClass|2|Software\Classes\SolidWorksFreeCam.Addin\CLSID||$clsid|FreeCam",
    "ComServer|2|$com\InprocServer32||mscoree.dll|FreeCam",
    "ThreadModel|2|$com\InprocServer32|ThreadingModel|Both|FreeCam")
foreach($suffix in '','\0.0.0.0') {
    $prefix=if($suffix){'Version'}else{'Core'}
    $key="$com\InprocServer32$suffix"
    $registry+=@(
        "${prefix}Class|2|$key|Class|SolidWorksFreeCam.Addin|FreeCam",
        "${prefix}Assembly|2|$key|Assembly|$assembly|FreeCam",
        "${prefix}Runtime|2|$key|RuntimeVersion|v4.0.30319|FreeCam",
        "${prefix}Path|2|$key|CodeBase|file:///[#SolidWorksFreeCam.dll]|FreeCam")
}
Table Registry 'Registry|Root|Key|Name|Value|Component_' 's72|i2|l255|L255|L0|s72' Registry $registry
Table RegLocator 'Signature_|Root|Key|Name|Type' 's72|i2|s255|S255|I2' Signature_ @(
    'SwFolder|2|SOFTWARE\SolidWorks\SOLIDWORKS 2026\Setup|SolidWorks Folder|16',
    "PriorCOM|2|$com\InprocServer32||18","PriorAddin|2|$swKey|Title|18")
$apis=@{SWAPI='sldworks';SWENUM='swconst';SWADDIN='swpublished'}
$find=@('SWROOT|SwFolder','EXISTINGCOM|PriorCOM','EXISTINGADDIN|PriorAddin')
$signatures=@(); $directories=@(); $copies=@(); $remove=@()
foreach($id in $apis.Keys) {
    $name="SolidWorks.Interop.$($apis[$id]).dll"
    $find+="$id|Find$id"
    $signatures+="Find$id|$name|||||||"
    $directories+="Find$id|SwFolder||0"
    $copies+="Copy$id|FreeCam|$name||SWROOT|INSTALLDIR|0"
    $remove+="Remove$id|FreeCam|$name|INSTALLDIR|2"
}
Table AppSearch 'Property|Signature_' 's72|s72' 'Property|Signature_' $find
Table Signature 'Signature|FileName|MinVersion|MaxVersion|MinSize|MaxSize|MinDate|MaxDate|Languages' 's72|s255|S20|S20|I4|I4|I4|I4|S255' Signature $signatures
Table DrLocator 'Signature_|Parent|Path|Depth' 's72|S72|S255|I2' 'Signature_|Parent|Path' $directories
Table MoveFile 'FileKey|Component_|SourceName|DestName|SourceFolder|DestFolder|Options' 's72|s72|L255|L255|S72|s72|i2' FileKey $copies
Table RemoveFile 'FileKey|Component_|FileName|DirProperty|InstallMode' 's72|s72|L255|s72|i2' FileKey $remove
Table LaunchCondition 'Condition|Description' 's255|l255' Condition @(
    'Installed OR (VersionNT64 AND SWROOT AND SWAPI AND SWENUM AND SWADDIN)|Install or repair 64-bit SOLIDWORKS 2026 before installing SolidWorksFreeCam.',
    'Installed OR (NOT EXISTINGCOM AND NOT EXISTINGADDIN)|An existing SolidWorksFreeCam registration was found. Remove the previous installation first. See the quick start guide.')

$seqCols='Action|Condition|Sequence'; $seqTypes='s72|S255|I2'
$cost=@('AppSearch||50','LaunchConditions||100','CostInitialize||800','FileCost||900','CostFinalize||1000')
Table InstallExecuteSequence $seqCols $seqTypes Action ($cost+@('InstallValidate||1400','InstallInitialize||1500',
    'ProcessComponents||1600','UnpublishFeatures||1800','RemoveRegistryValues||2600','RemoveFiles||3500','RemoveFolders||3600','CreateFolders||3700','MoveFiles||3800',
    'InstallFiles||4000','WriteRegistryValues||5000','RegisterUser||6000','RegisterProduct||6100',
    'PublishFeatures||6300','PublishProduct||6400','InstallFinalize||6600'))
Table AdminExecuteSequence $seqCols $seqTypes Action @('CostInitialize||800','FileCost||900','CostFinalize||1000',
    'InstallValidate||1400','InstallInitialize||1500','InstallAdminPackage||3900','InstallFiles||4000','InstallFinalize||6600')
Table InstallUISequence $seqCols $seqTypes Action ($cost+@('Welcome|NOT Installed|1200','ExecuteAction||1300','Complete|NOT REMOVE|-1'))
Table TextStyle 'TextStyle|FaceName|Size|Color|StyleBits' 's72|s32|i2|I4|I2' TextStyle @('Normal|Segoe UI|9||','Heading|Segoe UI|13||1')
Table Dialog 'Dialog|HCentering|VCentering|Width|Height|Attributes|Title|Control_First|Control_Default|Control_Cancel' 's72|i2|i2|i2|i2|i4|L128|s50|S50|S50' Dialog @(
    'Welcome|50|50|280|130|3|SolidWorksFreeCam Setup|Install|Install|Cancel',
    'Complete|50|50|280|130|3|SolidWorksFreeCam Setup|Finish|Finish|Finish')
Table Control 'Dialog_|Control|Type|X|Y|Width|Height|Attributes|Property|Text|Control_Next|Help' 's72|s50|s20|i2|i2|i2|i2|i4|S50|L0|S50|L50' 'Dialog_|Control' @(
    'Welcome|Title|Text|14|12|252|22|3||{\Heading}Install SolidWorksFreeCam||',
    'Welcome|Body|Text|14|42|250|45|3||Save your work and close SOLIDWORKS before continuing. Setup installs the controller add-in for SOLIDWORKS 2026 on this PC.||',
    'Welcome|Install|PushButton|128|100|63|18|3||Install|Cancel|',
    'Welcome|Cancel|PushButton|198|100|63|18|3||Cancel|Install|',
    'Complete|Title|Text|14|12|252|22|3||{\Heading}Ready for your first flight||',
    'Complete|Body|Text|14|42|250|50|3||Open SOLIDWORKS. In Tools > Add-Ins, check SolidWorksFreeCam. Open a part or assembly, center both sticks, and press Menu on your controller.||',
    'Complete|Finish|PushButton|198|100|63|18|3||Finish|Finish|')
Table ControlEvent 'Dialog_|Control_|Event|Argument|Condition|Ordering' 's72|s50|s50|s255|S255|I2' 'Dialog_|Control_|Event|Argument|Condition' @(
    'Welcome|Install|EndDialog|Return|1|1','Welcome|Cancel|EndDialog|Exit|1|1','Complete|Finish|EndDialog|Return|1|1')
$db.Commit()
$null=[Runtime.InteropServices.Marshal]::FinalReleaseComObject($db)
Copy-Item -LiteralPath $msi -Destination $OutputDirectory -Force
Copy-Item -LiteralPath "$PSScriptRoot\QuickStart.txt" -Destination $OutputDirectory -Force
Write-Output "Created $OutputDirectory\SolidWorksFreeCam-1.0.2-x64.msi"
