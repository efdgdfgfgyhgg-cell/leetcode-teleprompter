#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <shlobj.h>
#include <bcrypt.h>
#include <msctf.h>
#include <stdio.h>
#include <wchar.h>
#include "ids.h"

namespace {
constexpr LANGID language=0x0804;
constexpr wchar_t displayName[]=L"代码手敲练习";
constexpr wchar_t names[][25]={L"PracticeTipLive.dll",L"NOTICE.md",L"LICENSE.txt"};
wchar_t previous[MAX_PATH]={},original[MAX_PATH]={};
wchar_t folder[MAX_PATH]={},paths[3][MAX_PATH]={},classKey[120]={},inproc[150]={},profileKey[140]={},tip[100]={};
ITfInputProcessorProfiles* profiles=nullptr;
ITfCategoryMgr* categories=nullptr;
#include "obj/assets.inc"
const BYTE* const resources[3]={data0,data1,data2};
constexpr DWORD sizes[3]={sizeof(data0),sizeof(data1),sizeof(data2)};
int prepare(){
    PWSTR base=nullptr;
    if(FAILED(SHGetKnownFolderPath(FOLDERID_ProgramFiles,0,nullptr,&base)))return 10;
    if(wcslen(base)>MAX_PATH-60){CoTaskMemFree(base);return 11;}
    swprintf(folder,MAX_PATH,L"%ls\\CodePracticeTip",base);CoTaskMemFree(base);
    swprintf(previous,MAX_PATH,L"%ls\\PracticeTipInline.dll",folder);
    swprintf(original,MAX_PATH,L"%ls\\PracticeTip.dll",folder);
    for(int i=0;i<3;i++){
        swprintf(paths[i],MAX_PATH,L"%ls\\%ls",folder,names[i]);
        if(!sizes[i])return 13;
    }
    if(sizes[0]<10000||resources[0][0]!='M'||resources[0][1]!='Z')return 14;
    wchar_t cls[40]={},guid[40]={};
    StringFromGUID2(ServiceID,cls,40);StringFromGUID2(ProfileID,guid,40);
    swprintf(classKey,120,L"SOFTWARE\\Classes\\CLSID\\%ls",cls);
    swprintf(inproc,150,L"%ls\\InprocServer32",classKey);
    swprintf(profileKey,140,L"SOFTWARE\\Microsoft\\CTF\\TIP\\%ls",cls);
    swprintf(tip,100,L"0x0804:%ls%ls",cls,guid);
    if(FAILED(CoCreateInstance(CLSID_TF_InputProcessorProfiles,nullptr,CLSCTX_INPROC_SERVER,
                    IID_ITfInputProcessorProfiles,(void**)&profiles)))return 15;
    if(FAILED(CoCreateInstance(CLSID_TF_CategoryMgr,nullptr,CLSCTX_INPROC_SERVER,
                    IID_ITfCategoryMgr,(void**)&categories)))return 16;
    return 0;
}
bool exists(const wchar_t* key){
    HKEY handle=nullptr;
    auto err=RegOpenKeyExW(HKEY_LOCAL_MACHINE,key,0,KEY_READ,&handle);
    if(handle)RegCloseKey(handle);
    return err!=ERROR_FILE_NOT_FOUND&&err!=ERROR_PATH_NOT_FOUND;
}
bool fresh(){
    return GetFileAttributesW(folder)==INVALID_FILE_ATTRIBUTES&&!exists(classKey)&&!exists(profileKey);
}
bool sameFile(int i){
    DWORD a=GetFileAttributesW(paths[i]);
    if(a==INVALID_FILE_ATTRIBUTES||(a&FILE_ATTRIBUTE_REPARSE_POINT))return false;
    auto h=CreateFileW(paths[i],GENERIC_READ,FILE_SHARE_READ|FILE_SHARE_DELETE,nullptr,OPEN_EXISTING,0,nullptr);
    if(h==INVALID_HANDLE_VALUE)return false;
    LARGE_INTEGER actual{};
    bool same=GetFileSizeEx(h,&actual)&&actual.QuadPart==sizes[i];
    BYTE buf[8192];
    for(DWORD offset=0;same&&offset<sizes[i];){
        DWORD want=sizes[i]-offset,got=0;
        if(want>sizeof(buf))want=sizeof(buf);
        same=ReadFile(h,buf,want,&got,nullptr)&&got==want&&memcmp(buf,resources[i]+offset,want)==0;
        offset+=want;
    }
    CloseHandle(h);return same;
}
bool ours(){
    DWORD a=GetFileAttributesW(folder);
    if(a==INVALID_FILE_ATTRIBUTES||(a&FILE_ATTRIBUTE_REPARSE_POINT))return false;
    wchar_t dll[MAX_PATH]={};DWORD n=sizeof(dll);
    if(RegGetValueW(HKEY_LOCAL_MACHINE,inproc,nullptr,RRF_RT_REG_SZ,nullptr,dll,&n)!=ERROR_SUCCESS
       ||_wcsicmp(dll,paths[0]))return false;
    return sameFile(0)&&sameFile(1)&&sameFile(2);
}
int user(bool enable){
    if(!ours())return 50;
    HMODULE input=LoadLibraryExW(L"input.dll",nullptr,LOAD_LIBRARY_SEARCH_SYSTEM32);
    if(!input)return 51;
    using Install=BOOL(WINAPI*)(const wchar_t*,DWORD);
    auto address=GetProcAddress(input,"InstallLayoutOrTip");
    Install fn=nullptr;
    static_assert(sizeof(fn)==sizeof(address));
    memcpy(&fn,&address,sizeof(fn));
    // No default or clean-install flags. Touch exactly this one language profile.
    bool ok=fn&&fn(tip,enable?0:1);
    FreeLibrary(input);
    if(!ok)return 52;
    if(FAILED(profiles->EnableLanguageProfile(ServiceID,language,ProfileID,enable)))return 53;
    BOOL active=FALSE;
    HRESULT hr=profiles->IsEnabledLanguageProfile(ServiceID,language,ProfileID,&active);
    return SUCCEEDED(hr)&&!!active==enable?0:54;
}
bool put(HKEY key,const wchar_t* name,const wchar_t* str){
    return RegSetValueExW(key,name,0,REG_SZ,(const BYTE*)str,(DWORD)((wcslen(str)+1)*sizeof(wchar_t)))==ERROR_SUCCESS;
}
bool priorRelease(const wchar_t* path){
    // Only known local releases are eligible for upgrade, rollback or removal.
    static const BYTE first[32]={0x17,0x51,0xf0,0xf8,0x19,0x3f,0x62,0xcb,0x72,0xf1,0xd9,0x2f,0xcc,0x37,0x12,0x0b,
        0x24,0x98,0xa2,0xd9,0x29,0xa5,0x9c,0x91,0x55,0x0e,0x45,0x2c,0x14,0x26,0xa0,0xde};
    static const BYTE second[32]={0x99,0x0e,0x1e,0xc0,0x16,0x5a,0xa3,0xcd,0x26,0x20,0x1b,0xb0,0x36,0xc2,0xdb,0x1e,
        0x1d,0xcd,0xa8,0xb7,0x6b,0x96,0x64,0xf3,0x9c,0xd0,0x03,0xe5,0xa9,0xe4,0xd2,0xd9};
    if(path!=original&&path!=previous)return false;
    const BYTE* hash=path==original?first:second;
    const DWORD length=path==original?780288:781824;
    if((GetFileAttributesW(folder)|GetFileAttributesW(path))&FILE_ATTRIBUTE_REPARSE_POINT)return false;
    auto file=CreateFileW(path,GENERIC_READ,FILE_SHARE_READ|FILE_SHARE_DELETE,nullptr,OPEN_EXISTING,0,nullptr);
    if(file==INVALID_HANDLE_VALUE)return false;
    LARGE_INTEGER size{};
    bool ok=GetFileSizeEx(file,&size)&&size.QuadPart==length;
    BYTE *buf=ok?(BYTE*)HeapAlloc(GetProcessHeap(),0,length):nullptr;
    DWORD n=0;BYTE digest[32]={};
    ok=ok&&buf&&ReadFile(file,buf,length,&n,nullptr)&&n==length;
    CloseHandle(file);
    BCRYPT_ALG_HANDLE alg=nullptr;
    ok=ok&&BCryptOpenAlgorithmProvider(&alg,BCRYPT_SHA256_ALGORITHM,nullptr,0)==0&&
        BCryptHash(alg,nullptr,0,buf,n,digest,32)==0&&!memcmp(digest,hash,32);
    if(alg)BCryptCloseAlgorithmProvider(alg,0);
    if(buf)HeapFree(GetProcessHeap(),0,buf);
    return ok;
}
[[maybe_unused]] int upgrade(bool rollback,bool dry){
    if(!priorRelease(previous)||!sameFile(1)||!sameFile(2)||!exists(profileKey))return 61;
    wchar_t value[MAX_PATH]={};DWORD n=sizeof(value);
    if(RegGetValueW(HKEY_LOCAL_MACHINE,inproc,nullptr,RRF_RT_REG_SZ,nullptr,value,&n)!=ERROR_SUCCESS||
       _wcsicmp(value,rollback?paths[0]:previous))return 62;
    bool haveNew=GetFileAttributesW(paths[0])!=INVALID_FILE_ATTRIBUTES;
    if((rollback||haveNew)&&!sameFile(0))return 63;
    if(dry)return 0;
    if(!haveNew){
        auto f=CreateFileW(paths[0],GENERIC_WRITE,0,nullptr,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,nullptr);
        if(f==INVALID_HANDLE_VALUE)return 64;
        DWORD bytes=0;
        bool ok=WriteFile(f,resources[0],sizes[0],&bytes,nullptr)&&bytes==sizes[0];
        CloseHandle(f);
        if(!ok||!sameFile(0)){DeleteFileW(paths[0]);return 65;}
    }
    HKEY key=nullptr;
    if(RegOpenKeyExW(HKEY_LOCAL_MACHINE,inproc,0,KEY_SET_VALUE,&key)!=0)return 66;
    bool ok=put(key,nullptr,rollback?previous:paths[0]);
    RegCloseKey(key);
    return ok?0:67;
}
bool deleteClass(){
    // No recursive registry deletion. Only the two keys created by this installer.
    if(exists(inproc)&&RegDeleteKeyW(HKEY_LOCAL_MACHINE,inproc)!=ERROR_SUCCESS)return false;
    if(exists(classKey)&&RegDeleteKeyW(HKEY_LOCAL_MACHINE,classKey)!=ERROR_SUCCESS)return false;
    return true;
}
int install(){
    if(!fresh())return 20;
    if(!CreateDirectoryW(folder,nullptr))return 21;
    int created=0,err=0;
    bool ownClass=false,profile=false,category=false;
    do{
        for(int i=0;i<3;i++){
            auto h=CreateFileW(paths[i],GENERIC_WRITE,0,nullptr,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,nullptr);
            if(h==INVALID_HANDLE_VALUE){err=22;break;}
            ++created;
            DWORD bytes=0;
            bool ok=WriteFile(h,resources[i],sizes[i],&bytes,nullptr)&&bytes==sizes[i];
            CloseHandle(h);
            if(!ok||!sameFile(i)){err=23;break;}
        }
        if(err)break;
        HKEY key=nullptr;DWORD disposition=0;
        if(RegCreateKeyExW(HKEY_LOCAL_MACHINE,classKey,0,nullptr,0,KEY_WRITE,nullptr,&key,&disposition)!=0){err=24;break;}
        ownClass=disposition==REG_CREATED_NEW_KEY;
        bool ok=ownClass&&put(key,nullptr,displayName);
        RegCloseKey(key);
        if(!ok){err=25;break;}
        if(RegCreateKeyExW(HKEY_LOCAL_MACHINE,inproc,0,nullptr,0,KEY_WRITE,nullptr,&key,nullptr)!=0){err=26;break;}
        ok=put(key,nullptr,paths[0])&&put(key,L"ThreadingModel",L"Apartment");
        RegCloseKey(key);
        if(!ok){err=27;break;}
        if(FAILED(profiles->Register(ServiceID))){err=28;break;}
        profile=true;
        if(FAILED(profiles->AddLanguageProfile(ServiceID,language,ProfileID,displayName,ARRAYSIZE(displayName)-1,
                   paths[0],(ULONG)wcslen(paths[0]),0))){err=29;break;}
        if(FAILED(categories->RegisterCategory(ServiceID,GUID_TFCAT_TIP_KEYBOARD,ServiceID))){err=30;break;}
        category=true;
        if(!ours()||!exists(profileKey)){err=31;break;}
        return 0;
    }while(false);
    if(category)categories->UnregisterCategory(ServiceID,GUID_TFCAT_TIP_KEYBOARD,ServiceID);
    if(profile)profiles->Unregister(ServiceID);
    if(ownClass)deleteClass();
    for(int i=0;i<created;i++)DeleteFileW(paths[i]);
    RemoveDirectoryW(folder);
    return err;
}
int remove(){
    if(!ours())return 40;
    if(FAILED(categories->UnregisterCategory(ServiceID,GUID_TFCAT_TIP_KEYBOARD,ServiceID)))return 41;
    if(FAILED(profiles->Unregister(ServiceID)))return 42;
    if(!deleteClass())return 43;
    int code=0;
    const wchar_t* prior[]={previous,original};
    for(auto file:prior){
        if(priorRelease(file)&&!DeleteFileW(file)){
            if(!MoveFileExW(file,nullptr,MOVEFILE_DELAY_UNTIL_REBOOT))return 44;
            code=46;
        }
    }
    for(int i=0;i<3;i++){
        if(!DeleteFileW(paths[i])){
            // Only known, verified payloads may be scheduled for deletion.
            if(!MoveFileExW(paths[i],nullptr,MOVEFILE_DELAY_UNTIL_REBOOT))return 44;
            code=46;
        }
    }
    if(!RemoveDirectoryW(folder)&&!code)return 45;
    return code;
}
int status(){
    BOOL enabled=FALSE;
    bool exact=ours(),registered=exists(profileKey);
    ITfInputProcessorProfileMgr* info=nullptr;
    TF_INPUTPROCESSORPROFILE found{};
    HRESULT hr=profiles->QueryInterface(IID_ITfInputProcessorProfileMgr,(void**)&info);
    if(SUCCEEDED(hr)){
        hr=info->GetProfile(TF_PROFILETYPE_INPUTPROCESSOR,language,ServiceID,ProfileID,nullptr,&found);
        info->Release();
    }
    bool valid=hr==S_OK&&found.clsid==ServiceID&&found.guidProfile==ProfileID&&
        found.langid==language&&found.catid==GUID_TFCAT_TIP_KEYBOARD;
    if(valid)profiles->IsEnabledLanguageProfile(ServiceID,language,ProfileID,&enabled);
    printf("fresh=%d filesAndClass=%d tsf=%d profile=%d enabled=%d flags=%lu query=0x%08lX payloadBytes=%lu\n",
            fresh(),exact,registered,valid,enabled,found.dwFlags,(DWORD)hr,sizes[0]);
    return exact&&registered&&valid&&enabled?0:(fresh()?2:3);
}
}
#ifndef PRACTICE_GUI
int main(int argc,char** argv){
    SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32);
    if(argc!=2){puts("PracticeSetup --check | --check-upgrade | --upgrade | --rollback | --status | --install | --enable | --disable | --remove");return 1;}
    if(FAILED(CoInitializeEx(nullptr,COINIT_APARTMENTTHREADED)))return 4;
    int rc=prepare();
    if(!rc){
        if(!strcmp(argv[1],"--check")){status();rc=fresh()?0:20;}
        else if(!strcmp(argv[1],"--status"))rc=status();
        else if(!strcmp(argv[1],"--install"))rc=install();
        else if(!strcmp(argv[1],"--check-upgrade"))rc=upgrade(false,true);
        else if(!strcmp(argv[1],"--upgrade"))rc=upgrade(false,false);
        else if(!strcmp(argv[1],"--rollback"))rc=upgrade(true,false);
        else if(!strcmp(argv[1],"--remove"))rc=remove();
        else if(!strcmp(argv[1],"--enable"))rc=user(true);
        else if(!strcmp(argv[1],"--disable"))rc=user(false);
        else rc=1;
    }
    if(categories)categories->Release();
    if(profiles)profiles->Release();
    CoUninitialize();
    printf("result=%d\n",rc);
    return rc;
}
#else
#include <shellapi.h>
static int runElevated(const wchar_t* action){
    wchar_t file[MAX_PATH]={};
    DWORD n=GetModuleFileNameW(nullptr,file,MAX_PATH);
    if(!n||n>=MAX_PATH)return 71;
    SHELLEXECUTEINFOW job{};
    job.cbSize=sizeof(job);
    job.fMask=SEE_MASK_NOCLOSEPROCESS;
    job.lpVerb=L"runas";job.lpFile=file;job.lpParameters=action;job.nShow=SW_HIDE;
    if(!ShellExecuteExW(&job))return GetLastError()==ERROR_CANCELLED?72:73;
    WaitForSingleObject(job.hProcess,INFINITE);
    DWORD result=74;
    GetExitCodeProcess(job.hProcess,&result);CloseHandle(job.hProcess);
    return (int)result;
}
static int dialog(){
    const wchar_t* caption=L"代码手敲练习 · 输入法管理";
    bool installed=ours();
    if(!installed&&upgrade(false,true)==0){
        if(MessageBoxW(nullptr,L"已安装行内灰字版。升级为支持整段预览和千问练习的输入法？\n\n保留旧版文件和其他输入法。仅替换本组件的版本指向。请先保存当前编辑内容。",caption,
            MB_YESNO|MB_DEFBUTTON2|MB_ICONQUESTION)!=IDYES)return 0;
        const int code=runElevated(L"--confirmed-upgrade");
        if(code==72)return 0;
        if(code==0&&ours())MessageBoxW(nullptr,L"升级完成。请保存后重新打开练习程序和记事本。",caption,MB_OK|MB_ICONINFORMATION);
        else MessageBoxW(nullptr,L"未能验证升级。请使用自带的「输入法练习」窗口。",caption,MB_OK|MB_ICONWARNING);
        return code;
    }
    if(!installed&&!fresh()){
        MessageBoxW(nullptr,L"检测到其他版本或不完整的安装。未改动系统文件。",caption,MB_OK|MB_ICONWARNING);
        return 20;
    }
    auto message=installed?
        L"已安装千问练习版。要卸载“代码手敲练习”输入法吗？\n\n请先切回常用输入法并保存练习。卸载只移除本组件及其注册，保留所有练习文件。":
        L"安装“代码手敲练习”输入法？\n\n将在 Program Files 下安装 x64 文本服务，并添加简体中文输入配置。不会设为默认输入法。";
    if(MessageBoxW(nullptr,message,caption,MB_YESNO|MB_DEFBUTTON2|MB_ICONQUESTION)!=IDYES)return 0;
    int code=runElevated(installed?L"--confirmed-remove":L"--confirmed-install");
    const wchar_t *result=nullptr;
    if(code==72)return 0;
    if(code==0&&!installed){
        int enabled=user(true);
        result=enabled==0||status()==0?L"安装完成。在简体中文键盘列表中选择“代码手敲练习”。":
            L"文件已安装。请在 Windows 的简体中文语言选项中添加“代码手敲练习”键盘。";
    }else if(installed&&(code==0||code==46)){
        result=code==46?L"输入法已注销。仍在使用的文件将在重启后移除。":L"输入法已卸载。请重新打开需要使用的编辑器。";
    }
    if(result)MessageBoxW(nullptr,result,caption,MB_OK|MB_ICONINFORMATION);
    else{
        wchar_t error[160]={};
        swprintf(error,160,L"未完成操作，错误码 %d。请查看使用说明。",code);
        MessageBoxW(nullptr,error,caption,MB_OK|MB_ICONWARNING);
    }
    return code;
}
int WINAPI WinMain(HINSTANCE,HINSTANCE,char* command,int){
    SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32);
    if(FAILED(CoInitializeEx(nullptr,COINIT_APARTMENTTHREADED)))return 4;
    int rc=prepare();
    if(!rc){
        if(!*command)rc=dialog();
        else if(!strcmp(command,"--status"))rc=status();
        else if(!strcmp(command,"--check-upgrade"))rc=upgrade(false,true);
        else if(!strcmp(command,"--confirmed-upgrade"))rc=upgrade(false,false);
        else if(!strcmp(command,"--confirmed-install"))rc=install();
        else if(!strcmp(command,"--confirmed-remove")){
            if(!ours())rc=40;
            else{user(false);rc=remove();}
        }else rc=1;
    }
    if(categories)categories->Release();
    if(profiles)profiles->Release();
    CoUninitialize();
    return rc;
}
#endif
