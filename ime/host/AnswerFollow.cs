using System;
using System.Linq;

// Match only the text immediately preceding the caret. Return reference text, never editor text.
sealed record FollowMatch(int Row,string Text) {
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
        string tail=current.StartsWith(line,StringComparison.Ordinal)?current[line.Length..]:
            current.TrimStart()[line.TrimStart().Length..];
        if(tail.Length==0&&best==rows.Length-1)return null;
        if(tail.Trim().Length==0)tail="↵";
        if(whole&&best+1<rows.Length)tail+="\n"+string.Join("\n",rows.Skip(best+1).Take(9));
        return new(best,tail);
    }
}
