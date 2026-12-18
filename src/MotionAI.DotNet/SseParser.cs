using System.Text;
namespace MotionAI.DotNet;

    public sealed class SseParser
    {
        readonly List<byte> line=new List<byte>();readonly StringBuilder data=new StringBuilder();readonly Action<string> emit;bool hasData;const int MaxLine=48*1024*1024, MaxStream=128*1024*1024;long total;
        public SseParser(Action<string> callback){emit=callback??throw new ArgumentNullException(nameof(callback));}
        public void Feed(byte[] bytes,int count){if(bytes==null||count<0||count>bytes.Length)throw new ArgumentException("Invalid SSE bytes");total+=count;if(total>MaxStream)throw new IOException("SSE stream exceeds size limit");for(int i=0;i<count;i++){if(bytes[i]==10){Line();line.Clear();}else{if(line.Count>=MaxLine)throw new IOException("SSE line too large");line.Add(bytes[i]);}}}
        void Line(){string s=Encoding.UTF8.GetString(line.ToArray()).TrimEnd('\r');if(s.Length==0){Dispatch();return;}if(s=="data"||s.StartsWith("data:",StringComparison.Ordinal)){string value=s.Length==4?"":s.Substring(5);if(value.StartsWith(" "))value=value.Substring(1);if(hasData)data.Append('\n');hasData=true;if(data.Length+value.Length>MaxLine)throw new IOException("SSE event too large");data.Append(value);}}
        void Dispatch(){if(hasData){emit(data.ToString());data.Clear();hasData=false;}}
        public void Finish(){line.Clear();data.Clear();hasData=false;}
    }
