// Scoped host for testing a COM text service without any system registration.
// No COM registry entries, language-list changes, or session-wide activation.
namespace local {
constexpr DWORD RegisterLocal=4, UnregisterLocal=4;
constexpr DWORD ActivateProcess=0x10000000;
struct Host {
    ITfThreadMgr* manager=nullptr;
    ITfInputProcessorProfileMgr* profiles=nullptr;
    ITfTextInputProcessor* manual=nullptr;
    HANDLE manifest=INVALID_HANDLE_VALUE;
    LANGID language=0;
    TfClientId client=0;
    bool registered=false,activated=false,started=false;
};
static thread_local Host host{};
static thread_local live::Wire customData{};
static thread_local Lesson customLesson{};
struct UseManifest {
    ULONG_PTR cookie=0;
    UseManifest(){
        if(host.manifest!=INVALID_HANDLE_VALUE)ActivateActCtx(host.manifest,&cookie);
    }
    ~UseManifest(){if(cookie)DeactivateActCtx(0,cookie);}
};
static HRESULT prepare(){
    wchar_t path[MAX_PATH]={};
    DWORD n=GetModuleFileNameW(module,path,MAX_PATH);
    if(n==0||n>=MAX_PATH-6)return HRESULT_FROM_WIN32(ERROR_BAD_PATHNAME);
    auto dot=wcsrchr(path,L'.');
    if(!dot)return E_FAIL;
    wcscpy(dot,L".manifest");
    ACTCTXW ctx{};
    ctx.cbSize=sizeof(ctx);ctx.lpSource=path;
    host.manifest=CreateActCtxW(&ctx);
    if(host.manifest==INVALID_HANDLE_VALUE)return HRESULT_FROM_WIN32(GetLastError());
    HRESULT hr=TF_GetThreadMgr(&host.manager);
    if(FAILED(hr)||!host.manager)hr=TF_CreateThreadMgr(&host.manager);
    if(FAILED(hr)||!host.manager)return FAILED(hr)?hr:E_FAIL;
    hr=host.manager->Activate(&host.client);
    host.started=SUCCEEDED(hr);
    return hr;
}
static void unregisterProfile(){
    if(!host.profiles)return;
    if(host.activated){
        host.profiles->DeactivateProfile(TF_PROFILETYPE_INPUTPROCESSOR,host.language,ServiceID,ProfileID,nullptr,ActivateProcess);
        host.activated=false;
    }
    if(host.registered){
        state.cleanup=host.profiles->UnregisterProfile(ServiceID,host.language,ProfileID,UnregisterLocal);
        host.registered=false;
    }
    host.profiles->Release();host.profiles=nullptr;
}
static void tryProfile(){
    auto &p=host.profiles;
    HRESULT hr=CoCreateInstance(CLSID_TF_InputProcessorProfiles,nullptr,CLSCTX_INPROC_SERVER,
                       IID_ITfInputProcessorProfileMgr,reinterpret_cast<void**>(&p));
    if(FAILED(hr)){state.registration=hr;return;}
    host.language=LOWORD(reinterpret_cast<ULONG_PTR>(GetKeyboardLayout(0)));
    constexpr wchar_t name[]=L"Code Practice (local)";
    state.registration=p->RegisterProfile(ServiceID,host.language,ProfileID,name,ARRAYSIZE(name)-1,
                                           L"",0,0,nullptr,0,TRUE,RegisterLocal);
    if(FAILED(state.registration))return;
    host.registered=true;
    state.activation=p->ActivateProfile(TF_PROFILETYPE_INPUTPROCESSOR,host.language,ServiceID,ProfileID,nullptr,ActivateProcess);
    host.activated=SUCCEEDED(state.activation);
}
static void stop(){
    enabled=false;
    if(host.manual){
        host.manual->Deactivate();host.manual->Release();host.manual=nullptr;
    }
    unregisterProfile();
    if(current)current->Deactivate();
    if(host.started)host.manager->Deactivate();
    if(host.manager)host.manager->Release();
    if(host.manifest!=INVALID_HANDLE_VALUE)ReleaseActCtx(host.manifest);
    host=Host{};owner=nullptr;lesson=nullptr;state.mode=0;clear(Idle);
    SecureZeroMemory(&customData,sizeof(customData));
}
}

EXPORT PracticeStart(HWND window,int id,int language,int profile){
    using namespace local;
    if(owner)return HRESULT_FROM_WIN32(ERROR_ALREADY_INITIALIZED);
    if(!window||GetWindowThreadProcessId(window,nullptr)!=GetCurrentThreadId()||
       GetAncestor(window,GA_ROOT)!=window)return E_INVALIDARG;
    lesson=findLesson(id,language);
    if(!lesson)return E_INVALIDARG;
    owner=window;enabled=true;state=Snapshot{};
    HRESULT hr=prepare();
    if(SUCCEEDED(hr)){
        UseManifest m;
        if(!m.cookie)hr=HRESULT_FROM_WIN32(GetLastError());
        else{
            if(profile)tryProfile();
            if(current&&host.activated)state.mode=1;
            else {
                unregisterProfile();
                hr=CoCreateInstance(ServiceID,nullptr,CLSCTX_INPROC_SERVER,IID_ITfTextInputProcessor,
                                    reinterpret_cast<void**>(&host.manual));
                if(SUCCEEDED(hr)){
                    hr=host.manual->Activate(host.manager,host.client);
                    if(SUCCEEDED(hr))state.mode=2;
                }
            }
        }
    }
    if(FAILED(hr)||!current){stop();return FAILED(hr)?hr:E_FAIL;}
    return S_OK;
}
EXPORT PracticeSelect(int id,int language,int on){
    if(!owner||!current)return E_UNEXPECTED;
    auto next=findLesson(id,language);
    if(!next)return E_INVALIDARG;
    lesson=next;enabled=on!=0;
    SecureZeroMemory(&local::customData,sizeof(local::customData));
    current->invalidate();
    return S_OK;
}
EXPORT PracticeUseAnswer(int language,const wchar_t* code,const wchar_t* idea,int on){
    if(!owner||!current||desktop)return E_UNEXPECTED;
    if(!code||!idea||wcslen(code)>8192||wcslen(idea)>175)return E_INVALIDARG;
    live::Wire copy{};
    copy.epoch=2;copy.format=3;copy.language=language;copy.enabled=!!on;
    wcscpy(copy.code,code);wcscpy(copy.idea,idea);
    if(!live::valid(copy))return E_INVALIDARG;
    current->invalidate();
    local::customData=copy;
    local::customLesson=live::custom(local::customData);
    lesson=&local::customLesson;enabled=on!=0;
    return S_OK;
}
EXPORT PracticePoll(Snapshot* out,int size,int force){
    if(!out||size!=sizeof(Snapshot))return E_INVALIDARG;
    if(current)current->refresh(force!=0);
    *out=state;
    return current?S_OK:S_FALSE;
}
EXPORT PracticeStop(){
    if(!owner)return S_FALSE;
    local::stop();return S_OK;
}
