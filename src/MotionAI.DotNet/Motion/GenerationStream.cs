using System.Text.Json;
namespace MotionAI.DotNet;

public sealed record GenerationEvent(JsonElement Json, MotionStreamProgress Progress);
/// <summary>Shared event state machine. Requires a final VRMA and DONE, never silently accepts a partial response.</summary>
public sealed class GenerationStream
{
    byte[]? result;int chunks;
    public bool Done {get;private set;}
    public GenerationEvent? Accept(string data)
    {
        if(Done)throw new IOException("Unexpected event after DONE");
        if(data=="[DONE]"){Done=true;return null;}
        using var doc=JsonDocument.Parse(data);var j=doc.RootElement;
        string type=EngineSocket.Text(j,"type");if(type.Length==0)type=EngineSocket.Text(j,"event");
        if(type=="error")throw new IOException("Engine generation stream error: "+EngineSocket.Text(j,"message"));
        if(result!=null)throw new IOException("Unexpected event after final VRMA");
        if(type=="chunk")chunks++;
        if(type=="final"||j.TryGetProperty("vrma_base64",out _))
        {type="final";var encoded=EngineSocket.Text(j,"vrma_base64");if(encoded.Length==0||encoded.Length>((MotionApiClient.MaxVrmaBytes+2L)/3)*4)throw new IOException("Invalid final VRMA size");result=MotionApiClient.ValidateVrma(Convert.FromBase64String(encoded));}
        else if(type!="meta"&&type!="chunk")throw new IOException("Unknown Engine generation event: "+type);
        return new GenerationEvent(j.Clone(),new MotionStreamProgress(type,chunks));
    }
    public byte[] Complete()=>Done&&result!=null?result:throw new IOException("Incomplete generation SSE response (final or DONE missing)");
}
