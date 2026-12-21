using System;
using System.Linq;

// Counts and dots belong to the overlay only. Never pass decorated text back
// into matching, saved answers, TSF or the focused application.
sealed record IndentGuide(string Label,int Pending,bool Correction) {
    internal static int Leading(string line)=>line.Length-line.AsSpan().TrimStart().Length;
    internal static IndentGuide For(string[] rows,int row,int? entered,bool atMargin){
        var source=rows[row];
        int target=Leading(source);
        bool blank=source.Length==target;
        int delta=target-(entered??target);
        bool correction=!blank&&(delta<0||delta>0&&!atMargin);
        string label=blank?"本行空行":$"本行 {target} 格";
        if(!blank&&delta!=0)
            label+=atMargin?(delta>0?$"，还差 {delta} 格":$"，退 {-delta} 格")
                :(delta>0?$"，行首少 {delta} 格":$"，行首多 {-delta} 格");
        if(row+1<rows.Length){
            var next=rows[row+1];
            int count=Leading(next);
            label+=count==next.Length?"    下一行空行":$"    下一行 {count} 格";
            if(!blank&&count<next.Length&&count!=target)
                label+=count>target?$"（进 {count-target} 格）":$"（退 {target-count} 格）";
        }
        return new(label,atMargin?Math.Max(0,delta):0,correction);
    }
    internal static string Mark(string text,int first=int.MaxValue){
        if(text.Length==0)return text;
        char[]? dots=null;
        int left=first;
        for(int i=0;i<text.Length;i++){
            if(text[i]=='\n'){left=int.MaxValue;continue;}
            if(text[i]!=' '){left=0;continue;}
            if(left<=0)continue;
            dots??=text.ToCharArray();
            dots[i]='·';left--;
        }
        return dots==null?text:new string(dots);
    }
}

// Match only the text immediately preceding the caret. Return reference text, never editor text.
sealed record FollowMatch(int Row,string Text,IndentGuide? Guide=null) {
    internal const int Limit=768;
    internal static FollowMatch? Find(string code,string before,bool whole,bool python=false){
        if(before.Length>Limit)return null;
        var rows=code.Split('\n');
        var prefix=Preview.Normalize(before);
        if(python){
            prefix=PythonComments.Strip(prefix,out bool inComment);
            if(inComment)return null;
        }
        var typed=prefix.Split('\n');
        string line=typed[^1];
        int best=-1,score=-1;
        bool tie=false;
        for(int i=0;i<rows.Length;i++){
            var reference=rows[i].TrimStart();
            var part=line.TrimStart();
            if(!reference.StartsWith(part,StringComparison.Ordinal))continue;
            int n=0;
            while(n<i&&n+1<typed.Length&&rows[i-n-1].Trim()==typed[^(n+2)].Trim())n++;
            // At an empty field start at row zero. In a larger document require
            // a matching previous row or a distinct code prefix.
            if(n==0&&i!=0&&part.Length<3)continue;
            if(n==0&&i==0&&typed.Length>1&&part.Length==0&&typed[^2].Trim().Length>0)continue;
            int rank=n*4+(i==typed.Length-1?2:0)+(i==0?1:0);
            if(rank==score){tie=true;continue;}
            if(rank<score)continue;
            best=i;score=rank;tie=false;
        }
        if(best<0||tie)return null;
        string current=rows[best];
        int entered=IndentGuide.Leading(line);
        var guide=IndentGuide.For(rows,best,entered,entered==line.Length);
        string tail=entered==line.Length?current[Math.Min(entered,IndentGuide.Leading(current))..]:
            current.TrimStart()[line.TrimStart().Length..];
        if(tail.Length==0&&best==rows.Length-1&&!guide.Correction)return null;
        if(tail.Trim().Length==0)tail="↵";
        if(whole&&best+1<rows.Length)tail+="\n"+string.Join("\n",rows.Skip(best+1).Take(9));
        return new(best,tail,guide);
    }
}
