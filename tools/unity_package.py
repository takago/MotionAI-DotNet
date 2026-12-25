#!/usr/bin/env python3
"""Generate Unity UPM distribution from canonical sources. No remote publication."""
import hashlib, json, os, shutil, subprocess, sys, tempfile, tarfile
from pathlib import Path
CORE=Path(__file__).resolve().parents[1]
WORK=CORE/'dist'
UNITY=WORK/'Unity'
DOTNET=Path(os.environ.get('DOTNET_ROOT',Path.home()/'.dotnet')).expanduser().resolve()/'dotnet'
PROJECT=Path('src/MotionAI.Core/MotionAI.Core.csproj')
VOICE=CORE/'external/VoiceEngine-DotNet'
VOICE_PROJECT=VOICE/'src/VoiceEngine.Core'
sys.path.insert(0,str(VOICE/'tools'))
from unity_distribution import resolve_runtime_assets, stage_runtime_notices
VOICE_UPM='0.4.0'
VOICE_RUNTIME={'VoiceEngine.Core.dll': 'project', 'Microsoft.Bcl.AsyncInterfaces.dll': 'Microsoft.Bcl.AsyncInterfaces/10.0.16', 'System.IO.Pipelines.dll': 'System.IO.Pipelines/10.0.16', 'System.Runtime.CompilerServices.Unsafe.dll': 'System.Runtime.CompilerServices.Unsafe/6.1.2', 'System.Text.Encodings.Web.dll': 'System.Text.Encodings.Web/10.0.16', 'System.Text.Json.dll': 'System.Text.Json/10.0.16'}
def need(ok,msg):
    if not ok: raise RuntimeError(msg)
def run(*args,cwd=None):
    print('+',*map(str,args),flush=True)
    subprocess.run(list(map(str,args)),cwd=cwd,check=True)
def out(*args,cwd=None): return subprocess.check_output(list(map(str,args)),cwd=cwd,text=True).strip()
def git(repo,*args): return out('git','-C',repo,*args)
def read(p): return p.read_text(encoding='utf-8')
def write(p,s): p.parent.mkdir(parents=True,exist_ok=True);p.write_text(s,encoding='utf-8')
def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()

def stage_dlls():
    need(DOTNET.is_file(),'Microsoft .NET SDK not found at '+str(DOTNET)+'; run make setup')
    # Explicitly use the user-local SDK. Select only restored runtime assets for netstandard2.1.
    output=UNITY.parent/'managed-build'
    if output.exists(): shutil.rmtree(output)
    run(DOTNET,'build',PROJECT,'-c','Release','-f','netstandard2.1','-p:CopyLocalLockFileAssemblies=true','-p:ContinuousIntegrationBuild=true','-o',output,cwd=CORE)
    # NuGet's resolved target, not a wildcard over the build directory, defines the runtime dependency closure.
    assets=json.loads(read(CORE/PROJECT.parent/'obj/project.assets.json'))
    runtime,dlls=resolve_runtime_assets(assets,output,'MotionAI.Core.dll',('VoiceEngine.Core.dll',))
    entry=git(CORE,'ls-files','--stage','--','external/VoiceEngine-DotNet').split()
    need(len(entry)==4 and entry[0]=='160000' and entry[2]=='0','Stage the VoiceEngine gitlink first')
    voice_commit=entry[1]
    need(git(VOICE,'rev-parse','HEAD')==voice_commit,'VoiceEngine source/gitlink mismatch')
    need(not git(VOICE,'status','--porcelain','--untracked-files=no'),'VoiceEngine has uncommitted tracked changes')
    need(runtime==dict(VOICE_RUNTIME, **{'MotionAI.Core.dll':'project'}),'Unexpected runtime closure; review VoiceEngine UPM dependencies before packaging: '+repr(runtime))
    voice_package=VOICE/'dist/Unity'
    voice_info=json.loads(read(voice_package/'package.json'))
    voice_manifest=json.loads(read(voice_package/'Runtime/Plugins/VoiceEngine/manifest.json'))
    need(voice_info['name']=='jp.takago.voiceengine' and voice_info['version']==VOICE_UPM,'Invalid external VoiceEngine UPM identity')
    need(voice_manifest['voiceengine_commit']==voice_commit and voice_manifest['sources']==VOICE_RUNTIME,'External UPM is stale or incompatible')
    for name,digest in voice_manifest['dlls'].items():
        need(sha(voice_package/'Runtime/Plugins/VoiceEngine'/name)==digest,'External UPM DLL hash mismatch: '+name)
    # All common managed DLLs are supplied by the independent VoiceEngine UPM.
    dlls=[p for p in dlls if p.name not in VOICE_RUNTIME]
    runtime={p.name:runtime[p.name] for p in dlls}
    need([p.name for p in dlls]==['MotionAI.Core.dll'],'Unexpected MotionAI DLL distribution')
    dest=UNITY/'Runtime/Plugins/MotionAI-DotNet'
    if dest.exists():
        need((dest/'manifest.json').is_file(),'Unexpected existing plugin directory: '+str(dest))
        previous=json.loads(read(dest/'manifest.json'))
        for name,digest in previous['dlls'].items():
            need((dest/name).is_file() and sha(dest/name)==digest,'Plugin modified: '+name)
        allowed={'manifest.json','manifest.json.meta'} | set(previous['dlls']) | {n+'.meta' for n in previous['dlls']}
        need(all(p.name in allowed and p.is_file() for p in dest.iterdir()),'Unmanaged files in plugin directory')
        shutil.rmtree(dest)
    dest.mkdir(parents=True)
    # Keep the historical GUID namespace stable across the repository migration.
    def meta_guid(name): return hashlib.md5(('TAKAGO LAB/MotionAI-Unity/'+name).encode()).hexdigest()
    for p in dlls:
        shutil.copy2(p,dest/p.name)
        # Mark managed plugins compatible with Editor/players; explicitly reference the core from the asmdef.
        write(dest/(p.name+'.meta'), f'''fileFormatVersion: 2
guid: {meta_guid(p.name)}
PluginImporter:
  externalObjects: {{}}
  serializedVersion: 2
  iconMap: {{}}
  executionOrder: {{}}
  defineConstraints: []
  isPreloaded: 0
  isOverridable: 0
  isExplicitlyReferenced: 0
  validateReferences: 1
  platformData:
  - first:
      Any:
    second:
      enabled: 1
      settings: {{}}
  userData:
  assetBundleName:
  assetBundleVariant:
''')
    manifest={'core_commit':git(CORE,'rev-parse','HEAD'),'core_source_sha256':hashlib.sha256(b''.join(p.read_bytes() for p in sorted(p for p in (CORE/PROJECT.parent).rglob('*.cs') if not {'bin','obj'}.intersection(p.relative_to(CORE/PROJECT.parent).parts)))).hexdigest(),'target':'netstandard2.1','dlls':{p.name:sha(dest/p.name) for p in dlls},'sources':runtime,'status':'Development; Unity dependency/AOT audit required'}
    manifest['voiceengine_commit']=git(VOICE,'rev-parse','HEAD')
    manifest['external_upm']={'name':'jp.takago.voiceengine','version':VOICE_UPM,'runtime':VOICE_RUNTIME}
    manifest['voiceengine_source_sha256']=hashlib.sha256(b''.join(p.read_bytes() for p in sorted(p for p in VOICE_PROJECT.rglob('*.cs') if not {'bin','obj'}.intersection(p.relative_to(VOICE_PROJECT).parts)))).hexdigest()
    write(dest/'manifest.json',json.dumps(manifest,indent=2)+'\n')
    write(dest/'manifest.json.meta','fileFormatVersion: 2\nguid: '+meta_guid('manifest.json')+'\nTextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
    for folder in (dest.parent,dest):
        meta=folder.with_name(folder.name+'.meta')
        if not meta.exists():write(meta,'fileFormatVersion: 2\nguid: '+meta_guid(str(folder.relative_to(UNITY)))+'\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
    # Only direct core reference added to Unity runtime asmdef. Do not remove potential
    # framework conflicts silently: Unity may already provide some NuGet assemblies.
    print('Managed dependency audit:', ', '.join(manifest['dlls']),flush=True)



def stage_notices():
    manifest=json.loads(read(UNITY/'Runtime/Plugins/MotionAI-DotNet/manifest.json'))
    assets=json.loads(read(CORE/PROJECT.parent/'obj/project.assets.json'))
    dest=UNITY/'ThirdPartyNotices~'
    dest.mkdir(exist_ok=True)
    # VoiceEngine and its third-party notices are distributed in its own UPM.
    stage_runtime_notices(manifest,assets,dest)


def stage_examples(package):
    # Built-in examples are ordinary package assemblies, not Samples~ imports.
    examples=package/'Examples'
    for name in ('SimpleMotion','VoiceMotion','LLMChat'):
        source=CORE/'samples'/(name+'.Unity')
        dest=examples/name
        shutil.copytree(source,dest,ignore=shutil.ignore_patterns('*.md','*.md.meta'))
    tools=package/'Tools'
    tester=tools/'MotionTester'
    shutil.copytree(CORE/'samples/MotionTester.Unity',tester,ignore=shutil.ignore_patterns('*.md','*.md.meta','Fixtures'))
    notice=CORE/'samples/MotionTester.Unity/THIRD-PARTY-NOTICES.md'
    if notice.is_file():shutil.copy2(notice,tester/notice.name)
    studio=tools/'LLMChatEditor/Editor';studio.mkdir(parents=True)
    source=CORE/'tools/Unity/LLMChatEditor/Editor'
    shutil.copy2(source/'LLMChatEditor.cs',studio/'LLMChatEditor.cs')
    shutil.copy2(source/'LLMChatEditor.cs.meta',studio/'LLMChatEditor.cs.meta')
    def assembly(folder,name,refs,editor=False):
        data={'name':name,'references':refs+['VoiceEngine.Runtime'],'autoReferenced':True,'overrideReferences':True,
              'precompiledReferences':['MotionAI.Core.dll','VoiceEngine.Core.dll','System.Text.Json.dll','Newtonsoft.Json.dll']}
        if editor:data['includePlatforms']=['Editor']
        write(folder/(name+'.asmdef'),json.dumps(data,indent=2)+'\n')
    for name in ('SimpleMotion','VoiceMotion','LLMChat'):
        assembly(examples/name,name+'.Unity',['MotionAI.Unity'])
        assembly(examples/name/'Editor',name+'.Unity.Editor',['MotionAI.Unity','MotionAI.Unity.Editor',name+'.Unity'],True)
    assembly(studio,'LLMChat.Unity.Tools.Editor',['MotionAI.Unity','MotionAI.Unity.Editor','LLMChat.Unity'],True)
    # Milo is stored once in the package and imported into Assets on first use.
    models=package/'Models';models.mkdir()
    shutil.copy2(CORE/'samples/Shared/assets/milo.vrm',models/'milo.vrm.bytes')
    shutil.copy2(CORE/'samples/Shared/assets/README.md',models/'ASSET-NOTICE.md')
    dest=tester/'Models';dest.mkdir(exist_ok=True)
    shutil.copy2(CORE/'samples/MotionTester.Unity/Fixtures/test-wave.vrma',dest/'test-wave.bytes')
    write(dest/'test-wave.bytes.meta','fileFormatVersion: 2\nguid: 72fd9f9cbace4e67ba357d16de5ca02d\nTextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
    # Immutable packages need metadata for all imported files and folders.
    for root in (examples,tools,models):
        for p in [root,*sorted(root.rglob('*'))]:
            if p.name.endswith('.meta'):continue
            m=p.with_name(p.name+'.meta')
            if m.exists():continue
            guid=hashlib.md5(('MotionAI/BuiltIn/'+p.relative_to(package).as_posix()).encode()).hexdigest()
            if p.is_dir():kind='folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n'
            elif p.suffix=='.asmdef':kind='AssemblyDefinitionImporter:\n  externalObjects: {}\n'
            elif p.suffix=='.cs':kind='MonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n'
            elif p.suffix in ('.bytes','.md','.txt','.json'):kind='TextScriptImporter:\n  externalObjects: {}\n'
            else:kind='DefaultImporter:\n  externalObjects: {}\n'
            write(m,'fileFormatVersion: 2\nguid: '+guid+'\n'+kind+'  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
    # Prevent accidental duplicate GUIDs across package assets.
    guids={}
    for m in package.rglob('*.meta'):
        g=next((l.split(':',1)[1].strip() for l in read(m).splitlines() if l.startswith('guid:')),None)
        if g:
            need(g not in guids,'Duplicate Unity GUID: '+str(m)+' and '+str(guids.get(g)))
            guids[g]=m

def validate_package_metadata(package):
    missing=[]
    for p in sorted(package.rglob('*')):
        parts=p.relative_to(package).parts
        # Unity ignores dotfiles and folders ending in ~ (including Samples~).
        if any(part.startswith('.') or part.endswith('~') for part in parts):continue
        if p.name.endswith('.meta'):continue
        if not p.with_name(p.name+'.meta').is_file():missing.append('/'.join(parts))
    need(not missing,'Missing Unity metadata in immutable package: '+', '.join(missing))

def generate():
    global UNITY
    WORK.mkdir(exist_ok=True)
    final=WORK/'Unity'
    need(not final.exists() or (final/'Runtime/Plugins/MotionAI-DotNet/manifest.json').is_file(),'Refusing to replace unrecognized dist/Unity')
    with tempfile.TemporaryDirectory(prefix='.unity-',dir=WORK) as tmp:
        UNITY=Path(tmp)/'package'
        shutil.copytree(CORE/'adapters/MotionAI.Unity',UNITY,ignore=shutil.ignore_patterns('bin','obj','__pycache__'))
        # Unity audio adapter is supplied by VoiceEngine.Runtime, not copied here.
        stage_examples(UNITY)
        stage_dlls()
        stage_notices()
        need(not any((UNITY/'Runtime'/name).exists() for name in ('UChat','Realtime')),'Duplicated VoiceEngine Unity adapter')
        need({p.name for p in UNITY.rglob('*.dll')}=={'MotionAI.Core.dll'},'Unexpected bundled DLL')
        validate_package_metadata(UNITY)
        # Never commit staged DLLs to the source tree. Existing output is generator-owned.
        backup=Path(tmp)/'previous'
        if final.exists(): final.rename(backup)
        try: UNITY.rename(final)
        except BaseException:
            if backup.exists(): backup.rename(final)
            raise
    UNITY=final
    print('Unity package:',final/'package.json')

def pack():
    generate()
    version=json.loads(read(UNITY/'package.json'))['version']
    path=WORK/f'jp.takago.motionai.unity-{version}.tgz'
    with tarfile.open(path,'w:gz') as archive: archive.add(UNITY,arcname='package')
    print('UPM tarball:',path)

def unity_audit():
    project=Path(os.environ.get('UNITY_PROJECT','')).expanduser()
    need(os.environ.get('UNITY_PROJECT') and (project/'ProjectSettings').is_dir(),'Set UNITY_PROJECT to an existing Unity project directory')
    dest=UNITY/'Runtime/Plugins/MotionAI-DotNet'
    need((dest/'manifest.json').is_file(),'Run make unity first')
    manifest=json.loads(read(dest/'manifest.json'))
    names={name.lower():name for name in manifest['dlls']};found=[]
    for root in (project/'Assets',project/'Packages',project/'Library/PackageCache'):
        if not root.exists():continue
        for candidate in root.rglob('*.dll'):
            if candidate.name.lower() not in names:continue
            if candidate.resolve().parent==dest.resolve():continue
            name=names[candidate.name.lower()]
            found.append((candidate,'identical bytes' if sha(candidate)==manifest['dlls'][name] else 'different bytes'))
    for candidate,kind in found:print('REVIEW:',kind,candidate)
    if found:raise RuntimeError('Potential Unity DLL conflicts. Review assembly identity and package references; nothing was removed.')
    print('No matching DLL filenames found in project Assets, Packages or PackageCache. Unity Editor compile/AOT verification is still required.')

if __name__=='__main__':
    commands={'build':generate,'pack':pack,'audit':unity_audit}
    if len(sys.argv)!=2 or sys.argv[1] not in commands: raise SystemExit('usage: unity_package.py build|pack|audit')
    try: commands[sys.argv[1]]()
    except (RuntimeError,OSError,ValueError,subprocess.CalledProcessError) as e: raise SystemExit('STOP: '+str(e))
