#!/usr/bin/env python3
"""Transfer a private config with ADB, not in APK. Never print credentials."""
from chat_settings import group_chat, API_SECTION, CLIENT_SECTION
import argparse,ipaddress,json,os,subprocess,tempfile
from pathlib import Path
from urllib.parse import urlsplit
PACKAGE='jp.takagolab.voiceavatar'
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
        if u.scheme!=scheme or not host or u.username or u.password or u.fragment:raise ValueError('Quest requires HTTPS Motion and WSS Realtime URLs')
        try:local=ipaddress.ip_address(host).is_loopback or ipaddress.ip_address(host).is_unspecified
        except ValueError:local=host.lower().rstrip('.')=='localhost'
        if local:raise ValueError('Quest cannot use PC localhost; use reachable server address')
    if not api.get('model'):raise ValueError('Realtime model required')
    if d['motion'].get('skiptlsverification') or client.get('skiptlsverification'):print('WARNING: config explicitly disables TLS verification; prefer a trusted certificate.')
    d['chat'][API_SECTION]=api; d['chat'][CLIENT_SECTION]=client
    d['chat']=group_chat(d['chat'])
    raw=json.dumps(d,ensure_ascii=False).encode('utf-8')
    if len(raw)>65536:raise ValueError('Config exceeds 64 KiB')
    return raw

def main():
    p=argparse.ArgumentParser();p.add_argument('--adb',required=True);p.add_argument('--config',required=True);a=p.parse_args()
    try:raw=normalized_config(a.config)
    except (OSError,ValueError,TypeError,KeyError) as e:
        print('Invalid or unreadable avatar configuration; check HTTPS/WSS URLs, model and JSON (no localhost).');return 1
    def adb(*args):subprocess.run([a.adb,*args],check=True)
    with tempfile.TemporaryDirectory(prefix='voiceavatar-config-') as tmp:
        path=Path(tmp)/'settings.json';path.write_bytes(raw);path.chmod(0o600)
        # Stop old process so the import happens exactly once on next launch.
        try:
            adb('shell','am','force-stop',PACKAGE)
            adb('shell','mkdir','-p',FOLDER)
            adb('push',str(path),FOLDER+'/settings.json')
            adb('shell','am','start','-W','-n',PACKAGE+'/.MainActivity')
        except (OSError,subprocess.CalledProcessError):
            print('ADB transfer/launch failed. Launch VoiceAvatar once in Quest to create its folder, then retry. Remove any staged plaintext if abandoning setup.');return 1
    print('Config staged; grant microphone permission on Quest. App imports and removes staging file on startup.')
    print('Confirm launch and import with adb logcat -s VoiceAvatar; no secret values are logged by the importer.')
    return 0
if __name__=='__main__':raise SystemExit(main())
