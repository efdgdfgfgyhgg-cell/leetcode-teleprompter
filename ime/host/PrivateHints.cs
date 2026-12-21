using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

// Windows capture preference for the suggestion layer only. Text, editor chrome
// and settings remain ordinary, visible windows.
partial class Practice {
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(nint h,uint value);
    [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(nint h,out uint value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint h,nint other,int x,int y,int w,int height,uint flags);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int GetStyle(nint h,int n);
    [DllImport("user32.dll",EntryPoint="SetWindowLongW")] static extern int SetStyle(nint h,int n,int style);
    readonly Canvas glyphs=new(){IsHitTestVisible=false};
    readonly CheckBox protect=new(){
        Content="保护提示",VerticalAlignment=VerticalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,
        Margin=new Thickness(18,0,0,0),Foreground=Muted,Focusable=false,
        ToolTip="请求 Windows 在支持的截图和共享中排除灰字和思路。正文、设置及工具栏仍可见，请以接收端为准。"
    };
    Window? privateWindow;
    nint privateHandle;
    bool privateReady;
    (int x,int y,int w,int h) privateBox;
    bool Protected=>protect.IsChecked==true;
    void ConfigureProtection(StackPanel bar){
        bar.Children.Add(protect);
        layer.Children.Add(glyphs);
        glyphs.Children.Add(tail);glyphs.Children.Add(rest);glyphs.Children.Add(idea);glyphs.Children.Add(indentHint);
        protect.IsChecked=!test;
        protect.Checked+=(_,_)=>ApplyProtection();
        protect.Unchecked+=(_,_)=>ApplyProtection();
        LocationChanged+=(_,_)=>AlignHints();
        scroll.ScrollChanged+=(_,_)=>AlignHints();
        SizeChanged+=(_,_)=>Dispatcher.InvokeAsync(AlignHints);
        DpiChanged+=(_,_)=>Dispatcher.InvokeAsync(AlignHints);
        StateChanged+=(_,_)=>Dispatcher.InvokeAsync(AlignHints);
        IsVisibleChanged+=(_,_)=>{if(!IsVisible)ConcealOverlay();};
        Deactivated+=(_,_)=>ConcealOverlay();
    }
    void ConcealOverlay(){
        if(privateWindow?.IsVisible==true)privateWindow.Hide();
        privateBox=default;
    }
    void StopOverlay(){
        HidePrompt();ConcealOverlay();
        privateReady=false;
        if(privateWindow!=null){
            privateWindow.Content=null;privateWindow.Close();privateWindow=null;privateHandle=0;
        }
    }
    void ApplyProtection(){
        if(!ready)return;
        StopOverlay();
        layer.Children.Remove(glyphs);
        glyphs.RenderTransform=Transform.Identity;
        if(!Protected){
            layer.Children.Add(glyphs);
            if(!waiting)Notify(Standby());
        }else{
            if(OperatingSystem.IsWindowsVersionAtLeast(10,0,19041)){
                var win=new Window{
                    Owner=this,WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,
                    ResizeMode=ResizeMode.NoResize,ShowActivated=false,ShowInTaskbar=false,Focusable=false,
                    IsHitTestVisible=false,Content=glyphs,Width=1,Height=1,Left=Left,Top=Top
                };
                privateWindow=win;
                privateHandle=new WindowInteropHelper(win).EnsureHandle();
                const int passive=0x08000020;
                SetStyle(privateHandle,-20,GetStyle(privateHandle,-20)|passive);
                privateReady=(GetStyle(privateHandle,-20)&passive)==passive&&
                    SetWindowDisplayAffinity(privateHandle,0x11)&&GetWindowDisplayAffinity(privateHandle,out var a)&&a==0x11;
            }
            if(!privateReady)Notify("Windows 提示保护不可用。已暂停提示，取消勾选后可正常显示。",true);
        }
        force=true;
        Publish();
        if(IsActive)editor.Focus();
    }
    void AlignHints(){
        if(!ready||!Protected||!privateReady||privateWindow==null||!IsLoaded)return;
        if(!IsVisible||!IsActive||WindowState==WindowState.Minimized||!editor.IsKeyboardFocused||
           !on||!layer.IsVisible||scroll.ViewportWidth<=0||scroll.ViewportHeight<=0){ConcealOverlay();return;}
        var from=layer.PointToScreen(new Point(scroll.HorizontalOffset,scroll.VerticalOffset));
        var to=layer.PointToScreen(new Point(scroll.HorizontalOffset+scroll.ViewportWidth,scroll.VerticalOffset+scroll.ViewportHeight));
        int x=(int)Math.Round(from.X),y=(int)Math.Round(from.Y);
        int w=(int)Math.Round(to.X)-x,h=(int)Math.Round(to.Y)-y;
        if(w<1||h<1){ConcealOverlay();return;}
        var dpi=VisualTreeHelper.GetDpi(layer);
        double ox=(from.X-x)/dpi.DpiScaleX-scroll.HorizontalOffset;
        double oy=(from.Y-y)/dpi.DpiScaleY-scroll.VerticalOffset;
        if(glyphs.RenderTransform is not TranslateTransform t||t.X!=ox||t.Y!=oy)
            glyphs.RenderTransform=new TranslateTransform(ox,oy);
        if(privateBox!=(x,y,w,h)||!privateWindow.IsVisible){
            if(!SetWindowPos(privateHandle,0,x,y,w,h,0x14)||
               !GetWindowDisplayAffinity(privateHandle,out var current)||current!=0x11){
                ConcealOverlay();privateReady=false;
                Notify("窗口保护不可用。已暂停提示。",true);return;
            }
            if(!privateWindow.IsVisible)privateWindow.Show();
            privateBox=(x,y,w,h);
        }
    }
}
