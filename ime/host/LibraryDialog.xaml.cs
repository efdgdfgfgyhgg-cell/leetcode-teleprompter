using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

internal partial class LibraryDialog : Window {
    readonly IReadOnlyList<SavedAnswer> records;
    readonly string[] languages;
    readonly Func<int,string,bool> rename;
    internal int Selected=>records.Count-1-entries.SelectedIndex;
    internal LibraryDialog(Window owner,IReadOnlyList<SavedAnswer> items,string[] names,int active,Func<int,string,bool> save){
        records=items;languages=names;rename=save;
        InitializeComponent();
        Owner=owner;
        Practice.Accent(resume);
        if(items.Count==0){
            content.Visibility=resume.Visibility=Visibility.Collapsed;
            return;
        }
        empty.Visibility=Visibility.Collapsed;
        for(int i=items.Count-1;i>=0;i--)entries.Items.Add(Row(i));
        entries.SelectedIndex=active>=0?items.Count-1-active:0;
        entries.ScrollIntoView(entries.SelectedItem);
    }
    object Row(int i){
        var entry=records[i];
        return new {entry.Title,Detail=$"{entry.Created.LocalDateTime:MM-dd HH:mm}   ·   {languages[entry.Language]}   ·   {entry.Progress}"};
    }
    void SelectEntry(object sender,SelectionChangedEventArgs e){
        if(entries.SelectedIndex<0)return;
        var entry=records[Selected];
        titleBox.Text=entry.Title;
        solution.Text=entry.Solution.Code;
        draft.Text=entry.Draft;
        solution.ScrollToHome();draft.ScrollToHome();
        hint.Text=entry.Solution.Idea;
        resume.Content=entry.Draft.Length==0?"开始练习":entry.Progress=="已完成"?"查看练习":"继续练习";
        note.Text=$"{entry.Created.LocalDateTime:yyyy-MM-dd HH:mm}    ·    {languages[entry.Language]}    ·    {entry.Solution.Code.Split('\n').Length} 行";
    }
    void TitleKey(object sender,KeyEventArgs e){
        if(e.Key==Key.Enter){e.Handled=true;Rename(sender,e);}
    }
    void Rename(object sender,RoutedEventArgs e){
        if(entries.SelectedIndex<0)return;
        int row=entries.SelectedIndex,i=Selected;
        if(string.IsNullOrWhiteSpace(titleBox.Text)){note.Text="请填写题目名称。";titleBox.Focus();return;}
        if(!rename(i,titleBox.Text)){note.Text="题名未保存，请检查名称或目录权限。";return;}
        entries.Items[row]=Row(i);
        entries.SelectedIndex=row;
        titleBox.Text=records[i].Title;
        note.Text="题名已保存";
    }
    void Resume(object sender,RoutedEventArgs e){
        if(entries.SelectedIndex>=0)DialogResult=true;
    }
}
