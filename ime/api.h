#pragma once
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <objbase.h>
#include <msctf.h>
#include "match.h"

// Windows SDK msctf.h items missing from the bundled MinGW headers.
// Cross-checked against Win32Metadata 71.0.45.
#include "ids.h"
constexpr IID ExID={0x6e4e2102,0xf9cd,0x433d,{0xb4,0x96,0x30,0x3c,0xe0,0x3a,0x65,0x07}};
constexpr IID LayoutID={0x2af2d06a,0xdd5b,0x4927,{0xa0,0xb4,0x54,0xf1,0x9c,0x91,0xfa,0xde}};
struct TipEx:ITfTextInputProcessor {
    virtual HRESULT STDMETHODCALLTYPE ActivateEx(ITfThreadMgr*,TfClientId,DWORD)=0;
};
struct LayoutSink:IUnknown {
    virtual HRESULT STDMETHODCALLTYPE OnLayoutChange(ITfContext*,int,ITfContextView*)=0;
};
template<class T> struct Ref {
    T* p=nullptr;
    Ref()=default;
    Ref(const Ref&)=delete;
    Ref& operator=(const Ref&)=delete;
    ~Ref(){reset();}
    void reset(T* q=nullptr){if(q)q->AddRef(); T* before=p;p=q;if(before)before->Release();}
    T* operator->()const{return p;}
    explicit operator bool()const{return p!=nullptr;}
    void** out(){reset();return reinterpret_cast<void**>(&p);}
};
static LONG objects=0,locks=0;
struct ComObject {
    LONG count=1;
    ComObject(){InterlockedIncrement(&objects);}
    ~ComObject(){InterlockedDecrement(&objects);}
    static void* operator new(size_t n)noexcept{return HeapAlloc(GetProcessHeap(),HEAP_ZERO_MEMORY,n);}
    static void operator delete(void* p)noexcept{HeapFree(GetProcessHeap(),0,p);}
};
#define REFCOUNT \
    ULONG STDMETHODCALLTYPE AddRef() override{return InterlockedIncrement(&count);} \
    ULONG STDMETHODCALLTYPE Release() override{LONG n=InterlockedDecrement(&count);if(!n)delete this;return n;}

struct Snapshot {
    int version=1,mode=0,activationCount=0,deactivationCount=0;
    HRESULT registration=E_PENDING,activation=E_PENDING,cleanup=E_PENDING;
    int events=0,layouts=0,sessions=0,changes=0;
    HRESULT last=S_OK;
    RECT caret{};
    Hint hint{};
};
static_assert(sizeof(Snapshot)==872);
#define EXPORT extern "C" __declspec(dllexport) HRESULT WINAPI
