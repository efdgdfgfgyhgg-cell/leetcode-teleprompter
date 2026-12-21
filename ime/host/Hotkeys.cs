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
    public Chord? OtherZero=>Key switch{
        Key.D0=>new Chord(Mods,Key.NumPad0),Key.NumPad0=>new Chord(Mods,Key.D0),_=>null};
    public bool MatchesCapture(Chord pressed)=>this==pressed||OtherZero==pressed;
    public bool Matches(CommandKey action,Chord pressed)=>action==CommandKey.Capture?MatchesCapture(pressed):this==pressed;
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
    // Registration and local dispatch both give the crop shortcut first choice.
    public static readonly CommandKey[] Actions=Enum.GetValues<CommandKey>()
        .OrderByDescending(a=>a==CommandKey.Capture).ToArray();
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
            if(action!=CommandKey.Capture&&!used.Add((chord.Mods,chord.Vk)))return chord+" 重复，请为每项设置不同的按键";
        }
        return null;
    }
    public static string? CaptureConflict(Dictionary<CommandKey,Chord> map){
        var capture=map[CommandKey.Capture];
        foreach(var action in Actions){
            var chord=map[action];
            if(action!=CommandKey.Capture&&capture.MatchesCapture(chord))
                return $"截图优先，{Label(action)} 暂停，改为不同按键可恢复";
        }
        return null;
    }
    public static Dictionary<CommandKey,Chord> Load(string path)=>Load(path,out _);
    public static Dictionary<CommandKey,Chord> Load(string path,out bool startGlobal){
        startGlobal=false;
        if(!File.Exists(path))return Defaults();
        var strings=JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(path))!;
        var map=Actions.ToDictionary(a=>a,a=>Chord.Parse(strings[a.ToString()]));
        if(Validate(map) is string error)throw new InvalidDataException(error);
        startGlobal=strings.TryGetValue("StartGlobal",out var setting)&&bool.TryParse(setting,out bool value)&&value;
        return map;
    }
    public static void Save(string path,Dictionary<CommandKey,Chord> map,bool startGlobal=false){
        if(Validate(map) is string error)throw new InvalidDataException(error);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp=path+".tmp";
        try{
            var strings=Actions.ToDictionary(a=>a.ToString(),a=>map[a].ToString());
            strings["StartGlobal"]=startGlobal.ToString();
            File.WriteAllText(temp,JsonSerializer.Serialize(strings,new JsonSerializerOptions{WriteIndented=true}));
            File.Move(temp,path,true);
        }finally{File.Delete(temp);}
    }

    [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterHotKey(nint hwnd,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(nint hwnd,int id);
    const int First=0x4351;
    internal const int OtherZeroId=0x4360;
    nint owner;
    readonly Dictionary<int,(CommandKey Action,Chord Chord)> registered=new();
    readonly Dictionary<int,string> pending=new();
    public bool Active=>owner!=0;
    public bool Registered(CommandKey action)=>registered.ContainsKey(First+(int)action)||
        (action==CommandKey.Capture&&registered.ContainsKey(OtherZeroId));
    public Chord CaptureDisplay(Chord configured)=>!registered.ContainsKey(First+(int)CommandKey.Capture)&&
        registered.TryGetValue(OtherZeroId,out var alternate)?alternate.Chord:configured;
    public bool Waiting=>pending.Count>0;
    public string Warning {get;private set;}="";
    public string? Enable(nint hwnd,Dictionary<CommandKey,Chord> map){
        Release();
        if(Validate(map) is string error)return error;
        if(hwnd==0)return "窗口尚未就绪";
        owner=hwnd;
        RegisterMissing(map);
        return null;
    }
    void Register(int id,CommandKey action,Chord chord){
        if(registered.ContainsKey(id))return;
        if(!RegisterHotKey(owner,id,0x4000|(uint)chord.Mods,(uint)chord.Vk)){
            int code=Marshal.GetLastWin32Error();
            pending[id]=$"{Label(action)} {chord} "+(code==1409?"已被占用":$"注册失败 ({code})");
            return;
        }
        registered.Add(id,(action,chord));
        pending.Remove(id);
    }
    public void RegisterMissing(Dictionary<CommandKey,Chord> map){
        if(!Active)return;
        var capture=map[CommandKey.Capture];
        foreach(var action in Actions){
            Chord chord=map[action];
            if(action!=CommandKey.Capture&&capture.MatchesCapture(chord))continue;
            Register(First+(int)action,action,chord);
            // VK_0 and VK_NUMPAD0 need separate Windows registrations. Do not claim Insert.
            if(action==CommandKey.Capture&&capture.OtherZero is Chord alternate)
                Register(OtherZeroId,action,alternate);
        }
        var warnings=pending.Values.ToList();
        if(Waiting)warnings.Add("释放后自动重试");
        if(CaptureConflict(map) is string conflict)warnings.Add(conflict);
        Warning=string.Join("，",warnings);
    }
    public void Release(){
        foreach(int id in registered.Keys)UnregisterHotKey(owner,id);
        registered.Clear();
        pending.Clear();
        Warning="";
        owner=0;
    }
    public bool Match(nint id,nint detail,Dictionary<CommandKey,Chord> map,out CommandKey action){
        action=default;
        if(!registered.TryGetValue((int)id,out var binding))return false;
        action=binding.Action;
        var chord=binding.Chord;
        return map[action].Matches(action,chord)&&(int)detail==(chord.Vk<<16|(int)chord.Mods);
    }
}
