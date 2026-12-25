#!/usr/bin/env python3
"""Offline regression checks for grouped private settings and Quest transfer."""
import importlib.util, json, os, subprocess, sys, tempfile
from pathlib import Path
from chat_settings import API_SECTION, CLIENT_SECTION, group_chat

TOOLS=Path(__file__).resolve().parent
spec=importlib.util.spec_from_file_location('quest',TOOLS/'android-llmchat-config.py')
quest=importlib.util.module_from_spec(spec);spec.loader.exec_module(quest)
for name in ('MOTION_API_BASE_URL','MOTION_API_KEY','UCHAT_URL','UCHAT_API_KEY','UCHAT_MODEL','MOTIONAI_LLM_BASE_URL','MOTIONAI_LLM_API_KEY','MOTIONAI_LLM_MODEL'):
    os.environ.pop(name,None)
with tempfile.TemporaryDirectory() as tmp:
    path=Path(tmp)/'settings.json'
    old={'motion':{'baseUrl':'https://engine.example/v1','apiKey':'fake'},'chat':{'url':'wss://server.example/v1/realtime','model':'test','apiKey':'fake-chat','halfDuplex':True,'aecEnabled':True,'aecAutoCalibration':True,'aecNearEndVadSensitivity':.85,'aecOnsetLookaheadMs':400,'skipTlsVerification':True,'allowInsecureRemoteWs':True,'speechStartMs':81,'unknown':{'value':1}},'performance':{'anything':True}}
    path.write_text(json.dumps(old)); raw=path.read_bytes()
    def migrate(): subprocess.run([sys.executable,str(TOOLS/'migrate-chat-settings.py'),str(path)],check=True)
    migrate();doc=json.loads(path.read_text());chat=doc['chat'];local=chat[CLIENT_SECTION];api=chat[API_SECTION]
    assert 'aecAutoCalibration' not in local and 'aecAutoCalibration' not in chat
    assert local['audioMode']=='halfDuplex' and local['aecNearEndVadSensitivity']==.85 and local['aecOnsetLookaheadMs']==400
    assert api['speechStartMs']==81 and api['apiKey']=='fake-chat' and chat['unknown']==old['chat']['unknown'] and doc['performance']==old['performance']
    backup=Path(str(path)+'.pre-dev8.bak');assert backup.read_bytes()==raw
    if os.name=='posix': assert path.stat().st_mode&0o777==0o600 and backup.stat().st_mode&0o777==0o600
    migrate()
    flat=Path(tmp)/'old.json';flat.write_bytes(raw)
    assert json.loads(quest.normalized_config(path))==json.loads(quest.normalized_config(flat))
    os.environ['UCHAT_URL']='wss://other.example/v1/realtime'
    chat=json.loads(quest.normalized_config(path))['chat']
    assert chat[API_SECTION]['apiKey']=='' and not chat[CLIENT_SECTION]['skipTlsVerification'] and not chat[CLIENT_SECTION]['allowInsecureRemoteWs']
    os.environ.pop('UCHAT_URL')
    mixed=group_chat({'model':'old',API_SECTION:{'Model':'new'},'halfDuplex':True,CLIENT_SECTION:{'audioMode':'fullDuplex','aecAutoCalibration':False}})
    assert 'aecAutoCalibration' not in mixed[CLIENT_SECTION]
    assert mixed[API_SECTION]['model']=='new' and mixed[CLIENT_SECTION]['audioMode']=='fullDuplex'
print('Chat settings migration and Quest transfer PASS')
