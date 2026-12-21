using System;
using System.Collections.Generic;
using UnityEngine;
using MotionAI.DotNet.Avatar;

namespace MotionAI
{
    internal sealed class UnityPerformanceView : IDisposable
    {
        readonly UnityExpressionView expressions;
        readonly UnityEmotionTextView text;
        public UnityPerformanceView(GameObject root, SkinnedMeshRenderer mouth, int mouthIndex, bool enableExpression, bool enableText)
        {
            expressions = new UnityExpressionView(root, mouth, mouthIndex, enableExpression);
            text = new UnityEmotionTextView(root, enableText);
        }
        public string[] Expressions => expressions.Expressions;
        public bool SupportsText => text.SupportsText;
        public string TextDrawStatus => text.TextDrawStatus;
        public void Apply(IReadOnlyDictionary<string,float> weights, float level, EmotionTextFrame frame, bool diagnose = false)
        {
            expressions.Apply(weights, level);
            text.Apply(frame, diagnose);
        }
        public void Dispose()
        {
            try { expressions.Dispose(); }
            finally { text.Dispose(); }
        }
    }
}
