#include "api.h"
#include "live.h"

class Service;
static thread_local Service *current=nullptr;
static thread_local HWND owner=nullptr;
static thread_local const Lesson *lesson=nullptr;
static thread_local Snapshot state{};
static thread_local bool enabled=false;
static HMODULE module;
namespace candidate {
    static bool supported();
    static HRESULT start();
    static void stop();
    static void conceal();
    static const Lesson* target(HWND,HWND);
}
static thread_local bool desktop=false;
static thread_local HWND control=nullptr;

static bool permitted(){
    return owner && enabled && lesson && IsWindow(owner)
        && GetForegroundWindow()==owner && GetAncestor(GetFocus(),GA_ROOT)==owner
        && (!desktop||(control==GetFocus()&&candidate::target(owner,control)==lesson));
}
static void clear(State why,HRESULT code=S_OK){
    state.caret={};
    state.hint={why,0,{},{}};
    state.last=code;
    state.changes++;
}
struct Sink {
    Ref<ITfSource> source;
    DWORD cookie=TF_INVALID_COOKIE;
    void stop(){
        DWORD old=cookie;cookie=TF_INVALID_COOKIE;
        if(source&&old!=TF_INVALID_COOKIE)source->UnadviseSink(old);
        source.reset();
    }
    HRESULT start(IUnknown* obj,REFIID id,IUnknown* sink){
        stop();
        HRESULT hr=obj->QueryInterface(IID_ITfSource,source.out());
        if(FAILED(hr))return hr;
        return source->AdviseSink(id,sink,&cookie);
    }
    ~Sink(){stop();}
};

// Each request holds the context that issued it. Focus changes invalidate
// older requests even when TSF delivers them after returning to the same box.
class ReadRequest final:public ITfEditSession,public ComObject {
    Service* service;
    Ref<ITfContext> context;
    ULONG generation;
public:
    ReadRequest(Service*,ITfContext*,ULONG);
    ~ReadRequest();
    REFCOUNT
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID id,void** out)override{
        if(!out)return E_POINTER;
        *out=nullptr;
        if(id!=IID_IUnknown&&id!=IID_ITfEditSession)return E_NOINTERFACE;
        *out=static_cast<ITfEditSession*>(this);AddRef();return S_OK;
    }
    HRESULT STDMETHODCALLTYPE DoEditSession(TfEditCookie)override;
};

class Service final:public TipEx,public ITfThreadMgrEventSink,public ITfThreadFocusSink,
                     public ITfTextEditSink,public LayoutSink,public ComObject {
    Ref<ITfThreadMgr> manager;
    Ref<ITfContext> context;
    TfClientId client=0;
    Sink documents,focus,edits,layout;
    ULONG epoch=0;
    bool pending=false,dirty=true;
    friend class ReadRequest;
public:
    REFCOUNT
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID id,void** out)override{
        if(!out)return E_POINTER;
        *out=nullptr;
        if(id==IID_IUnknown||id==IID_ITfTextInputProcessor||id==ExID)*out=static_cast<TipEx*>(this);
        else if(id==IID_ITfThreadMgrEventSink)*out=static_cast<ITfThreadMgrEventSink*>(this);
        else if(id==IID_ITfThreadFocusSink)*out=static_cast<ITfThreadFocusSink*>(this);
        else if(id==IID_ITfTextEditSink)*out=static_cast<ITfTextEditSink*>(this);
        else if(id==LayoutID)*out=static_cast<LayoutSink*>(this);
        else return E_NOINTERFACE;
        AddRef();return S_OK;
    }
    HRESULT STDMETHODCALLTYPE Activate(ITfThreadMgr* mgr,TfClientId cid)override{
        return ActivateEx(mgr,cid,0);
    }
    HRESULT STDMETHODCALLTYPE ActivateEx(ITfThreadMgr* mgr,TfClientId cid,DWORD flags)override{
        if(!mgr)return E_INVALIDARG;
        if(current||manager)return E_UNEXPECTED;
        if(flags&(TF_TMAE_SECUREMODE|TF_TMAE_CONSOLE|TF_TMAE_UIELEMENTENABLEDONLY))return E_ACCESSDENIED;
        if(owner&&GetWindowThreadProcessId(owner,nullptr)!=GetCurrentThreadId())return E_ACCESSDENIED;
        if(!owner&&!candidate::supported())return E_ACCESSDENIED;
        manager.reset(mgr);client=cid;
        HRESULT hr=documents.start(mgr,IID_ITfThreadMgrEventSink,static_cast<ITfThreadMgrEventSink*>(this));
        if(SUCCEEDED(hr))hr=focus.start(mgr,IID_ITfThreadFocusSink,static_cast<ITfThreadFocusSink*>(this));
        if(FAILED(hr)){documents.stop();focus.stop();manager.reset();return hr;}
        current=this;
        desktop=!owner;
        if(desktop){
            state=Snapshot{};
            hr=candidate::start();
            if(FAILED(hr)){Deactivate();return hr;}
            state.mode=3;
        }
        ++state.activationCount;
        dirty=true;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE Deactivate()override{
        if(current!=this)return S_FALSE;
        current=nullptr;
        if(desktop){candidate::stop();desktop=false;}
        ++state.deactivationCount;
        unbind();
        documents.stop();focus.stop();
        manager.reset();client=0;
        return S_OK;
    }
    void unbind(){
        ++epoch;pending=false;dirty=true;
        edits.stop();layout.stop();context.reset();clear(Away);
    }
    void invalidate(){++epoch;pending=false;dirty=true;clear(Away);if(desktop)candidate::conceal();}
    HRESULT STDMETHODCALLTYPE OnInitDocumentMgr(ITfDocumentMgr*)override{return S_OK;}
    HRESULT STDMETHODCALLTYPE OnUninitDocumentMgr(ITfDocumentMgr*)override{return S_OK;}
    HRESULT STDMETHODCALLTYPE OnSetFocus(ITfDocumentMgr*,ITfDocumentMgr*)override{invalidate();return S_OK;}
    HRESULT STDMETHODCALLTYPE OnPushContext(ITfContext*)override{invalidate();return S_OK;}
    HRESULT STDMETHODCALLTYPE OnPopContext(ITfContext*)override{invalidate();return S_OK;}
    HRESULT STDMETHODCALLTYPE OnSetThreadFocus()override{invalidate();return S_OK;}
    HRESULT STDMETHODCALLTYPE OnKillThreadFocus()override{invalidate();return S_OK;}
    HRESULT STDMETHODCALLTYPE OnLayoutChange(ITfContext* c,int code,ITfContextView*)override{
        if(c==context.p){state.layouts++;dirty=true;if(code==2)invalidate();}
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE OnEndEdit(ITfContext* c,TfEditCookie,ITfEditRecord*)override{
        if(c==context.p){++state.events;dirty=true;}
        return S_OK;
    }

    // Called on the editor's STA after notifications return, never under
    // a document write lock. No key hooks, keystroke sinks or document writes.
    void refresh(bool force){
        if(!permitted()){
            if(context)unbind();
            if(!enabled&&state.hint.state!=Paused)clear(Paused);
            return;
        }
        if(!force&&!dirty&&context)return;
        Ref<ITfDocumentMgr> doc;
        Ref<ITfContext> top;
        HRESULT hr=manager->GetFocus(&doc.p);
        if(SUCCEEDED(hr)&&doc)hr=doc->GetTop(&top.p);
        if(!top||FAILED(hr)){unbind();clear(Away,hr);return;}
        if(top.p!=context.p){
            unbind();
            context.reset(top.p);
            edits.start(top.p,IID_ITfTextEditSink,static_cast<ITfTextEditSink*>(this));
            layout.start(top.p,LayoutID,static_cast<LayoutSink*>(this));
        }
        if(pending)return;
        auto r=new ReadRequest(this,context.p,epoch);
        if(!r){clear(Failed,E_OUTOFMEMORY);return;}
        pending=true;dirty=false;
        HRESULT session=E_FAIL;
        hr=context->RequestEditSession(client,r,TF_ES_READ|TF_ES_ASYNCDONTCARE,&session);
        r->Release();
        if(FAILED(hr)||FAILED(session)){pending=false;clear(Failed,FAILED(hr)?hr:session);}
    }

    HRESULT inspect(ITfContext* c,TfEditCookie cookie,ULONG token){
        if(!permitted()||current!=this||token!=epoch)return S_OK;
        ++state.sessions;
        TF_SELECTION selection{};
        ULONG n=0;
        HRESULT hr=c->GetSelection(cookie,TF_DEFAULT_SELECTION,1,&selection,&n);
        Ref<ITfRange> caret;caret.p=selection.range;
        if(FAILED(hr)||n!=1||!caret){clear(Failed,hr);return S_OK;}
        BOOL empty=FALSE;
        hr=caret->IsEmpty(cookie,&empty);
        if(FAILED(hr)||!empty||selection.style.fInterimChar){clear(Selected,hr);return S_OK;}
        Ref<ITfContextView> view;
        RECT bounds{};BOOL clipped=FALSE;
        hr=c->GetActiveView(&view.p);
        if(desktop&&view){
            HWND w=nullptr;
            if(SUCCEEDED(view->GetWnd(&w))&&w&&w!=control&&w!=owner){clear(Away);return S_OK;}
        }
        if(SUCCEEDED(hr)&&view)hr=view->GetTextExt(cookie,caret.p,&bounds,&clipped);
        if(FAILED(hr)||clipped||bounds.bottom<=bounds.top){clear(NoLayout,hr);return S_OK;}
        // RichEdit can disagree with GetEnd about the final insertion point.
        // Check whether a clone can actually advance, without reading any suffix.
        Ref<ITfRange> test;
        hr=caret->Clone(&test.p);
        LONG following=0;
        if(SUCCEEDED(hr)&&test)hr=test->ShiftEnd(cookie,1,&following,nullptr);
        if(FAILED(hr)||!test){clear(Failed,hr);return S_OK;}
        if(following!=0){clear(NotAtEnd);return S_OK;}
        Ref<ITfRange> before;
        hr=caret->Clone(&before.p);
        LONG shifted=0;
        // TSF may use CRLF for every line, even though the answer uses LF.
        constexpr LONG limit=8192+180+2;
        if(SUCCEEDED(hr)&&before)hr=before->ShiftStart(cookie,-limit,&shifted,nullptr);
        if(FAILED(hr)||!before||shifted<=-limit){clear(OutOfRange,hr);return S_OK;}
        wchar_t text[limit]={};
        ULONG used=0;
        hr=before->GetText(cookie,0,text,limit,&used);
        if(SUCCEEDED(hr)&&used<limit&&token==epoch&&current==this&&permitted()){
            bool inComment=false;
            if(!wcscmp(lesson->language,L"python")&&wmemchr(text,L'#',used))
                used=pythonPrefix(text,used,inComment);
            state.hint=inComment?Hint{Paused,1,{},{}}:match(*lesson,text,used);
            state.caret=bounds;state.last=hr;++state.changes;
        }else clear(Failed,hr);
        SecureZeroMemory(text,sizeof(text));
        return S_OK;
    }
};
ReadRequest::ReadRequest(Service* s,ITfContext* c,ULONG token):service(s),generation(token){
    service->AddRef();context.reset(c);
}
ReadRequest::~ReadRequest(){service->Release();}
HRESULT ReadRequest::DoEditSession(TfEditCookie ec){
    if(current!=service||generation!=service->epoch||context.p!=service->context.p)return S_OK;
    service->pending=false;
    return service->inspect(context.p,ec,generation);
}

class Factory final:public IClassFactory,public ComObject {
public:
    REFCOUNT
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID id,void** out)override{
        if(!out)return E_POINTER;
        *out=nullptr;
        if(id!=IID_IUnknown&&id!=IID_IClassFactory)return E_NOINTERFACE;
        *out=static_cast<IClassFactory*>(this);AddRef();return S_OK;
    }
    HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* outer,REFIID id,void** out)override{
        if(!out)return E_POINTER;
        *out=nullptr;
        if(outer)return CLASS_E_NOAGGREGATION;
        auto s=new Service;
        if(!s)return E_OUTOFMEMORY;
        HRESULT hr=s->QueryInterface(id,out);s->Release();return hr;
    }
    HRESULT STDMETHODCALLTYPE LockServer(BOOL lock)override{
        if(lock)InterlockedIncrement(&locks);else InterlockedDecrement(&locks);
        return S_OK;
    }
};
STDAPI DllGetClassObject(REFCLSID id,REFIID iid,void** out){
    if(!out)return E_POINTER;
    *out=nullptr;
    if(id!=ServiceID)return CLASS_E_CLASSNOTAVAILABLE;
    auto f=new Factory;
    if(!f)return E_OUTOFMEMORY;
    HRESULT hr=f->QueryInterface(iid,out);f->Release();return hr;
}
STDAPI DllCanUnloadNow(){return objects==0&&locks==0?S_OK:S_FALSE;}
BOOL WINAPI DllMain(HINSTANCE h,DWORD reason,LPVOID){
    if(reason==DLL_PROCESS_ATTACH)module=h;
    return TRUE;
}
#include "candidate.h"
#include "local.h"


// No C++ runtime is linked. Invalid pure virtual dispatch is a programming error.
extern "C" void __cxa_pure_virtual(){__builtin_trap();}
