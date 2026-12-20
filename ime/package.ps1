param([switch]$Build)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
if($Build){& .\build.ps1 -Setup}
$root=Join-Path $PSScriptRoot 'release'
$release=Join-Path $root 'qwen-v3'
$archive=Join-Path $root 'CodePractice-qwen-v3-x64.zip'
# Fixed allowlist only. No recursive archiving of the workspace, personal
# exercise documents, credentials, screenshots or diagnostic artifacts.
$names=@('Practice.exe','Practice.dll','Practice.deps.json','Practice.runtimeconfig.json',
         'PracticeTip.dll','PracticeTip.manifest','PracticePad.exe','PracticeSetup.exe',
         'ManagePractice.exe','InspectPractice.exe','QwenKey.exe','data/hot100.json','NOTICE.md','LICENSE.txt')
foreach($sub in @($root,$release,(Join-Path $release 'data'))){
    if(!(Test-Path -LiteralPath $sub)){New-Item -ItemType Directory -Path $sub|Out-Null}
    if((Get-Item -LiteralPath $sub).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unexpected link in release path'}
}
function Copy-ReleaseItem([string]$Source,[string]$Name){
    $item=Get-Item -LiteralPath $Source
    if($item.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Unexpected input link $Name"}
    $target=Join-Path $release $Name
    if((Test-Path -LiteralPath $target) -and ((Get-Item -LiteralPath $target).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Unexpected destination link $Name"}
    if(!(Test-Path -LiteralPath $target) -or (Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath $Source).Hash){
        Copy-Item -LiteralPath $Source -Destination $target -Force
    }
}
foreach($name in $names){Copy-ReleaseItem (Join-Path 'bin' $name) $name}
Copy-ReleaseItem '使用说明-v3.txt' '使用说明.txt'
$names+='使用说明.txt'
$lines=foreach($name in $names){$hash=(Get-FileHash -LiteralPath (Join-Path $release $name)).Hash; "$hash  $name"}
$lines | Set-Content -LiteralPath (Join-Path $release 'SHA256SUMS.txt') -Encoding utf8
$names+='SHA256SUMS.txt'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$temp=Join-Path $root ("qwen-"+[guid]::NewGuid().ToString('N')+".zip")
$zip=[IO.Compression.ZipFile]::Open($temp,'Create')
try{
    foreach($name in $names){
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $release $name),$name,'Optimal')|Out-Null
    }
}finally{$zip.Dispose()}
$zip=[IO.Compression.ZipFile]::OpenRead($temp)
try{
    if($zip.Entries.Count -ne $names.Count){throw 'Entry count mismatch'}
    foreach($name in $names){
        $entry=$zip.GetEntry($name)
        if(!$entry){throw "Missing release file $name"}
        $stream=$entry.Open()
        try{$digest=(Get-FileHash -InputStream $stream -Algorithm SHA256).Hash}
        finally{$stream.Dispose()}
        if($digest -ne (Get-FileHash -LiteralPath (Join-Path $release $name)).Hash){throw "Entry mismatch $name"}
    }
}finally{$zip.Dispose()}
if(Test-Path -LiteralPath $archive){
    if((Get-Item -LiteralPath $archive).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unexpected archive link'}
    [IO.File]::Move($temp,$archive,$true)
}else{[IO.File]::Move($temp,$archive)}
"Verified $($names.Count) entries, $((Get-Item -LiteralPath $archive).Length) bytes."
(Get-FileHash -LiteralPath $archive).Hash
