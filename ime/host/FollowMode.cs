using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

partial class Practice {
    readonly CheckBox follow=new(){
        Content="跨软件提示",VerticalAlignment=VerticalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,
        Margin=new Thickness(16,0,0,0),Focusable=false,Foreground=Ink};
    readonly DispatcherTimer followTimer=new(){Interval=TimeSpan.FromMilliseconds(85)};
    readonly DispatcherTimer retryKeys=new(){Interval=TimeSpan.FromSeconds(2)};
    FollowWindow? candidate;
    bool reading;
    long lastMatch,noticeUntil;
    int generation;
    nint lastWindow;
    ClientCaret? tracker;
    string client="";
    void SetupFollow(DockPanel info){
        if(test)return;
        DockPanel.SetDock(follow,Dock.Right);
        info.Children.Add(follow);
        Activated+=(_,_)=>HideFollow();
        follow.Checked+=(_,_)=>StartFollow();
        follow.Unchecked+=(_,_)=>StopFollow();
        followTimer.Tick+=(_,_)=>CheckCaret();
        retryKeys.Tick+=(_,_)=>{
            if(!globalKeys.Waiting)return;
            bool idle=cloudNote.Text==Standby();
            globalKeys.RegisterMissing(keys);
            ShowKeyStatus();
            if(idle)Notify(Standby());
        };
        Closing+=(_,e)=>{
            if(e.Cancel)return;
            StopFollow();
        };
    }
    void HideFollow(){
        generation++;noticeUntil=0;candidate?.Clear();lastWindow=0;tracker=null;client="";
    }
    void StartFollow(){
        if(globalKeys.Enable(messageSource?.Handle??0,keys) is string error){
            follow.IsChecked=false;
            Notify(error,true);
            return;
        }
        try{
            candidate=new FollowWindow();
            if(!candidate.Safe){FailFollow();return;}
            if(!on)Toggle();
            followTimer.Start();
            retryKeys.Start();
            ShowKeyStatus();
            Notify(Standby());
        }catch(Exception){FailFollow();}
    }
    void StopFollow(){
        followTimer.Stop();retryKeys.Stop();HideFollow();
        globalKeys.Release();
        ShowKeyStatus();
        candidate?.Close();candidate=null;
        if(!waiting)Notify(Standby());
    }
    void FailFollow(){
        follow.IsChecked=false;
        Notify("未能确认浮窗捕获保护，已关闭跨软件提示。",true);
    }
    bool AllowFollow=>globalKeys.Active&&ready&&on&&!IsActive&&IsEnabled&&IsVisible&&!selectingRegion&&!waiting&&follow.IsChecked==true;
    async void CheckCaret(){
        if(noticeUntil!=0){
            if(Environment.TickCount64<noticeUntil&&!IsActive&&on&&candidate?.Safe==true)return;
            HideFollow();
        }
        var window=TargetArea.GetForegroundWindow();
        if(!AllowFollow||window==0){if(lastWindow!=0)HideFollow();return;}
        if(candidate==null||!candidate.Safe){FailFollow();return;}
        if(lastWindow!=window){
            HideFollow();lastWindow=window;
            try{client=ClientCaret.Client(window);}catch(Exception){return;}
            if(client.Length>0)tracker=new ClientCaret();
        }
        if(Environment.TickCount64-lastMatch>360)candidate?.Clear();
        if(reading)return;
        int ticket=generation;
        var code=Code;
        bool multiple=whole,python=language==0;
        long startedAt=Environment.TickCount64;
        reading=true;
        try{
            var geometry=tracker;
            var app=client;
            var hint=await Task.Run(()=>{
                var found=CaretReader.Read(window,code,multiple,app,python:python);
                if(found!=null||geometry==null)return found;
                if(app=="飞书"){
                    var field=System.Windows.Automation.AutomationElement.FocusedElement;
                    if(field==null||field.TryGetCurrentPattern(System.Windows.Automation.TextPattern.Pattern,out _))return null;
                }
                return geometry.Read(window,app,code,multiple);
            });
            if(ticket!=generation||!AllowFollow||candidate==null)return;
            if(hint==null||Environment.TickCount64-startedAt>600||!CaretReader.Current(window,hint.Caret)){
                candidate.Clear();return;
            }
            int row=hint.Match.Row;
            string explanation=ActiveAnswer?.Idea??(language==0&&row<bank[index].steps.Length?bank[index].steps[row]:bank[index].idea);
            if(!candidate.Display(hint,explanation)){FailFollow();return;}
            lastMatch=Environment.TickCount64;
        }catch(Exception){
            // Providers may go away or refuse access between any two UIA operations.
            if(ticket==generation)candidate?.Clear();
        }finally{reading=false;}
    }
}
