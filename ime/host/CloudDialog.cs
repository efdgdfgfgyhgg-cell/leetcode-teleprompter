using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

sealed class CloudDialog:Window {
    readonly TextBox note;
    internal string Prompt=>note.Text.Trim();
    internal CloudDialog(Window owner,string prompt,Action editKey,Action<string> savePrompt){
        Owner=owner;Title="千问设置";
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        ShowInTaskbar=false;FontFamily=owner.FontFamily;FontSize=14;
        Foreground=Practice.Ink;Background=Brushes.White;
        Width=600;Height=456;MinWidth=500;MinHeight=400;
        MaxHeight=Math.Max(400,SystemParameters.WorkArea.Height-20);
        var wrap=new DockPanel{Margin=new Thickness(24,20,24,20)};Content=wrap;
        var head=new StackPanel();DockPanel.SetDock(head,Dock.Top);wrap.Children.Add(head);
        head.Children.Add(new TextBlock{Text="Qwen4-Max",FontSize=22,FontWeight=FontWeights.SemiBold});
        head.Children.Add(new TextBlock{Text="松开鼠标即发送选区、语言和提示词到千问北京节点。未得到可用代码时会用同一题图自动补问一次，两次调用均可能计费。拖动时按 Esc 或右键取消。请勿框选私人信息。",
            TextWrapping=TextWrapping.Wrap,LineHeight=22,Margin=new Thickness(0,8,0,14),Foreground=Practice.Muted});
        var row=new DockPanel();
        var key=new Button{Content="管理本机密钥"};
        key.Click+=(_,_)=>editKey();
        DockPanel.SetDock(key,Dock.Right);row.Children.Add(key);
        var label=new TextBlock{TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
        void Status(){label.Text=KeyVault.Exists()?"当前账户已保存加密密钥":"尚未设置可用密钥";}
        Activated+=(_,_)=>Status();Status();row.Children.Add(label);
        head.Children.Add(row);
        head.Children.Add(new TextBlock{Text="附加提示词",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,16,0,8)});
        var bottom=new StackPanel();DockPanel.SetDock(bottom,Dock.Bottom);wrap.Children.Add(bottom);
        var message=new TextBlock{Text="在本机加密保存，以后每次拍题自动使用。",Foreground=Practice.Muted,
            Margin=new Thickness(0,8,0,14),TextWrapping=TextWrapping.Wrap};
        bottom.Children.Add(message);
        var actions=new DockPanel();
        var save=Practice.Accent(new Button{Content="保存设置"});
        save.Click+=(_,_)=>{
            try{savePrompt(Prompt);}
            catch(Exception){message.Text="无法保存提示词，请检查本机目录的写入权限。";message.Foreground=Brushes.Firebrick;return;}
            DialogResult=true;
        };
        DockPanel.SetDock(save,Dock.Right);actions.Children.Add(save);
        var cancel=new Button{Content="取消",IsCancel=true};
        DockPanel.SetDock(cancel,Dock.Right);actions.Children.Add(cancel);
        var reset=new Button{Content="恢复默认",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0)};
        actions.Children.Add(reset);bottom.Children.Add(actions);
        note=new TextBox{MaxLength=1000,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,Text=prompt,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(8),BorderBrush=Practice.Rule};
        reset.Click+=(_,_)=>note.Text=Qwen.DefaultPrompt;
        wrap.Children.Add(note);
    }
}
