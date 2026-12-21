using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using MotionAI.DotNet.Avatar;

namespace MotionAI
{
    // Optional UniVRM integration; non-VRM projects retain blendshape lip-sync.
    internal sealed class UnityExpressionView : IDisposable
    {
        readonly SkinnedMeshRenderer mouth;
        readonly int mouthIndex;
        readonly Dictionary<string, object> keys = new Dictionary<string, object>();
        object expressionRuntime;
        MethodInfo setWeight, apply;
        bool isVrm;
        readonly object[] arguments = new object[2];
        static readonly IReadOnlyDictionary<string,float> EmptyWeights = new Dictionary<string,float>();
        public string[] Expressions => keys.Keys.Where(x => x != "aa").ToArray();
        static object Member(object instance, string name)
        {
            if (instance == null) return null;
            var type = instance.GetType();
            return type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public)?.GetValue(instance) ?? type.GetField(name, BindingFlags.Instance | BindingFlags.Public)?.GetValue(instance);
        }
        void AddKey(object key)
        {
            if (key == null) return;
            string name = Convert.ToString(Member(key, "Preset"));
            if (string.IsNullOrEmpty(name)) name = key.ToString();
            name = MotionAI.DotNet.VrmExpressionCatalog.Canonical(name);
            if (name.Length > 0 && !keys.ContainsKey(name)) keys.Add(name, key);
        }
        public UnityExpressionView(GameObject root, SkinnedMeshRenderer mouth, int mouthIndex, bool enableExpression)
        {
            this.mouth = mouth; this.mouthIndex = mouthIndex;
            // Keep non-VRM lip-sync when the optional expression channel is disabled.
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
        }
        public void Apply(IReadOnlyDictionary<string,float> weights, float level)
        {
            float lip = PerformancePresentation.LipWeight(level);
            if (setWeight != null)
            {
                try
                {
                    foreach (var pair in keys)
                    {
                        float weight = pair.Key == "aa" ? lip : weights.TryGetValue(pair.Key, out var w) ? w : 0;
                        arguments[0] = pair.Value; arguments[1] = weight;
                        setWeight.Invoke(expressionRuntime, arguments);
                    }
                    apply?.Invoke(expressionRuntime, null);
                }
                catch (Exception) { Debug.LogWarning("MotionAI: optional expression application failed"); setWeight = null; }
            }
            // Keep the previous non-VRM (or unavailable UniVRM API) fallback.
            if ((!isVrm || setWeight == null || !keys.ContainsKey("aa")) && mouth != null && mouth.sharedMesh != null && mouthIndex >= 0 && mouthIndex < mouth.sharedMesh.blendShapeCount)
                mouth.SetBlendShapeWeight(mouthIndex, lip * 100);
        }
        public void Dispose() => Apply(EmptyWeights, 0);
    }
}
