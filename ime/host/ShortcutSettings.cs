using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

partial class Practice {
    readonly Hotkeys globalKeys=new();
    readonly string keyFile=Path.GetFullPath("../.private/hotkeys.local.json",AppContext.BaseDirectory);
    Dictionary<CommandKey,Chord> keys=Hotkeys.Defaults();
    string KeyName(CommandKey action)=>keys[action].ToString()
        .Replace("+Left","+←").Replace("+Right","+→").Replace("+Up","+↑").Replace("+Down","+↓");
    string CaptureLabel=>"框选题面   "+KeyName(CommandKey.Capture);

    void SetupKeys(StackPanel bottom){
        var row=new DockPanel();
        var settings=ActionButton(new Button(),"快捷键",EditKeys);
        DockPanel.SetDock(settings,Dock.Right);
        row.Children.Add(settings);
        row.Children.Add(status);
        bottom.Children.Add(row);
        if(!test){
            try{keys=Hotkeys.Load(keyFile);}
            catch(Exception){MessageBox.Show(this,"无法读取本机快捷键，暂用默认值。请打开「快捷键」重新保存。","快捷键");}
        }
        RefreshKeys();
    }
    void RefreshKeys(){
        follow.Content="跨软件提示   "+KeyName(CommandKey.Follow);
        follow.ToolTip=$"开启后全部快捷键全局生效，关闭后仅限主窗口。{KeyName(CommandKey.AlternateMode)} 切换逐行和多行。";
        prompt.ToolTip=KeyName(CommandKey.Hint)+" 显示或隐藏灰字与思路";
        snap.ToolTip=CaptureLabel;
        ShowMode();
        force=true;
    }
    bool LocalKey(KeyEventArgs e){
        if(globalKeys.Active||!ready||test)return false;
        Chord pressed=Chord.From(e);
        foreach(var pair in keys){
            if(pressed!=pair.Value)continue;
            if(!e.IsRepeat)RunKey(pair.Key);
            return true;
        }
        return false;
    }
    void RunKey(CommandKey action){
        if(!ready||!IsLoaded||selectingRegion||!IsEnabled||test)return;
        if(action==CommandKey.Follow){follow.IsChecked=follow.IsChecked!=true;return;}
        if(waiting)return;
        switch(action){
            case CommandKey.Capture:StartCapture(true);break;
            case CommandKey.Previous:
            case CommandKey.Next:
                int count=question.Items.Count;
                question.SelectedIndex=(index+count+(action==CommandKey.Previous?-1:1))%count;
                break;
            case CommandKey.Mode:
            case CommandKey.AlternateMode:ToggleWhole();break;
            case CommandKey.Hint:Toggle();break;
        }
    }

    void EditKeys(){
        if(waiting||selectingRegion||messageSource==null)return;
        var draft=new Dictionary<CommandKey,Chord>(keys);
        var dialog=new Window{Owner=this,Title="快捷键",WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=450,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,
            Background=Paper,FontFamily=FontFamily,FontSize=14};
        var body=new StackPanel{Margin=new Thickness(24,20,24,20)};
        dialog.Content=body;
        body.Children.Add(new TextBlock{Text="点击右侧输入框，直接按下新的组合键。",FontSize=17,
            FontWeight=FontWeights.SemiBold,Foreground=Ink});
        body.Children.Add(new TextBlock{Text="跨软件提示开启时全局生效，关闭后仅在主窗口生效。\n两组显示切换键控制同一模式。设置只保存在本机。",
            Foreground=Muted,Margin=new Thickness(0,8,0,12)});
        var note=new TextBlock{Foreground=Brushes.Firebrick,TextWrapping=TextWrapping.Wrap,
            MinHeight=32,Margin=new Thickness(0,6,0,4)};
        var boxes=new Dictionary<CommandKey,TextBox>();
        foreach(var action in Hotkeys.Actions){
            var row=new DockPanel{Margin=new Thickness(0,4,0,4)};
            var box=new TextBox{Text=draft[action].ToString(),IsReadOnly=true,Width=206,
                Padding=new Thickness(9,5,9,5),BorderBrush=Rule,Foreground=Ink};
            boxes[action]=box;
            InputMethod.SetIsInputMethodEnabled(box,false);
            box.PreviewKeyDown+=(_,e)=>{
                var chord=Chord.From(e);
                if(chord.Key is Key.Tab or Key.Escape)return;
                e.Handled=true;
                if(e.IsRepeat||chord.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift)return;
                if(!chord.Valid){note.Text="请用 Ctrl 或 Alt 组合键，或功能键（不含 F12）。";return;}
                draft[action]=chord;
                box.Text=chord.ToString();
                note.Text=Hotkeys.Validate(draft)??"";
            };
            DockPanel.SetDock(box,Dock.Right);row.Children.Add(box);
            row.Children.Add(new TextBlock{Text=Hotkeys.Label(action),VerticalAlignment=VerticalAlignment.Center,Foreground=Ink});
            body.Children.Add(row);
        }
        body.Children.Add(note);
        var buttons=new DockPanel();
        buttons.Children.Add(ActionButton(new Button(),"恢复默认",()=>{
            draft=Hotkeys.Defaults();
            foreach(var pair in boxes)pair.Value.Text=draft[pair.Key].ToString();
            note.Text="";
        }));
        var save=Accent(ActionButton(new Button(),"保存",()=>{
            if(globalKeys.Enable(messageSource.Handle,draft) is string error){note.Text=error;return;}
            try{Hotkeys.Save(keyFile,draft);}
            catch(Exception){globalKeys.Release();note.Text="无法保存，请检查本机设置目录的写入权限。";return;}
            if(follow.IsChecked!=true)globalKeys.Release();
            keys=draft;
            pinned=null;
            dialog.DialogResult=true;
        }));
        DockPanel.SetDock(save,Dock.Right);buttons.Children.Add(save);
        buttons.Children.Add(ActionButton(new Button{IsCancel=true,HorizontalAlignment=HorizontalAlignment.Right},"取消",()=>dialog.DialogResult=false));
        body.Children.Add(buttons);

        // Temporarily release registrations so the editor can receive the current chords.
        HideFollow();
        globalKeys.Release();
        bool saved=dialog.ShowDialog()==true;
        if(saved){RefreshKeys();Notify(Standby());}
        else if(follow.IsChecked==true&&globalKeys.Enable(messageSource.Handle,keys) is string error){
            follow.IsChecked=false;
            Notify(error,true);
        }
        if(IsActive)editor.Focus();
    }
}
