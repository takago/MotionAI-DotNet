#!/usr/bin/env python3
"""Transfer a private config with ADB, not in APK. Never print credentials."""
from chat_settings import group_chat, API_SECTION, CLIENT_SECTION
import argparse,ipaddress,json,os,subprocess,tempfile
from pathlib import Path
from urllib.parse import urlsplit
PACKAGE='jp.takago.motionai.llmchat'
FOLDER=f'/sdcard/Android/data/{PACKAGE}/files'

def normalized_config(path):
    with open(path,'rb') as f: raw=f.read(65537)
    if len(raw)>65536:raise ValueError('Config exceeds 64 KiB')
    def lower_keys(obj):
        if not isinstance(obj,dict):raise ValueError('Expected JSON object')
        result={}
        for k,v in obj.items():
            k=k.lower()
            if k in result:raise ValueError('Duplicate config field')
            result[k]=v
        return result
    def unique_pairs(pairs):
        result={}
        for key,value in pairs:
            key=key.lower()
            if key in result:raise ValueError('Duplicate config field')
            result[key]=value
        return result
    d=json.loads(raw.decode('utf-8-sig'),object_pairs_hook=unique_pairs)
    d=lower_keys(d);d['motion']=lower_keys(d['motion']);d['chat']=group_chat(d['chat'])
    api=lower_keys(d['chat'][API_SECTION]); client=lower_keys(d['chat'][CLIENT_SECTION])
    sections={'motion':d['motion'],'chat':api}
    if 'llm' in d:
        d['llm']=lower_keys(d['llm']); sections['llm']=d['llm']
    for group,urlkey,urlenv,keyenv,modelenv,flags in [
        ('motion','baseurl','MOTION_API_BASE_URL','MOTION_API_KEY',None,('allowinsecureremotehttp','skiptlsverification')),
        ('chat','url','UCHAT_URL','UCHAT_API_KEY','UCHAT_MODEL',('allowinsecureremotews','skiptlsverification')),
        ('llm','baseurl','MOTIONAI_LLM_BASE_URL','MOTIONAI_LLM_API_KEY','MOTIONAI_LLM_MODEL',('allowinsecureremotehttp',))]:
        if group not in sections:continue
        config=sections[group];url=os.environ.get(urlenv)
        if url and url!=config.get(urlkey):
            config[urlkey]=url;config['apikey']=''
            for flag in flags:(client if group=='chat' else config)[flag]=False
        if keyenv in os.environ:config['apikey']=os.environ[keyenv]
        if modelenv and modelenv in os.environ:config['model']=os.environ[modelenv]
    endpoints=[('motion','baseurl','https'),('chat','url','wss')]
    if d.get('llm',{}).get('enabled'):
        endpoints.append(('llm','baseurl','https'))
        if not d['llm'].get('model'):raise ValueError('Analysis model required')
    for group,key,scheme in endpoints:
        u=urlsplit(sections[group][key]);host=u.hostname
        if u.scheme!=scheme or not host or u.username or u.password or u.fragment:raise ValueError('Android XR requires HTTPS Motion and WSS Realtime URLs')
        try:local=ipaddress.ip_address(host).is_loopback or ipaddress.ip_address(host).is_unspecified
        except ValueError:local=host.lower().rstrip('.')=='localhost'
        if local:raise ValueError('Android XR cannot use PC localhost; use reachable server address')
    if not api.get('model'):raise ValueError('Realtime model required')
    if d['motion'].get('skiptlsverification') or client.get('skiptlsverification'):print('WARNING: config explicitly disables TLS verification; prefer a trusted certificate.')
    d['chat'][API_SECTION]=api; d['chat'][CLIENT_SECTION]=client
    d['chat']=group_chat(d['chat'])
    raw=json.dumps(d,ensure_ascii=False).encode('utf-8')
    if len(raw)>65536:raise ValueError('Config exceeds 64 KiB')
    return raw

TTS_NAME='audio-setup-tts.json'

def normalized_tts_config(path):
    with open(path,'rb') as f: raw=f.read(65537)
    if len(raw)>65536:raise ValueError('TTS config exceeds 64 KiB')
    def unique_pairs(pairs):
        obj={};seen=set()
        for k,v in pairs:
            if k.lower() in seen:raise ValueError('Duplicate TTS field')
            seen.add(k.lower());obj[k]=v
        return obj
    def reject_constant(_):raise ValueError('Non-JSON constant')
    d=json.loads(raw.decode('utf-8-sig'),object_pairs_hook=unique_pairs,parse_constant=reject_constant)
    if not isinstance(d,dict):raise ValueError('Expected JSON object')
    fields={k.lower():v for k,v in d.items()}
    for k in ('url','model'):
        if not isinstance(fields.get(k),str) or not fields[k].strip():raise ValueError('Missing TTS field')
    for k in ('voice','apikey'):
        if k in fields and not isinstance(fields[k],str):raise ValueError('Invalid TTS field')
    u=urlsplit(fields['url']);host=u.hostname
    if u.scheme!='https' or not host or u.username is not None or u.password is not None or u.fragment:raise ValueError('HTTPS required')
    try:local=ipaddress.ip_address(host).is_loopback or ipaddress.ip_address(host).is_unspecified
    except ValueError:local=host.lower().rstrip('.')=='localhost'
    if local:raise ValueError('Reachable TTS endpoint required')
    # Preserve the source field names and extension fields for VoiceEngine.
    raw=json.dumps(d,ensure_ascii=False,allow_nan=False).encode('utf-8')
    if len(raw)>65536:raise ValueError('TTS config exceeds 64 KiB')
    return raw

def main():
    p=argparse.ArgumentParser();p.add_argument('--adb',required=True);p.add_argument('--config',required=True)
    p.add_argument('--tts-config',default='',help='TTS file; default: beside --config if present; none: skip');a=p.parse_args()
    try:raw=normalized_config(a.config)
    except (OSError,ValueError,TypeError,KeyError):
        print('Invalid or unreadable avatar configuration; check HTTPS/WSS URLs, model and JSON (no localhost).');return 1
    tts=None
    if a.tts_config!='none':
        path=Path(a.tts_config).expanduser() if a.tts_config else Path(a.config).expanduser().parent/TTS_NAME
        try:
            if a.tts_config or path.exists():tts=normalized_tts_config(path)
        except (OSError,ValueError,TypeError,KeyError):
            print('Invalid or unreadable TTS configuration; check HTTPS URL, model and JSON (no localhost). No files transferred.');return 1
    def adb(*args):subprocess.run([a.adb,*args],check=True)
    with tempfile.TemporaryDirectory(prefix='llmchat-config-') as tmp:
        files={'settings.json':raw}
        if tts is not None:files[TTS_NAME]=tts
        for name,data in files.items():
            path=Path(tmp)/name;path.write_bytes(data);path.chmod(0o600)
        # Stop old process so the import happens exactly once on next launch.
        stopped=False
        try:
            adb('shell','am','force-stop',PACKAGE);stopped=True
            adb('shell','mkdir','-p',FOLDER)
            # Discard any abandoned staging files; encrypted settings are untouched.
            adb('shell','rm','-f',FOLDER+'/settings.json',FOLDER+'/'+TTS_NAME)
            for name in files:adb('push',str(Path(tmp)/name),FOLDER+'/'+name)
            adb('shell','am','start','-W','-n',PACKAGE+'/.MainActivity')
        except (OSError,subprocess.CalledProcessError):
            if stopped:
                try:adb('shell','rm','-f',FOLDER+'/settings.json',FOLDER+'/'+TTS_NAME)
                except (OSError,subprocess.CalledProcessError):pass
            print('ADB transfer/launch failed. Launch LLMChat once on the Android device to create its folder, then retry. Remove any staged plaintext if abandoning setup.');return 1
    print('Connection config staged; '+('TTS config staged.' if tts is not None else 'TTS not supplied; existing saved TTS settings are retained.'))
    print('Confirm import and microphone permission on the Android device; adb logcat -s LLMChat. The app encrypts and removes staging files on startup.')
    return 0
if __name__=='__main__':raise SystemExit(main())
