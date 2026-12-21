#pragma once
#include <richedit.h>
// The desktop profile does nothing in unsupported programs. Only an explicitly
// named practice file in Notepad or PracticePad can opt in to document reads.
namespace candidate {
constexpr wchar_t className[]=L"CodePractice.Candidate.F4B1327C";
constexpr wchar_t prefix[]=L"LeetPractice-";
static thread_local HWND popup=nullptr;
static thread_local bool busy=false;
static thread_local int lastChange=-1;
static thread_local unsigned ticks=0;
static thread_local live::Wire data{};
static thread_local Lesson transient{};
static thread_local wchar_t currentTag[33]={};
static thread_local bool full=false;
static thread_local bool protection=false;
static thread_local ULONGLONG nextRead=0;
static thread_local RECT lastBounds{};

static void resetFeed(){
    currentTag[0]=0;nextRead=0;
    SecureZeroMemory(&data,sizeof(data));
    transient={};
}
static const Lesson* fromSession(const wchar_t (&tag)[33],bool update){
    const bool changed=wcscmp(tag,currentTag)!=0;
    if(changed&&!update)return nullptr;
    if(update&&(changed||GetTickCount64()>=nextRead)){
        if(changed){resetFeed();wcscpy(currentTag,tag);}
        nextRead=GetTickCount64()+95;
        live::Wire snapshot{};
        bool valid=live::read(tag,snapshot);
        if(!valid){
            if(data.epoch){current->invalidate();SecureZeroMemory(&data,sizeof(data));}
            return nullptr;
        }
        if(changed||snapshot.epoch!=data.epoch){
            current->invalidate();
            data=snapshot;
            if(!data.id)transient=live::custom(data);
        }
    }
    if(!data.enabled)return nullptr;
    return data.id?findLesson(data.id,data.language):&transient;
}

static bool supported(){
    wchar_t image[MAX_PATH]={};
    DWORD n=GetModuleFileNameW(nullptr,image,MAX_PATH);
    if(!n||n>=MAX_PATH)return false;
    const auto slash=wcsrchr(image,L'\\');
    if(!slash)return false;
    return !_wcsicmp(slash+1,L"notepad.exe")||!_wcsicmp(slash+1,L"PracticePad.exe");
}
static const Lesson* decode(const wchar_t* title){
    if(*title==L'*')++title;
    if(wcsncmp(title,prefix,ARRAYSIZE(prefix)-1))return nullptr;
    title+=ARRAYSIZE(prefix)-1;
    int number=0;
    while(*title>=L'0'&&*title<=L'9'){
        if(number>99999)return nullptr;
        number=number*10+(*title++-L'0');
    }
    if(!number||*title++!=L'-')return nullptr;
    for(int i=0;i<5;i++){
        auto l=findLesson(number,i);
        if(!l)return nullptr;
        auto n=wcslen(l->language);
        if(wcsncmp(title,l->language,n))continue;
        auto end=title+n;
        if(!_wcsnicmp(end,L".txt",4))end+=4;
        if(!*end||!wcsncmp(end,L" - ",3)||!wcsncmp(end,L" \u2013 ",3))return l;
    }
    return nullptr;
}
static const Lesson* matchTarget(HWND root,HWND edit,bool update){
    if(!root||!edit||GetWindowThreadProcessId(root,nullptr)!=GetCurrentThreadId()||
       GetWindowThreadProcessId(edit,nullptr)!=GetCurrentThreadId()||
       GetAncestor(edit,GA_ROOT)!=root||!IsWindowVisible(edit)||IsIconic(root)||GetPropW(root,L"CodePractice.Paused"))return nullptr;
    wchar_t cls[100]={};
    if(!GetClassNameW(edit,cls,ARRAYSIZE(cls))||_wcsnicmp(cls,L"RichEdit",8))return nullptr;
    if(GetWindowLongPtrW(edit,GWL_STYLE)&(ES_PASSWORD|ES_READONLY))return nullptr;
    wchar_t title[260]={};
    int len=GetWindowTextW(root,title,ARRAYSIZE(title));
    if(len<=0||len>=259)return nullptr;
    wchar_t tag[33]={};
    if(!wcscmp(title,L"LeetPractice-Live.txt - PracticePad")){
        wchar_t klass[32]={};
        if(!GetClassNameW(root,klass,ARRAYSIZE(klass))||wcscmp(klass,L"PracticePad")||
           GetEnvironmentVariableW(L"CODE_PRACTICE_LIVE3",tag,ARRAYSIZE(tag))!=32||
           wcsspn(tag,L"0123456789abcdef")!=32)return nullptr;
        return fromSession(tag,update);
    }
    if(live::parseName(title,tag))return fromSession(tag,update);
    if(update&&currentTag[0])resetFeed();
    return decode(title);
}
static const Lesson* target(HWND root,HWND edit){
    return matchTarget(root,edit,false);
}
static void conceal(){
    if(popup&&IsWindowVisible(popup))ShowWindow(popup,SW_HIDE);
    if(popup)RemovePropW(popup,L"CodePractice.VisibleRows");
    lastChange=-1;
}
// Render glyph coverage into an alpha bitmap. The compositor receives
// transparent pixels for every gap and leading space, never a panel.
static HFONT editorFont(int height){
    LOGFONTW lf{};
    auto font=(HFONT)SendMessageW(control,WM_GETFONT,0,0);
    if(!font||!GetObjectW(font,sizeof(lf),&lf)){
        CHARFORMAT2W cf{};cf.cbSize=sizeof(cf);
        SendMessageW(control,EM_GETCHARFORMAT,SCF_SELECTION,(LPARAM)&cf);
        lf.lfHeight=cf.yHeight>0?-MulDiv(cf.yHeight,GetDpiForWindow(control),1440):-MulDiv(height,6,7);
        lf.lfWeight=cf.wWeight?cf.wWeight:FW_NORMAL;
        lstrcpynW(lf.lfFaceName,cf.szFaceName[0]?cf.szFaceName:L"Consolas",LF_FACESIZE);
    }
    lf.lfQuality=ANTIALIASED_QUALITY;
    return CreateFontIndirectW(&lf);
}
static bool drawGhost(RECT caret,RECT client){
    auto current=state.hint.line==1?lesson->code:remainingRows(*lesson,state.hint.line-1);
    if(!current)return false;
    wchar_t text[224],guide[96];
    markIndent(text,current,state.hint.tail);
    auto next=remainingRows(*lesson,state.hint.line);
    indentLabel(guide,current,next);
    int len=lstrlenW(text);
    int line=caret.bottom-caret.top;
    auto more=full?next:nullptr;
    // The next line begins at the document margin, including its own indent.
    // It must not inherit the horizontal offset of the current typed prefix.
    LONG origin=caret.left,extraLeft=0;
    if(more){
        LRESULT index=SendMessageW(control,EM_LINEINDEX,(WPARAM)-1,0);
        POINT start{};
        if(index>=0&&SendMessageW(control,EM_POSFROMCHAR,(WPARAM)&start,index)!=-1){
            ClientToScreen(control,&start);
            if(start.x>=client.left&&start.x<=caret.left)origin=start.x;
            else if(start.x<client.left){origin=client.left;extraLeft=start.x-client.left;}
        }
        if(origin==caret.left&&index<0)origin=client.left;
    }
    int available=client.right-origin;
    if(available<2||line<1||line>384)return false;
    HDC dc=CreateCompatibleDC(nullptr);
    if(!dc)return false;
    HFONT font=editorFont(line);
    HGDIOBJ oldFont=font?SelectObject(dc,font):nullptr;
    SIZE extent{};
    GetTextExtentPoint32W(dc,text,len,&extent);
    wchar_t comment[288]={};
    swprintf(comment,ARRAYSIZE(comment),L"%ls\n%ls %ls",guide,!wcscmp(lesson->language,L"python")?L"#":L"//",state.hint.idea);
    int size=MulDiv(14,GetDpiForWindow(control),96);
    HFONT hintFont=CreateFontW(-size,0,0,0,FW_NORMAL,0,0,0,DEFAULT_CHARSET,0,0,ANTIALIASED_QUALITY,
                             DEFAULT_PITCH,L"Microsoft YaHei UI");
    int gap=MulDiv(4,GetDpiForWindow(control),96);
    int room=client.bottom-caret.top;
    int count=1;
    auto extra=more;
    while(extra&&*extra&&count<180&&(count+1)*line+gap+size+4<=room){
        ++count;
        extra=wcschr(extra,L'\n');
        if(extra)++extra;
    }
    int hintY=count*line+gap;
    RECT tipRect{0,hintY,available-1,hintY};
    if(hintFont){
        SelectObject(dc,hintFont);
        DrawTextW(dc,comment,-1,&tipRect,DT_CALCRECT|DT_NOPREFIX|DT_WORDBREAK);
        SelectObject(dc,font);
    }
    int w=more?available:extent.cx+3;
    if(tipRect.right+1>w)w=tipRect.right+1;
    if(w>available)w=available;
    int h=tipRect.bottom+2;
    if(h>line*(count+3))h=line*(count+3);
    if(h+caret.top>client.bottom)h=client.bottom-caret.top;
    BITMAPINFO bmi{};
    auto &head=bmi.bmiHeader;
    head.biSize=sizeof(head);head.biPlanes=1;head.biBitCount=32;head.biCompression=BI_RGB;
    head.biWidth=w;head.biHeight=-h;
    DWORD *pixels=nullptr;
    HBITMAP bmp=(w>0&&w<=10000&&h>0&&(long long)w*h<=12000000&&font)?CreateDIBSection(dc,&bmi,DIB_RGB_COLORS,(void**)&pixels,nullptr,0):nullptr;
    bool shown=false;
    if(bmp&&pixels){
        auto saved=SelectObject(dc,bmp);
        memset(pixels,0,(size_t)w*h*sizeof(DWORD));
        SetTextColor(dc,RGB(255,255,255));SetBkColor(dc,RGB(0,0,0));
        SetBkMode(dc,TRANSPARENT);
        TEXTMETRICW metrics{};
        GetTextMetricsW(dc,&metrics);
        int offset=(line-metrics.tmHeight)/2;
        TextOutW(dc,caret.left-origin,offset,text,len);
        for(int row=1;row<count&&more;row++){
            int n=(int)wcscspn(more,L"\n");
            if(n){
                markIndent(text,more,more);
                TextOutW(dc,extraLeft,offset+line*row,text,lstrlenW(text));
            }
            more=more[n]?more+n+1:nullptr;
        }
        if(hintFont&&h>tipRect.top){
            SelectObject(dc,hintFont);
            tipRect.right=w;tipRect.bottom=h;
            DrawTextW(dc,comment,-1,&tipRect,DT_NOPREFIX|DT_WORDBREAK|DT_END_ELLIPSIS);
            SelectObject(dc,font);
        }
        GdiFlush();
        bool ink=false;
        for(int i=0;i<w*h;i++){
            DWORD a=pixels[i]&255;
            bool hint=i>=w*hintY;
            DWORD r=(a*(hint?86:151)+127)/255;
            DWORD g=(a*(hint?135:151)+127)/255;
            DWORD b=(a*(hint?119:151)+127)/255;
            pixels[i]=(a<<24)|(r<<16)|(g<<8)|b;
            if(a)ink=true;
        }
        if(ink){
            POINT dst{origin,caret.top},src{};
            SIZE size{w,h};
            BLENDFUNCTION alpha{AC_SRC_OVER,0,255,AC_SRC_ALPHA};
            shown=UpdateLayeredWindow(popup,nullptr,&dst,&size,dc,&src,0,&alpha,ULW_ALPHA);
            if(shown)SetPropW(popup,L"CodePractice.VisibleRows",(HANDLE)(INT_PTR)count);
        }
        SelectObject(dc,saved);
    }
    if(bmp)DeleteObject(bmp);
    if(oldFont)SelectObject(dc,oldFont);
    if(font)DeleteObject(font);
    if(hintFont)DeleteObject(hintFont);
    DeleteDC(dc);
    return shown;
}
static void display(){
    if(!popup||!permitted()||state.hint.state!=Match){
        conceal();return;
    }
    RECT caret=state.caret,edit{};
    if(!GetClientRect(control,&edit)){conceal();return;}
    MapWindowPoints(control,nullptr,(POINT*)&edit,2);
    // RichEdit may temporarily hand TSF the previous screen coordinates on move.
    GUITHREADINFO info{};info.cbSize=sizeof(info);
    if(GetGUIThreadInfo(GetCurrentThreadId(),&info)&&info.hwndCaret==control){
        POINT pt{};
        if(GetCaretPos(&pt)&&ClientToScreen(control,&pt))
            OffsetRect(&caret,pt.x-caret.left,pt.y-caret.top);
    }
    if(lastChange==state.changes&&EqualRect(&caret,&lastBounds)&&IsWindowVisible(popup))return;
    if(caret.left<edit.left||caret.left>edit.right||caret.top<edit.top||caret.bottom>edit.bottom+1){conceal();return;}
    if(GetWindow(popup,GW_OWNER)!=owner)SetWindowLongPtrW(popup,GWLP_HWNDPARENT,(LONG_PTR)owner);
    if(!drawGhost(caret,edit)){conceal();return;}
    SetWindowTextW(popup,lesson->id?state.hint.tail:L"");
    if(!IsWindowVisible(popup))ShowWindow(popup,SW_SHOWNOACTIVATE);
    lastChange=state.changes;lastBounds=caret;
}
static void poll(){
    if(!current||!popup||busy)return;
    busy=true;
    auto root=GetForegroundWindow(),edit=GetFocus();
    auto chosen=matchTarget(root,edit,true);
    if(!chosen){
        if(enabled){
            enabled=false;current->unbind();owner=nullptr;control=nullptr;lesson=nullptr;
        }
        if(currentTag[0]&&data.enabled)resetFeed();
        conceal();
    }else{
        const bool wantProtection=currentTag[0]?(data.full&2)!=0:GetPropW(root,L"CodePractice.PrivateHints")!=nullptr;
        if(wantProtection!=protection){
            conceal();
            DWORD setting=wantProtection?0x11:0,actual=~0u;
            if(!SetWindowDisplayAffinity(popup,setting)||!GetWindowDisplayAffinity(popup,&actual)||actual!=setting){
                busy=false;return;
            }
            protection=wantProtection;
        }
        const bool whole=(currentTag[0]&&(data.full&1)) != (GetPropW(root,L"CodePractice.Whole")!=nullptr);
        if(full!=whole){full=whole;lastChange=-1;}
        if(chosen!=lesson||owner!=root||control!=edit){
            conceal();current->unbind();
            owner=root;control=edit;lesson=chosen;enabled=true;
        }
        current->refresh((++ticks%10)==0);
        if(popup)display();
    }
    busy=false;
}
static LRESULT CALLBACK proc(HWND w,UINT msg,WPARAM wp,LPARAM lp){
    switch(msg){

        case WM_ERASEBKGND:return TRUE;
        case WM_MOUSEACTIVATE:return MA_NOACTIVATE;
        case WM_NCHITTEST:return HTTRANSPARENT;
        case WM_TIMER: poll();return 0;
        case WM_CLOSE: conceal();return 0;
        case WM_NCDESTROY:
            if(w==popup)popup=nullptr;
            break;
    }
    return DefWindowProcW(w,msg,wp,lp);
}
static HRESULT start(){
    WNDCLASSW wc{};
    wc.hInstance=module;wc.lpszClassName=className;wc.lpfnWndProc=proc;
    if(!RegisterClassW(&wc)&&GetLastError()!=ERROR_CLASS_ALREADY_EXISTS)return HRESULT_FROM_WIN32(GetLastError());
    popup=CreateWindowExW(WS_EX_TOOLWINDOW|WS_EX_NOACTIVATE|WS_EX_LAYERED|WS_EX_TRANSPARENT,className,L"",WS_POPUP,0,0,1,1,
                          nullptr,nullptr,module,nullptr);
    if(!popup)return E_FAIL;
    if(!SetTimer(popup,1,32,nullptr))return E_FAIL;
    return S_OK;
}
static void stop(){
    if(popup){KillTimer(popup,1);DestroyWindow(popup);popup=nullptr;}
    UnregisterClassW(className,module);
    resetFeed();full=false;protection=false;
    owner=nullptr;control=nullptr;lesson=nullptr;enabled=false;lastChange=-1;
}
}
