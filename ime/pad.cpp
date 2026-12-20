// Independent Win32 RichEdit sample. No PracticeStart/PracticeRead and no
// direct loading of the text service. Windows resolves the class via COM.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <objbase.h>
#include <msctf.h>
#include <richedit.h>
#include <stdio.h>
#include <wchar.h>
#include <shellapi.h>
#include "ids.h"

namespace {
const wchar_t title[]=L"LeetPractice-1-python.txt - PracticePad";
const wchar_t label[]=L"CodePractice.Candidate.F4B1327C";
HWND frame=nullptr,box=nullptr;
constexpr wchar_t modeProperty[]=L"CodePractice.Whole";
constexpr wchar_t rowsProperty[]=L"CodePractice.VisibleRows";
void toggleFlag(const wchar_t* flag){
    if(GetPropW(frame,flag))RemovePropW(frame,flag);
    else SetPropW(frame,flag,(HANDLE)1);
}
ITfInputProcessorProfileMgr* editorProfiles=nullptr;
LANGID editorLanguage=0;
bool hasSystemVersion(){
    wchar_t dll[MAX_PATH]={};
    DWORD length=sizeof(dll);
    if(RegGetValueW(HKEY_LOCAL_MACHINE,L"SOFTWARE\\Classes\\CLSID\\{F4B1327C-525E-433B-B643-888B23D97162}\\InprocServer32",
       nullptr,RRF_RT_REG_SZ,nullptr,dll,&length)!=ERROR_SUCCESS)return false;
    auto name=wcsrchr(dll,L'\\');
    return name&&!_wcsicmp(name+1,L"PracticeTipLive.dll")&&GetFileAttributesW(dll)!=INVALID_FILE_ATTRIBUTES;
}
HWND candidateWindow();
LRESULT CALLBACK mainProc(HWND w,UINT msg,WPARAM wp,LPARAM lp){
    if(msg==WM_SIZE&&box)MoveWindow(box,18,20,LOWORD(lp)-36,HIWORD(lp)-40,TRUE);
    if(msg==WM_SETFOCUS&&box)SetFocus(box);
    if(msg==WM_ACTIVATE&&LOWORD(wp)!=WA_INACTIVE&&box)PostMessageW(w,WM_APP+1,0,0);
    if(msg==WM_APP+1&&GetForegroundWindow()==w&&box){
        if(GetFocus()!=box)SetFocus(box);
        if(editorProfiles&&!candidateWindow()){
            // Reacquire the editor's process-local service after task changes.
            // Do not switch the input language for any other program.
            editorProfiles->ActivateProfile(TF_PROFILETYPE_INPUTPROCESSOR,editorLanguage,ServiceID,ProfileID,nullptr,0x10000000);
        }
        return 0;
    }
    if(msg==WM_CLOSE){PostQuitMessage(0);return 0;}
    return DefWindowProcW(w,msg,wp,lp);
}
bool pump(int delay){
    ULONGLONG end=GetTickCount64()+delay;
    MSG message{};
    do{
        while(PeekMessageW(&message,nullptr,0,0,PM_REMOVE)){
            if(message.message==WM_QUIT)return false;
            if(message.hwnd==box&&message.message==WM_KEYDOWN&&(message.wParam==VK_F9||message.wParam==VK_F6)){
                if(!(message.lParam&(1UL<<30)))toggleFlag(message.wParam==VK_F9?modeProperty:L"CodePractice.Paused");
                continue;
            }
            TranslateMessage(&message);DispatchMessageW(&message);
        }
        MsgWaitForMultipleObjects(0,nullptr,FALSE,8,QS_ALLINPUT);
    }while(GetTickCount64()<end);
    return true;
}
BOOL CALLBACK findPopup(HWND w,LPARAM param){
    wchar_t cls[80]={};GetClassNameW(w,cls,ARRAYSIZE(cls));
    if(!wcscmp(cls,label)){*reinterpret_cast<HWND*>(param)=w;return FALSE;}
    return TRUE;
}
HWND candidateWindow(){
    HWND result=nullptr;
    EnumThreadWindows(GetCurrentThreadId(),findPopup,reinterpret_cast<LPARAM>(&result));
    return result;
}
void set(const wchar_t *text){
    SetWindowTextW(box,text);
    SendMessageW(box,EM_SETSEL,-1,-1);SendMessageW(box,EM_SCROLLCARET,0,0);
}
int checkFeed(){
    FILE* report=_wfopen(L"feed.csv",L"wb");
    if(!report)return 3;
    int errors=0;
    auto stage=[&](const char* name,int rows,const wchar_t* expected){
        bool ok=false;
        int seen=-1;
        auto wait=GetTickCount64()+2000;
        do{
            pump(65);
            auto win=candidateWindow();
            wchar_t text[80]={};GetWindowTextW(box,text,ARRAYSIZE(text));
            seen=(int)(INT_PTR)GetPropW(win,rowsProperty);
            RECT r{};GetWindowRect(win,&r);
            POINT cursor{};GetCaretPos(&cursor);ClientToScreen(box,&cursor);
            ok=win&&GetFocus()==box&&!wcscmp(text,expected)&&
                (rows>0?(IsWindowVisible(win)&&seen==rows&&labs(r.top-cursor.y)<=3&&
                  (rows>1&&expected[0]?r.left<cursor.x:labs(r.left-cursor.x)<=3)):!IsWindowVisible(win));
        }while(!ok&&GetTickCount64()<wait);
        if(!ok)errors++;
        fprintf(report,"%s,%d,%d,%d\n",name,ok,rows,seen);fflush(report);
    };
    fprintf(report,"step,pass,expectedRows,actualRows\n");
    stage("mapped",2,L"");
    auto checkSetting=[&](const char* name,DWORD expected){
        DWORD current=0xffff;
        bool ok=GetWindowDisplayAffinity(candidateWindow(),&current)&&current==expected;
        fprintf(report,"%s,%d,%lu,%lu\n",name,ok,expected,current);if(!ok)errors++;
    };
    checkSetting("protected-on",0x11);
    set(L"def tw");stage("typed",2,L"def tw");
    set(L"def tr");stage("mismatch",0,L"def tr");
    if(auto marker=_wfopen(L"received.live",L"wb"))fclose(marker);
    stage("updated",1,L"def tr");
    checkSetting("protected-off",0);
    PostMessageW(box,WM_KEYDOWN,VK_F9,1);stage("toggle",2,L"def tr");
    set(L"def triple(n):\r\n    return n * 3");stage("complete",0,L"def triple(n):\r\n    return n * 3");
    set(L"def tr");stage("resume",2,L"def tr");
    if(auto marker=_wfopen(L"switched.live",L"wb"))fclose(marker);
    stage("publisher-closed",0,L"def tr");
    fclose(report);
    return errors?1:0;
}
int check(){
    int failures=0;
    FILE *file=_wfopen(L"pad.csv",L"wb");
    if(!file)return 3;
    fprintf(file,"action,passed,window,visible,expected_text,focus,offsetX,offsetY,body_intact\n");
    auto verify=[&](const char *name,const wchar_t *expected,const wchar_t *wanted=nullptr){
        wchar_t before[256]={},after[256]={};
        GetWindowTextW(box,before,ARRAYSIZE(before));
        pump(340);
        HWND candidate=candidateWindow();
        bool exists=candidate!=nullptr;
        bool visible=IsWindowVisible(candidate);
        wchar_t result[238]={};
        if(visible)GetWindowTextW(candidate,result,ARRAYSIZE(result));
        RECT r{};GetWindowRect(candidate,&r);
        POINT caret{};bool valid=GetCaretPos(&caret);ClientToScreen(box,&caret);
        bool focus=GetFocus()==box&&GetForegroundWindow()==frame;
        bool matches=expected?visible&&!wcscmp(expected,result):!visible;
        long dx=r.left-caret.x,dy=r.top-caret.y;
        GetWindowTextW(box,after,ARRAYSIZE(after));
        bool intact=!wcscmp(before,after)&&(!wanted||!wcscmp(after,wanted));
        auto exstyle=GetWindowLongPtrW(candidate,GWL_EXSTYLE);
        const LONG_PTR mask=WS_EX_NOACTIVATE|WS_EX_TRANSPARENT|WS_EX_LAYERED;
        bool pass=exists&&focus&&matches&&intact&&(!expected||(valid&&labs(dx)<=3&&labs(dy)<=3&&(exstyle&mask)==mask));
        if(!pass)failures++;
        fprintf(file,"%s,%d,%d,%d,%d,%d,%ld,%ld,%d\n",name,pass,exists,visible,matches,focus,
                visible?dx:0,visible?dy:0,intact);
        fflush(file);
    };
    verify("empty",L"class Solution:");
    set(L"cl");verify("prefix",L"ass Solution:");
    auto modeCheck=[&](const char *label,bool full){
        pump(300);
        auto win=candidateWindow();
        auto n=(INT_PTR)GetPropW(win,rowsProperty);
        RECT r{};GetWindowRect(win,&r);
        POINT caret{};GetCaretPos(&caret);ClientToScreen(box,&caret);
        wchar_t body[32]={};GetWindowTextW(box,body,ARRAYSIZE(body));
        bool ok=IsWindowVisible(win)&&!wcscmp(body,L"cl")&&GetFocus()==box&&
              (full?(n>=6&&r.left<caret.x&&r.bottom-r.top>120):(n==1&&labs(r.left-caret.x)<=3));
        if(!ok)failures++;
        fprintf(file,"%s,%d,1,%d,%d,%d,%ld,%ld,%d\n",label,ok,!!IsWindowVisible(win),!!ok,
                GetFocus()==box,r.left-caret.x,r.top-caret.y,!wcscmp(body,L"cl"));
    };
    PostMessageW(box,WM_KEYDOWN,VK_F9,1);modeCheck("whole-mode",true);
    PostMessageW(box,WM_KEYDOWN,VK_F9,1);modeCheck("line-mode",false);
    // Inspect only the synthetic cl line, never store screen content.
    if(GetForegroundWindow()==frame&&IsWindowVisible(candidateWindow())){
        RECT r{};GetWindowRect(candidateWindow(),&r);
        int w=r.right-r.left,h=r.bottom-r.top;
        int gray=0,green=0,paper=0;
        if(w>4&&h>4&&w<=950&&h<=185){
            HDC display=GetDC(nullptr),mem=CreateCompatibleDC(display);
            HBITMAP bmp=CreateCompatibleBitmap(display,w,h);
            auto save=SelectObject(mem,bmp);
            if(BitBlt(mem,0,0,w,h,display,r.left,r.top,SRCCOPY|CAPTUREBLT)){
                for(int y=0;y<h;y++)for(int x=3;x<w;x++){
                    auto pixel=GetPixel(mem,x,y);
                    int red=GetRValue(pixel),g=GetGValue(pixel),b=GetBValue(pixel);
                    if(red==255&&g==255&&b==255)paper++;
                    if(y<h/2&&red>=145&&red<212&&abs(red-b)<3&&abs(red-g)<3)gray++;
                    if(y>=h/2&&g>red+10&&g>b+3)green++;
                }
            }
            SelectObject(mem,save);DeleteObject(bmp);DeleteDC(mem);ReleaseDC(nullptr,display);
        }
        bool pass=gray>30&&green>30&&paper>w*h/2;
        fprintf(file,"pixels,%d,1,1,1,1,0,0,1\n",pass);
        if(!pass)failures++;
        FILE* counts=_wfopen(L"pixels.txt",L"wb");
        if(counts){fprintf(counts,"gray=%d comment=%d white=%d width=%d height=%d\n",gray,green,paper,w,h);fclose(counts);}
    }else failures++;
    PostMessageW(box,WM_KEYDOWN,VK_F6,1);verify("pause",nullptr,L"cl");
    PostMessageW(box,WM_KEYDOWN,VK_F6,1);verify("unpause",L"ass Solution:",L"cl");
    SetPropW(frame,L"CodePractice.PrivateHints",(HANDLE)1);
    pump(300);
    DWORD affinity=0;
    bool protectedOk=IsWindowVisible(candidateWindow())&&GetWindowDisplayAffinity(candidateWindow(),&affinity)&&affinity==0x11;
    if(protectedOk&&GetForegroundWindow()==frame){
        int ink=0;
        RECT r{};GetWindowRect(candidateWindow(),&r);
        int w=r.right-r.left,h=r.bottom-r.top;
        if(w<30||h<30||w>950||h>200)protectedOk=false;
        if(protectedOk){
            auto screen=GetDC(nullptr);
            auto memory=CreateCompatibleDC(screen);
            auto bmp=CreateCompatibleBitmap(screen,w,h);
            auto saved=SelectObject(memory,bmp);
            if(BitBlt(memory,0,0,w,h,screen,r.left,r.top,SRCCOPY|CAPTUREBLT)){
                // Exclude the blinking OS caret at the left edge of the crop.
                for(int y=0;y<h;y++)for(int x=4;x<w;x++)if(GetPixel(memory,x,y)!=RGB(255,255,255))ink++;
            }else protectedOk=false;
            SelectObject(memory,saved);DeleteObject(bmp);DeleteDC(memory);ReleaseDC(nullptr,screen);
            if(ink>0)protectedOk=false;
            auto file2=_wfopen(L"protected.txt",L"wb");
            if(file2){fprintf(file2,"nonwhite_excluding_caret=%d\n",ink);fclose(file2);}
        }
    }else protectedOk=false;
    if(!protectedOk)failures++;
    fprintf(file,"private,%d,1,1,1,1,0,0,1\n",protectedOk);
    RemovePropW(frame,L"CodePractice.PrivateHints");
    pump(310);
    bool restored=IsWindowVisible(candidateWindow())&&GetWindowDisplayAffinity(candidateWindow(),&affinity)&&affinity==0;
    if(!restored)failures++;
    fprintf(file,"public-again,%d,1,1,1,1,0,0,1\n",restored);
    SendMessageW(box,WM_CHAR,L'x',1);verify("wrong",nullptr,L"clx");
    SendMessageW(box,WM_KEYDOWN,VK_BACK,1);SendMessageW(box,WM_KEYUP,VK_BACK,1);
    verify("back",L"ass Solution:",L"cl");
    set(L"class Solution:\r\n    ");verify("indent",L"def twoSum(self, nums, target):");
    SendMessageW(box,EM_SETSEL,0,3);verify("selection",nullptr);
    SendMessageW(box,EM_SETSEL,1,1);verify("middle",nullptr);
    SendMessageW(box,EM_SETSEL,-1,-1);verify("end",L"def twoSum(self, nums, target):");
    SetWindowPos(frame,nullptr,140,86,0,0,SWP_NOSIZE|SWP_NOZORDER);verify("move",L"def twoSum(self, nums, target):");
    SetWindowTextW(frame,L"ordinary.txt - PracticePad");verify("ordinary-file",nullptr);
    SetWindowTextW(frame,L"LeetPractice-1-java.txt - PracticePad");set(L"cl");verify("java",L"ass Solution {");
    SetWindowTextW(frame,L"LeetPractice-999999-python.txt - PracticePad");verify("invalid-id",nullptr);
    SetWindowTextW(frame,title);verify("return",L"ass Solution:");
    set(L"class Solution:\r\n    def twoSum(self, nums, target):\r\n        ");
    verify("third-line",L"seen = {}");
    for(int k=0;k<3;k++){
        auto aux=CreateWindowExW(WS_EX_TOOLWINDOW,L"STATIC",L"Temporary focus",WS_OVERLAPPED|WS_VISIBLE,
                                 420,360,270,90,frame,nullptr,GetModuleHandleW(nullptr),nullptr);
        if(!aux){failures++;break;}
        SetForegroundWindow(aux);SetFocus(aux);pump(180);
        bool hidden=GetForegroundWindow()==aux&&!IsWindowVisible(candidateWindow());
        fprintf(file,"deactivate-%d,%d,0,0,0,0,0,0,1\n",k,hidden);
        if(!hidden)failures++;
        // Transfer activation back to our frame like a dismissed modal. Leave
        // the choice of which child receives input to the actual frame code.
        if(GetForegroundWindow()==aux)SetActiveWindow(frame);
        DestroyWindow(aux);
        pump(200);
        verify("restore",L"seen = {}");
        if(GetFocus()==box&&GetForegroundWindow()==frame)PostMessageW(GetFocus(),WM_CHAR,'s',1);
        pump(60);
        verify("type-after-return",L"een = {}",L"class Solution:\r\n    def twoSum(self, nums, target):\r\n        s");
        if(GetFocus()==box&&GetForegroundWindow()==frame){
            SendMessageW(box,WM_KEYDOWN,VK_BACK,1);SendMessageW(box,WM_KEYUP,VK_BACK,1);
        }
        verify("delete-after-return",L"seen = {}");
    }
    fclose(file);return failures?1:0;
}
}

int WINAPI WinMain(HINSTANCE instance,HINSTANCE,char *,int){
    const wchar_t *args=GetCommandLineW();
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    bool testing=wcsstr(args,L"--check")!=nullptr;
    bool testingFeed=wcsstr(args,L"--check-feed")!=nullptr;
    bool installed=wcsstr(args,L"--installed")||(wcsstr(args,L"--local")==nullptr&&hasSystemVersion());
    bool normal=wcsstr(args,L"--plain")!=nullptr;
    wchar_t caption[128]={};
    wcscpy(caption,title);
    int argc=0;
    LPWSTR* argv=CommandLineToArgvW(args,&argc);
    if(!argv)return 2;
    bool session=false;
    for(int i=1;i+1<argc;i++){
        if(!wcscmp(argv[i],L"--session")){
            const auto id=argv[++i];
            if(wcslen(id)!=32||wcsspn(id,L"0123456789abcdef")!=32)return 2;
            if(!SetEnvironmentVariableW(L"CODE_PRACTICE_LIVE3",id))return 2;
            wcscpy(caption,L"LeetPractice-Live.txt - PracticePad");
            session=true;
            continue;
        }
        if(testing||session)continue;
        if(wcscmp(argv[i],L"--lesson"))continue;
        wchar_t* end=nullptr;
        long id=wcstol(argv[i+1],&end,10);
        if(id<1||id>99999||!end||*end!=L'-')return 2;
        const wchar_t* lang=end+1;
        if(wcscmp(lang,L"python")&&wcscmp(lang,L"java")&&wcscmp(lang,L"cpp")&&wcscmp(lang,L"csharp")&&wcscmp(lang,L"go"))return 2;
        swprintf(caption,ARRAYSIZE(caption),L"LeetPractice-%ld-%ls.txt - PracticePad",id,lang);
    }
    LocalFree(argv);
    if(testingFeed&&!session)return 2;
    if(FAILED(OleInitialize(nullptr)))return 10;
    HMODULE edit=LoadLibraryExW(L"Msftedit.dll",nullptr,LOAD_LIBRARY_SEARCH_SYSTEM32);
    if(!edit)return 11;
    WNDCLASSW c{};c.hInstance=instance;c.lpfnWndProc=mainProc;c.lpszClassName=L"PracticePad";
    c.hCursor=LoadCursorW(nullptr,IDC_ARROW);c.hbrBackground=(HBRUSH)(COLOR_WINDOW+1);
    if(!RegisterClassW(&c))return 12;
    frame=CreateWindowExW(0,c.lpszClassName,caption,WS_OVERLAPPEDWINDOW,120,92,860,530,
                            nullptr,nullptr,instance,nullptr);
    if(!frame)return 13;
    if(!testing&&!session)SetPropW(frame,L"CodePractice.PrivateHints",(HANDLE)1);
    box=CreateWindowExW(0,MSFTEDIT_CLASS,L"",WS_CHILD|WS_VISIBLE|WS_VSCROLL|WS_HSCROLL|ES_AUTOHSCROLL|ES_AUTOVSCROLL|ES_MULTILINE|
                           ES_WANTRETURN,18,20,760,460,frame,nullptr,instance,nullptr);
    if(!box)return 14;
    SendMessageW(box,EM_SETTARGETDEVICE,0,1);
    SendMessageW(box,EM_SETEDITSTYLE,SES_USECTF,SES_USECTF);
    HFONT font=CreateFontW(-MulDiv(19,GetDpiForWindow(frame),96),0,0,0,FW_NORMAL,0,0,0,DEFAULT_CHARSET,0,0,
                           CLEARTYPE_QUALITY,FIXED_PITCH,L"Consolas");
    SendMessageW(box,WM_SETFONT,(WPARAM)font,TRUE);
    ShowWindow(frame,SW_SHOWNORMAL);SetForegroundWindow(frame);SetFocus(box);pump(250);
    ITfThreadMgr* mgr=nullptr;TfClientId client=0;
    HRESULT hr=TF_GetThreadMgr(&mgr);
    if(FAILED(hr)||!mgr)hr=TF_CreateThreadMgr(&mgr);
    if(FAILED(hr)||!mgr||FAILED(mgr->Activate(&client)))return 15;
    HANDLE act=INVALID_HANDLE_VALUE;ULONG_PTR cookie=0;
    ITfInputProcessorProfileMgr* profiles=nullptr;
    LANGID language=installed?0x0804:LOWORD((ULONG_PTR)GetKeyboardLayout(0));
    bool registered=false,activated=false;
    if(!installed&&!normal){
        wchar_t path[MAX_PATH]={};
        if(GetModuleFileNameW(nullptr,path,MAX_PATH-32)>=MAX_PATH-32)return 16;
        wcscpy(wcsrchr(path,L'\\')+1,L"PracticeTip.manifest");
        ACTCTXW ctx{};ctx.cbSize=sizeof(ctx);ctx.lpSource=path;
        act=CreateActCtxW(&ctx);
        if(act==INVALID_HANDLE_VALUE||!ActivateActCtx(act,&cookie))return 17;
    }
    if(testing){
        for(int retry=0;retry<50&&GetForegroundWindow()!=frame;retry++){pump(100);}
        if(GetForegroundWindow()!=frame)return 22;
    }
    if(!normal){
        hr=CoCreateInstance(CLSID_TF_InputProcessorProfiles,nullptr,CLSCTX_INPROC_SERVER,
                             IID_ITfInputProcessorProfileMgr,(void**)&profiles);
        if(SUCCEEDED(hr)&&!installed){
            hr=profiles->RegisterProfile(ServiceID,language,ProfileID,L"PracticePad",11,L"",0,0,nullptr,0,TRUE,4);
            registered=SUCCEEDED(hr);
        }
        if(SUCCEEDED(hr)){
            hr=profiles->ActivateProfile(TF_PROFILETYPE_INPUTPROCESSOR,language,ServiceID,ProfileID,nullptr,0x10000000);
            activated=SUCCEEDED(hr);
            if(activated){editorProfiles=profiles;editorLanguage=language;}
        }
    }
    int exitCode=0;
    if(FAILED(hr)){
        if(!testing)MessageBoxW(frame,L"没有激活练习输入法。请检查 Windows 中文键盘列表，或使用自带练习框。",L"手敲练习",MB_OK|MB_ICONWARNING);
        exitCode=18;
    }
    else if(testing){
        auto popup=candidateWindow();
        auto dll=popup?(HMODULE)GetWindowLongPtrW(popup,GWLP_HINSTANCE):nullptr;
        wchar_t actual[MAX_PATH]={};
        if(dll&&GetModuleFileNameW(dll,actual,ARRAYSIZE(actual))){
            auto log=_wfopen(L"loaded.txt",L"wb");
            if(log){fprintf(log,"installed=%d module=%ls\n",installed,actual);fclose(log);}
        }
        exitCode=testingFeed?checkFeed():check();
    }
    else {
        if(wcsstr(args,L"--resume")&&!wcscmp(caption,title))set(L"class Solution:\r\n    def twoSum(self, nums, target):\r\n        ");
        if(wcsstr(args,L"--sample")&&!wcscmp(caption,title))set(L"cl");
        while(pump(100)){}
    }
    editorProfiles=nullptr;
    if(activated&&FAILED(profiles->DeactivateProfile(TF_PROFILETYPE_INPUTPROCESSOR,language,ServiceID,ProfileID,nullptr,0x10000000)))exitCode=19;
    if(registered&&FAILED(profiles->UnregisterProfile(ServiceID,language,ProfileID,4)))exitCode=20;
    if(profiles)profiles->Release();
    if(cookie)DeactivateActCtx(0,cookie);
    if(act!=INVALID_HANDLE_VALUE)ReleaseActCtx(act);
    mgr->Deactivate();mgr->Release();
    if(testing&&candidateWindow()!=nullptr)exitCode=21;
    DestroyWindow(frame);DeleteObject(font);OleUninitialize();
    return exitCode;
}
