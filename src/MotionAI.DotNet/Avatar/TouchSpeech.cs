namespace MotionAI.DotNet.Avatar;

/// <summary>Frame-thread contact dwell and one-shot speech arbitration. No network or renderer dependency.</summary>
public sealed class TouchSpeech
{
    public const float DwellSeconds=.8f, MinIntervalSeconds=3f;
    sealed class Contact { public string Part=""; public float Held; public bool Latched; }
    readonly Dictionary<string,Contact> contacts=new();
    readonly Random random;
    readonly PerformanceVisuals visuals=new();
    float time, nextSpeech;
    public bool Enabled {get;set;}=true;
    public Func<string,bool>? Request {get;set;}
    public string LastLine {get;private set;}="";
    public EmotionTextFrame? Text=>Enabled?visuals.Text(time):null;
    public TouchSpeech():this(new Random()){}
    public TouchSpeech(Random random){this.random=random??throw new ArgumentNullException(nameof(random));}
    public void Tick(float dt){time+=InteractionMath.Clamp(dt,0,.1f);if(!Enabled)visuals.ClearText();}
    public void Reset(){contacts.Clear();visuals.ClearText();LastLine="";lastRegion="";lastSpoken=-100;nextSpeech=time;}
    // Collapse detailed collision shapes into ten spoken regions; moving along one limb is not a new touch.
    public static string Region(string part)=>part switch {
        "leftUpperArm" or "leftLowerArm"=>"leftArm", "rightUpperArm" or "rightLowerArm"=>"rightArm",
        "leftUpperLeg" or "leftLowerLeg" or "leftFoot"=>"leftLeg", "rightUpperLeg" or "rightLowerLeg" or "rightFoot"=>"rightLeg", _=>part};
    static readonly Dictionary<string,string[]> Lines=new(StringComparer.Ordinal){
        ["head"]=new[]{"えへへ","なあに？","よしよし？"}, ["neck"]=new[]{"くすぐったいよ","ひゃっ！","ん？"},
        ["torso"]=new[]{"わっ！","くすぐったいよ","どうしたの？"}, ["hips"]=new[]{"わっ，びっくりした！","ちょっと，びっくりしたよ"},
        ["leftArm"]=new[]{"なあに？","どうしたの？","ん？"}, ["rightArm"]=new[]{"なあに？","どうしたの？","ん？"},
        ["leftHand"]=new[]{"ふふっ","握手？","こんにちは！"}, ["rightHand"]=new[]{"ふふっ","握手？","こんにちは！"},
        ["leftLeg"]=new[]{"ひゃっ！","足がくすぐったいよ","わっ！"}, ["rightLeg"]=new[]{"ひゃっ！","足がくすぐったいよ","わっ！"}};
    static readonly string[] Rear={"わっ，びっくりした！","後ろにいたの？","あっ，そこにいたんだ！"};
    static readonly string[] Repeat={"くすぐったいよ","もうっ，びっくりした！"};
    string lastRegion="";float lastSpoken=-100;
    /// <returns>True once when a new contact crosses its dwell threshold (or is clicked).</returns>
    public bool Observe(string source,string? part,string direction,float dt,bool immediate,bool blocked)
    {
        if(string.IsNullOrEmpty(part)){contacts.Remove(source);return false;}
        string region=Region(part!);
        if(!contacts.TryGetValue(source,out var c)){c=new Contact();contacts.Add(source,c);}
        if(c.Part!=region){c.Part=region;c.Held=0;c.Latched=false;}
        if(c.Latched)return false;
        c.Held+=InteractionMath.Clamp(dt,0,.1f);
        if(!immediate&&c.Held+.0001f<DwellSeconds)return false;
        c.Latched=true;
        // Other sources holding the same region share its speech latch.
        foreach(var pair in contacts)if(pair.Key!=source&&pair.Value.Part==region&&pair.Value.Latched)return true;
        // Consume even a suppressed contact. Never queue speech for later.
        if(!Enabled||blocked||time<nextSpeech||Request==null)return true;
        if(!Lines.TryGetValue(region,out var candidates))return true;
        if(direction=="back")candidates=Rear;
        else if(lastRegion==region&&time-lastSpoken<8)candidates=Repeat;
        int index=random.Next(candidates.Length);
        if(candidates.Length>1&&candidates[index]==LastLine)index=(index+1)%candidates.Length;
        string line=candidates[index];
        if(Request(line)){nextSpeech=time+MinIntervalSeconds;lastSpoken=time;lastRegion=region;LastLine=line;visuals.ShowText(new EmotionTextDecision(line,direction=="back"?"surprised":"gentle",2.4f),time);}
        return true;
    }
}
