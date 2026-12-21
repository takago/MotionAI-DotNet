#!/usr/bin/env python3
"""Merge existing local engine.json and avatar.json without modifying either or printing credentials."""
import argparse, json, os, sys
from pathlib import Path
MAX=65536

def load(p):
    raw=p.read_bytes()
    if len(raw)>MAX:raise ValueError('Settings exceed 64 KiB')
    def pairs(items):
        result={};seen=set()
        for k,v in items:
            if k.casefold() in seen:raise ValueError('Duplicate field')
            seen.add(k.casefold());result[k]=v
        return result
    value=json.loads(raw.decode('utf-8-sig'),object_pairs_hook=pairs)
    if not isinstance(value,dict):raise ValueError('Expected a JSON object')
    return value

def section(doc,name):
    return next((v for k,v in doc.items() if k.casefold()==name.casefold()),None)

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--engine',type=Path,default=Path('engine.json'))
    p.add_argument('--avatar',type=Path,default=Path('avatar.json'))
    p.add_argument('--output',type=Path,default=Path('settings.json'))
    p.add_argument('--motion-source',choices=['engine','avatar'],default='engine',help='Which motion settings take priority when both files exist (default: engine).')
    a=p.parse_args()
    try:
        eng=load(a.engine) if a.engine.is_file() else None
        avatar=load(a.avatar) if a.avatar.is_file() else None
        if eng is None and avatar is None:raise ValueError('Neither legacy settings file was found')
        motion_engine=(section(eng,'motion') if section(eng,'motion') is not None else eng) if eng is not None else None
        motion_avatar=section(avatar,'motion') if avatar is not None else None
        chat=section(avatar,'chat') if avatar is not None else None
        if eng is not None and not isinstance(motion_engine,dict):raise ValueError('Invalid engine motion section')
        if avatar is not None and (not isinstance(motion_avatar,dict) or not isinstance(chat,dict)):raise ValueError('Invalid avatar settings sections')
        if motion_engine is not None and motion_avatar is not None and motion_engine!=motion_avatar:
            print('Motion settings differ; selecting '+a.motion_source+' values. Existing files are unchanged.',file=sys.stderr)
        motion=(motion_engine if motion_engine is not None else motion_avatar) if a.motion_source=='engine' else (motion_avatar if motion_avatar is not None else motion_engine)
        doc={k:v for k,v in (avatar or {}).items() if k.casefold() not in ('motion','chat')}
        doc['motion']=motion;doc['chat']=chat or {'url':'wss://localhost:18765/v1/realtime','model':'','apiKey':'','voice':'','instructions':'日本語で自然に短く応答してください．','gatewayExtensions':True,'transcriptionLanguage':'ja'}
        raw=(json.dumps(doc,ensure_ascii=False,indent=2)+'\n').encode('utf-8')
        if len(raw)>MAX:raise ValueError('Combined settings exceed 64 KiB')
        fd=os.open(a.output,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600)
        try:
            with os.fdopen(fd,'wb') as f:f.write(raw);f.flush();os.fsync(f.fileno())
        except BaseException:
            a.output.unlink(missing_ok=True);raise
        print('Created '+str(a.output)+' (private settings; do not commit).')
    except Exception as e:
        # No JSON values or parse excerpts are printed.
        sys.exit('Migration failed: '+type(e).__name__+'; check input files and choose a new output path.')
if __name__=='__main__':main()
