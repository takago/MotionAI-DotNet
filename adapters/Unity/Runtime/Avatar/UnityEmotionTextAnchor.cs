using UnityEngine;
using MotionAI.DotNet.Avatar;

namespace MotionAI
{
    // MotionPlayer applies the final pose at order 10000. Keep facial/lip
    // updates at their existing order and update only the label afterwards.
    [DefaultExecutionOrder(20000)]
    public sealed class UnityEmotionTextAnchor : MonoBehaviour
    {
        Transform head;
        internal float Rise { get; set; }
        float clearance, modelHeight;
        internal void Initialize(Transform value, float offset, float height) { head = value; clearance = offset; modelHeight = height; }
        internal void Place()
        {
            if (head == null) return;
            transform.position = head.position + Vector3.up * (EmotionTextLayout.Offset(clearance, modelHeight, Rise));
            var camera = Camera.main;
            if (camera != null) transform.rotation = camera.transform.rotation;
        }
        void LateUpdate() => Place();
    }
}
