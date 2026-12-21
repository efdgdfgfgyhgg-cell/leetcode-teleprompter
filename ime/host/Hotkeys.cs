using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Input;

enum CommandKey { Capture, Previous, Next, Mode, Hint, Follow, AlternateMode }

readonly record struct Chord(ModifierKeys Mods, Key Key) {
    public static Chord From(KeyEventArgs e)=>new(Keyboard.Modifiers,e.Key switch{
        Key.System=>e.SystemKey,Key.ImeProcessed=>e.ImeProcessedKey,_=>e.Key});
    public int Vk=>KeyInterop.VirtualKeyFromKey(Key);
    public bool Valid=>Vk>0&&(Mods&~(ModifierKeys.Control|ModifierKeys.Alt|ModifierKeys.Shift))==0&&
        Key is not (Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.Escape or Key.Tab or Key.F12 or Key.ImeProcessed or Key.System)&&
        ((Mods&(ModifierKeys.Control|ModifierKeys.Alt))!=0||Key is >=Key.F1 and <=Key.F24);
    public override string ToString()=>new KeyGestureConverter().ConvertToInvariantString(new KeyGesture(Key,Mods))!;
    public static Chord Parse(string text){
        var gesture=(KeyGesture)new KeyGestureConverter().ConvertFromInvariantString(text)!;
        return new Chord(gesture.Modifiers,gesture.Key);
    }
}

sealed class Hotkeys {
    public static readonly CommandKey[] Actions=Enum.GetValues<CommandKey>();
    public static string Label(CommandKey action)=>action switch{
        CommandKey.Capture=>"框选搜题",CommandKey.Previous=>"上一题",CommandKey.Next=>"下一题",
        CommandKey.Mode=>"逐行 / 整段",CommandKey.Hint=>"显示 / 隐藏提示",
        CommandKey.Follow=>"跨软件提示",CommandKey.AlternateMode=>"逐行 / 多行（备用）",
        _=>throw new ArgumentOutOfRangeException(nameof(action))};
    public static Dictionary<CommandKey,Chord> Defaults()=>new(){
        [CommandKey.Capture]=Chord.Parse("Ctrl+Alt+Q"),
        [CommandKey.Previous]=Chord.Parse("F7"),[CommandKey.Next]=Chord.Parse("F8"),
        [CommandKey.Mode]=Chord.Parse("F9"),[CommandKey.Hint]=Chord.Parse("F6"),
        [CommandKey.Follow]=Chord.Parse("Ctrl+Alt+H"),[CommandKey.AlternateMode]=Chord.Parse("Ctrl+Alt+J")};
    public static string? Validate(Dictionary<CommandKey,Chord> map){
        var used=new HashSet<(ModifierKeys,int)>();
        foreach(var action in Actions){
            if(!map.TryGetValue(action,out var chord)||!chord.Valid)return Label(action)+" 的按键无效";
            if(!used.Add((chord.Mods,chord.Vk)))return chord+" 重复，请为每项设置不同的按键";
        }
        return null;
    }
    public static Dictionary<CommandKey,Chord> Load(string path){
        if(!File.Exists(path))return Defaults();
        var strings=JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(path))!;
        var map=Actions.ToDictionary(a=>a,a=>Chord.Parse(strings[a.ToString()]));
        if(Validate(map) is string error)throw new InvalidDataException(error);
        return map;
    }
    public static void Save(string path,Dictionary<CommandKey,Chord> map){
        if(Validate(map) is string error)throw new InvalidDataException(error);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp=path+".tmp";
        try{
            var strings=Actions.ToDictionary(a=>a.ToString(),a=>map[a].ToString());
            File.WriteAllText(temp,JsonSerializer.Serialize(strings,new JsonSerializerOptions{WriteIndented=true}));
            File.Move(temp,path,true);
        }finally{File.Delete(temp);}
    }

    [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterHotKey(nint hwnd,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(nint hwnd,int id);
    const int First=0x4351;
    nint owner;
    int count;
    public bool Active=>count==Actions.Length;
    public string? Enable(nint hwnd,Dictionary<CommandKey,Chord> map){
        Release();
        if(Validate(map) is string error)return error;
        if(hwnd==0)return "窗口尚未就绪";
        owner=hwnd;
        foreach(var action in Actions){
            Chord chord=map[action];
            if(!RegisterHotKey(hwnd,First+count,0x4000|(uint)chord.Mods,(uint)chord.Vk)){
                int code=Marshal.GetLastWin32Error();
                Release();
                return $"{Label(action)} {chord} "+(code==1409?"已被占用":$"注册失败 ({code})")+"，请在「快捷键」中更改";
            }
            count++;
        }
        return null;
    }
    public void Release(){
        while(count>0)UnregisterHotKey(owner,First+--count);
        owner=0;
    }
    public bool Match(nint id,nint detail,Dictionary<CommandKey,Chord> map,out CommandKey action){
        action=(CommandKey)(id-First);
        if(!Active||!map.TryGetValue(action,out var chord))return false;
        return (int)detail==(chord.Vk<<16|(int)chord.Mods);
    }
}
