using System;
using System.Drawing;
using System.Linq;

// No key events or message text. Infer a position in the known reference from
// consecutive caret movements. The same blinking point must never advance it.
sealed class LineProgress {
    Rectangle previous;
    int row,column,origin;
    float unit;
    string[] rows=Array.Empty<string>();
    string? reference;
    internal void Reset(){previous=Rectangle.Empty;reference=null;row=column=0;}
    static float Width(char c){
        if(c>=0x2e80)return 1f;
        if(" .'!|:;ilI,[]()".Contains(c))return 0.285f;
        if("MWwm@%".Contains(c))return 0.85f;
        if("frt".Contains(c))return 0.36f;
        if(char.IsUpper(c))return 0.66f;
        return 0.55f;
    }
    internal FollowMatch? Move(Rectangle caret,string code,bool whole){
        if(code!=reference||previous.IsEmpty||Math.Abs(previous.Height-caret.Height)>3){
            rows=code.Split('\n');reference=code;row=column=0;origin=caret.Left;
            unit=caret.Height*0.76f;
        }else{
            int dx=caret.Left-previous.Left,dy=caret.Top-previous.Top;
            string line=rows[row];
            if(dy>caret.Height/2||(dx<0&&caret.Left<=origin+2&&column>=line.Length&&dy==0&&column>1)){
                if(row+1<rows.Length)row++;
                column=0;origin=caret.Left;
            }else if(dy< -caret.Height/2){
                if(row>0)row--;
                column=rows[row].Length;
            }else if(dx!=0){
                if(caret.Left<=origin+1)column=0;
                else{
                    int dir=Math.Sign(dx);
                    float remaining=Math.Abs(dx);
                    int moved=0;
                    while(column+dir>=0&&column+dir<=line.Length){
                        float width=Width(line[dir>0?column:column-1])*unit;
                        if(moved>0&&remaining<width*0.72f)break;
                        column+=dir;remaining-=width;moved++;
                        if(remaining<=0)break;
                    }
                }
            }
        }
        previous=caret;
        var tail=rows[row][column..];
        if(tail.Length==0&&row==rows.Length-1)return null;
        if(string.IsNullOrWhiteSpace(tail))tail="↵";
        if(whole&&row+1<rows.Length)tail+="\n"+string.Join("\n",rows.Skip(row+1).Take(9));
        // Geometry alone cannot confirm how many spaces the editor inserted.
        var guide=IndentGuide.For(rows,row,null,false) with {
            Pending=Math.Max(0,IndentGuide.Leading(rows[row])-column)
        };
        return new FollowMatch(row,tail,guide);
    }
}
