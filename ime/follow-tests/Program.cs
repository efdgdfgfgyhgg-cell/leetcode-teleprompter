using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Drawing;
using Forms=System.Windows.Forms;
using Controls=System.Windows.Controls;

static partial class FollowChecks {
    const string Sample="class Solution:\n    def twice(n):\n        return n * 2";
    static int failures;
    static void Check(bool pass,string label){
        Console.WriteLine((pass?"PASS ":"FAIL ")+label);
        if(!pass)failures++;
    }
    // Only the child owns the sample fields. No synthetic keystrokes or real documents.
    static void Fixture(bool wpf){
        var app=new Application();
        var window=new Window{Title="自动测试中 · 请稍候，窗口将自动关闭",Width=820,Height=530,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,Topmost=false};
        var editor=new Controls.TextBox{FontSize=20,AcceptsReturn=true};
        var native=new Forms.TextBox{Multiline=true,Font=new Font("Consolas",16)};
        var password=new Controls.PasswordBox();
        var bridge=new System.Windows.Forms.Integration.WindowsFormsHost{Child=native};
        var layout=new Controls.Grid();
        layout.RowDefinitions.Add(new Controls.RowDefinition());
        layout.RowDefinitions.Add(new Controls.RowDefinition{Height=new GridLength(46)});
        layout.Children.Add(wpf?editor:bridge);Controls.Grid.SetRow(password,1);
        layout.Children.Add(password);
        window.Content=layout;
        window.ContentRendered+=async(_,_)=>{
            window.WindowState=WindowState.Normal;
            window.Activate();
            Console.WriteLine(new WindowInteropHelper(window).Handle);
            while(await Task.Run(Console.ReadLine) is string step){
                if(step=="exit")break;
                string sample=step switch{
                    "empty"=>"","prefix"=>"cl","advance"=>"class So","next"=>"class Solution:\r\n    def t",_=>"other"};
                if(step=="password"){
                    password.Focus();
                }else if(wpf){
                    editor.Text=sample;editor.Focus();editor.CaretIndex=sample.Length;
                    if(step=="selection")editor.SelectAll();
                }else{
                    native.Text=sample;native.Focus();native.Select(sample.Length,0);
                    if(step=="selection")native.SelectAll();
                }
                await Task.Delay(200);
                Console.WriteLine("ready");
            }
            window.Close();
        };
        app.Run(window);
    }
    static int[] SamplePixels(nint window,Rectangle c){
        if(!CaretReader.Current(window,c))throw new Exception("Test window lost focus");
        using var bmp=new Bitmap(175,38);
        using(var g=Graphics.FromImage(bmp))g.CopyFromScreen(c.Left+10,c.Bottom+12,0,0,bmp.Size);
        int[] pixels=new int[bmp.Width*bmp.Height];
        for(int i=0;i<pixels.Length;i++)pixels[i]=bmp.GetPixel(i%bmp.Width,i/bmp.Width).ToArgb();
        return pixels;
    }
    static async Task Run(string kind){
        using var child=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"--"+kind){
            UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardInput=true,CreateNoWindow=true})!;
        var popup=new FollowWindow();
        try{
            var hwnd=(nint)long.Parse((await child.StandardOutput.ReadLineAsync())!);
            CaretReader.GetWindowThreadProcessId(hwnd,out int pid);
            if(pid!=child.Id)throw new Exception("Unexpected target");
            async Task<CaretHint?> Step(string name){
                popup.Clear();
                await child.StandardInput.WriteLineAsync(name);
                if(await child.StandardOutput.ReadLineAsync()!="ready")throw new Exception("Fixture exited");
                if(TargetArea.GetForegroundWindow()!=hwnd)Console.WriteLine("Waiting for test editor to receive foreground");
                for(int attempt=0;attempt<150&&TargetArea.GetForegroundWindow()!=hwnd;attempt++)await Task.Delay(200);
                if(TargetArea.GetForegroundWindow()!=hwnd)throw new Exception("Fixture needs foreground");
                return await Task.Run(()=>CaretReader.Read(hwnd,Sample,true));
            }
            Check(popup.Safe,kind+" capture exclusion verified");
            var empty=await Step("empty");
            Check(empty?.Match.Text.StartsWith("class Solution:")==true,kind+" empty");
            var first=await Step("prefix");
            Check(first?.Match.Text.StartsWith("ass Solution:")==true,kind+" prefix");
            Check(first?.Match.Guide?.Label=="本行 0 格    下一行 4 格（进 4 格）",kind+" visible next indent");
            if(first!=null){
                var baseline=SamplePixels(hwnd,first.Caret);
                bool shown=popup.Display(first,"演示题，仅在本机显示。");
                await Task.Delay(350);
                Check(shown&&popup.IsVisible&&popup.ActualWidth>140&&popup.ActualHeight>50&&popup.Safe,kind+" popup displayed");
                var point=popup.PointToScreen(new System.Windows.Point(0,0));
                Check(Math.Abs(point.X-(first.Caret.X-8))<4&&Math.Abs(point.Y-(first.Caret.Bottom+5))<4,
                    kind+" anchored at caret");
                Check(TargetArea.GetForegroundWindow()==hwnd,kind+" focus unchanged");
                var after=SamplePixels(hwnd,first.Caret);
                int delta=0;
                for(int i=0;i<after.Length;i++)if(after[i]!=baseline[i])delta++;
                Check(delta==0,kind+" screenshot changed pixels = "+delta);
            }
            var second=await Step("advance");
            Check(second?.Match.Text.StartsWith("lution:")==true&&second.Caret.Left>first?.Caret.Left,kind+" moved right");
            var next=await Step("next");
            Check(next?.Match.Text.StartsWith("wice(n):")==true&&next.Caret.Top>second?.Caret.Top,kind+" moved down");
            Check(await Step("wrong")==null,kind+" hide on mismatch");
            Check(await Step("selection")==null,kind+" hide on selection");
            Check(await Step("password")==null,kind+" skip password control");
        }finally{
            popup.Close();
            if(!child.HasExited){await child.StandardInput.WriteLineAsync("exit");child.StandardInput.Close();}
            await child.WaitForExitAsync();
        }
    }
    [STAThread] static int Main(string[] args){
        if(args.Length>0&&args[0]=="--keys"){TestKeys(args.Length>1?args[1]:null);return failures==0?0:1;}
        if(args.Length==1&&args[0]=="--tracking"){Tracking();return failures==0?0:1;}
        // Optional capability check. Never read the editor name, value, chat or document text.
        if(args.Length==2&&args[0]=="--capabilities"&&int.TryParse(args[1],out var pid)){
            return Task.Run(()=>Capabilities(pid)).GetAwaiter().GetResult();
        }
        if(args.Length==2&&args[0]=="--geometry"&&int.TryParse(args[1],out var client)){
            return Task.Run(()=>Geometry(client)).GetAwaiter().GetResult();
        }
        if(args.Length!=0&&args[0]!="--visual"){Fixture(args[0]=="--wpf");return 0;}
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        app.Startup+=async(_,_)=>{
            try{Tracking();if(args.Length==0){await Run("native");await Run("wpf");}await Visual();}
            catch(Exception e){Console.WriteLine(e);failures++;}
            finally{app.Shutdown(failures==0?0:1);}
        };
        return app.Run();
    }
    static void Tracking(){
        var motion=new LineProgress();
        var start=new Rectangle(100,210,2,25);
        var mid=new Rectangle(109,210,2,25);
        Check(motion.Move(start,Sample,false)?.Text=="class Solution:","first row at origin");
        Check(motion.Move(mid,Sample,false)?.Text=="lass Solution:","advance one glyph");
        Check(motion.Move(mid,Sample,false)?.Text=="lass Solution:","blink never consumes characters");
        Check(motion.Move(new Rectangle(114,210,2,25),Sample,true)?.Text.StartsWith("ass Solution:\n")==true,"narrow glyph");
        Check(motion.Move(mid,Sample,false)?.Text=="lass Solution:","backspace reverses progress");
        var nl=new Rectangle(100,241,2,25);
        Check(motion.Move(nl,Sample,false) is {Row:1,Text:"    def twice(n):"},"new line follows automatically");
        Check(motion.Move(nl,Sample,false)?.Guide is {Pending:4,Label:"本行 4 格    下一行 8 格（进 4 格）"},
            "position-only hints include target indentation");
        Check(motion.Move(new Rectangle(121,241,2,25),Sample,false)?.Text=="def twice(n):","multi-space indentation");
        var finder=new ClientCaret();
        Check(finder.Observe(new(),0).IsEmpty&&finder.Observe(new(){start},500).IsEmpty,"ignore a single static edge");
        Check(finder.Observe(new(),1000)==start,"recognize repeated blink");
        Check(finder.Observe(new(){mid},1100)==mid&&finder.Observe(new(),1500)==mid,"track horizontal movement across blink");
        Check(finder.Observe(new(){nl},1600)==nl,"track vertical movement");
        Check(finder.Observe(new(){nl},3700).IsEmpty,"dismiss stale caret");
    }
    static async Task Visual(){
        var canvas=new Controls.Canvas{Background=System.Windows.Media.Brushes.White};
        var bar=new System.Windows.Shapes.Rectangle{Fill=System.Windows.Media.Brushes.Black,Width=1.5,Height=19};
        canvas.Children.Add(bar);
        var win=new Window{Title="自动光标测试 · 窗口将自动关闭",Content=canvas,Width=600,Height=360,Topmost=true,
            WindowStartupLocation=WindowStartupLocation.CenterScreen};
        win.Show();
        var finder=new ClientCaret();
        try{
            await Task.Delay(350);
            var p=canvas.PointToScreen(new System.Windows.Point(0,0));
            var area=new Rectangle((int)p.X+4,(int)p.Y+4,440,230);
            async Task<Rectangle> Observe(bool show,int x,int y,long time){
                Controls.Canvas.SetLeft(bar,x);Controls.Canvas.SetTop(bar,y);
                bar.Visibility=show?Visibility.Visible:Visibility.Hidden;
                await Task.Delay(200);
                var bars=ClientCaret.Strokes(area);
                var box=finder.Observe(bars,time);
                Console.WriteLine($"frame {time} expected {bar.PointToScreen(new System.Windows.Point())}, edges {bars.Count}, detected {box}");
                return box;
            }
            await Observe(false,30,30,0);
            await Observe(true,30,30,500);
            var start=await Observe(false,30,30,1000);
            var right=await Observe(true,54,30,1140);
            var down=await Observe(true,30,58,1280);
            Check(!start.IsEmpty&&right.Left>start.Left&&down.Top>start.Top&&down.Left==start.Left,
                "real pixel caret acquisition, typing and newline");
        }finally{win.Close();}
    }
    static int Geometry(int targetPid){
        for(int i=0;i<50;i++){
            var w=TargetArea.GetForegroundWindow();
            CaretReader.GetWindowThreadProcessId(w,out var pid);
            if(pid!=targetPid){System.Threading.Thread.Sleep(160);continue;}
            string appName=ClientCaret.Client(w);
            if(appName=="")return 2;
            var area=ClientCaret.Region(w,appName);
            var field=System.Windows.Automation.AutomationElement.FocusedElement;
            if(field==null||field.Current.IsPassword)return 3;
            Console.WriteLine($"Client={appName}, region={area}, MSAA={ClientCaret.AccessibleCaret(w)}");
            var check=CaretReader.Read(w,Sample,false,appName,true);
            Console.WriteLine($"Located without reading any text={check?.Caret}");
            if(check!=null)return 0;
            if(appName=="微信"){
                var p=field.Current;
                Console.WriteLine($"Check main window name={p.Name is "微信" or "WeChat" or "Weixin"}, own hwnd={p.NativeWindowHandle==w}, focus={p.HasKeyboardFocus} offscreen={p.IsOffscreen} enabled={p.IsEnabled}");
                var tracker=new ClientCaret();
                int hits=0;
                var location=Rectangle.Empty;
                for(int f=0;f<40;f++){
                    if(TargetArea.GetForegroundWindow()!=w)break;
                    var hint=tracker.Read(w,appName,Sample,false);
                    if(hint!=null){
                        if(hint.Caret!=location)Console.WriteLine("Located "+hint.Caret);
                        location=hint.Caret;hits++;
                    }
                    System.Threading.Thread.Sleep(85);
                }
                Console.WriteLine($"Verified positions {hits}");if(hits>0)return 0;
            }
            int previous=0;
            void Count(int changes,int edges,int bars){
                if(previous!=changes)Console.WriteLine($"edge count {changes}, high contrast {edges}, tall {bars}");
                previous=changes;
            }
            var last=ClientCaret.Strokes(area,Count);
            Console.WriteLine($"initial lines={last.Count}");
            for(int frame=0;frame<24;frame++){
                System.Threading.Thread.Sleep(95);
                if(TargetArea.GetForegroundWindow()!=w)break;
                var rows=ClientCaret.Strokes(area,Count);
                last.SymmetricExceptWith(rows);
                if(last.Count>0&&last.Count<=4)Console.WriteLine($"frame={frame}, changes={string.Join(" ",last)}");
                last=rows;
            }
            return 0;
        }
        return 4;
    }
    static int Capabilities(int targetPid){
        for(int i=0;i<40;i++){
            var w=TargetArea.GetForegroundWindow();
            CaretReader.GetWindowThreadProcessId(w,out var pid);
            if(w!=0&&pid==targetPid){
                var f=System.Windows.Automation.AutomationElement.FocusedElement;
                if(f==null){Console.WriteLine("No accessible focus");return 1;}
                var c=f.Current;
                Console.WriteLine($"Role={c.ControlType.ProgrammaticName}, same process={c.ProcessId==pid}, has focus={c.HasKeyboardFocus}, password={c.IsPassword}");
                Console.WriteLine($"TextPattern={f.TryGetCurrentPattern(System.Windows.Automation.TextPattern.Pattern,out _)}, ValuePattern={f.TryGetCurrentPattern(System.Windows.Automation.ValuePattern.Pattern,out _)}, system caret={!CaretReader.SystemCaret(w).IsEmpty}");
                Console.WriteLine($"role class={c.ClassName}, framework={c.FrameworkId}, passwordKnown={f.GetCurrentPropertyValue(System.Windows.Automation.AutomationElement.IsPasswordProperty,true) is false}, bounds={c.BoundingRectangle}, offscreen={c.IsOffscreen}");
                if(f.TryGetCurrentPattern(System.Windows.Automation.TextPattern.Pattern,out var raw)){
                    var text=(System.Windows.Automation.TextPattern)raw;
                    var ranges=text.GetSelection();
                    Console.WriteLine($"selection={ranges.Length}");
                    if(ranges.Length==1){
                        var s=ranges[0];
                        var boxes=s.GetBoundingRectangles();
                        Console.WriteLine($"collapsed={s.CompareEndpoints(System.Windows.Automation.Text.TextPatternRangeEndpoint.Start,s,System.Windows.Automation.Text.TextPatternRangeEndpoint.End)==0}, rects={boxes.Length}, first={System.Linq.Enumerable.FirstOrDefault(boxes)}, readOnly={s.GetAttributeValue(System.Windows.Automation.TextPattern.IsReadOnlyAttribute)}");
                    }
                }
                if(f.TryGetCurrentPattern(System.Windows.Automation.ValuePattern.Pattern,out var val))Console.WriteLine("Value readonly="+((System.Windows.Automation.ValuePattern)val).Current.IsReadOnly);
                return 0;
            }
            System.Threading.Thread.Sleep(150);
        }
        Console.WriteLine("No foreground sample for that process");return 2;
    }
}
