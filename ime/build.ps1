param([switch]$Setup,[switch]$OnlyMatcher,[switch]$NativeOnly,[switch]$Dev)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
New-Item -Force -ItemType Directory -Path obj/tmp | Out-Null
$env:TEMP=$env:TMP=$env:TMPDIR="$PWD\obj\tmp"
$env:UV_CACHE_DIR="$PWD\obj\uv"
$env:ZIG_GLOBAL_CACHE_DIR="$PWD\obj\zig-global"
$env:ZIG_LOCAL_CACHE_DIR="$PWD\obj\zig-local"
$zig="$PWD\obj\toolchain\Lib\site-packages\ziglang\zig.exe"
if($Setup -and !(Test-Path $zig)){
    if(!(Test-Path obj/toolchain/Scripts/python.exe)){uv venv --python 3.13 --no-project obj/toolchain}
    uv pip install --python .\obj\toolchain\Scripts\python.exe --index-url https://pypi.org/simple 'ziglang==0.14.1'
    if($LASTEXITCODE){throw "Toolchain setup failed"}
}
if(!(Test-Path $zig)){throw 'Run ./build.ps1 -Setup first'}
New-Item -ItemType Directory -Force -Path bin | Out-Null
node lessons.mjs
if($LASTEXITCODE){throw 'Invalid bank'}
# Split compilation and linking so Clang writes the object directly in obj/.
$zlib=Join-Path (Split-Path $zig) 'lib'
$flags=@('--target=x86_64-w64-windows-gnu','-std=c++17','-D_WIN32_WINNT=0x0a00',
    '-isystem',"$zlib\include",'-isystem',"$zlib\libc\include\any-windows-any",
    '-O2','-Wall','-Wextra','-Werror','-fno-rtti','-fno-exceptions','-DUNICODE','-D_UNICODE')
$link=@('cc','-target','x86_64-windows-gnu','-O2','-g0')
& $zig clang @flags -c test-match.cpp -o obj/test-match.obj
if($LASTEXITCODE){throw 'Matcher compilation failed'}
& $zig @link obj/test-match.obj -o obj/test-match.exe
if($LASTEXITCODE){throw 'Matcher link failed'}
& .\obj\test-match.exe
if($LASTEXITCODE){throw 'Matcher failed'}
if($OnlyMatcher){return}
& $zig clang @flags -c tip.cpp -o obj/tip.obj
if($LASTEXITCODE){throw 'TIP compilation failed'}
& $zig @link -shared obj/tip.obj PracticeTip.def -o bin/PracticeTip.dll -lole32 -luuid -lmsctf -luser32 -lgdi32
if($LASTEXITCODE){throw 'TIP link failed'}
Copy-Item PracticeTip.manifest bin
& $zig clang @flags -c pad.cpp -o obj/pad.obj
if($LASTEXITCODE){throw 'Pad compilation failed'}
& $zig @link obj/pad.obj -mwindows -o bin/PracticePad.exe -lole32 -luuid -lmsctf -luser32 -lgdi32 -lshell32 -ladvapi32
if($LASTEXITCODE){throw 'Pad link failed'}
& $zig clang @flags -c inspect.cpp -o obj/inspect.obj
if($LASTEXITCODE){throw 'Diagnostic compilation failed'}
& $zig @link obj/inspect.obj -o bin/InspectPractice.exe -luser32
if($LASTEXITCODE){throw 'Diagnostic link failed'}
if(!$Dev){
node embed.mjs
if($LASTEXITCODE){throw 'Payload embedding failed'}
& $zig clang @flags -c setup.cpp -o obj/setup.obj
if($LASTEXITCODE){throw 'Installer compilation failed'}
& $zig @link obj/setup.obj -o bin/PracticeSetup.exe -lole32 -luuid -lmsctf -luser32 -ladvapi32 -lshell32 -lbcrypt
if($LASTEXITCODE){throw 'Installer link failed'}
& $zig clang @flags -DPRACTICE_GUI -c setup.cpp -o obj/manager.obj
if($LASTEXITCODE){throw 'Manager compilation failed'}
& $zig @link obj/manager.obj -mwindows -o bin/ManagePractice.exe -lole32 -luuid -lmsctf -luser32 -ladvapi32 -lshell32 -lbcrypt
if($LASTEXITCODE){throw 'Manager link failed'}
}
if($NativeOnly){return}
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /codepage:65001 /define:ENTRY /out:bin\QwenKey.exe /r:System.Security.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll QwenKey.cs
if($LASTEXITCODE){throw 'Key utility compilation failed'}
.\bin\QwenKey.exe --test | Out-Null
if($LASTEXITCODE){throw 'Key utility local round trip failed'}
$env:APPDATA="$PWD\obj"
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE="false"
$env:DOTNET_CLI_HOME="$PWD\obj\dotnet"
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
dotnet build host/Practice.csproj -c Release --configfile ./offline.config -o bin
if($LASTEXITCODE){throw 'Practice host build failed'}
Copy-Item ../data/NOTICE.md,../data/LICENSE.txt -Destination bin
