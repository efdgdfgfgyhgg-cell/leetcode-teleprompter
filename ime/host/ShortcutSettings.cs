using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

partial class Practice {
    readonly Hotkeys globalKeys=new();
    bool startGlobal;
    readonly Button shortcutSettings=new();
    readonly string keyFile=Path.GetFullPath("../.private/hotkeys.local.json",AppContext.BaseDirectory);
    Dictionary<CommandKey,Chord> keys=Hotkeys.Defaults();
    string KeyName(CommandKey action)=>(action==CommandKey.Capture?globalKeys.CaptureDisplay(keys[action]):keys[action]).ToString()
        .Replace("+Left","+←").Replace("+Right","+→").Replace("+Up","+↑").Replace("+Down","+↓");
    bool CaptureGlobal=>globalKeys.Registered(CommandKey.Capture);
    string CaptureLabel=>globalKeys.Active&&!CaptureGlobal?"框选题面（按键占用）":"框选题面   "+KeyName(CommandKey.Capture);

    void ShowKeyStatus(){
        bool warning=globalKeys.Warning.Length>0;
        shortcutSettings.Content=warning?"快捷键 ⚠":"快捷键";
        shortcutSettings.ToolTip=warning?globalKeys.Warning:"设置按键和启动方式";
        snap.ToolTip=globalKeys.Active&&!CaptureGlobal?globalKeys.Warning:
            CaptureLabel+(keys[CommandKey.Capture].OtherZero!=null?"（主键盘 0 或小键盘 0，请开启 Num Lock）":"");
        if(!waiting)snap.Content=CaptureLabel;
    }

    void SetupKeys(StackPanel bottom){
        var row=new DockPanel();
        var settings=ActionButton(shortcutSettings,"快捷键",EditKeys);
        DockPanel.SetDock(settings,Dock.Right);
        row.Children.Add(settings);
        row.Children.Add(status);
        bottom.Children.Add(row);
        if(!test){
            try{keys=Hotkeys.Load(keyFile,out startGlobal);}
            catch(Exception){MessageBox.Show(this,"无法读取本机快捷键，暂用默认值。请打开「快捷键」重新保存。","快捷键");}
        }
        RefreshKeys();
    }
    void RefreshKeys(){
        follow.Content="跨软件提示   "+KeyName(CommandKey.Follow);
        follow.ToolTip=$"开启后全部快捷键全局生效，关闭后仅限主窗口。{KeyName(CommandKey.AlternateMode)} 切换逐行和多行。";
        prompt.ToolTip=KeyName(CommandKey.Hint)+" 显示或隐藏灰字与思路";
        ShowKeyStatus();
        ShowMode();
        force=true;
    }
    bool LocalKey(KeyEventArgs e){
        if(globalKeys.Active||!ready||test)return false;
        Chord pressed=Chord.From(e);
        foreach(var action in Hotkeys.Actions){
            if(!keys[action].Matches(action,pressed))continue;
            if(!e.IsRepeat)RunKey(action);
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
        body.Children.Add(new TextBlock{Text="跨软件提示开启时全局生效，关闭后仅在主窗口生效。\n截图键优先，其他冲突键暂时停用。设置只保存在本机。",
            Foreground=Muted,Margin=new Thickness(0,8,0,12)});
        var startup=new CheckBox{Content="启动时开启跨软件提示和全局快捷键",IsChecked=startGlobal,
            Margin=new Thickness(0,0,0,8),Foreground=Ink};
        body.Children.Add(startup);
        var note=new TextBlock{Foreground=Brushes.Firebrick,TextWrapping=TextWrapping.Wrap,
            Text=globalKeys.Warning,MinHeight=32,Margin=new Thickness(0,6,0,4)};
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
                note.Text=Hotkeys.Validate(draft)??Hotkeys.CaptureConflict(draft)??"";
            };
            DockPanel.SetDock(box,Dock.Right);row.Children.Add(box);
            row.Children.Add(new TextBlock{Text=Hotkeys.Label(action)+(action==CommandKey.Capture?"（两种 0 通用）":""),
                VerticalAlignment=VerticalAlignment.Center,Foreground=Ink});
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
            if(Hotkeys.Validate(draft) is string error){note.Text=error;return;}
            try{Hotkeys.Save(keyFile,draft,startup.IsChecked==true);}
            catch(Exception){note.Text="无法保存，请检查本机设置目录的写入权限。";return;}
            startGlobal=startup.IsChecked==true;
            keys=draft;
            dialog.DialogResult=true;
        }));
        DockPanel.SetDock(save,Dock.Right);buttons.Children.Add(save);
        buttons.Children.Add(ActionButton(new Button{IsCancel=true,HorizontalAlignment=HorizontalAlignment.Right},"取消",()=>dialog.DialogResult=false));
        body.Children.Add(buttons);

        // Temporarily release registrations so the editor can receive the current chords.
        HideFollow();
        globalKeys.Release();
        bool saved=dialog.ShowDialog()==true;
        if(follow.IsChecked==true&&globalKeys.Enable(messageSource.Handle,keys) is string error){
            follow.IsChecked=false;
            Notify(error,true);
        }else if(saved||globalKeys.Active)Notify(Standby());
        RefreshKeys();
        if(IsActive)editor.Focus();
    }
}
