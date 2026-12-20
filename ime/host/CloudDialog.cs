using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;

sealed class CloudDialog:Window {
    readonly TextBox note;
    readonly CheckBox remember;
    internal string Prompt=>note.Text.Trim();
    internal bool Keep=>remember.IsEnabled&&remember.IsChecked==true;
    internal bool ClearPin {get;private set;}
    internal CloudDialog(Window owner,byte[]? png,string prompt,string language,bool canPin,bool hasPin,Action editKey){
        bool send=png!=null;
        Owner=owner;Title=send?"确认发送题面":"千问设置";
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        WindowStyle=WindowStyle.SingleBorderWindow;ResizeMode=ResizeMode.CanResize;
        ShowInTaskbar=false;FontFamily=owner.FontFamily;FontSize=14;
        Foreground=Practice.Ink;Background=Brushes.White;
        Width=send?740:604;Height=send?646:450;
        MinWidth=520;MinHeight=send?470:385;
        MaxHeight=Math.Max(400,SystemParameters.WorkArea.Height-20);
        var wrap=new DockPanel{Margin=new Thickness(24,20,24,20)};Content=wrap;
        var head=new StackPanel();DockPanel.SetDock(head,Dock.Top);wrap.Children.Add(head);
        head.Children.Add(new TextBlock{Text=send?"确认题面":"Qwen4-Max",FontSize=22,FontWeight=FontWeights.SemiBold});
        var description=new TextBlock{Text=send?$"仅发送下图、{language} 和解题提示词至千问北京节点。按服务商规则计费。":
            "北京节点   ·   按量调用   ·   支持图片输入\ncn-beijing.maas.qianwenaiapi.com/compatible-mode/v1",
            TextWrapping=TextWrapping.Wrap,FontSize=13,LineHeight=20,Margin=new Thickness(0,8,0,15),Foreground=Practice.Muted};
        head.Children.Add(description);
        var bottom=new StackPanel();DockPanel.SetDock(bottom,Dock.Bottom);wrap.Children.Add(bottom);
        bottom.Children.Add(new TextBlock{Text="附加提示词",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,12,0,7)});
        note=new TextBox{MaxLength=1000,Height=78,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,Text=prompt,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(8),BorderBrush=Practice.Rule};
        bottom.Children.Add(note);
        remember=new CheckBox{Content="本次运行记住选区，再按快捷键直接发送该区域",IsEnabled=canPin,
            IsChecked=false,Margin=new Thickness(0,12,0,4),VerticalContentAlignment=VerticalAlignment.Center};
        if(send){
            bottom.Children.Add(remember);
            bottom.Children.Add(new TextBlock{Text=canPin?"仅限原前台窗口且位置未变。发送前请确认该区域没有个人信息。":
                  "当前选区无法绑定单个前台窗口，这次仅发送预览图。",
                  Foreground=Practice.Muted,FontSize=12,TextWrapping=TextWrapping.Wrap});
        }else{
            bottom.Children.Add(new TextBlock{Text="附加提示词仅本次运行有效。系统提示词要求返回完整代码和简短中文思路。",TextWrapping=TextWrapping.Wrap,
                Foreground=Practice.Muted,FontSize=12,Margin=new Thickness(0,10,0,0)});
        }
        var actions=new DockPanel{Margin=new Thickness(0,17,0,0)};bottom.Children.Add(actions);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal};DockPanel.SetDock(buttons,Dock.Right);actions.Children.Add(buttons);
        var cancel=new Button{Content="取消",IsCancel=true};buttons.Children.Add(cancel);
        var ok=Practice.Accent(new Button{Content=send?"发送给 Qwen4-Max":"应用设置"});
        ok.Click+=(_,_)=>DialogResult=true;buttons.Children.Add(ok);
        if(hasPin&&!send){
            var reset=new Button{Content="解除固定选区",HorizontalAlignment=HorizontalAlignment.Left};
            reset.Click+=(_,_)=>{ClearPin=true;reset.Content="应用后解除";reset.IsEnabled=false;};actions.Children.Add(reset);
        }
        if(send){
            var src=new BitmapImage();
            using(var stream=new MemoryStream(png!)){
                src.BeginInit();src.CacheOption=BitmapCacheOption.OnLoad;src.StreamSource=stream;src.EndInit();src.Freeze();
            }
            var image=new Image{Source=src,Stretch=Stretch.Uniform};
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            wrap.Children.Add(new Border{Child=image,Background=Practice.Paper,Padding=new Thickness(5),CornerRadius=new CornerRadius(6)});
        }else{
            var row=new DockPanel{VerticalAlignment=VerticalAlignment.Center};
            var key=new Button{Content="管理本机密钥"};
            key.Click+=(_,_)=>editKey();
            DockPanel.SetDock(key,Dock.Right);row.Children.Add(key);
            var label=new TextBlock{TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
            void Status(){label.Text=KeyVault.Exists()?"当前账户已保存加密密钥":"尚未设置可用密钥";}
            Activated+=(_,_)=>Status();Status();row.Children.Add(label);
            wrap.Children.Add(row);
        }
    }
}
