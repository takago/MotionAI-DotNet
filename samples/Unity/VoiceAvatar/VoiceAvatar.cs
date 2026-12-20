using UnityEngine;
using MotionAI;

[RequireComponent(typeof(UnityVoiceAvatar))]
public sealed class VoiceAvatar : MonoBehaviour
{
    UnityVoiceAvatar avatar;
    string text="";
    void Awake()=>avatar=GetComponent<UnityVoiceAvatar>();
    void OnGUI()
    {
        GUILayout.BeginArea(new Rect(12,12,380,Screen.height-24),GUI.skin.box);
        GUILayout.Label("VoiceAvatar / uChatEngine");GUILayout.Label(avatar.Status+" / "+avatar.MotionStatus);
        if(GUILayout.Button(avatar.Running?"Disconnect":"Connect")){if(avatar.Running)avatar.StopChat();else _=avatar.StartChatAsync();}
        avatar.Muted=GUILayout.Toggle(avatar.Muted,"Mute microphone");
        if(GUILayout.Button("Interrupt response"))avatar.Interrupt();
        text=GUILayout.TextField(text);if(GUILayout.Button("Send")&&avatar.SendText(text))text="";
        GUILayout.Label("You: "+avatar.UserText);GUILayout.Label("Avatar: "+avatar.AssistantText);GUILayout.EndArea();
    }
}
