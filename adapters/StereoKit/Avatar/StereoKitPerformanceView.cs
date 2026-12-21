using MotionAI.DotNet.Avatar;
using StereoKit;

namespace MotionAI.StereoKit;

/// <summary>Draw in world coordinates, after the avatar's current frame is applied.</summary>
public sealed class StereoKitPerformanceView
{
    static readonly IReadOnlyDictionary<string,float> EmptyWeights = new Dictionary<string,float>();
    readonly VrmAvatar avatar;
    readonly EmotionTextLayout textLayout;
    readonly StereoKitUiFont font;
    readonly StereoKitMorphExpressions? morphs;
    public StereoKitPerformanceView(VrmAvatar avatar, StereoKitUiFont font, string path, bool enableExpression)
    {
        this.avatar = avatar; this.font = font;
        var bounds = avatar.Model.Bounds;
        float headToTop = 0;
        if (avatar.TryHeadWorld(Vec3.Zero, System.Numerics.Vector3.Zero, out var restHead))
            headToTop = bounds.center.y + bounds.dimensions.y * .5f - restHead.y;
        textLayout = EmotionTextLayout.Measure(bounds.dimensions.y, headToTop);
        if (enableExpression && Environment.GetEnvironmentVariable("MOTIONAI_DISABLE_MORPHS") != "1" && Environment.GetEnvironmentVariable("MOTIONAI_EXPERIMENTAL_MORPHS") != "0")
            try { morphs = new StereoKitMorphExpressions(avatar, path); } catch (Exception) { Console.Error.WriteLine("[MotionAI] StereoKit morph expressions unavailable for this model"); }
    }
    public string[] Expressions => morphs?.Names ?? Array.Empty<string>();
    public void ApplyExpressions(IReadOnlyDictionary<string,float>? weights,float audioLevel) => morphs?.Apply(weights ?? EmptyWeights, Math.Clamp(audioLevel*5,0,1));
    public bool SupportsText => font.Available && avatar.HasHead;
    public string TextDrawStatus {get;private set;} = "Text test: waiting for draw";
    public void Draw(EmotionTextFrame? frame, Vec3 origin, System.Numerics.Vector3 travel)
    {
        if (frame == null || frame.Alpha <= 0) { TextDrawStatus = "Text test: no frame"; return; }
        if (!font.Available) { TextDrawStatus = "Text test: Japanese font unavailable"; return; }
        if (!avatar.TryHeadWorld(origin, travel, out var head)) { TextDrawStatus = "Text test: head bone unavailable"; return; }
        // The humanoid head joint is near the neck, not the top of the skull.
        var pos = head + new Vec3(0, textLayout.Clearance + frame.Rise * textLayout.ModelHeight / 1.7f, 0);
        var facing = Quat.LookAt(pos, Input.Head.position);
        var transform = Matrix.TRS(pos, facing, frame.Size * textLayout.CharacterHeight / .055f);
        Text.Add(frame.Text, transform, font.WorldStyle, new Color(frame.Red, frame.Green, frame.Blue, frame.Alpha), TextAlign.Center, TextAlign.Center, 0, 0, 0);
        TextDrawStatus = $"Head: ({head.x:F2}, {head.y:F2}, {head.z:F2})\nText submitted: ({pos.x:F2}, {pos.y:F2}, {pos.z:F2})";
    }
}
