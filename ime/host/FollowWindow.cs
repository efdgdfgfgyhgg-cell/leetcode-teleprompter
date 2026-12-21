using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Forms=System.Windows.Forms;

// A separate top-level window: the foreground editor must keep focus.
// Only put hint content into it after the capture exclusion was verified.
sealed class FollowWindow : Window {
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(nint h,uint value);
    [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(nint h,out uint value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint h,nint after,int x,int y,int w,int height,uint flags);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int GetStyle(nint h,int n);
    [DllImport("user32.dll",EntryPoint="SetWindowLongW")] static extern int SetStyle(nint h,int n,int style);
    const int Passive=0x08000000|0x00000020|0x00000080; // no activation, click through, tool window
    readonly TextBlock code=new(){FontFamily=new FontFamily("Consolas"),FontSize=17,Foreground=Brushes.Gainsboro,TextWrapping=TextWrapping.Wrap};
    readonly TextBlock indent=new(){FontFamily=new FontFamily("Microsoft YaHei UI"),FontSize=14,
        FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,5),TextWrapping=TextWrapping.Wrap};
    readonly TextBlock tip=new(){FontFamily=new FontFamily("Microsoft YaHei UI"),FontSize=13,Foreground=Brushes.PaleTurquoise,
        Margin=new Thickness(0,6,0,0),TextWrapping=TextWrapping.Wrap};
    readonly Border panel;
    readonly nint handle;
    internal bool Safe=>GetWindowDisplayAffinity(handle,out var affinity)&&affinity==0x11&&
        (GetStyle(handle,-20)&Passive)==Passive;
    internal FollowWindow(){
        WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
        ResizeMode=ResizeMode.NoResize;ShowActivated=false;ShowInTaskbar=false;Focusable=false;
        IsHitTestVisible=false;Topmost=true;Width=Height=1;
        var stack=new StackPanel();
        stack.Children.Add(indent);stack.Children.Add(code);stack.Children.Add(tip);
        Content=panel=new Border{Child=stack,CornerRadius=new CornerRadius(7),Padding=new Thickness(13,9,13,10),
            Background=new SolidColorBrush(Color.FromArgb(245,26,38,56)),BorderThickness=new Thickness(1),
            BorderBrush=new SolidColorBrush(Color.FromRgb(70,98,125)),ClipToBounds=true};
        handle=new WindowInteropHelper(this).EnsureHandle();
        SetStyle(handle,-20,GetStyle(handle,-20)|Passive);
        if(OperatingSystem.IsWindowsVersionAtLeast(10,0,19041))SetWindowDisplayAffinity(handle,0x11);
    }
    internal void Clear(){
        if(IsVisible)Hide();
        indent.Text=code.Text=tip.Text="";
    }
    internal bool Display(CaretHint hint,string explanation){
        if(!Safe){Clear();return false;}
        var c=hint.Caret;
        var screen=Forms.Screen.FromRectangle(c).WorkingArea;
        var dpi=VisualTreeHelper.GetDpi(this);
        var scale=dpi.DpiScaleX;
        double width=Math.Min(660,screen.Width/scale-20);
        double height=Math.Min(370,screen.Height/scale*0.45);
        if(width<100||height<110){Clear();return true;}
        var guide=hint.Match.Guide;
        indent.Visibility=guide==null?Visibility.Collapsed:Visibility.Visible;
        indent.Text=guide?.Label??"";
        indent.Foreground=guide?.Correction==true?Brushes.PeachPuff:Brushes.LightSkyBlue;
        code.Text=guide==null?hint.Match.Text:IndentGuide.Mark(hint.Match.Text,guide.Pending);
        tip.Text=explanation;
        tip.MaxWidth=Math.Min(width-30,448);
        code.MaxHeight=Math.Max(26,height-(guide==null?78:104));
        panel.Measure(new Size(width,height));
        int w=(int)Math.Ceiling(panel.DesiredSize.Width*scale),h=(int)Math.Ceiling(panel.DesiredSize.Height*scale);
        int x=Math.Clamp(c.Left-8,screen.Left+4,screen.Right-w-4);
        int y=c.Bottom+5;
        if(y+h>screen.Bottom-4)y=c.Top-h-5;
        y=Math.Max(screen.Top+4,y);
        if(!SetWindowPos(handle,-1,x,y,w,h,0x0010)||!Safe){Clear();return false;}
        if(!IsVisible)Show();
        if(!Safe){Clear();return false;}
        return true;
    }
}
