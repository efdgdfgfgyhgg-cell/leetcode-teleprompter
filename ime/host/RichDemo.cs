using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

// A second editor technology with no dependency on WPF TextBox/Selection.
sealed class RichDemo : Form {
    [DllImport("user32.dll",EntryPoint="SendMessageW")]
    static extern nint Send(nint w,int msg,nint a,nint b);
    [DllImport("user32.dll")] static extern bool GetCaretPos(out Point position);
    readonly RichTextBox box=new(){
        Font=new Font("Consolas",16),Dock=DockStyle.Fill,WordWrap=false,DetectUrls=false,
        AcceptsTab=true,BorderStyle=BorderStyle.None,BackColor=Color.FromArgb(23,30,39),ForeColor=Color.White
    };
    readonly Label note=new(){Dock=DockStyle.Bottom,Height=80,ForeColor=Color.Aquamarine,Font=new Font("Microsoft YaHei UI",12)};
    readonly Timer clock=new(){Interval=24};
    readonly bool profile,check;
    bool ready;
    int tick;
    public RichDemo(bool test,bool tryProfile){
        profile=tryProfile;check=test;
        Text="RichEdit   /   两数之和 · Python";
        Width=820;Height=440;Padding=new Padding(22);StartPosition=FormStartPosition.CenterScreen;
        BackColor=box.BackColor;
        Controls.Add(box);Controls.Add(note);
        clock.Tick+=(_,_)=>RefreshHint();
    }
    void Set(string text){
        box.Text=text;
        box.Select(box.TextLength,0);box.ScrollToCaret();
    }
    Snapshot RefreshHint(){
        var s=Native.Read(++tick%8==0);
        note.Text=s.phase switch{
            Phase.Match=>"接着输入   "+s.tail+"\n"+s.idea,
            Phase.Mismatch=>"当前输入与示例不同",Phase.Complete=>"已完成示例",_=>""
        };
        return s;
    }
    protected override async void OnShown(EventArgs e){
        base.OnShown(e);
        var report=new Report();
        string? problem=null;
        try{
            const int useCtf=0x10000;
            Send(box.Handle,0x400+204,useCtf,useCtf);
            Activate();box.Focus();
            await Task.Delay(300);
            Native.Start(Handle,1,0,profile);ready=true;
            clock.Start();
            if(!check)return;
            report.Add("rich-edit-tsf",Native.Read(),(Send(box.Handle,0x400+205,0,0)&useCtf)!=0);
            async Task Case(string name,string? expected,Phase phase=Phase.Match){
                await Task.Delay(260);
                var s=RefreshHint();
                double? error=null;
                if(phase==Phase.Match&&GetCaretPos(out var point)){
                    var p=box.PointToScreen(point);
                    error=Math.Round(Math.Sqrt(Math.Pow(p.X-s.x,2)+Math.Pow(p.Y-s.y,2)),2);
                }
                report.Add(name,s,s.phase==phase&&(phase!=Phase.Match||
                    (s.tail==expected&&s.idea.Length>0&&error<=3)),error);
            }
            await Case("empty","class Solution:");
            Set("cl");await Case("prefix","ass Solution:");
            box.SelectedText="x";await Case("mismatch",null,Phase.Mismatch);
            box.Select(2,1);box.SelectedText="";await Case("backspace","ass Solution:");
            box.Select(box.TextLength-1,0);await Case("one-before-end",null,Phase.NotAtEnd);
            Set("class Solution:\n");box.Select(box.TextLength-1,0);await Case("before-newline",null,Phase.NotAtEnd);
            Set("class Solution:\n    ");await Case("newline","def twoSum(self, nums, target):");
            Set("class Solution:\n    def twoSum(self, nums, target):\n        seen = {}\n        for i, num in enumerate(nums):\n            need = ta");
            await Case("sample","rget - num");
            box.Select(0,3);await Case("selection",null,Phase.Selected);
            box.Select(1,0);await Case("left",null,Phase.NotAtEnd);
            box.Select(box.TextLength,0);await Case("end","rget - num");
            Left+=26;Top+=15;await Case("move","rget - num");
            Native.Select(1,0,false);await Case("off",null,Phase.Paused);
            Native.Select(1,0,true);await Case("on","rget - num");
        }catch(Exception ex){
            problem=ex.ToString();
            if(!check)note.Text=ex.Message;
        }finally{
            if(check){clock.Stop();ready=false;report.Save("rich.json",problem);Close();}
        }
    }
    protected override void OnFormClosing(FormClosingEventArgs e){
        clock.Stop();
        if(ready)Native.Stop();
        base.OnFormClosing(e);
    }
}
