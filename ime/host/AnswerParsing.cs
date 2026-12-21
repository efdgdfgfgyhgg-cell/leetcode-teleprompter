using System;
using System.Linq;
using System.Text;
using System.Text.Json;

static partial class Qwen {
    internal const string MissingIdea="本题未返回简短思路，可直接练习代码。";
    static readonly JsonDocumentOptions ResponseOptions=new(){MaxDepth=16,AllowTrailingCommas=true};
    static JsonElement Field(JsonElement value,params string[] names){
        if(value.ValueKind==JsonValueKind.Object)
            foreach(var key in names)
                foreach(var prop in value.EnumerateObject())
                    if(string.Equals(prop.Name,key,StringComparison.OrdinalIgnoreCase))return prop.Value;
        return default;
    }
    static string TextValue(JsonElement element)=>element.ValueKind==JsonValueKind.String?element.GetString()??"":"";
    // Only the final assistant content can become a practice answer. Never use
    // reasoning_content, raw HTTP bodies, tool calls or error details as a fallback.
    internal static Answer Parse(string raw){
        if(raw.Length>256*1024)throw new AnswerError("千问返回内容过长。");
        try{
            using var doc=JsonDocument.Parse(raw.TrimStart('\uFEFF'),ResponseOptions);
            var root=doc.RootElement;
            if(Field(root,"error").ValueKind==JsonValueKind.Object)throw new AnswerError("千问服务返回错误，未生成新题。");
            var choices=Field(root,"choices");
            if(choices.ValueKind!=JsonValueKind.Array)choices=Field(Field(root,"output"),"choices");
            if(choices.ValueKind!=JsonValueKind.Array||choices.GetArrayLength()==0)
                throw new AnswerError("响应中缺少答案列表，未生成新题。");
            var choice=choices[0];
            var end=TextValue(Field(choice,"finish_reason"));
            if(end!="stop")throw new AnswerError(end switch{
                "length"=>"本次答案被截断，请缩小题目范围或要求简短解法。",
                "content_filter"=>"本次回答被服务端过滤，未生成新题。",
                _=>"无法确认答案完整，未生成新题。"});
            var content=Field(Field(choice,"message"),"content");
            string text=TextValue(content);
            if(content.ValueKind==JsonValueKind.Object)text=content.GetRawText();
            if(content.ValueKind==JsonValueKind.Array){
                var parts=new StringBuilder();
                foreach(var part in content.EnumerateArray()){
                    var kind=TextValue(Field(part,"type"));
                    if(kind is "" or "text" or "output_text")parts.Append(TextValue(Field(part,"text")));
                }
                text=parts.ToString();
            }
            if(string.IsNullOrWhiteSpace(text))throw new AnswerError("千问没有返回答案正文，未生成新题。");
            return ReadContent(text.Trim().TrimStart('\uFEFF'));
        }catch(JsonException){throw new AnswerError("千问响应不是完整的 JSON，未生成新题。");}
        catch(InvalidOperationException){throw new AnswerError("千问响应包含无效字段，未生成新题。");}
    }
    static string? SingleFence(string text,out string tag){
        tag="";
        var fence=new string((char)96,3);
        int first=text.IndexOf(fence,StringComparison.Ordinal);
        if(first<0){fence="~~~";first=text.IndexOf(fence,StringComparison.Ordinal);}
        if(first<0)return null;
        int start=text.IndexOf('\n',first+3);
        if(start<0)return null;
        int end=text.IndexOf(fence,start+1,StringComparison.Ordinal);
        if(end<0||text.IndexOf(fence,end+3,StringComparison.Ordinal)>=0)return null;
        tag=text[(first+3)..start].Trim().ToLowerInvariant();
        return text[(start+1)..end].TrimEnd('\r','\n');
    }
    // Some responses contain literal line breaks inside JSON strings.
    static string EscapeLineBreaks(string s){
        var result=new StringBuilder(s.Length);
        bool quoted=false,escaped=false;
        foreach(char c in s){
            if(escaped){escaped=false;result.Append(c);continue;}
            if(quoted&&c=='\\')escaped=true;
            if(c=='"')quoted=!quoted;
            if(quoted&&c is '\n' or '\r' or '\t')result.Append(c=='\n'?"\\n":c=='\r'?"\\r":"\\t");
            else result.Append(c);
        }
        return result.ToString();
    }
    static bool LooksLikeCode(string s){
        if(!s.Contains('\n'))return false;
        string first=s[..s.IndexOf('\n')].Trim();
        if((first.StartsWith("def ",StringComparison.Ordinal)||first.StartsWith("class ",StringComparison.Ordinal))&&
           first.EndsWith(':')&&(s.Contains("\n    ")||s.Contains("\n\t")))return true;
        return (first.StartsWith("public class ",StringComparison.Ordinal)||first.StartsWith("class ",StringComparison.Ordinal)||
            first.StartsWith("func ",StringComparison.Ordinal))&&s.Contains('{')&&s.TrimEnd().TrimEnd(';').EndsWith('}');
    }
    static Answer ReadContent(string original){
        string s=original;
        for(int pass=0;pass<3;pass++){
            try{
                using var parsed=JsonDocument.Parse(s,ResponseOptions);
                var root=parsed.RootElement;
                if(root.ValueKind==JsonValueKind.String){s=TextValue(root).Trim();continue;}
                var value=Field(root,"code","solution","代码");
                if(value.ValueKind==JsonValueKind.Undefined)break;
                string code=TextValue(value);
                if(value.ValueKind==JsonValueKind.Array&&value.EnumerateArray().All(v=>v.ValueKind==JsonValueKind.String))
                    code=string.Join("\n",value.EnumerateArray().Select(TextValue));
                if(string.IsNullOrWhiteSpace(code))throw new AnswerError("本次没有识别到代码，请重新框选完整题目。");
                string idea=TextValue(Field(root,"idea","explanation","思路","解题思路"));
                return ValidateAnswer(code,idea);
            }catch(JsonException){
                if(s.StartsWith('{')){
                    var escaped=EscapeLineBreaks(s);
                    if(s!=escaped){s=escaped;continue;}
                }
                var block=SingleFence(s,out var tag);
                if(block!=null){
                    if(tag=="json"||block.TrimStart().StartsWith('{')){s=block.Trim();continue;}
                    if(tag is "python" or "py" or "python3" or "java" or "cpp" or "c++" or "csharp" or "c#" or "go" or "golang")
                        return ValidateAnswer(block,"");
                    if(tag==""){s=block;continue;}
                    break;
                }
                if(LooksLikeCode(s))return ValidateAnswer(s,"");
                int begin=s.IndexOf('{'),end=s.LastIndexOf('}');
                if(begin>=0&&end>begin&&(begin!=0||end!=s.Length-1)&&s[begin..].TrimStart('{',' ','\r','\n','\t').StartsWith('"')){
                    s=s[begin..(end+1)];continue;
                }
                break;
            }
        }
        // Ambiguous text is offered for local correction, never silently treated as code.
        string? editable=original.Length<=32768&&!original.Any(c=>c!='\r'&&c!='\t'&&UnsafeCharacter(c))?original:null;
        throw new AnswerError(editable==null?"答复未包含可安全使用的代码，未生成新题。":
            "已收到答复，格式无法自动识别。可点「整理代码」，无需重新请求。",editable);
    }
    internal static Answer ValidateAnswer(string code,string idea){
        code=Preview.Normalize(code).Trim('\n').TrimEnd();
        if(code.TrimStart().StartsWith(new string((char)96,3),StringComparison.Ordinal)||code.TrimStart().StartsWith("~~~",StringComparison.Ordinal))
            code=SingleFence(code,out _)??code;
        idea=idea.Trim().Replace('\r',' ').Replace('\n',' ');
        if(string.IsNullOrWhiteSpace(idea))idea=MissingIdea;
        if(string.IsNullOrWhiteSpace(code))throw new AnswerError("请保留完整的代码。");
        if(code.Contains("~~~")||code.Contains(new string((char)96,3))||code.Any(UnsafeCharacter)||idea.Any(UnsafeCharacter))
            throw new AnswerError("答复中有隐藏字符或多个代码块，未替换当前练习。");
        if(code.Length>MaxCode||code.Count(c=>c=='\n')>=MaxRows||code.Split('\n').Any(l=>l.Length>MaxLine))
            throw new AnswerError("代码过长，请限制在 180 行、每行 223 字符、总计 8192 字符内。",code.Length<=32768?code:null);
        if(idea.Length>MaxIdea)throw new AnswerError("解题思路太长，点「整理代码」可保留代码。",code);
        return new(code,idea);
    }
}
