using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using TMPro;
using MotionAI.DotNet.Avatar;

namespace MotionAI
{
    // Optional UniVRM integration: the SDK must still load in a non-VRM Unity project.
    // Reflection is cached at connection time; validate on the Mono desktop player before IL2CPP use.
    internal sealed class UnityPerformanceView : IDisposable
    {
        readonly Transform head;
        readonly SkinnedMeshRenderer mouth;
        readonly int mouthIndex;
        readonly Dictionary<string, object> keys = new Dictionary<string, object>();
        object expressionRuntime;
        MethodInfo setWeight, apply;
        bool isVrm;
        TMP_FontAsset font;
        TextMeshPro text;
        UnityEmotionTextAnchor anchor;
        float textScale = .02f;
        float characterHeight;
        int visibleGlyphs;
        float meshHeight;
        GameObject label;
        string lastText = "";
        public string[] Expressions => keys.Keys.Where(x => x != "aa").ToArray();
        public bool SupportsText => font != null && head != null;
        public string TextDrawStatus {get;private set;} = "Text test: waiting for draw";
        // Measure the avatar once, not its head bone alone. The actual skinned
        // geometry includes hair, helmets and antennas. Bounds are sampled at
        // view creation; extreme poses/accessories may need a larger margin.
        static Bounds MeasureAvatar(GameObject root)
        {
            bool have = false; Bounds result = default;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(false))
            {
                if (!renderer.enabled) continue;
                Bounds world;
                if (renderer is SkinnedMeshRenderer skinned && skinned.sharedMesh != null)
                {
                    Mesh baked = new Mesh();
                    try
                    {
                        skinned.BakeMesh(baked);
                        if (baked.vertexCount == 0) continue;
                        var b = baked.bounds; var ext = b.extents;
                        world = new Bounds(skinned.transform.TransformPoint(b.center), Vector3.zero);
                        for (int i=0; i<8; i++)
                            world.Encapsulate(skinned.transform.TransformPoint(b.center + new Vector3((i&1)==0?-ext.x:ext.x,(i&2)==0?-ext.y:ext.y,(i&4)==0?-ext.z:ext.z)));
                    }
                    catch (Exception) { world = renderer.bounds; }
                    finally { UnityEngine.Object.Destroy(baked); }
                }
                else if (renderer is MeshRenderer && renderer.GetComponent<MeshFilter>() != null) world = renderer.bounds;
                else continue;
                if (float.IsNaN(world.size.y) || float.IsInfinity(world.size.y) || world.size.y <= 0) continue;
                if (!have) { result = world; have = true; } else result.Encapsulate(world);
            }
            return have ? result : new Bounds(root.transform.position + Vector3.up * .85f, new Vector3(1,1.7f,1));
        }
        static object Member(object instance, string name)
        {
            if (instance == null) return null;
            var type = instance.GetType();
            return type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public)?.GetValue(instance) ?? type.GetField(name, BindingFlags.Instance | BindingFlags.Public)?.GetValue(instance);
        }
        static string Canonical(string name)
        {
            switch (name.ToLowerInvariant())
            {
                case "joy": return "happy";
                case "sorrow": return "sad";
                case "fun": return "relaxed";
                case "a": return "aa";
                case "happy": case "sad": case "angry": case "surprised": case "relaxed": case "aa": return name.ToLowerInvariant();
                default: return "";
            }
        }
        void AddKey(object key)
        {
            if (key == null) return;
            string name = Convert.ToString(Member(key, "Preset"));
            if (string.IsNullOrEmpty(name)) name = key.ToString();
            name = Canonical(name);
            if (name.Length > 0 && !keys.ContainsKey(name)) keys.Add(name, key);
        }
        public UnityPerformanceView(GameObject root, SkinnedMeshRenderer mouth, int mouthIndex, bool enableExpression, bool enableText)
        {
            this.mouth = mouth; this.mouthIndex = mouthIndex;
            var animator = root.GetComponent<Animator>();
            if (animator != null && animator.isHuman) head = animator.GetBoneTransform(HumanBodyBones.Head);
            // Preserve the v0.9.6 lip-sync path unless the new expression channel is enabled.
            if (enableExpression) try
            {
                foreach (var component in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (component == null) continue;
                    var name = component.GetType().FullName;
                    if (name == "UniVRM10.Vrm10Instance")
                    {
                        isVrm = true;
                        expressionRuntime = Member(Member(component, "Runtime"), "Expression");
                        if (expressionRuntime == null) break;
                        var available = Member(expressionRuntime, "ExpressionKeys") as IEnumerable;
                        if (available != null) foreach (var key in available) AddKey(key);
                        setWeight = expressionRuntime.GetType().GetMethods().FirstOrDefault(m => m.Name == "SetWeight" && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(float));
                        break;
                    }
                    if (name == "VRM.VRMBlendShapeProxy")
                    {
                        isVrm = true; expressionRuntime = component;
                        var clips = Member(Member(component, "BlendShapeAvatar"), "Clips") as IEnumerable;
                        if (clips != null) foreach (var clip in clips) AddKey(Member(clip, "Key"));
                        var values = component.GetType().GetMethod("GetValues", Type.EmptyTypes)?.Invoke(component, null) as IEnumerable;
                        if (values != null) foreach (var pair in values) AddKey(Member(pair, "Key"));
                        setWeight = component.GetType().GetMethods().FirstOrDefault(m => m.Name == "AccumulateValue" && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(float) && keys.Values.Any(k => m.GetParameters()[0].ParameterType == k.GetType()));
                        apply = component.GetType().GetMethod("Apply", Type.EmptyTypes);
                        if (apply == null) setWeight = null;
                        break;
                    }
                }
                if (setWeight == null) keys.Clear();

            }
            catch (Exception) { keys.Clear(); setWeight = null; Debug.LogWarning("MotionAI: optional UniVRM expression API unavailable"); }
            if (enableText && head != null)
            {
                try
                {
                    // Runtime OS font: no font files are redistributed in the SDK.
                    var retainedMaterial = Resources.Load<Material>("MotionAIEmotionText");
                    var shader = retainedMaterial != null ? retainedMaterial.shader : Shader.Find("TextMeshPro/Mobile/Distance Field");
                    if (shader == null) shader = Shader.Find("TextMeshPro/Distance Field");
                    if (shader == null) throw new InvalidOperationException("TMP depth-tested shader missing");
                    string path = Environment.GetEnvironmentVariable("MOTIONAI_FONT");
                    if (!string.IsNullOrWhiteSpace(path) && System.IO.File.Exists(path))
                        font = TMP_FontAsset.CreateFontAsset(path, 0, 64, 8, GlyphRenderMode.SDFAA, 1024, 1024);
                    if (font == null)
                    {
                        var installed = Font.GetOSInstalledFontNames();
                        var preferred = new[] { "Noto Sans CJK JP", "Noto Sans JP", "IPAGothic", "Meiryo", "Yu Gothic", "Hiragino Sans" };
                        foreach (var name in preferred)
                        {
                            if (!installed.Any(i => string.Equals(i, name, StringComparison.OrdinalIgnoreCase))) continue;
                            font = TMP_FontAsset.CreateFontAsset(name, "Regular", 64);
                            if (font != null) break;
                        }
                    }
                    if (font == null) throw new InvalidOperationException("Japanese TMP font unavailable");
                    font.material.shader = shader; // Never use Distance Field Overlay.
                    label = new GameObject("MotionAI Emotion Text");
                    label.SetActive(false);
                    text = label.AddComponent<TextMeshPro>();
                    text.font = font; text.fontSize = 36; text.richText = false;
                    text.alignment = TextAlignmentOptions.Center;
                    text.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
                    text.overflowMode = TextOverflowModes.Overflow;
                    text.rectTransform.sizeDelta = new Vector2(100, 30);
                    text.rectTransform.pivot = new Vector2(.5f, .5f);
                    var bounds = MeasureAvatar(root);
                    var layout = EmotionTextLayout.Measure(bounds.size.y, bounds.max.y - head.position.y);
                    characterHeight = layout.CharacterHeight;
                    anchor = label.AddComponent<UnityEmotionTextAnchor>();
                    anchor.Initialize(head, layout.Clearance, layout.ModelHeight);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("MotionAI: TMP emotion text unavailable (" + e.GetType().Name + "); check TMP resources and Japanese font");
                    if (label != null) UnityEngine.Object.Destroy(label);
                    label = null; text = null; anchor = null;
                    ReleaseFont();
                }
            }
        }
        public void Apply(IReadOnlyDictionary<string, float> weights, float level, EmotionTextFrame frame)
        {
            float lip = Mathf.Clamp01(level * 5);
            if (setWeight != null)
            {
                try
                {
                    foreach (var pair in keys)
                    {
                        float weight = pair.Key == "aa" ? lip : weights.TryGetValue(pair.Key, out var w) ? w : 0;
                        setWeight.Invoke(expressionRuntime, new object[] { pair.Value, weight });
                    }
                    apply?.Invoke(expressionRuntime, null);
                }
                catch (Exception) { Debug.LogWarning("MotionAI: optional expression application failed"); setWeight = null; }
            }
            // Keep the previous non-VRM (or unavailable UniVRM API) fallback.
            if ((!isVrm || setWeight == null || !keys.ContainsKey("aa")) && mouth != null && mouth.sharedMesh != null && mouthIndex >= 0 && mouthIndex < mouth.sharedMesh.blendShapeCount)
                mouth.SetBlendShapeWeight(mouthIndex, lip * 100);
            if (label == null || head == null || anchor == null) { TextDrawStatus = "Text test: font, head or label unavailable"; return; }
            if (frame == null || frame.Alpha <= 0) { label.SetActive(false); TextDrawStatus = "Text test: no frame"; return; }
            bool refresh = lastText != frame.Text || !label.activeSelf;
            if (lastText != frame.Text)
            {
                lastText = frame.Text;
                text.text = lastText;
            }
            text.color = new Color(frame.Red, frame.Green, frame.Blue, frame.Alpha);
            anchor.Rise = frame.Rise;
            label.SetActive(true);
            if (refresh)
            {
                // Use the actual TMP mesh height rather than a pre-activation
                // preferred-size estimate. This also diagnoses missing glyphs.
                text.ForceMeshUpdate();
                meshHeight = text.mesh != null ? text.mesh.bounds.size.y : 0;
                visibleGlyphs = 0;
                for (int i=0; i<text.textInfo.characterCount; i++)
                    if (text.textInfo.characterInfo[i].isVisible) visibleGlyphs++;
                if (meshHeight > .00001f && !float.IsInfinity(meshHeight)) textScale = characterHeight / meshHeight;
            }
            label.transform.localScale = Vector3.one * (textScale * frame.Size);
            anchor.Place();
            var camera = Camera.main;
            if (camera == null) TextDrawStatus = "Text submitted: MainCamera unavailable";
            else
            {
                var v = camera.WorldToViewportPoint(label.transform.position);
                TextDrawStatus = $"Text submitted: viewport ({v.x:F2}, {v.y:F2}), depth {v.z:F2} / glyphs {visibleGlyphs}, height {meshHeight * textScale * frame.Size:F3} m";
            }
        }
        void ReleaseFont()
        {
            if (font == null) return;
            var material = font.material;
            var textures = font.atlasTextures;
            UnityEngine.Object.Destroy(font);
            if (material != null) UnityEngine.Object.Destroy(material);
            if (textures != null) foreach (var texture in textures)
                if (texture != null) UnityEngine.Object.Destroy(texture);
            font = null;
        }
        public void Dispose()
        {
            try { Apply(new Dictionary<string, float>(), 0, null); } catch (Exception) { }
            if (label != null) UnityEngine.Object.Destroy(label);
            ReleaseFont();
        }
    }
}
