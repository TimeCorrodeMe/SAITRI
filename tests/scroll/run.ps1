param(
    [string]$Exe=(Join-Path $PSScriptRoot '..\..\artifacts\bin\Release\SAITRI.exe'),
    [ValidateSet('sai','ps')][string]$Gallery='sai',
    [ValidateSet('standard','compact','immersive')][string]$View='standard',
    [ValidateRange(1,8)][int]$Repeat=1,
    [string]$Name='local',
    [switch]$Offscreen
)
$ErrorActionPreference='Stop'
$src=(Resolve-Path -LiteralPath $Exe).Path
$tag=$Name+'-'+$Gallery+'-'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'-'+[Guid]::NewGuid().ToString('N').Substring(0,8)
$dir=[IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot "..\..\artifacts\scroll\$tag")).FullName
$fw="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
if(!(Test-Path -LiteralPath "$fw\csc.exe")){$fw="$env:WINDIR\Microsoft.NET\Framework\v4.0.30319"}
$flags=@('/nologo','/codepage:65001','/langversion:5','/target:exe','/optimize+',"/out:$dir\FrameProbe.exe","/reference:$fw\System.Xaml.dll")
foreach($name in 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes'){
    $flags+="/reference:$fw\WPF\$name.dll"
}
& "$fw\csc.exe" @flags "$PSScriptRoot\FrameProbe.cs"
if($LASTEXITCODE -ne 0){throw 'Compilation failed'}
Copy-Item -LiteralPath $src -Destination "$dir\SAITRI.exe"
Write-Output "Scratch directory $dir"
Push-Location -LiteralPath $dir
try {
    $placement=if($Offscreen){'offscreen'}else{'corner'}
    for($i=1;$i -le $Repeat;$i++){
        & .\FrameProbe.exe $Gallery $i $View $placement | Tee-Object -FilePath "$dir\results.txt" -Append
        if($LASTEXITCODE -ne 0){throw "Frame probe failed in $dir"}
    }
} finally { Pop-Location }
