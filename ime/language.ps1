# Windows PowerShell 5.1. Never construct a new language list or change its order.
param([ValidateSet("Status","Add","Remove")][string]$Action="Status")
$ErrorActionPreference="Stop"
$tip="0804:{F4B1327C-525E-433B-B643-888B23D97162}{50282C80-6EE9-4C33-9F78-0154256F3F85}"
$classes="HKLM:\SOFTWARE\Classes\CLSID\{F4B1327C-525E-433B-B643-888B23D97162}\InprocServer32"
$settings="HKCU:\Control Panel\International\User Profile"
function Get-OtherInputs($list){
    foreach($item in $list){
        [pscustomobject]@{
            tag=$item.LanguageTag
            tips=@($item.InputMethodTips | Where-Object {$_ -ne $tip})
            spelling=$item.Spellchecking
            handwriting=$item.Handwriting
        }
    }
}
function Get-Override {
    (Get-Item -LiteralPath $settings).GetValue("InputMethodOverride","")
}
$previous=Get-WinUserLanguageList
$working=Get-WinUserLanguageList
$before=Get-OtherInputs $previous | ConvertTo-Json -Compress
$override=Get-Override
$cn=@($working | Where-Object {$_.LanguageTag -in "zh-CN","zh-Hans-CN","zh-Hans"})
if($cn.Count -ne 1){throw "No unique Simplified Chinese language entry. No change."}
$present=($cn[0].InputMethodTips -contains $tip)
"Language entries=$($previous.Count), Chinese profiles=$($cn[0].InputMethodTips.Count), practice=$present"
if($Action -eq "Status"){return}
if($Action -eq "Add"){
    if($present){return}
    if(!(Test-Path -LiteralPath $classes) -or
        (Get-Item -LiteralPath $classes).GetValue("") -notin @("$env:ProgramFiles\CodePracticeTip\PracticeTip.dll",
        "$env:ProgramFiles\CodePracticeTip\PracticeTipInline.dll","$env:ProgramFiles\CodePracticeTip\PracticeTipLive.dll")){throw "Practice service is not installed."}
    if($cn[0].InputMethodTips.Count -lt 1){throw "Refusing to change default input."}
    [void]$cn[0].InputMethodTips.Add($tip)
}else{
    if(!$present){return}
    if($cn[0].InputMethodTips.Count -le 1){throw "The last keyboard must not be removed."}
    [void]$cn[0].InputMethodTips.Remove($tip)
}
if((Get-OtherInputs $working | ConvertTo-Json -Compress) -ne $before){throw "Unexpected language list difference. No change."}
Set-WinUserLanguageList -LanguageList $working -Force
$after=Get-WinUserLanguageList
$listed=@($after | Where-Object {$_.InputMethodTips -contains $tip}).Count -eq 1
if((Get-OtherInputs $after | ConvertTo-Json -Compress) -ne $before -or (Get-Override) -ne $override -or $listed -ne ($Action -eq "Add")){
    Set-WinUserLanguageList -LanguageList $previous -Force
    throw "Windows returned an unexpected input list. Previous language list submitted for restoration."
}
"Practice listed=$listed; other inputs and override unchanged."
