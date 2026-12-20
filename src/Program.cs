using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

record Question(int id,string topic,string title,string idea,Dictionary<string,string> code,string[]? steps);
record Settings(string language="python",int questionId=1,bool showHint=true,double fontSize=18,double ghostOpacity=.74,double hintOpacity=.95);
record Prompt(string Tail,string Hint,bool Matched,bool End);

static class Engine {
    public static Prompt Match(Question q,string lang,string text){
        var lines=q.code[lang].Split('\n');
        var typed=text.Replace("\r","").Split('\n');
        int n=typed.Length-1;
        for(int i=0;i<=n;i++){
            if(i>=lines.Length) return new("","多出一行，退格返回。",false,false);
            string a=typed[i].Replace("\t","    "),b=lines[i];
            if(i<n?a!=b:!b.StartsWith(a,StringComparison.Ordinal))
                return new("",$"第 {i+1} 行与示例不同，检查拼写、空格或缩进。",false,false);
        }
        var tail=lines[n][typed[n].Replace("\t","    ").Length..];
        if(tail==""&&n==lines.Length-1)return new("","已完成本题 · F8 下一题",true,true);
        var hint=lang=="python"&&q.steps!=null?q.steps[n]:q.idea;
        return new(tail,hint,true,false);
    }
}

class Practice : Window {
    readonly TextBox editor=new(){AcceptsReturn=true,AcceptsTab=false,BorderThickness=new(0),Padding=new(0),
        FontFamily=new("Consolas"),Background=Brushes.Transparent,Foreground=Brushes.Gainsboro,
        CaretBrush=Brushes.White,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
        TextWrapping=TextWrapping.NoWrap,IsUndoEnabled=true};
    readonly Canvas layer=new(){IsHitTestVisible=false,ClipToBounds=true};
    readonly TextBlock ghost=new(){Foreground=Brushes.LightSlateGray,FontFamily=new("Consolas")};
    readonly TextBlock hint=new(){Foreground=Brushes.MediumAquamarine,TextWrapping=TextWrapping.Wrap};
    readonly Question[] bank;
    Settings cfg=new();
    int index;
    string last="";
    bool enabled=true;
    readonly Dictionary<(int,string),string> drafts=new();
    Question Q=>bank[index];
    static string FileAt(string name)=>Path.Combine(AppContext.BaseDirectory,name);
    static T Read<T>(string file)=>JsonSerializer.Deserialize<T>(File.ReadAllText(FileAt(file)))!;
    public Practice(Question[] questions){
        bank=questions;
        Width=900;Height=540;MinWidth=440;MinHeight=240;WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Background=new SolidColorBrush(Color.FromRgb(25,30,39));
        var grid=new Grid{Margin=new Thickness(24)};
        editor.Margin=new Thickness(0,0,0,74);
        Content=grid;grid.Children.Add(editor);grid.Children.Add(layer);layer.Children.Add(ghost);layer.Children.Add(hint);
        DataObject.AddPastingHandler(editor,(_,e)=>e.CancelCommand());
        editor.AllowDrop=false;
        // Code examples use ASCII. Keep composition local to other applications.
        InputMethod.SetIsInputMethodEnabled(editor,false);
        FocusManager.SetFocusedElement(this,editor);
        Activated+=(_,_)=>Dispatcher.InvokeAsync(()=>{
            if(IsActive&&!editor.IsKeyboardFocusWithin) Keyboard.Focus(editor);
        },DispatcherPriority.Input);
        grid.Background=Brushes.Transparent;
        grid.PreviewMouseLeftButtonDown+=(_,e)=>{
            if(!editor.IsMouseOver){editor.Focus();editor.CaretIndex=editor.Text.Length;e.Handled=true;}
        };
        editor.TextChanged+=(_,_)=>RefreshSoon();
        editor.SelectionChanged+=(_,_)=>RefreshSoon();
        editor.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler((_,_)=>RefreshSoon()));
        SizeChanged+=(_,_)=>RefreshSoon();
        PreviewKeyDown+=KeyDownHandler;
        Loaded+=(_,_)=>{editor.Focus();RefreshSoon();};
        Reload();
        new DispatcherTimer(TimeSpan.FromMilliseconds(600),DispatcherPriority.Background,(_,_)=>Reload(),Dispatcher).Start();
    }
    void Reload(){
        try{
            var raw=File.ReadAllText(FileAt("config.json"));
            if(raw==last)return;
            var next=JsonSerializer.Deserialize<Settings>(raw)!;
            int idx=Array.FindIndex(bank,x=>x.id==next.questionId);
            if(idx<0||!bank[idx].code.ContainsKey(next.language)||next.fontSize is <12 or >40||
               next.ghostOpacity is <0 or >1||next.hintOpacity is <0 or >1)throw new Exception();
            bool switchQ=last==""||next.language!=cfg.language||next.questionId!=cfg.questionId;
            if(switchQ)drafts[(Q.id,cfg.language)]=editor.Text;
            cfg=next;last=raw;
            editor.FontSize=ghost.FontSize=cfg.fontSize;hint.FontSize=Math.Max(13,cfg.fontSize*.8);
            ghost.Opacity=cfg.ghostOpacity;hint.Opacity=cfg.hintOpacity;
            if(switchQ)LoadQuestion(idx);else RefreshSoon();
        }catch{last="";Title="config.json 配置有误 · 保留上次设置";}
    }
    void LoadQuestion(int i){
        index=(i+bank.Length)%bank.Length;
        editor.IsUndoEnabled=false;
        editor.Text=drafts.GetValueOrDefault((Q.id,cfg.language),"");
        editor.IsUndoEnabled=true;editor.CaretIndex=editor.Text.Length;editor.ScrollToEnd();
        RefreshSoon();
    }
    void KeyDownHandler(object sender,KeyEventArgs e){
        if(e.Key==Key.F8||e.Key==Key.F7){
            drafts[(Q.id,cfg.language)]=editor.Text;
            LoadQuestion(index+(e.Key==Key.F8?1:-1));e.Handled=true;return;
        }
        if(e.Key==Key.F6){enabled=!enabled;RefreshSoon();e.Handled=true;return;}
        if(e.Key==Key.Tab){e.Handled=true;return;}
        if(editor.SelectionLength!=0||editor.CaretIndex!=editor.Text.Length)return;
        var p=Engine.Match(Q,cfg.language,editor.Text);
        if(e.Key==Key.Enter){
            e.Handled=true;
            if(!p.Matched||p.Tail!=""||p.End)return;
            string next=Q.code[cfg.language].Split('\n')[editor.Text.Count(c=>c=='\n')+1];
            editor.SelectedText="\r\n"+new string(' ',next.Length-next.TrimStart().Length);
            editor.CaretIndex=editor.Text.Length;editor.ScrollToEnd();
        }
        if(e.Key==Key.Back&&editor.Text.Contains('\n')&&editor.Text.Split('\n')[^1].Trim()==""){
            int start=editor.Text.LastIndexOf("\r\n",StringComparison.Ordinal);
            if(start>=0){editor.Select(start,editor.Text.Length-start);editor.SelectedText="";e.Handled=true;}
        }
    }
    bool pending;
    void RefreshSoon(){
        if(pending)return;
        pending=true;
        Dispatcher.InvokeAsync(()=>{pending=false;Draw();},DispatcherPriority.Loaded);
    }
    void Draw(){
        Title=$"#{Q.id} {Q.title}  ·  {cfg.language}  |  F7 上题   F8 下题   F6 提示{(enabled?"开":"关")}";
        ghost.Text=hint.Text="";
        if(!enabled||!editor.IsLoaded||editor.SelectionLength!=0||editor.CaretIndex!=editor.Text.Length)return;
        var p=Engine.Match(Q,cfg.language,editor.Text);
        var rect=editor.GetRectFromCharacterIndex(editor.CaretIndex);
        if(rect.IsEmpty||rect.Top<0||rect.Bottom>editor.ActualHeight+1)return;
        ghost.Text=p.Tail;Canvas.SetLeft(ghost,rect.X);Canvas.SetTop(ghost,rect.Y);
        if(!cfg.showHint&&p.Matched&&!p.End)return;
        hint.Text=(cfg.language=="python"?"# ":"// ")+p.Hint;
        hint.MaxWidth=Math.Max(100,layer.ActualWidth-32);
        hint.Measure(new Size(hint.MaxWidth,double.PositiveInfinity));
        Canvas.SetLeft(hint,0);
        Canvas.SetTop(hint,rect.Bottom+6);
    }
    void TestEditor(){
        void Check(string tail){
            UpdateLayout();Draw();
            if(ghost.Text!=tail||string.IsNullOrWhiteSpace(hint.Text)||!double.IsFinite(Canvas.GetLeft(ghost)))
                throw new Exception($"expected {tail}, got {ghost.Text}, {hint.Text}");
        }
        void Type(string text){
            editor.SelectedText=text;editor.CaretIndex=editor.Text.Length;
        }
        void Press(Key key){
            var e=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(editor),0,key);
            e.RoutedEvent=Keyboard.PreviewKeyDownEvent;
            editor.RaiseEvent(e);
        }
        Check("class Solution:");
        Type("cl");Check("ass Solution:");
        Press(Key.Tab);Press(Key.Enter);Check("ass Solution:");
        Type("x");Check("");
        editor.Text="class Solution:";editor.CaretIndex=editor.Text.Length;
        Press(Key.Enter);Check("def twoSum(self, nums, target):");
        Press(Key.Back);Check("");
        Press(Key.F8);Check("class Solution:");
        Press(Key.F7);Check("");
        editor.Text=string.Join("\r\n",Q.code["python"].Split('\n').Take(4))+"\r\n            need = ta";
        editor.CaretIndex=editor.Text.Length;Check("rget - num");
        if(editor.Text.Contains("target - num"))throw new Exception("candidate inserted");
        File.WriteAllText(FileAt("editor-check.txt"),"PASS: WPF ghost, hints, mismatch, Tab, Enter, indentation, Backspace, F7/F8, need = ta");
        Close();
    }
    [STAThread] static void Main(string[] args){
        try{
            var b=Read<Question[]>("data/hot100.json");
            if(args.Contains("--test")){
                int count=0;
                foreach(var q in b)foreach(var (lang,src) in q.code){
                    int offset=0;
                    foreach(string line in src.Split('\n')){
                        foreach(int i in new[]{0,line.Length/2,line.Length}){
                            var p=Engine.Match(q,lang,src[..(offset+i)]);
                            if(!p.Matched||p.Tail!=line[i..]||p.Hint=="")throw new Exception($"{q.id} {lang} {offset}");
                            count++;
                        }
                        offset+=line.Length+1;
                    }
                    if(!Engine.Match(q,lang,src).End||Engine.Match(q,lang,"?").Matched)throw new Exception("state");
                }
                File.WriteAllText(FileAt("checks.txt"),$"{b.Length} questions, {count} prefix tests passed");
                return;
            }
            var app=new Application();
            var w=new Practice(b);
            if(args.Contains("--ui-test")){
                w.ShowInTaskbar=false;w.ShowActivated=false;w.Opacity=0;
                w.ContentRendered+=(_,_)=>{
                    try{w.TestEditor();}catch(Exception error){
                        File.WriteAllText(FileAt("editor-check.txt"),error.ToString());Environment.Exit(1);
                    }
                };
            }
            app.Run(w);
        }catch(Exception ex){
            if(args.Contains("--test"))throw;
            MessageBox.Show(ex.Message,"LeetCode Teleprompter");
        }
    }
}
