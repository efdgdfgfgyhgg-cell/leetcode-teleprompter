using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

partial class Practice {
    readonly Button repair=new(){Visibility=Visibility.Collapsed,ToolTip="仅在本机整理上一条答复，不会再次请求千问。下一次答复会替换它。"};
    string? pendingReply;
    int pendingLanguage;
    void HoldReply(string? reply,int requested){
        pendingReply=reply;
        pendingLanguage=requested;
        repair.Visibility=reply==null?Visibility.Collapsed:Visibility.Visible;
    }
    void ReviewReply(){
        if(pendingReply==null||waiting||selectingRegion)return;
        var dialog=new Window{Owner=this,Title="整理代码  /  "+lang.Items[pendingLanguage],
            Width=780,Height=550,MinWidth=540,MinHeight=380,Background=Paper,FontFamily=FontFamily,FontSize=14,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};
        var handle=new WindowInteropHelper(dialog).EnsureHandle();
        if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,19041)||!SetWindowDisplayAffinity(handle,0x11)||
           !GetWindowDisplayAffinity(handle,out var flag)||flag!=0x11){
            dialog.Close();Notify("无法确认窗口保护，未展示答复。",true);return;
        }
        var layout=new DockPanel{Margin=new Thickness(20)};
        dialog.Content=layout;
        var help=new TextBlock{Text="仅保留完整代码，删去说明文字、JSON 标记和代码围栏。保存前请核对，操作不会重新请求千问。",
            TextWrapping=TextWrapping.Wrap,Foreground=Ink,Margin=new Thickness(0,0,0,12)};
        DockPanel.SetDock(help,Dock.Top);layout.Children.Add(help);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
        DockPanel.SetDock(actions,Dock.Bottom);layout.Children.Add(actions);
        var ideaBox=new TextBox{MaxLength=Qwen.MaxIdea,Padding=new Thickness(8),ToolTip="可选的简短思路"};
        DockPanel.SetDock(ideaBox,Dock.Bottom);layout.Children.Add(ideaBox);
        var label=new TextBlock{Text="思路（可选）",Margin=new Thickness(0,10,0,6)};
        DockPanel.SetDock(label,Dock.Bottom);layout.Children.Add(label);
        var codeBox=new TextBox{Text=pendingReply,AcceptsReturn=true,AcceptsTab=true,FontFamily=new FontFamily("Consolas"),
            FontSize=16,Padding=new Thickness(10),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
        layout.Children.Add(codeBox);
        Answer? result=null;
        actions.Children.Add(new Button{IsCancel=true,Content="取消"});
        actions.Children.Add(Accent(ActionButton(new Button(),"保存为新练习",()=>{
            try{result=Qwen.ValidateAnswer(codeBox.Text,ideaBox.Text);dialog.DialogResult=true;}
            catch(AnswerError e){help.Text=e.Message;help.Foreground=Brushes.Firebrick;}
        })));
        if(dialog.ShowDialog()==true&&result!=null){
            HoldReply(null,pendingLanguage);
            AcceptAnswer(result,pendingLanguage);
            bool failed=dirty.Contains(received.Count-1);
            Notify(failed?"已载入，写入本机失败。":"已在本机整理并保存为新练习。",failed);
        }
        editor.Focus();
    }
}
