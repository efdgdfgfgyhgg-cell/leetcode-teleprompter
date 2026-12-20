#pragma once
#include <stddef.h>
// Same layout as AnswerSession.cs. No handles are retained across polls.
// The one-way channel carries a lesson only. Never dispatch model output.
namespace live {
struct Wire {
    LONG epoch,format,id,language,full,enabled;
    wchar_t code[8193],idea[176];
};
constexpr size_t bytes=24+2*(8193+176);
static_assert(offsetof(Wire,idea)==24+8193*2&&offsetof(Wire,code)==24);
inline bool parseName(const wchar_t* title,wchar_t (&tag)[33]){
    constexpr wchar_t head[]=L"LeetPractice-Live-";
    if(*title==L'*')title++;
    if(wcsncmp(title,head,ARRAYSIZE(head)-1))return false;
    title+=ARRAYSIZE(head)-1;
    for(int i=0;i<32;i++){
        auto c=title[i];
        if(!(c>=L'0'&&c<=L'9')&&!(c>=L'a'&&c<=L'f'))return false;
    }
    auto end=title+32;
    if(!_wcsnicmp(end,L".txt",4))end+=4;
    if(*end&&wcsncmp(end,L" - ",3)&&wcsncmp(end,L" \u2013 ",3))return false;
    memcpy(tag,title,32*sizeof(wchar_t));tag[32]=0;
    return true;
}
inline bool safe(wchar_t c){
    return c>=32&&!(c>=127&&c<=159)&&!(c>=0x2028&&c<=0x202e)&&!(c>=0x2066&&c<=0x2069)
        &&c!=0xfeff&&!(c>=0x200b&&c<=0x200f);
}
inline bool valid(const Wire& w){
    if(w.epoch<=0||(w.epoch&1)||w.format!=3||w.language<0||w.language>4||
       (w.enabled!=1&&w.enabled!=0)||w.full<0||w.full>3)return false;
    if(w.id)return findLesson(w.id,w.language)!=nullptr;
    if(!w.code[0]||!w.idea[0])return false;
    int cols=0,rows=1;
    for(auto c:w.idea){
        if(!c)break;
        if(!safe(c))return false;
    }
    if(!wmemchr(w.idea,0,ARRAYSIZE(w.idea)))return false;
    for(auto c:w.code){
        if(!c)return true;
        if(c==L'\n'){cols=0;if(++rows>180)return false;}
        else if(!safe(c)||++cols>223)return false;
    }
    return false;
}
inline bool read(const wchar_t* tag,Wire& copy){
    wchar_t name[96]={};
    swprintf(name,ARRAYSIZE(name),L"Local\\CodePractice.Live3.%ls",tag);
    HANDLE map=OpenFileMappingW(FILE_MAP_READ,FALSE,name);
    if(!map)return false;
    auto mem=static_cast<const Wire*>(MapViewOfFile(map,FILE_MAP_READ,0,0,bytes));
    CloseHandle(map);
    if(!mem)return false;
    const volatile LONG *epoch=&mem->epoch;
    LONG a=*epoch;MemoryBarrier();
    memcpy(&copy,mem,bytes);
    MemoryBarrier();LONG b=*epoch;
    UnmapViewOfFile(mem);
    return a==b&&a==copy.epoch&&valid(copy);
}
inline Lesson custom(const Wire& data){
    constexpr const wchar_t* languages[]={L"python",L"java",L"cpp",L"csharp",L"go"};
    return {0,languages[data.language],L"Live",data.code,data.idea,nullptr};
}
}
