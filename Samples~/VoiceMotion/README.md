# VoiceMotion / Unity

Install UniVRM, import VoiceMotion, create the scene with Window > MotionAI > VoiceMotion, configure MotionPlayer URL and session API key in Inspector, enter Play Mode and press Start listening. Spoken commands are sent to the Motion Engine using its voice generation API. The sample uses local PCM/VAD, up to two queued utterances, one request and pose-conditioned playback. No Realtime API is needed. Stop listening or exit Play Mode to cancel capture and requests. The sample expects a 48 kHz mono microphone; use Motion Tester for more advanced microphone options.
