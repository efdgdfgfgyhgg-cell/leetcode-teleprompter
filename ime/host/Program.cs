using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

record Question(int id,string title,string topic,Dictionary<string,string> code,string idea,string[] steps);

partial class Practice : Window {
    static SolidColorBrush ColorOf(string s)=>new((Color)ColorConverter.ConvertFromString(s));
    readonly Question[] bank=JsonSerializer.Deserialize<Question[]>(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory,"data","hot100.json")))!;
    readonly string[] languages={"python","java","cpp","csharp","go"};
    readonly Dictionary<(int,int),string> drafts=new();
    readonly ComboBox question=new(){Width=326,MaxDropDownHeight=340};
    readonly ComboBox lang=new(){Width=110};
    readonly TextBox editor=new(){AcceptsReturn=true,AcceptsTab=true,BorderThickness=new Thickness(0),
        Padding=new Thickness(0),FontFamily=new FontFamily("Consolas"),FontSize=19,TextWrapping=TextWrapping.NoWrap,
        VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
        Background=Brushes.White,Foreground=ColorOf("#18212D"),CaretBrush=ColorOf("#152237")};
    readonly Canvas layer=new(){IsHitTestVisible=false,ClipToBounds=true};
    readonly ScrollViewer scroll=new(){VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false};
    readonly TextBlock tail=GrayText(),rest=GrayText();
    readonly TextBlock indentHint=new(){FontSize=14,FontWeight=FontWeights.SemiBold,FontFamily=new FontFamily("Microsoft YaHei UI")};
    static readonly Brush IndentNormal=ColorOf("#376492"),IndentWarning=ColorOf("#AE4815");
    static TextBlock GrayText()=>new(){Foreground=ColorOf("#90969F"),FontFamily=new FontFamily("Consolas"),FontSize=19,
        TextWrapping=TextWrapping.NoWrap,LineStackingStrategy=LineStackingStrategy.BlockLineHeight};
    readonly TextBlock idea=new(){Foreground=ColorOf("#558475"),FontSize=15,TextWrapping=TextWrapping.Wrap};
    readonly TextBlock status=new(){Foreground=ColorOf("#546275"),FontSize=13,VerticalAlignment=VerticalAlignment.Center};
    readonly Button prompt=new();
    readonly Button mode=new();
    readonly List<SavedAnswer> received=new();
    readonly AnswerRuns requests=new();
    AnswerSession? publication;
    bool whole,selecting;
    readonly DispatcherTimer timer=new(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(20)};
    readonly bool test,profile;
    bool started,on=true,force=true,ready,followAtLaunch;
    int tick,index,language;
    Answer? ActiveAnswer=>index<bank.Length?null:received[index-bank.Length].PracticeSolution;
    int Id=>index<bank.Length?bank[index].id:0;
    string Code=>ActiveAnswer?.Code??bank[index].code[languages[language]];
    string Sample=>string.Join("\r\n",bank[0].code["python"].Split('\n').Take(4))+"\r\n            need = ta";
    static Button ActionButton(Button b,string name,Action action){
        b.Content=name;b.Focusable=false;b.Padding=new Thickness(13,6,13,6);
        b.Margin=new Thickness(6,0,0,0);b.Cursor=Cursors.Hand;
        b.Click+=(_,_)=>action();return b;
    }
    public Practice(bool check,bool tryProfile,bool resume){
        test=check;profile=tryProfile;
        Width=998;Height=640;MinWidth=870;MinHeight=432;Title="手敲练习   /   自动跟随";
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Background=ColorOf("#F2F5F8");FontFamily=new FontFamily("Microsoft YaHei UI");FontSize=14;
        var layout=new DockPanel{Background=Background,Margin=new Thickness(24,20,24,18)};Content=layout;
        var top=new DockPanel{Margin=new Thickness(0,0,0,18)};
        DockPanel.SetDock(top,Dock.Top);layout.Children.Add(top);
        var cmd=new StackPanel{Orientation=Orientation.Horizontal};
        DockPanel.SetDock(cmd,Dock.Right);top.Children.Add(cmd);
        cmd.Children.Add(ActionButton(new Button(),"示例",LoadSample));
        cmd.Children.Add(ActionButton(new Button(),"输入法练习",()=>OpenExternal(false)));
        cmd.Children.Add(ActionButton(new Button(),"记事本",()=>OpenExternal(true)));
        cmd.Children.Add(ActionButton(library,"我的拍题",OpenLibrary));
        top.Children.Add(new TextBlock{Text="手敲练习",FontWeight=FontWeights.SemiBold,FontSize=23,Foreground=ColorOf("#172132")});
        var menu=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,16)};
        DockPanel.SetDock(menu,Dock.Top);layout.Children.Add(menu);
        foreach(var q in bank)question.Items.Add($"#{q.id}   {q.title}   ·   {q.topic}");
        lang.ItemsSource=new[]{"Python","Java","C++","C#","Go"};
        foreach(var box in new[]{question,lang}){
            box.Padding=new Thickness(9,5,9,5);box.Margin=new Thickness(0,0,10,0);box.SelectedIndex=0;
            menu.Children.Add(box);box.SelectionChanged+=(_,_)=>Switch();
        }
        menu.Children.Add(ActionButton(mode,"切为整段",ToggleWhole));
        mode.ToolTip="切换为整段灰字，不写入正文";
        menu.Children.Add(ActionButton(prompt,"隐藏提示",Toggle));
        var bottom=new StackPanel{Margin=new Thickness(0,13,0,0)};
        DockPanel.SetDock(bottom,Dock.Bottom);layout.Children.Add(bottom);
        SetupKeys(bottom);
        InitializeHistory();
        SetupCapture(cmd,bottom);
        var surface=new Grid{ClipToBounds=true};
        scroll.Content=surface;
        var border=new Border{CornerRadius=new CornerRadius(10),Padding=new Thickness(17),Background=editor.Background,Child=scroll};
        layout.Children.Add(border);
        surface.Children.Add(editor);surface.Children.Add(layer);
        ConfigureProtection(menu);
        scroll.ScrollChanged+=(_,_)=>force=true;
        InputMethod.SetIsInputMethodEnabled(editor,true);
        editor.LostKeyboardFocus+=(_,_)=>HidePrompt();
        editor.TextChanged+=(_,_)=>{HidePrompt();force=true;TrackDraft();};
        editor.SelectionChanged+=(_,_)=>{HidePrompt();force=true;};
        editor.GotKeyboardFocus+=(_,_)=>force=true;
        editor.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler((_,_)=>force=true));
        LocationChanged+=(_,_)=>force=true; SizeChanged+=(_,_)=>force=true;
        Deactivated+=(_,_)=>HidePrompt();
        Activated+=(_,_)=>Dispatcher.InvokeAsync(()=>{
            if(IsActive&&!question.IsDropDownOpen&&!lang.IsDropDownOpen&&
                !editor.IsKeyboardFocused&&!IsKeyboardFocusWithin)editor.Focus();
            force=true;
        },DispatcherPriority.Input);
        PreviewKeyDown+=(_,e)=>{
            if(LocalKey(e)){e.Handled=true;return;}
            if(e.Key==Key.Enter&&editor.IsKeyboardFocused&&editor.CaretIndex==editor.Text.Length&&
               editor.SelectionLength==0&&Keyboard.Modifiers==ModifierKeys.None){
                string prefix=Preview.Prefix(editor.Text+"\n",language==0);
                if(Code.StartsWith(prefix,StringComparison.Ordinal)){
                    var next=Code.AsSpan(prefix.Length);
                    int indent=0;
                    while(indent<next.Length&&next[indent]==' ')indent++;
                    editor.SelectedText="\r\n"+new string(' ',indent);
                    editor.CaretIndex=editor.Text.Length;editor.ScrollToEnd();e.Handled=true;
                }
            }
        };
        DataObject.AddPastingHandler(editor,(_,e)=>e.CancelCommand());editor.AllowDrop=false;
        timer.Tick+=(_,_)=>Refresh();
        ContentRendered+=async(_,_)=>{
            if(started)return;
            started=true;
            Activate();editor.Focus();
            await Task.Delay(220);
            if(!IsLoaded)return;
            try{
                if(test){
                    for(int i=0;i<80&&!IsActive;i++)await Task.Delay(100);
                    if(!IsActive)throw new InvalidOperationException("Test window did not receive foreground focus");
                    editor.Focus();
                }
                if(resume)Set(string.Join("\r\n",Code.Split('\n').Take(2))+"\r\n        ");
                // PracticeStart requires a built-in ID. ApplyProtection immediately
                // publishes the restored custom answer via PracticeUseAnswer.
                Native.Start(new WindowInteropHelper(this).Handle,ActiveAnswer==null?Id:bank[0].id,language,profile);
                ready=true;ApplyProtection();timer.Start();
                if(!test&&(followAtLaunch||startGlobal))follow.IsChecked=true;
                if(test)await Test();
            }catch(Exception ex){
                if(test){new Report().Save("wpf.json",ex.ToString());Close();}
                else status.Text="服务启动失败 · "+ex.Message;
            }
        };
        Closed+=(_,_)=>{timer.Stop();requests.Dispose();publication?.Dispose();if(ready)Native.Stop();};
    }
    void Switch(){
        if(selecting||question.SelectedIndex<0||lang.SelectedIndex<0)return;
        CancelRequest();
        if(!selectingRegion)Notify(Standby());
        FlushHistory();
        if(index<bank.Length)drafts[(index,language)]=editor.Text;
        selecting=true;
        if(index==question.SelectedIndex&&index>=bank.Length&&lang.SelectedIndex!=language)question.SelectedIndex=0;
        index=question.SelectedIndex;
        if(index>=bank.Length)lang.SelectedIndex=received[index-bank.Length].Language;
        language=lang.SelectedIndex;
        Set(index>=bank.Length?received[index-bank.Length].Draft:drafts.GetValueOrDefault((index,language),""));
        selecting=false;
        if(editor.Text.Length>0)editor.ScrollToEnd();
        Publish();
    }
    void AcceptAnswer(Answer answer,int langId){
        AddEntry(SavedAnswer.Create(langId,answer));
        dirty.Add(received.Count-1);
        question.SelectedIndex=question.Items.Count-1;
    }
    void Publish(){
        HideFollow();
        if(ready){
            if(ActiveAnswer is {} answer)Native.Select(answer,language,on);
            else Native.Select(Id,language,on);
        }
        publication?.Publish(Id,language,ActiveAnswer,whole,on,Protected);
        force=true;
    }
    void ToggleWhole(){
        whole=!whole;
        if(!test&&!history.SetWhole(whole))Notify("显示模式未能保存，本次切换仍有效。",true);
        ShowMode();
        Publish();if(IsActive)editor.Focus();HidePrompt();
    }
    void ShowMode(){
        mode.Content=whole?"切为逐行":"切为整段";
        mode.ToolTip=$"{KeyName(CommandKey.Mode)} / {KeyName(CommandKey.AlternateMode)} 切换逐行和整段灰字";
        mode.Foreground=ColorOf(whole?"#194E98":"#30394B");
        mode.FontWeight=whole?FontWeights.SemiBold:FontWeights.Normal;
    }
    void Set(string text){
        editor.Text=text;editor.CaretIndex=text.Length;if(IsActive)editor.Focus();scroll.ScrollToTop();scroll.ScrollToLeftEnd();
        force=true;
    }
    void OpenExternal(bool notepad){
        try{
            const string reg=@"HKEY_LOCAL_MACHINE\SOFTWARE\Classes\CLSID\{F4B1327C-525E-433B-B643-888B23D97162}\InprocServer32";
            var active=Microsoft.Win32.Registry.GetValue(reg,"","") as string;
            bool v3=string.Equals(Path.GetFileName(active),"PracticeTipLive.dll",StringComparison.OrdinalIgnoreCase)&&File.Exists(active);
            if(notepad&&!v3){
                if(MessageBox.Show(this,"记事本需要升级系统输入法。可点「输入法练习」直接体验新版，无需升级。\n\n现在打开系统输入法管理工具吗？",
                    "记事本适配",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                        Path.Combine(AppContext.BaseDirectory,"ManagePractice.exe")){UseShellExecute=false})?.Dispose();
                return;
            }
            publication??=new AnswerSession();
            Publish();
            var info=new System.Diagnostics.ProcessStartInfo{UseShellExecute=false};
            if(notepad){
                var folder=Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory,"exercises"));
                string path=Path.Combine(folder.FullName,$"LeetPractice-Live-{publication.Id}.txt");
                if(!File.Exists(path))using(File.Open(path,FileMode.CreateNew,FileAccess.Write)){}
                info.FileName=Path.Combine(Environment.SystemDirectory,"notepad.exe");
                info.ArgumentList.Add(path);
            }else{
                info.FileName=Path.Combine(AppContext.BaseDirectory,"PracticePad.exe");
                info.ArgumentList.Add(v3?"--installed":"--local");
                info.ArgumentList.Add("--session");
                info.ArgumentList.Add(publication.Id);
            }
            System.Diagnostics.Process.Start(info)?.Dispose();
            Notify(notepad?"在专用练习文件中按 Win + 空格选择「代码手敲练习」。记事本适配仍在验证。":
                "输入法练习跟随本窗口切题。请保持本程序运行。");
        }catch(Exception e){MessageBox.Show(this,e.Message,"无法打开练习窗口");}
    }
    void LoadSample(){
        question.SelectedIndex=0;lang.SelectedIndex=0;
        if(editor.Text.Length>0&&!test&&MessageBox.Show(this,"用示例替换当前两数之和 Python 草稿？","手敲练习",
            MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
        Set(Sample);
    }
    void Toggle(){
        on=!on;prompt.Content=on?"隐藏提示":"显示提示";
        Publish();
        if(IsActive)editor.Focus();
        force=true;HidePrompt();
    }
    void HidePrompt(){tail.Text=rest.Text=idea.Text=indentHint.Text="";layer.MinWidth=0;layer.MinHeight=0;}
    Snapshot Refresh(){
        var s=Native.Read(force||++tick%10==0);
        force=false;
        bool local=false;
        if(!editor.IsKeyboardFocused||!IsActive||question.IsDropDownOpen||lang.IsDropDownOpen||
           !on||(Protected&&!privateReady)||editor.SelectionLength!=0||
           editor.CaretIndex!=editor.Text.Length||editor.Text.Length>Qwen.MaxCode*2)HidePrompt();
        else {
            var client=editor.GetRectFromCharacterIndex(editor.CaretIndex);
            var preview=Preview.For(Code,editor.Text,whole,language==0);
            if(client.IsEmpty||client.Top<0||client.Left<0||preview==null)HidePrompt();
            else{
                var expected=preview.Tail;
                var pos=layer.PointFromScreen(new Point(s.x,s.y));
                local=s.phase!=Phase.Match||s.tail!=expected||(pos-client.TopLeft).Length>3;
                if(local)pos=client.TopLeft;
                Canvas.SetLeft(tail,pos.X);Canvas.SetTop(tail,pos.Y);
                tail.LineHeight=rest.LineHeight=Math.Max(1,client.Height);
                tail.Text=IndentGuide.Mark(local?expected:s.tail,preview.Guide.Pending);
                indentHint.Text=preview.Guide.Label;
                indentHint.Foreground=preview.Guide.Correction?IndentWarning:IndentNormal;
                var start=editor.GetRectFromCharacterIndex(editor.GetCharacterIndexFromLineIndex(editor.LineCount-1));
                var left=start.IsEmpty?0:start.Left;
                rest.Text=IndentGuide.Mark(preview.More);
                Canvas.SetLeft(rest,left);Canvas.SetTop(rest,client.Bottom);
                int row=preview.Line;
                string tip=ActiveAnswer?.Idea??(language==0&&row<bank[index].steps.Length?bank[index].steps[row]:bank[index].idea);
                idea.Text=(language==0?"# ":"// ")+tip;
                idea.MaxWidth=Math.Max(100,scroll.ViewportWidth-22);
                var infinite=new Size(double.PositiveInfinity,double.PositiveInfinity);
                tail.Measure(infinite);rest.Measure(infinite);idea.Measure(infinite);
                indentHint.Measure(infinite);
                double guideLeft=pos.X+tail.DesiredSize.Width+16;
                Canvas.SetLeft(indentHint,guideLeft);
                Canvas.SetTop(indentHint,client.Top+Math.Max(0,(client.Height-indentHint.DesiredSize.Height)/2));
                double y=client.Bottom+5+(rest.Text.Length==0?0:rest.DesiredSize.Height);
                Canvas.SetLeft(idea,left);Canvas.SetTop(idea,y);
                layer.MinWidth=Math.Ceiling(Math.Max(left+rest.DesiredSize.Width,guideLeft+indentHint.DesiredSize.Width))+6;
                layer.MinHeight=Math.Ceiling(y+idea.DesiredSize.Height)+8;
                if(Protected)AlignHints();
            }
        }
        string modeName=whole?"整段":"逐行";
        string current=!on?"提示已暂停":Protected&&!privateReady?"保护不可用，已暂停":ActiveAnswer!=null?"千问回答":"本地题库";
        string details=on&&s.phase==Phase.Mismatch?"输入与答案不一致，修正后继续":
            on&&s.phase==Phase.Complete?"已完成当前答案":$"{KeyName(CommandKey.Previous)} / {KeyName(CommandKey.Next)} 切题";
        status.Text=$"{current}    ·    {modeName}灰字    ·    {details}    ·    {SaveStatus()}";
        return s;
    }
    async Task Test(){
        var report=new Report();
        string? problem=null;
        try{
            if(captureOnly){await TestSessionHotkey(report);return;}
            async Task Check(string name,string? expected,Phase phase=Phase.Match){
                await Task.Delay(250);
                if(phase!=Phase.Away){
                    for(int k=0;k<30&&!IsActive;k++)await Task.Delay(100);
                    if(!IsActive)throw new InvalidOperationException("No foreground for "+name);
                }
                var s=Refresh();
                if(name is "third-line" or "sample" or "type-after-restore"){
                    UpdateLayout();
                    var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
                    var visual=new DrawingVisual();
                    using(var drawing=visual.RenderOpen())drawing.DrawRectangle(Background,null,new Rect(0,0,ActualWidth,ActualHeight));
                    bmp.Render(visual);bmp.Render((Visual)Content);
                    var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
                    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                    using var output=File.Create(name+".png");encoder.Save(output);
                }
                double? delta=null;
                if(phase==Phase.Match){
                    var r=editor.GetRectFromCharacterIndex(editor.CaretIndex);
                    if(!r.IsEmpty)delta=Math.Round((editor.PointToScreen(r.TopLeft)-new Point(s.x,s.y)).Length,2);
                }
                var ok=s.phase==phase&&tail.Text==(expected??"")&&
                    tail.Background==null&&layer.Background==null&&idea.Background==null&&
                    (phase==Phase.Match?(delta<=3&&s.tail==expected&&s.idea.Length>0&&idea.Text.EndsWith(s.idea)&&
                    Canvas.GetTop(idea)>Canvas.GetTop(tail)):idea.Text=="");
                report.Add(name,s,ok,delta);
            }
            await Check("empty","class Solution:");
            Set("cl");await Check("prefix","ass Solution:");
            Set("clx");await Check("mismatch",null,Phase.Mismatch);
            EditingCommands.Backspace.Execute(null,editor);await Check("backspace","ass Solution:");
            Set("class Solution:\r\n    ");await Check("newline","def twoSum(self, nums, target):");
            LoadSample();await Check("sample","rget - num");
            for(int i=0;i<4;i++){editor.SelectedText="rget"[i].ToString();editor.CaretIndex=editor.Text.Length;await Task.Delay(45);}
            await Check("typing"," - num");
            editor.Select(0,3);await Check("selection",null,Phase.Selected);
            editor.CaretIndex=1;await Check("left",null,Phase.NotAtEnd);
            editor.CaretIndex=editor.Text.Length;await Check("end"," - num");
            Toggle();await Check("off",null,Phase.Paused);
            Toggle();await Check("on"," - num");
            Left+=28;Top+=18;await Check("move"," - num");
            var aux=new Window{Owner=this,Width=210,Height=100,Title="焦点切换测试",WindowStartupLocation=WindowStartupLocation.CenterOwner};
            aux.Show();aux.Activate();await Check("blur",null,Phase.Away);
            aux.Close();Activate();editor.Focus();await Check("restore"," - num");
            Set(string.Join("\r\n",Code.Split('\n').Take(2))+"\r\n        ");
            await Check("third-line","seen = {}");
            var overlay=new Window{Owner=this,Width=240,Height=110,ShowInTaskbar=false,Title="临时失焦测试"};
            overlay.Show();overlay.Activate();await Check("temporary-blur",null,Phase.Away);
            overlay.Close();await Task.Delay(220);
            await Check("restore-without-explicit-focus","seen = {}");
            var before=editor.Text;
            var composition=new TextComposition(InputManager.Current,editor,"s");
            TextCompositionManager.StartComposition(composition);
            await Check("type-after-restore","een = {}");
            report.Add("input-intact",Refresh(),editor.Text==before+"s"&&editor.IsKeyboardFocused);
            Set(Code.Replace("\n","\r\n"));await Check("complete",null,Phase.Complete);
            lang.SelectedIndex=1;Set("cl");await Check("java","ass Solution {");
            question.SelectedIndex=1;await Check("second-question",Code.Split('\n')[0]);
            question.SelectedIndex=0;await Check("draft","ass Solution {");
            await TestAnswers(report);
            await TestToolbar(report);
            await TestCapture(report);
            await TestProtectedHints(report);
            await TestSessionHotkey(report);
        }catch(Exception ex){problem=ex.ToString();}
        finally{timer.Stop();ready=false;report.Save("wpf.json",problem);Close();}
    }
    [STAThread]static void Main(string[] args){
        // The named event is both a session-wide instance guard and a wake-up signal.
        using var wake=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,
            args.Contains("--check")?null:@"Local\LeetcodeTeleprompter.Practice",out bool first);
        if(!first){wake.Set();return;}
        if(args.Contains("--rich")){
            System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);
            System.Windows.Forms.Application.Run(new RichDemo(args.Contains("--check"),!args.Contains("--manual")));
            return;
        }
        var a=new Application();
        a.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/Practice;component/Controls.xaml",UriKind.Relative)});
        var main=new Practice(args.Contains("--check"),args.Contains("--profile"),args.Contains("--resume")){
            cloudCard=args.Contains("--check")&&args.Contains("--cloud-card"),
            captureOnly=args.Contains("--check")&&args.Contains("--capture-only"),
            followAtLaunch=args.Contains("--follow")
        };
        if(!main.test&&args.Contains("--latest-capture")&&main.received.Count>0)
            main.question.SelectedIndex=main.question.Items.Count-1;
        var listener=System.Threading.ThreadPool.RegisterWaitForSingleObject(wake,(_,_)=>{
            main.Dispatcher.InvokeAsync(()=>{
                if(!main.IsLoaded||main.selectingRegion||!main.IsEnabled)return;
                if(main.WindowState==WindowState.Minimized)main.WindowState=WindowState.Normal;
                main.Activate();
            });
        },null,System.Threading.Timeout.Infinite,false);
        try{a.Run(main);}
        finally{listener.Unregister(null);}
    }
}
