using System;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Security.Cryptography;
using System.Drawing;
public static class KeyVault {
    static string Folder { get {
        // Shared by the WPF host and the standalone .NET Framework key manager.
        string local=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..",".private"));
        if(File.Exists(Path.Combine(local,"qwen.dpapi")))return local;
        string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if(!String.IsNullOrEmpty(home)){
            string legacy=Path.Combine(home,"Desktop","leetcode-teleprompter","ime",".private");
            if(File.Exists(Path.Combine(legacy,"qwen.dpapi")))return legacy;
        }
        return local;
    } }
    static string FileName { get {return Path.Combine(Folder,"qwen.dpapi");} }
    static bool Valid(string s) {
        if (String.IsNullOrWhiteSpace(s)||s.Length<16||s.Length>512||!s.StartsWith("sk-",StringComparison.Ordinal)) return false;
        foreach(char ch in s) if(ch<33||ch>126)return false;
        return true;
    }
    static byte[] Encode(string s){
        if(!Valid(s))throw new ArgumentException();
        byte[] bytes=Encoding.UTF8.GetBytes(s);
        try{return ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser);}
        finally{Array.Clear(bytes,0,bytes.Length);}
    }
    static string Decode(byte[] b) {
        byte[] bytes=ProtectedData.Unprotect(b,null,DataProtectionScope.CurrentUser);
        try{return Encoding.UTF8.GetString(bytes);}finally{Array.Clear(bytes,0,bytes.Length);}
    }
    public static string Read(){
        if(!File.Exists(FileName))return "";
        var info=new FileInfo(FileName);
        if(info.Length>8192)throw new InvalidDataException();
        var value=Decode(File.ReadAllBytes(FileName));
        if(!Valid(value))throw new InvalidDataException();
        return value;
    }
    static void Store(string key) {
        byte[] bytes=Encode(key);
        if(Decode(bytes)!=key)throw new CryptographicException();
        Directory.CreateDirectory(Folder);
        string temp=Path.Combine(Folder,Guid.NewGuid().ToString("N")+".tmp");
        try {
            File.WriteAllBytes(temp,bytes);
            if(File.Exists(FileName))File.Replace(temp,FileName,null);else File.Move(temp,FileName);
            if(Read()!=key)throw new CryptographicException();
        } finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public static bool Exists(){try{return Read().Length>0;}catch{return false;}}
#if ENTRY
    [STAThread]static int Main(string[] args) {
        if(args.Length>0&&args[0]=="--status")return Exists()?0:2;
        if(args.Length>0&&args[0]=="--test"){
            string dummy="sk-local-test-only-"+Guid.NewGuid().ToString("N");
            try {
                var bytes=Encode(dummy);
                if(Decode(bytes)!=dummy||Encoding.UTF8.GetString(bytes).Contains(dummy)||Valid("bad"))return 1;
                Directory.CreateDirectory(Folder);
                string temp=Path.Combine(Folder,Guid.NewGuid().ToString("N")+".test");
                try{File.WriteAllBytes(temp,bytes);if(Decode(File.ReadAllBytes(temp))!=dummy)return 3;}
                finally{if(File.Exists(temp))File.Delete(temp);}
                return 0;
            }catch(Exception e){return e.HResult;}
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var form=new Form{Text="千问密钥  ·  本机保存 v2",StartPosition=FormStartPosition.CenterScreen,
            FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,
            ClientSize=new Size(520,254),Font=new Font("Microsoft YaHei UI",10),BackColor=Color.White};
        var head=new Label{Left=22,Top=18,Text="千问 API Key",AutoSize=true,Font=new Font(form.Font.FontFamily,14,FontStyle.Bold)};
        var text=new Label{Left=24,Top=58,Width=480,Height=30,Text="Qwen4-Max    /    北京节点    /    仅当前 Windows 账户可用"};
        var key=new TextBox{Left=26,Top=94,Width=465,MaxLength=550,UseSystemPasswordChar=true,ShortcutsEnabled=true};
        var note=new Label{Left=23,Top=132,Width=478,Height=58,ForeColor=Color.FromArgb(54,83,103),
            Text=Exists()?"已有加密密钥。输入新密钥并保存即可替换。":"请粘贴北京地域的密钥。保存时仅在本机加密，不联网。\n保存成功后窗口自动关闭。"};
        var cancel=new Button{Left=295,Top=198,Width=89,Height=34,Text="取消",DialogResult=DialogResult.Cancel};
        var save=new Button{Left=393,Top=198,Width=98,Height=34,Text="保存",BackColor=Color.FromArgb(29,90,174),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
        var remove=new Button{Left=24,Top=198,Width=108,Height=34,Text="移除密钥",Visible=File.Exists(FileName)};
        remove.Click+=delegate{
            if(MessageBox.Show(form,"确定从本机移除练习程序的千问密钥？","移除密钥",MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            try{File.Delete(FileName);form.Close();}catch{note.Text="移除失败，请检查目录权限。";}
        };
        save.Click+=delegate{
            var value=key.Text.Trim();
            if(!Valid(value)){note.Text="请检查密钥格式，应为 sk- 开头的完整密钥。";key.Focus();return;}
            try{Store(value);key.Clear();note.Text="密钥已加密保存。";form.Close();}
            catch(Exception ex){note.Text="无法保存  "+ex.GetType().Name+"  "+ex.HResult.ToString("X8");}
        };
        form.Controls.AddRange(new Control[]{head,text,key,note,remove,cancel,save});
        form.AcceptButton=save;form.CancelButton=cancel;
        form.Shown+=delegate{form.Activate();key.Focus();};
        Application.Run(form);
        return 0;
    }
#endif
}
