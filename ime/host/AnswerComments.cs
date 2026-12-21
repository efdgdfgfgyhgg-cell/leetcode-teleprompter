using System;
using System.Text;

// Project a Python answer or typed prefix onto its executable lines. The
// original answer and the user's draft stay intact. Input uses LF line endings.
static class PythonComments {
    internal static Answer Practice(Answer source){
        var text=source.Code;
        if(!text.Contains('#'))return source;
        var code=Strip(text,out _).TrimEnd('\n');
        return code.Length==0||code==text?source:source with {Code=code};
    }
    internal static string Strip(string text,out bool inComment){
        inComment=false;
        if(!text.Contains('#'))return text;
        var result=new StringBuilder(text.Length);
        char quote='\0';
        bool triple=false;
        int start=0;
        for(int i=0;i<text.Length;i++){
            char c=text[i];
            if(c=='\n'){
                result.Append(text,start,i-start+1);
                start=i+1;
                continue;
            }
            if(quote!='\0'){
                if(c=='\\'&&i+1<text.Length&&text[i+1]!='\n'){i++;continue;}
                if(c!=quote)continue;
                if(triple){
                    if(i+2>=text.Length||text[i+1]!=c||text[i+2]!=c)continue;
                    i+=2;
                }
                quote='\0';
            }else if(c is '\'' or '"'){
                quote=c;
                triple=i+2<text.Length&&text[i+1]==c&&text[i+2]==c;
                if(triple)i+=2;
            }else if(c=='#'){
                int end=i;
                while(end>start&&text[end-1] is ' ' or '\t')end--;
                int newline=text.IndexOf('\n',i);
                if(end>start){
                    result.Append(text,start,end-start);
                    if(newline>=0)result.Append('\n');
                }
                if(newline<0){inComment=true;return result.ToString();}
                i=newline;start=i+1;
            }
        }
        return result.Append(text,start,text.Length-start).ToString();
    }
}
