using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

static class AnswerPrompt {
    internal static string Load(string path){
        if(!File.Exists(path))return Qwen.DefaultPrompt;
        if(new FileInfo(path).Length>16384)throw new InvalidDataException();
        byte[] data=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
        try{
            var text=Encoding.UTF8.GetString(data);
            if(text.Length>1000)throw new InvalidDataException();
            return text;
        }finally{Array.Clear(data);}
    }
    internal static void Save(string path,string prompt){
        if(prompt.Length>1000)throw new InvalidDataException();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        byte[] data=Encoding.UTF8.GetBytes(prompt);
        try{
            File.WriteAllBytes(temp,ProtectedData.Protect(data,null,DataProtectionScope.CurrentUser));
            File.Move(temp,path,true);
        }finally{Array.Clear(data);if(File.Exists(temp))File.Delete(temp);}
    }
}
