using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

partial class Practice {
    readonly AnswerHistory history=new(Path.GetFullPath("../.private/answers",AppContext.BaseDirectory));
    readonly Button library=new();
    readonly HashSet<int> dirty=new();
    readonly DispatcherTimer saveDelay=new(){Interval=TimeSpan.FromMilliseconds(500)};
    int unreadable;
    void InitializeHistory(){
        saveDelay.Tick+=(_,_)=>FlushHistory();
        if(test)return;
        foreach(var entry in history.Read(out unreadable))AddEntry(entry);
        whole=history.Whole;
        ShowMode();
        Closing+=(_,e)=>{
            FlushHistory();
            if(dirty.Count>0&&MessageBox.Show(this,"有拍题记录未保存。仍要退出并放弃未保存的更改吗？",
                "我的拍题",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)
                e.Cancel=true;
        };
    }
    string Label(SavedAnswer item)=>$"{item.Title}   ·   {lang.Items[item.Language]}";
    void AddEntry(SavedAnswer item){
        received.Add(item);
        question.Items.Add(Label(item));
        library.ToolTip=$"共 {received.Count} 道拍题，查看代码、修改题名或继续练习";
    }
    void TrackDraft(){
        if(selecting||index<bank.Length)return;
        int i=index-bank.Length;
        var entry=received[i] with {Draft=editor.Text};
        received[i]=entry;
        dirty.Add(i);
        saveDelay.Stop();
        if(Preview.Normalize(entry.Draft)==entry.Solution.Code)FlushHistory();
        else saveDelay.Start();
    }
    void FlushHistory(){
        saveDelay.Stop();
        foreach(int i in dirty.ToArray())if(test||history.Save(received[i]))dirty.Remove(i);
    }
    string SaveStatus(){
        if(dirty.Count!=0)return saveDelay.IsEnabled?"正在保存拍题…":"拍题未保存，请检查磁盘和目录权限";
        if(unreadable>0)return $"有 {unreadable} 条记录无法读取，原文件已保留";
        return index<bank.Length?"内置题草稿仅本次保留":"当前练习已保存到「我的拍题」";
    }
    bool RenameEntry(int i,string title){
        var entry=received[i] with {Title=title.Trim()};
        if(!entry.Valid()||(!test&&!history.Save(entry)))return false;
        received[i]=entry;
        dirty.Remove(i);
        selecting=true;
        question.Items[bank.Length+i]=Label(entry);
        question.SelectedIndex=index;
        selecting=false;
        return true;
    }
    void OpenLibrary(){
        if(selectingRegion||waiting){Notify("请先完成或取消当前拍题。");return;}
        FlushHistory();
        var dialog=new LibraryDialog(this,received,lang.Items.Cast<string>().ToArray(),index-bank.Length,RenameEntry);
        if(dialog.ShowDialog()==true)question.SelectedIndex=bank.Length+dialog.Selected;
        editor.Focus();
    }
}
