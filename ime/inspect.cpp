// One-shot read-only check. Only our named practice windows and their
// candidate class are identifiable. No document text, screenshots or keys.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdio.h>
#include <wchar.h>
namespace {
struct Summary{
    HWND root;
    bool found=false,visible=false,owned=false;
};
BOOL CALLBACK candidate(HWND h,LPARAM ptr){
    auto &s=*reinterpret_cast<Summary*>(ptr);
    wchar_t cls[128]={};GetClassNameW(h,cls,128);
    if(wcscmp(cls,L"CodePractice.Candidate.F4B1327C"))return TRUE;
    s.found=true;s.visible=IsWindowVisible(h);s.owned=GetWindow(h,GW_OWNER)==s.root;
    wchar_t title[240]={};GetWindowTextW(h,title,240);
    RECT r{};GetWindowRect(h,&r);
    printf(" popup=1 visible=%d owned=%d x=%ld y=%ld w=%ld h=%ld cl_match=%d empty_match=%d",
            s.visible,s.owned,r.left,r.top,r.right-r.left,r.bottom-r.top,
            wcscmp(title,L"ass Solution:")==0,wcscmp(title,L"class Solution:")==0);
    return TRUE;
}
BOOL CALLBACK root(HWND h,LPARAM ptr){
    if(!IsWindowVisible(h))return TRUE;
    wchar_t title[260]={};
    GetWindowTextW(h,title,260);
    if(!wcscmp(title,L"手敲练习   /   Hot 100")||!wcscmp(title,L"手敲练习   /   灰字与思路")){
        printf("practice editor visible=1 foreground=%d hintBuild=%d\n",h==GetForegroundWindow(),wcsstr(title,L"灰字")!=nullptr);return TRUE;
    }
    if(wcsncmp(title+(title[0]==L'*'),L"LeetPractice-",13)!=0)return TRUE;
    DWORD pid=0;DWORD tid=GetWindowThreadProcessId(h,&pid);
    HANDLE process=OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION,FALSE,pid);
    if(!process)return TRUE;
    wchar_t image[520]={};DWORD n=520;
    auto read=QueryFullProcessImageNameW(process,0,image,&n);
    CloseHandle(process);
    auto last=wcsrchr(image,L'\\');
    if(!read||!last||(_wcsicmp(last+1,L"notepad.exe")&&_wcsicmp(last+1,L"PracticePad.exe")))return TRUE;
    GUITHREADINFO info{};info.cbSize=sizeof(info);
    GetGUIThreadInfo(tid,&info);
    wchar_t cls[128]={};
    if(info.hwndFocus)GetClassNameW(info.hwndFocus,cls,128);
    bool front=h==GetForegroundWindow();
    printf("app=%ls pid=%lu focused=%d rich=%d modified=%d",last+1,pid,front,
           !_wcsnicmp(cls,L"RichEdit",8),title[0]==L'*');
    Summary result{h};
    EnumThreadWindows(tid,candidate,reinterpret_cast<LPARAM>(&result));
    if(!result.found)printf(" popup=0");
    puts("");
    if(front&&result.visible&&result.owned)*reinterpret_cast<bool*>(ptr)=true;
    return TRUE;
}
}
int main(){
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    bool pass=false;
    EnumWindows(root,reinterpret_cast<LPARAM>(&pass));
    return pass?0:1;
}
