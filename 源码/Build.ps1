# Build using only the local Windows x64 .NET Framework tools. Does not start the application.
param([switch]$Check,[switch]$Pictures,[string]$History='',[switch]$ExportDefaults)
$ErrorActionPreference='Stop'
$fr=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$cc=Join-Path $fr 'csc.exe'
$md=Join-Path $env:WINDIR 'System32\WinMetadata'
$dest=Join-Path $PSScriptRoot '小米点按听写.exe'
$refs=@('System.Runtime','System.Runtime.InteropServices.WindowsRuntime','System.Runtime.WindowsRuntime','System.Collections','System.Threading.Tasks','System.Threading','System.ObjectModel','System.Runtime.Extensions','System.Xaml','System.Windows.Forms','System.Drawing','System.Web.Extensions')|ForEach-Object{"/r:$fr\$_.dll"}
$refs+=@('WindowsBase','PresentationCore','PresentationFramework')|ForEach-Object{"/r:$fr\WPF\$_.dll"}
$refs+=@('Foundation','Devices','Storage','System','ApplicationModel')|ForEach-Object{"/r:$md\Windows.$_.winmd"}
$shared='Tap.cs Windows.cs Actions.cs Mapping.cs Gesture.cs Bluetooth.cs Provision.cs ExtraWire.cs KeySession.cs ExtraKeys.cs'.Split(' ')
$files=$shared+'Controller.cs Design.cs Remote.cs Dashboard.cs Editor.cs Setup.cs Session.cs SelfCheck.cs SwitchCheck.cs Badge.cs KeyAccess.cs'.Split(' ')
$opts=@('/nologo','/resource:rc003.png,remote.png','/resource:猫猫听写.ico,cat.ico','/r:Microsoft.CSharp.dll','/utf8output','/optimize+','/warn:4','/warnaserror+','/platform:x64','/codepage:65001')
Push-Location -LiteralPath $PSScriptRoot
try {
    $badge=Join-Path $PSScriptRoot ('art-'+[Guid]::NewGuid().ToString('N')+'.exe')
    $worker=Join-Path $PSScriptRoot ('module-'+[Guid]::NewGuid().ToString('N')+'.exe')
    & $cc /nologo /utf8output /codepage:65001 /target:exe /define:BADGE_BUILD "/out:$badge" @refs Badge.cs
    if($LASTEXITCODE -ne 0){throw 'Badge compilation failed'}
    & $badge
    if($LASTEXITCODE -ne 0){throw 'Badge generation failed'}
    & $cc /nologo /utf8output /codepage:65001 /target:winexe /platform:x64 /optimize+ /warnaserror+ /define:KEY_WORKER /win32icon:猫猫听写.ico "/out:$worker" @refs @shared
    if($LASTEXITCODE -ne 0){throw 'Helper build failed'}
    $opts+="/resource:$worker,MiTap.Keys.exe"
    & $cc @opts /target:winexe "/out:$dest" /win32icon:猫猫听写.ico @refs @files
    if($LASTEXITCODE -ne 0){throw 'Build failed.'}
    & $cc /nologo /utf8output /optimize+ /warn:4 /warnaserror+ /platform:x64 /codepage:65001 /target:winexe /win32icon:猫猫听写.ico /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Windows.Forms.dll "/out:$PSScriptRoot\一键打包.exe" MakeZip.cs
    if($LASTEXITCODE -ne 0){throw 'Packaging tool build failed.'}
    if($Check){
        foreach($test in @('Offline','Review')){
            $bin=Join-Path $PSScriptRoot ('verify-'+[Guid]::NewGuid().ToString('N')+'.exe')
            try {
                & $cc @opts /define:OFFLINE_REVIEW /target:exe "/main:MiTap.$test" "/out:$bin" @refs @files "$test.cs"
                if($LASTEXITCODE -ne 0){throw 'Offline build failed.'}
                if($test -eq 'Offline' -and $History){
                    $data=Get-Content -LiteralPath $History -Raw -Encoding UTF8|ConvertFrom-Json
                    @($data.设备[0][1];foreach($row in $data.遥控器){"$($row[0]) $($row[1]) $($row[2]) $([int][Math]::Round(1000*$row[3]))"}) | & $bin --history
                } else {
                    $options=@()
                    if($Pictures){$options+='--pictures'}
                    if($ExportDefaults){$options+='--export-defaults'}
                    & $bin @options
                }
                if($LASTEXITCODE -ne 0){throw "Failed $test."}
            } finally {
                if(Test-Path -LiteralPath $bin -PathType Leaf){Remove-Item -LiteralPath $bin}
            }
        }
    }
    Get-FileHash -LiteralPath $dest -Algorithm SHA256 | Select-Object Hash,Path
} finally {
    foreach($b in @($badge,$worker)){if($b -and (Test-Path -LiteralPath $b -PathType Leaf)){Remove-Item -LiteralPath $b}}
    Pop-Location
}
