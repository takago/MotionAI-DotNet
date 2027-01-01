"""Shared private chat-settings format for Python import and Quest tooling."""
API_SECTION = "OpenAI_RealtimeAPI_Param"
CLIENT_SECTION = "Client_Internal_Param"
API_FIELDS = ['url', 'model', 'apiKey', 'voice', 'instructions', 'vadThreshold', 'prefixPaddingMs', 'silenceDurationMs', 'gatewayExtensions', 'speechStartMs', 'transcriptionLanguage', 'transcriptionModel']
CLIENT_FIELDS = ['aecAutoTune', 'aecRecordWav', 'aecHoldAdaptationOnDoubleTalk', 'aecNearEndVadEnabled', 'aecNearEndVadSensitivity', 'aecLogEvents', 'aecOnsetLookaheadMs', 'playbackBufferSeconds', 'aecTaps', 'aecMaxDelayMs', 'allowInsecureRemoteWs', 'skipTlsVerification', 'responseTimeoutSeconds', 'audioMode']

def unique(obj):
    if not isinstance(obj, dict): raise ValueError('Expected settings object')
    result = {}
    for k, v in obj.items():
        key = k.lower()
        if key in result: raise ValueError('Duplicate settings field')
        result[key] = (k, v)
    return result

def group_chat(chat):
    root = unique(chat)
    def group(section, names):
        found = {k.lower(): root[k.lower()] for k in names if k.lower() in root}
        if section.lower() in root:
            found.update(unique(root[section.lower()][1]))
        canonical = {k.lower(): k for k in names}
        return {canonical.get(k, pair[0]): pair[1] for k, pair in found.items()}
    api = group(API_SECTION, API_FIELDS)
    # Match VoiceEngine v0.4.1: the old Gateway mode never sent its STT model.
    # Grouped fields override flat fields before migration (including case variants).
    if api.get('gatewayExtensions') is True:
        api.pop('transcriptionModel', None)
    api.pop('gatewayExtensions', None)
    api.pop('speechStartMs', None)
    client = group(CLIENT_SECTION, CLIENT_FIELDS)
    client = {k:v for k,v in client.items() if k.lower() != 'aecautocalibration'}
    if 'audioMode' not in client:
        half = root.get('halfduplex', ('', False))[1]
        aec = root.get('aecenabled', ('', True))[1]
        if type(half) is not bool or type(aec) is not bool: raise ValueError('Invalid legacy audio mode')
        client['audioMode'] = 'halfDuplex' if half else 'aecFullDuplex' if aec else 'fullDuplex'
    if client['audioMode'] not in ('halfDuplex', 'aecFullDuplex', 'fullDuplex'): raise ValueError('Invalid audio mode')
    # Preserve unknown top-level fields, rather than deleting future settings.
    known = {k.lower() for k in API_FIELDS + CLIENT_FIELDS + [API_SECTION, CLIENT_SECTION, 'halfDuplex', 'aecEnabled', 'aecAutoCalibration']}
    return {API_SECTION: api, CLIENT_SECTION: client, **{pair[0]: pair[1] for k,pair in root.items() if k not in known}}
