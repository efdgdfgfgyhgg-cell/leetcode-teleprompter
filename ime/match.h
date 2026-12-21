#pragma once
#include <wchar.h>

struct Lesson {
    int id;
    const wchar_t *language, *title, *code, *idea;
    const wchar_t *const *steps;
};
#include "obj/lessons.inc"

enum State { Idle, Match, Mismatch, Complete, Selected, Away, NoLayout, OutOfRange, Paused, NotAtEnd, Failed };
struct Hint {
    State state;
    int line;
    wchar_t tail[224], idea[176];
};

inline const Lesson* findLesson(int id,int lang) {
    if(lang<0||lang>=5)return nullptr;
    for(unsigned i=lang;i<sizeof(bank)/sizeof(*bank);i+=5)
        if(bank[i].id==id)return bank+i;
    return nullptr;
}

// Keep only the current line in the ABI. Subsequent lines are tied to column
// zero of the editor, not the current caret. Line numbers here are 1-based.
inline const wchar_t* remainingRows(const Lesson& item,int line){
    if(line<1)return nullptr;
    auto next=item.code;
    while(line--){
        auto nl=wcschr(next,L'\n');
        if(!nl)return nullptr;
        next=nl+1;
    }
    return next;
}

inline int indentOf(const wchar_t* line){
    int n=0;
    while(line[n]==L' ')++n;
    return n;
}
// Only mark leading spaces still pending at the caret. Preserve spaces in
// expressions and string literals. Never mutate the lesson or the TSF hint.
inline void markIndent(wchar_t (&dest)[224],const wchar_t* row,const wchar_t* tail){
    int length=(int)wcscspn(tail,L"\n");
    int offset=(int)wcscspn(row,L"\n")-length;
    int indent=indentOf(row);
    int i=0;
    for(;i<length&&i<223;i++)dest[i]=i+offset<indent?L'·':tail[i];
    dest[i]=0;
}
inline void indentLabel(wchar_t (&dest)[96],const wchar_t* row,const wchar_t* next){
    int a=indentOf(row);
    if(!next)swprintf(dest,96,L"本行 %d 格",a);
    else if(*next==L'\n')swprintf(dest,96,L"本行 %d 格    下一行空行",a);
    else {
        int b=indentOf(next);
        if(a==b||*row==L'\n')swprintf(dest,96,L"本行 %d 格    下一行 %d 格",a,b);
        else swprintf(dest,96,L"本行 %d 格    下一行 %d 格（%ls %d 格）",a,b,b>a?L"进":L"退",b>a?b-a:a-b);
    }
}

// The host publishes a comment-free Python practice copy. Apply the same
// projection in place to the temporary TSF prefix, never to the document.
inline unsigned pythonPrefix(wchar_t *text,unsigned n,bool& inComment){
    unsigned out=0,start=0;
    wchar_t quote=0;
    bool triple=false;
    inComment=false;
    for(unsigned i=0;i<n;++i){
        wchar_t c=text[i];
        if(c==L'\r'||c==L'\n'){
            if(c==L'\r'&&i+1<n&&text[i+1]==L'\n')++i;
            text[out++]=L'\n';start=out;
            continue;
        }
        if(!quote&&c==L'#'){
            while(out>start&&(text[out-1]==L' '||text[out-1]==L'\t'))--out;
            while(i<n&&text[i]!=L'\r'&&text[i]!=L'\n')++i;
            if(i==n){inComment=true;break;}
            if(text[i]==L'\r'&&i+1<n&&text[i+1]==L'\n')++i;
            if(out>start)text[out++]=L'\n';
            start=out;
            continue;
        }
        text[out++]=c;
        if(quote&&c==L'\\'&&i+1<n&&text[i+1]!=L'\r'&&text[i+1]!=L'\n'){
            text[out++]=text[++i];continue;
        }
        if(c!=L'\''&&c!=L'"')continue;
        bool three=i+2<n&&text[i+1]==c&&text[i+2]==c;
        if(!quote){quote=c;triple=three;}
        else if(quote==c&&(!triple||three))quote=0;
        else continue;
        if(triple){text[out++]=c;text[out++]=c;i+=2;}
    }
    return out;
}

// No document text is retained. Both static and transient lessons are read-only.
inline Hint match(const Lesson& lesson,const wchar_t *input,unsigned n) {
    Hint h{Mismatch,1,{},{}};
    const wchar_t *s=lesson.code;
    for(unsigned i=0;i<n;i++) {
        wchar_t c=input[i];
        if(c==L'\r') {
            if(i+1<n && input[i+1]==L'\n') i++;
            c=L'\n';
        }
        if(c==L'\t') {
            for(int k=0;k<4;k++){ if(*s!=L' ')return h; ++s; }
        } else {
            if(!*s||*s!=c)return h;
            ++s;
            if(c==L'\n') ++h.line;
        }
    }
    if(!*s){ h.state=Complete;return h; }
    h.state=Match;
    for(unsigned i=0;s[i]&&s[i]!=L'\n'&&i<223;i++)h.tail[i]=s[i];
    const wchar_t *idea=lesson.steps?lesson.steps[h.line-1]:lesson.idea;
    for(unsigned i=0;idea[i]&&i<175;i++)h.idea[i]=idea[i];
    return h;
}
