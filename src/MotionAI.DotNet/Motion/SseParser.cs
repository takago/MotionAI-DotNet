using System.Text;
namespace MotionAI.DotNet;

public sealed class SseParser
{
    readonly MemoryStream line=new();
    readonly StringBuilder data=new();
    readonly Action<string> emit;
    bool hasData;
    const int MaxLine=48*1024*1024, MaxStream=128*1024*1024;
    long total;
    public SseParser(Action<string> callback){emit=callback??throw new ArgumentNullException(nameof(callback));}
    public void Feed(byte[] bytes,int count)
    {
        if(bytes==null||count<0||count>bytes.Length)throw new ArgumentException("Invalid SSE bytes");
        total+=count;if(total>MaxStream)throw new IOException("SSE stream exceeds size limit");
        for(int offset=0;offset<count;)
        {
            int newline=Array.IndexOf(bytes,(byte)10,offset,count-offset);
            int end=newline<0?count:newline;
            int length=end-offset;
            if(line.Length+length>MaxLine)throw new IOException("SSE line too large");
            if(length>0)line.Write(bytes,offset,length);
            if(newline<0)break;
            Line();line.SetLength(0);line.Position=0;offset=end+1;
        }
    }
    void Line()
    {
        // Decode only complete lines, so split UTF-8 code points remain intact.
        string s=Encoding.UTF8.GetString(line.GetBuffer(),0,(int)line.Length).TrimEnd('\r');
        if(s.Length==0){Dispatch();return;}
        if(s=="data"||s.StartsWith("data:",StringComparison.Ordinal))
        {
            int offset=s.Length==4?4:5;
            if(offset<s.Length&&s[offset]==' ')offset++;
            if(hasData)data.Append('\n');hasData=true;
            if(data.Length+s.Length-offset>MaxLine)throw new IOException("SSE event too large");
            data.Append(s,offset,s.Length-offset);
        }
    }
    void Dispatch(){if(hasData){emit(data.ToString());data.Clear();hasData=false;}}
    public void Finish(){line.SetLength(0);line.Position=0;data.Clear();hasData=false;}
}
