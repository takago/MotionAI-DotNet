#!/usr/bin/env python3
"""Static release checks. Not a substitute for Unity or Android runtime testing."""
import json, re, struct, subprocess, xml.etree.ElementTree as ET
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def need(ok, msg):
    if not ok: raise SystemExit('AUDIT FAILED: '+msg)
def files(folder, pattern): return sorted(p for p in (root/folder).rglob(pattern) if not {'bin','obj','__pycache__'}.intersection(p.relative_to(root).parts))
core=root/'src/MotionAI.Core'
voice=root/'external/VoiceEngine-DotNet'
voice_core=voice/'src/VoiceEngine.Core'
voice_sk=voice/'adapters/StereoKit'
need((voice_core/'VoiceEngine.Core.csproj').is_file(),'VoiceEngine submodule not initialized')
version=ET.parse(core/'MotionAI.Core.csproj').findtext('.//Version')
need(bool(version and re.fullmatch(r'\d+\.\d+\.\d+',version)), 'Core version must be a stable x.y.z version')
for p in files('src','*.cs'):
    need(not re.search(r'\bUnityEngine\b|\busing\s+StereoKit\b|\bunityFreshness\b|\bstrictWait\b',p.read_text()),str(p)+' contains platform-specific code')
for p in files('src','*.csproj'):
    tree=ET.parse(p)
    refs={(p.parent/x.get('Include')).resolve() for x in tree.iter('ProjectReference')}
    need(refs=={(voice_core/'VoiceEngine.Core.csproj').resolve()} if p==core/'MotionAI.Core.csproj' else not refs,str(p)+' has unexpected project dependencies')
    need(all(x.get('Include')=='System.Text.Json' for x in tree.iter('PackageReference')),str(p)+' has an unexpected dependency')
need((root/'.gitmodules').is_file(),'Missing VoiceEngine submodule')
need(subprocess.check_output(['git','-C',str(root),'config','-f','.gitmodules','--get','submodule.external/VoiceEngine-DotNet.path'],text=True).strip()=='external/VoiceEngine-DotNet','Unexpected VoiceEngine submodule path')
need(subprocess.check_output(['git','-C',str(root),'config','-f','.gitmodules','--get','submodule.external/VoiceEngine-DotNet.url'],text=True).strip()=='https://github.com/takago/VoiceEngine-DotNet.git','Unexpected VoiceEngine submodule URL')
subprocess.run(['python3',str(voice/'tools/audit.py')],check=True)
need(not any((core/name).exists() for name in ('Audio','UChat','Realtime')),'Duplicated voice implementation')
# make test builds this solution once, then runs each smoke program with --no-build.
solution=ET.parse(root/'MotionAI-DotNet.slnx')
solution_projects=[(root/x.get('Path').replace('\\','/')).resolve() for x in solution.iter('Project')]
need(len(solution_projects)==len(set(solution_projects)), 'Duplicate solution project')
need(all(p.is_relative_to(root) and p.is_file() for p in solution_projects), 'Invalid solution project path')
smoke_projects=set(files('tests','*.csproj'))
missing=smoke_projects-set(solution_projects)
need(not missing, 'Smoke projects missing from desktop solution: '+', '.join(str(p.relative_to(root)) for p in sorted(missing)))
for p in files('.','*.csproj'):
    tree=ET.parse(p)
    for item in tree.iter('ProjectReference'):
        target=(p.parent/item.get('Include').replace('\\','/')).resolve()
        need(target.is_relative_to(root) and target.is_file(),str(p)+' has an invalid ProjectReference: '+str(target))
        if p.is_relative_to(root/'adapters'): need(target.is_relative_to(core) or target.is_relative_to(voice_sk),'Adapter depends on unexpected project')
    if p in (core/'MotionAI.Core.csproj',root/'adapters/MotionAI.StereoKit/MotionAI.StereoKit.csproj'):
        need(tree.findtext('.//Version')==version,str(p)+' has unexpected release version')
need((root/'adapters/MotionAI.Unity/package.json.meta').is_file(),'Missing UPM package.json.meta')
package=json.loads((root/'adapters/MotionAI.Unity/package.json').read_text())
need(package['name']=='jp.takago.motionai.unity' and package['version']==version,'UPM identity/version mismatch')
android=ET.parse(root/'samples/MotionTester.Android/MotionTester.Android.csproj')
need(android.findtext('.//ApplicationDisplayVersion')==version,'Android display version mismatch')
need((android.findtext('.//ApplicationVersion') or '').isdigit() and int(android.findtext('.//ApplicationVersion'))>0,'Invalid Android versionCode')
need(set(package['dependencies'])=={'com.unity.nuget.newtonsoft-json','com.unity.ugui','jp.takago.voiceengine'},'Unexpected Unity package dependencies')
need(package['dependencies']['jp.takago.voiceengine']=='0.4.1','Wrong VoiceEngine UPM version')
entry=subprocess.check_output(['git','-C',str(root),'ls-files','--stage','--','external/VoiceEngine-DotNet'],text=True).split()
need(len(entry)==4 and entry[0]=='160000' and entry[2]=='0','Stage the VoiceEngine gitlink first')
need(entry[1]=='89103629d492c05eac84e013785e245b34dafa3b','Expected published VoiceEngine v0.4.1 commit')
need(subprocess.check_output(['git','-C',str(voice),'rev-parse','HEAD'],text=True).strip()==entry[1],'Wrong VoiceEngine source commit')
need(not subprocess.check_output(['git','-C',str(voice),'status','--porcelain','--untracked-files=no'],text=True).strip(),'VoiceEngine has uncommitted tracked changes')
need(ET.parse(voice_core/'VoiceEngine.Core.csproj').findtext('.//Version')=='0.4.1','Wrong VoiceEngine Core version')
need(not any((root/'adapters/MotionAI.Unity/Runtime'/name).exists() for name in ('UChat','Realtime')),'Duplicated Unity audio adapter')
for folder in ('adapters/MotionAI.Unity',*(f'samples/{a}.Unity' for a in ('LLMChat','MotionTester','SimpleMotion','VoiceMotion')),'tools/Unity'):
    for asm in files(folder,'*.asmdef'):
        need('VoiceEngine.Runtime' in json.loads(asm.read_text())['references'],'Missing external VoiceEngine assembly reference: '+str(asm))
need(not package.get('samples'),'Built-in examples must not require Samples import')
guids={}
for d in ('adapters/MotionAI.Unity',*(f'samples/{a}.Unity' for a in ('LLMChat','MotionTester','SimpleMotion','VoiceMotion')),'tools/Unity','external/VoiceEngine-DotNet/adapters/Unity'):
    for p in files(d,'*.meta'):
        m=re.search(r'^guid:\s*([0-9a-f]{32})\s*$',p.read_text(),re.M)
        if not m:continue
        need(m[1] not in guids,'Duplicate Unity GUID: '+str(p)+' and '+str(guids.get(m[1])))
        guids[m[1]]=p
need((root/'adapters/MotionAI.Unity/LICENSE').read_text()==(root/'LICENSE').read_text(),'UPM must preserve Core license')
for p in files('.','*.md'):
    if any(x in p.relative_to(root).parts for x in ('.git','dist','generated')) or 'LEGACY' in p.name:continue
    for link in re.findall(r'\]\(([^)]+)\)',p.read_text()):
        if re.match(r'https?://|#|mailto:',link):continue
        target=link.split('#')[0]
        need(not target or (p.parent/target).exists(),'Broken documentation link: '+str(p)+': '+link)
b=(root/'samples/Shared/assets/milo.vrm').read_bytes()
n=struct.unpack_from('<I',b,12)[0]
meta=json.loads(b[20:20+n])['extensions']['VRMC_vrm']['meta']
print('Milo VRM metadata:',json.dumps(meta,ensure_ascii=False))
if meta.get('allowRedistribution') is not True:print('REVIEW REQUIRED before publication: Milo VRM and animation redistribution authorization.')
print('Static structure, dependency boundaries, project references, package identity, GUIDs, license and documentation links: PASS')

need(not (root/'adapters/MotionAI.Unity/Editor/GettingStarted.cs').exists(),'Retired launcher remains')
need((root/'adapters/MotionAI.Unity/Editor/MotionAISettings.cs').is_file(),'Missing Settings window')
need((root/'adapters/MotionAI.Unity/Editor/VrmModels.cs').is_file(),'Missing VRM registry')
need('stage_examples(UNITY)' in (root/'tools/unity_package.py').read_text(),'Missing built-in package staging')
need(not (root/'samples/QuickStart.Unity').exists(),'Retired offline sample still present')
need((root/'tools/Unity/LLMChatEditor/Editor/LLMChatEditor.cs').is_file(),'Studio tool not separated')
need(android.findtext('.//ApplicationId')=='jp.takago.motionai.motiontester','Motion Tester Android ID changed')
chat=ET.parse(root/'samples/LLMChat.Android/LLMChat.Android.csproj')
need(chat.findtext('.//ApplicationId')=='jp.takago.motionai.llmchat' and chat.findtext('.//ApplicationDisplayVersion')==version,'LLMChat Android identity/version mismatch')
for renderer in ('Unity','StereoKit'):
    for name in ('SingleMotion.cs','ContinuousMotion.cs'):
        src=(root/'samples'/('SimpleMotion.'+renderer)/name).read_text()
        need('YOUR_API_KEY' not in src and ('duration: 5' in src or 'Duration: 5' in src),'SimpleMotion connection/duration mismatch: '+renderer+'/'+name)
need((root/'samples/MotionTester.Unity/Fixtures/test-wave.vrma').is_file(),'Original Unity offline fixture missing')
need('EngineConnectionSettings.Read' in (root/'samples/SimpleMotion.StereoKit/Program.cs').read_text(),'SimpleMotion must read engine settings')
need('PasswordField' in (root/'adapters/MotionAI.Unity/Editor/MotionAISettings.cs').read_text(),'Missing masked Settings token field')
need('settings.json' in (root/'Makefile').read_text(),'Missing unified settings default')
need((root/'adapters/MotionAI.Unity/Runtime/Avatar/UnityPerformanceView.cs.meta').is_file(),'Missing Unity performance metadata')
need((core/'Avatar/Performance/PerformanceCoordinator.cs').is_file(),'Missing common performance coordinator')
need((root/'adapters/MotionAI.StereoKit/Avatar/StereoKitMorphExpressions.cs').is_file(),'Missing StereoKit morph adapter')
need((root/'adapters/MotionAI.Unity/Runtime/Avatar/UnityEmotionTextAnchor.cs.meta').is_file(),'Missing TMP anchor metadata')
print('v'+version+' built-in examples, unified settings, performance and Android identities: PASS')

for path in ('engine.example.json','samples/Shared/avatar.example.json','tools/migrate-settings.py','tools/check-llmchat-apk.py'):
    need(not (root/path).exists(),'Retired settings or APK helper remains: '+path)
shared=(root/'adapters/MotionAI.Android/EncryptedSettingsStore.cs').resolve()
need(shared.is_file(),'Missing shared Android encrypted settings store')
for project in (root/'samples/MotionTester.Android/MotionTester.Android.csproj',root/'samples/LLMChat.Android/LLMChat.Android.csproj'):
    links=[(project.parent/x.get('Include')).resolve() for x in ET.parse(project).iter('Compile') if x.get('Include')]
    need(shared in links,'Android app does not use shared encrypted settings: '+str(project))
need('settings.json' in (root/'tools/check-apk.py').read_text(),'APK private settings check missing')
print('Shared configuration, Android encryption and retired-file checks: PASS')

for section in ('Connection','Voice','Behavior'):
    p=root/f'samples/MotionTester.Unity/Editor/MotionTesterWindow.{section}.cs'
    need(p.is_file() and Path(str(p)+'.meta').is_file(),'Missing Motion Tester section: '+section)
for path in ('adapters/MotionAI.Unity/Runtime/Motion/MotionPlayer.cs','adapters/MotionAI.StereoKit/Avatar/StereoKitAvatarMotion.cs'):
    need('ProgressivePlayback' in (root/path).read_text(),'Missing shared progressive playback: '+path)
need('MotionChunks' not in (root/'adapters/MotionAI.Unity/Runtime/Motion/MotionData.cs').read_text(),'Retired Unity streaming decoder remains')
print('Shared progressive playback and Motion Tester sections: PASS')

for folder in ('src','adapters','samples','tests','tools/Unity'):
    for p in files(folder,'*.cs'):
        need(not re.search(r'\bMotionAI\.DotNet\b|\b(?:UChatEngine|UChatSettings|UChatSettingsConverter|UChatAudioProcessor|UChatAudioMode|UChatTool|UChatResponseSnapshot|UnityUChatAudio|StereoKitUChatAudio)\b',p.read_text(),re.IGNORECASE),str(p)+' contains a legacy voice API reference')
print('MotionAI voice API migration: PASS')
