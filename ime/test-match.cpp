#include <stdio.h>
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include "match.h"
#include "live.h"
#define CHECK(c) do{if(!(c)){fprintf(stderr,"failed at %d: %s\n",__LINE__,#c);return 1;}}while(0)
int main(){
    unsigned total=0;
    for(const auto &l:bank){
        const auto n=wcslen(l.code);
        for(unsigned i=0;i<=n;i++){
            Hint h=match(l,l.code,i);
            CHECK(h.state==(i==n?Complete:Match));
            if(i<n){
                CHECK(h.idea[0]);
                CHECK(wcslen(h.tail)==wcscspn(l.code+i,L"\n"));
                CHECK(wcsncmp(h.tail,l.code+i,wcslen(h.tail))==0);
                const auto nl=wcschr(l.code+i,L'\n');
                CHECK(remainingRows(l,h.line)==(nl?nl+1:nullptr));
            }
            total++;
        }
        wchar_t win[4096]={};
        unsigned j=0;
        for(auto s=l.code;*s;s++){
            if(*s=='\n')win[j++]=L'\r';
            win[j++]=*s;
        }
        CHECK(match(l,win,j).state==Complete);
        win[j++]=L'x';
        CHECK(match(l,win,j).state==Mismatch);
    }
    CHECK(!findLesson(0,0)&&!findLesson(1,-1)&&!findLesson(1,5));
    auto l=findLesson(1,0);
    CHECK(l && match(*l,L"clx",3).state==Mismatch);
    CHECK(!wcscmp(match(*l,L"class Solution:\r\t",17).tail,L"def twoSum(self, nums, target):"));
    Lesson custom={0,L"python",L"Test",L"def twice(n):\n    return n * 2",L"乘二。",nullptr};
    wchar_t guide[96],marked[224];
    indentLabel(guide,L"            pass",L"    return n");
    CHECK(!wcscmp(guide,L"本行 12 格    下一行 4 格（退 8 格）"));
    markIndent(marked,L"    return n",L"  return n");
    CHECK(!wcscmp(marked,L"··return n"));
    markIndent(marked,L"    return n",L" n");
    CHECK(!wcscmp(marked,L" n"));
    markIndent(marked,L"    return n\nnext",L"    return n\nnext");
    CHECK(!wcscmp(marked,L"····return n"));
    CHECK(remainingRows(custom,0)==nullptr);
    CHECK(remainingRows(custom,2)==nullptr);
    CHECK(!wcscmp(remainingRows(custom,1),L"    return n * 2"));
    auto row=match(custom,L"def twice(n):\r\n\tre",18);
    CHECK(row.state==Match&&row.line==2&&!wcscmp(row.tail,L"turn n * 2")&&!wcscmp(row.idea,L"乘二。"));
    bool comment=false;
    wchar_t optional[]=L"# a\r\ndef twice(n):  # b\r\n\t# c\r\n\tre";
    auto count=pythonPrefix(optional,ARRAYSIZE(optional)-1,comment);
    auto skipped=match(custom,optional,count);
    CHECK(!comment&&skipped.state==Match&&skipped.line==2&&!wcscmp(skipped.tail,row.tail));
    wchar_t literals[]=L"x = '#'\r\ny = \"\"\"\n# keep\n\"\"\" # omit";
    count=pythonPrefix(literals,ARRAYSIZE(literals)-1,comment);
    literals[count]=0;
    CHECK(comment&&!wcscmp(literals,L"x = '#'\ny = \"\"\"\n# keep\n\"\"\""));
    wchar_t invalid[]=L"def twice(x):\r\n# a\r\n    re";
    count=pythonPrefix(invalid,ARRAYSIZE(invalid)-1,comment);
    CHECK(!comment&&match(custom,invalid,count).state==Mismatch);
    wchar_t tag[33]={};
    CHECK(live::parseName(L"*LeetPractice-Live-a0b1a0b1a0b1a0b1a0b1a0b1a0b1a0b1.txt - Notepad",tag));
    CHECK(!live::parseName(L"LeetPractice-Live-xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx.txt - Notepad",tag));
    CHECK(!live::parseName(L"LeetPractice-Live-a0b1a0b1a0b1a0b1a0b1a0b1a0b1a0b1.doc - Notepad",tag));
    CHECK(!live::parseName(L"unrelated.txt",tag));
    live::Wire message{};
    message.epoch=2;message.format=3;message.language=0;message.enabled=1;
    wcscpy(message.code,custom.code);wcscpy(message.idea,custom.idea);
    CHECK(live::valid(message));
    message.epoch=1;CHECK(!live::valid(message));message.epoch=4;
    message.language=5;CHECK(!live::valid(message));message.language=0;
    message.code[0]=0;CHECK(!live::valid(message));
    for(auto &c:message.code)c=L'a';
    CHECK(!live::valid(message));
    message.code[224]=0;CHECK(!live::valid(message));message.code[223]=0;CHECK(live::valid(message));
    message.code[0]=0x202e;CHECK(!live::valid(message));
    message.id=500000;CHECK(!live::valid(message));
    message.id=1;CHECK(live::valid(message));
    message.full=3;CHECK(live::valid(message));message.full=4;CHECK(!live::valid(message));
    printf("PASS: %zu lessons, %u prefixes, CRLF, extra character, TAB, mismatch\n",sizeof(bank)/sizeof(*bank),total);
}
