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
    readonly string promptFile=Path.GetFullPath("../.private/prompt.dpapi",AppContext.BaseDirectory);
    bool promptUnavailable;
    readonly Button snap=new();
    readonly TextBlock cloudNote=new(){VerticalAlignment=VerticalAlignment.Center,Foreground=Muted,
        TextTrimming=TextTrimming.CharacterEllipsis,FontSize=13};
    void SetupCapture(StackPanel commands,StackPanel bottom){
        commands.Children.Add(ActionButton(new Button(),"千问设置",Configure));
        commands.Children.Add(Accent(ActionButton(snap,CaptureLabel,()=>StartCapture(false))));
        snap.MinWidth=150;
        var info=new DockPanel{Margin=new Thickness(0,0,0,7)};
        if(!test){
            try{extraPrompt=AnswerPrompt.Load(promptFile);}
            catch(Exception){promptUnavailable=true;}
        }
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
    string Standby()=>promptUnavailable?"无法读取提示词，请在「千问设置」中重新保存。":
        globalKeys.Active&&!CaptureGlobal?globalKeys.Warning:
        (CaptureGlobal?"全局":"主窗口")+"   ·   "+KeyName(CommandKey.Capture)+" 框选题面，松开即发给千问"+
        (globalKeys.Warning.Length>0?"   ·   "+globalKeys.Warning:"");
    void Notify(string text,bool error=false){
        cloudNote.Text=text;cloudNote.ToolTip=text;cloudNote.Foreground=error?ColorOf("#AD3C30"):Muted;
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
        var d=new CloudDialog(this,extraPrompt,ChangeKey,prompt=>AnswerPrompt.Save(promptFile,prompt));
        if(d.ShowDialog()==true){
            promptUnavailable=false;
            extraPrompt=d.Prompt;
            if(!waiting)Notify(Standby());
        }
        editor.Focus();
    }
    void CancelRequest(){
        requests.Cancel();
        if(waiting){waiting=false;repair.IsEnabled=true;Notify("已取消本次显示，已发出的请求仍可能计费。");}
    }
    void CaptureNotice(string text,bool error=false){
        Notify(text,error);
        if(!IsActive&&on&&candidate?.Safe==true&&follow.IsChecked==true){
            HideFollow();
            var pos=Forms.Cursor.Position;
            var hint=new CaretHint(new Rectangle(pos.X,pos.Y,1,12),new FollowMatch(0,text));
            if(candidate.Display(hint,""))noticeUntil=Environment.TickCount64+(error?3500:950);
        }
    }
    async void StartCapture(bool hotkey){
        try{await CaptureQuestion(hotkey);}
        catch(Exception){
            CancelRequest();
            if(IsLoaded)CaptureNotice("本次拍题未能完成，请重试。",true);
        }
    }
    async Task CaptureQuestion(bool hotkey){
        if(!ready||selectingRegion||!IsEnabled)return;
        if(waiting){if(!hotkey)CancelRequest();return;}
        HideFollow();
        if(promptUnavailable){CaptureNotice(Standby(),true);return;}
        if(!service.Configured){CaptureNotice("请先在「千问设置」配置可用密钥，未截图。",true);return;}
        selectingRegion=true;
        byte[]? png=null;
        try{
            int requested=language;
            if(WindowState!=WindowState.Minimized)WindowState=WindowState.Minimized;
            await Task.Delay(160);
            if(!IsLoaded||!ready)return;
            DwmFlush();
            using(var picker=new RegionPicker(Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds,true)){
                if(picker.ShowDialog()!=Forms.DialogResult.OK||picker.ImageBytes==null){
                    if(picker.Failure is string error)CaptureNotice(error,true);
                    else Notify("已取消框选，没有发送图片。");
                    return;
                }
                png=picker.ImageBytes;
                picker.ImageBytes=null;
            }
            if(!IsLoaded||!ready||requested!=language)return;
            selectingRegion=false;
            await RequestAnswer(png,requested);
        }catch(AnswerError e){CaptureNotice(e.Message,true);}
         catch(Exception e)when(e is Win32Exception or ExternalException or InvalidOperationException or ArgumentException){
            CaptureNotice("无法取得有效选区，请回到题面窗口重试。",true);
        }finally{
            if(png!=null)Array.Clear(png);
            selectingRegion=false;
        }
    }
    async Task RequestAnswer(byte[] png,int requested){
        var token=requests.Begin();
        waiting=true;repair.IsEnabled=false;CaptureNotice("千问正在解题…");
        try{
            var answer=await service.Solve(png,languages[requested],extraPrompt,token);
            if(!requests.Owns(token)||!ready||requested!=language)return;
            waiting=false;
            HoldReply(null,requested);
            AcceptAnswer(answer,requested);
            bool saved=!dirty.Contains(received.Count-1);
            CaptureNotice(saved?"答案已就绪，切到输入框开始练习。":"答案已加载，保存失败，请检查目录权限。",!saved);
        }catch(OperationCanceledException){
            if(requests.Owns(token))CaptureNotice("请求超时，已保留原练习。",true);
        }catch(AnswerError e){
            if(requests.Owns(token)){
                HoldReply(e.Reply,requested);
                CaptureNotice("本次拍题 · "+e.Message,true);
            }
        }
         catch(HttpRequestException){if(requests.Owns(token))CaptureNotice("无法连接千问北京节点，已保留原练习。",true);}
         catch(IOException){if(requests.Owns(token))CaptureNotice("接收中断，已保留原练习。",true);}
        finally{
            repair.IsEnabled=!waiting||requests.Owns(token);
            if(requests.Owns(token)){
                requests.Cancel();waiting=false;snap.Content=CaptureLabel;
            }
        }
    }
}
