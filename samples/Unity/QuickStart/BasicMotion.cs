using UnityEngine;
using MotionAI;

// Attach to the generated test humanoid and assign test-wave.bytes.
[RequireComponent(typeof(MotionPlayer))]
public sealed class BasicMotion : MonoBehaviour
{
    public TextAsset motion;
    void Start()
    {
        if (motion != null) GetComponent<MotionPlayer>().PlayVrma(motion.bytes, true);
    }
}
