using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Forms=System.Windows.Forms;
using Rectangle=System.Drawing.Rectangle;

interface IQuestionService{
    bool Configured {get;}
    Task<Answer> Solve(byte[] png,string language,string prompt,CancellationToken token);
}
sealed class BeijingService:IQuestionService{
    public bool Configured=>KeyVault.Exists();
    public Task<Answer> Solve(byte[] png,string language,string prompt,CancellationToken token){
        string key;
        try{key=KeyVault.Read();}
        catch{throw new AnswerError("当前账户无法读取密钥，请重新设置。");}
        return Qwen.SolveAsync(Qwen.Client,key,png,language,prompt,token);
    }
}

partial class Practice {
    internal static readonly SolidColorBrush Ink=ColorOf("#172132"),Paper=ColorOf("#F2F5F8"),Muted=ColorOf("#53667C"),Rule=ColorOf("#D3DBE5");
    internal static Button Accent(Button b){
        b.Background=ColorOf("#235BBD");b.Foreground=Brushes.White;b.BorderBrush=b.Background;
        b.FontWeight=FontWeights.SemiBold;return b;
    }
    [DllImport("dwmapi.dll")] static extern int DwmFlush();
    const int HotKeyMessage=0x0312;
    bool selectingRegion,waiting;
    IQuestionService service=new BeijingService();
    HwndSource? messageSource;
    string extraPrompt=Qwen.DefaultPrompt;
    TargetArea? pinned;
    readonly Button snap=new(),forget=new();
    readonly TextBlock cloudNote=new(){VerticalAlignment=VerticalAlignment.Center,Foreground=Muted,
        TextTrimming=TextTrimming.CharacterEllipsis,FontSize=13};
    void SetupCapture(StackPanel commands,StackPanel bottom){
        commands.Children.Add(ActionButton(new Button(),"千问设置",Configure));
        commands.Children.Add(Accent(ActionButton(snap,CaptureLabel,()=>StartCapture(false))));
        snap.MinWidth=150;
        var info=new DockPanel{Margin=new Thickness(0,0,0,7)};
        ActionButton(forget,"解除固定选区",()=>{pinned=null;Notify(Standby());});
        DockPanel.SetDock(forget,Dock.Right);info.Children.Add(forget);
        bottom.Children.Insert(0,info);
        SourceInitialized+=(_,_)=>{
            var handle=new WindowInteropHelper(this).Handle;
            messageSource=HwndSource.FromHwnd(handle);
            messageSource?.AddHook(WindowMessage);
            Notify(Standby());
        };
        SetupFollow(info);
        ActionButton(repair,"整理代码",ReviewReply);
        DockPanel.SetDock(repair,Dock.Right);
        info.Children.Add(repair);
        info.Children.Add(cloudNote);
        Closing+=(_,e)=>{
            if(e.Cancel)return;
            messageSource?.RemoveHook(WindowMessage);
        };
    }
    nint WindowMessage(nint hwnd,int message,nint id,nint details,ref bool handled){
        if(message==HotKeyMessage&&globalKeys.Match(id,details,keys,out var action)){
            handled=true;
            Dispatcher.InvokeAsync(()=>{
                if(globalKeys.Match(id,details,keys,out _))RunKey(action);
            });
        }
        return 0;
    }
    string Standby()=>pinned!=null?$"固定选区已开启。原窗口按 {KeyName(CommandKey.Capture)} 直接发送，点击上方按钮可重新框选。":
        (globalKeys.Active?"全局":"主窗口")+"   ·   "+KeyName(CommandKey.Capture)+" 框选题面，预览后发送";
    void Notify(string text,bool error=false){
        cloudNote.Text=text;cloudNote.ToolTip=text;cloudNote.Foreground=error?ColorOf("#AD3C30"):Muted;
        forget.Visibility=pinned==null?Visibility.Collapsed:Visibility.Visible;
        snap.Content=waiting?"取消请求":CaptureLabel;
    }
    void ChangeKey(){
        var path=Path.Combine(AppContext.BaseDirectory,"QwenKey.exe");
        try{
            Process.Start(new ProcessStartInfo(path){UseShellExecute=false})?.Dispose();
        }catch(Win32Exception){MessageBox.Show(this,"未能打开密钥工具，请保留完整的发布目录。","千问设置");}
    }
    void Configure(){
        if(selectingRegion)return;
        var d=new CloudDialog(this,null,extraPrompt,lang.Text,false,pinned!=null,ChangeKey);
        if(d.ShowDialog()==true){
            if(d.ClearPin)pinned=null;
            extraPrompt=d.Prompt;
            if(!waiting)Notify(Standby());
        }
        editor.Focus();
    }
    void CancelRequest(){
        requests.Cancel();
        if(waiting){waiting=false;repair.IsEnabled=true;Notify("已取消本次显示，已发出的请求仍可能计费。");}
    }
    void RestoreForReview(){
        if(!IsVisible)Show();
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        Activate();editor.Focus();
    }
    async void StartCapture(bool hotkey){
        try{await CaptureQuestion(hotkey);}
        catch(Exception){
            CancelRequest();pinned=null;
            if(IsLoaded)Notify("本次练习未能完成，已停止自动发送。",true);
        }
    }
    async Task CaptureQuestion(bool hotkey){
        if(!ready||selectingRegion||!IsEnabled)return;
        HideFollow();
        if(waiting){if(!hotkey)CancelRequest();return;}
        if(!service.Configured){
            RestoreForReview();Notify("请先设置北京地域的千问密钥。",true);Configure();return;
        }
        selectingRegion=true;
        byte[]? png=null;
        bool hidden=false;
        try{
            var requested=language;
            var direct=hotkey?pinned:null;
            if(direct!=null){
                if(!direct.Active()){
                    pinned=null;
                    RestoreForReview();Notify("原窗口被遮挡、位置已变或不在前台。已解除固定，未截图发送，请重新框选。",true);
                    return;
                }
                using var image=CaptureGeometry.Grab(direct.Region,direct);
                png=CaptureGeometry.Png(image);
            }else{
                if(IsVisible&&WindowState!=WindowState.Minimized){Hide();hidden=true;}
                await Task.Delay(120);DwmFlush();
                var prior=TargetArea.GetForegroundWindow();
                Rectangle area;
                using(var picker=new RegionPicker(Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds)){
                    if(picker.ShowDialog()!=Forms.DialogResult.OK){Notify("已取消框选，没有发送图片。");return;}
                    area=picker.Selected;
                }
                await Task.Delay(100);DwmFlush();
                var candidate=(test||globalKeys.Active)?TargetArea.TryBind(prior,area):null;
                using(var image=CaptureGeometry.Grab(area))png=CaptureGeometry.Png(image);
                if(candidate!=null&&!candidate.Active())candidate=null;
                RestoreForReview();hidden=false;
                var dialog=new CloudDialog(this,png,extraPrompt,lang.Text,candidate!=null,pinned!=null,ChangeKey);
                if(dialog.ShowDialog()!=true){
                    Notify("已取消，没有发送图片。"+(pinned==null?"":"原固定选区仍有效。"));return;
                }
                extraPrompt=dialog.Prompt;
                pinned=dialog.Keep?candidate:null;
            }
            if(!ready||requested!=language)return;
            selectingRegion=false;
            await RequestAnswer(png,requested);
        }catch(AnswerError e){pinned=null;Notify(e.Message,true);}
         catch(Exception e)when(e is Win32Exception or ExternalException or InvalidOperationException or ArgumentException){
            pinned=null;Notify("无法取得有效选区，请回到题面窗口重试。",true);
        }finally{
            if(png!=null)Array.Clear(png);
            if(hidden)RestoreForReview();
            selectingRegion=false;
            if(IsActive)editor.Focus();
        }
    }
    async Task RequestAnswer(byte[] png,int requested){
        var token=requests.Begin();
        waiting=true;repair.IsEnabled=false;Notify("正在等待 Qwen4-Max 返回代码和思路…");
        try{
            var answer=await service.Solve(png,languages[requested],extraPrompt,token);
            if(!requests.Owns(token)||!ready||requested!=language)return;
            waiting=false;
            HoldReply(null,requested);
            AcceptAnswer(answer,requested);
            bool saved=!dirty.Contains(received.Count-1);
            Notify((saved?"已存入「我的拍题」，可查看完整代码、思路和改名。":"保存失败，请先保留当前窗口并检查目录权限。")+
                (pinned==null?"":"   ·   固定选区已开启"),!saved);
        }catch(OperationCanceledException){
            if(requests.Owns(token))Notify("请求超时，已保留原练习。",true);
        }catch(AnswerError e){
            if(requests.Owns(token)){
                HoldReply(e.Reply,requested);
                Notify("本次拍题 · "+e.Message,true);
            }
        }
         catch(HttpRequestException){if(requests.Owns(token))Notify("无法连接千问北京节点，已保留原练习。",true);}
         catch(IOException){if(requests.Owns(token))Notify("接收中断，已保留原练习。",true);}
        finally{
            repair.IsEnabled=!waiting||requests.Owns(token);
            if(requests.Owns(token)){
                requests.Cancel();waiting=false;snap.Content=CaptureLabel;
            }
        }
    }
}
