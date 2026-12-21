#!/usr/bin/env python3
"""Generate Unity UPM distribution from canonical sources. No remote publication."""
import hashlib, json, os, shutil, subprocess, sys, tempfile, tarfile
from pathlib import Path
CORE=Path(__file__).resolve().parents[1]
WORK=CORE/'dist'
UNITY=WORK/'Unity'
DOTNET=Path(os.environ.get('DOTNET_ROOT',Path.home()/'.dotnet')).expanduser().resolve()/'dotnet'
PROJECT=Path('src/MotionAI.DotNet/MotionAI.DotNet.csproj')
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
    targets=assets['targets']; selected=[v for n,v in targets.items() if n.lower() in ('netstandard2.1','.netstandard,version=v2.1')]
    need(len(selected)==1,'Cannot identify unique netstandard2.1 restore target')
    runtime={'MotionAI.DotNet.dll':'project'}
    for package,info in selected[0].items():
        for asset in info.get('runtime',{}):
            name=Path(asset).name
            if not name.lower().endswith('.dll'):continue
            need(name not in runtime or runtime[name]==package,'Duplicate runtime assembly in restore graph: '+name)
            runtime[name]=package
        # Only portable assets belong to the Unity package. RID-specific alternatives are not selected for this non-RID build.
        alternatives=[a for a in info.get('runtimeTargets',{}) if a.lower().endswith('.dll')]
        if alternatives:print('RID-specific alternatives not staged:',package,', '.join(alternatives))
    dlls=[output/name for name in sorted(runtime)]
    need(all(p.is_file() for p in dlls),'Restored runtime assets missing from build output: '+', '.join(p.name for p in dlls if not p.is_file()))
    need('System.Text.Json.dll' in runtime,'System.Text.Json runtime dependency missing')
    extra=sorted(p.name for p in output.glob('*.dll') if p.name not in runtime)
    if extra:print('Not staged (not in resolved runtime graph):',', '.join(extra))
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
    write(dest/'manifest.json',json.dumps(manifest,indent=2)+'\n')
    write(dest/'manifest.json.meta','fileFormatVersion: 2\nguid: '+meta_guid('manifest.json')+'\nTextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
    for folder in (dest.parent,dest):
        meta=folder.with_name(folder.name+'.meta')
        if not meta.exists():write(meta,'fileFormatVersion: 2\nguid: '+meta_guid(str(folder.relative_to(UNITY)))+'\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
    # Only direct core reference added to Unity runtime asmdef. Do not remove potential
    # framework conflicts silently: Unity may already provide some NuGet assemblies.
    print('Managed dependency audit:', ', '.join(manifest['dlls']),flush=True)



def stage_notices():
    import re
    import urllib.request
    import urllib.error
    import xml.etree.ElementTree as ET

    manifest=json.loads(read(UNITY/'Runtime/Plugins/MotionAI-DotNet/manifest.json'))
    assets=json.loads(read(CORE/PROJECT.parent/'obj/project.assets.json'))
    dest=UNITY/'ThirdPartyNotices~'
    dest.mkdir(exist_ok=True)
    # These are the Microsoft runtime packages selected by our netstandard2.1 build.
    runtime_ids={'microsoft.bcl.asyncinterfaces','system.io.pipelines',
                 'system.runtime.compilerservices.unsafe','system.text.encodings.web',
                 'system.text.json'}
    upstream_prefix={'https://github.com/dotnet/runtime':'',
                     'https://github.com/dotnet/dotnet':'src/runtime/'}
    maintenance_repo='https://github.com/dotnet/maintenance-packages'
    upstream_prefix[maintenance_repo]=''
    fetched={}

    def fetch(url, optional=False):
        if url not in fetched:
            print('Fetching pinned upstream license document:',url,flush=True)
            req=urllib.request.Request(url,headers={'User-Agent':'MotionAI-DotNet-license-audit'})
            try:
                with urllib.request.urlopen(req,timeout=30) as response:
                    data=response.read(4*1024*1024+1)
            except urllib.error.HTTPError as exc:
                if optional and exc.code == 404:
                    return None
                raise
            need(0<len(data)<=4*1024*1024,'Invalid license document size: '+url)
            text=data.decode('utf-8-sig')
            need(bool(text.strip()) and not text.lstrip().lower().startswith(('<html','<!doctype','<?xml')),
                 'Invalid license document: '+url)
            fetched[url]=data
        return fetched[url]

    for package in sorted(set(manifest['sources'].values())-{'project'}):
        info=assets['libraries'][package]
        roots=[Path(root)/info['path'] for root in assets['packageFolders']]
        source=next((root for root in roots if root.is_dir()),None)
        need(source is not None,'Cannot find restored license files for '+package)
        nuspecs=list(source.glob('*.nuspec'))
        need(len(nuspecs)==1,'Expected exactly one NuGet metadata file for '+package)
        metadata=ET.parse(nuspecs[0]).getroot()
        # NuGet manifests can use different XML namespace versions.
        for element in metadata.iter():
            element.tag=element.tag.rsplit('}',1)[-1]
        metadata=metadata.find('metadata')
        need(metadata is not None,'Missing NuGet metadata: '+package)
        package_id,version=package.rsplit('/',1)
        need((metadata.findtext('id') or '').lower()==package_id.lower() and
             metadata.findtext('version')==version,'NuGet identity mismatch: '+package)
        license_node=metadata.find('license')
        kind=license_node.get('type','') if license_node is not None else ''
        value=(license_node.text or '').strip() if license_node is not None else ''
        target=dest/package.replace('/','-')
        target.mkdir(exist_ok=True)
        files=[f for f in source.iterdir() if f.is_file() and
               (f.name.lower().startswith(('license','notice','thirdparty','third-party','third_party','copyright'))
                or f.suffix.lower()=='.nuspec')]
        for f in files: shutil.copy2(f,target/f.name)
        license_files=[f for f in files if f.name.lower().startswith('license') and f.stat().st_size]
        notice_files=[f for f in files if f.name.lower().startswith(('notice','thirdparty','third-party','third_party')) and f.stat().st_size]
        provenance={'package':package,'license_type':kind,'license':value,'upstream_documents':{}}
        if kind=='file':
            declared=(source/value).resolve()
            need(bool(value) and declared.is_relative_to(source.resolve()) and declared.is_file() and declared.stat().st_size,
                 'Declared license file missing or invalid: '+package+' '+value)
            relative=declared.relative_to(source.resolve())
            output=target/relative
            output.parent.mkdir(parents=True,exist_ok=True)
            shutil.copy2(declared,output)
            license_files.append(declared)
        elif kind=='expression':
            need(bool(value),'Empty NuGet license expression: '+package)
        if package_id.lower() in runtime_ids and kind=='expression' and value=='MIT':
            if not license_files or not notice_files:
                repo=metadata.find('repository')
                url=repo.get('url','').rstrip('/') if repo is not None else ''
                if url.endswith('.git'): url=url[:-4]
                commit=repo.get('commit','') if repo is not None else ''
                need(url in upstream_prefix and re.fullmatch(r'[0-9a-fA-F]{40}',commit) is not None,
                     'Missing trusted pinned Microsoft source repository/commit for '+package+'; inspect '+str(nuspecs[0]))
                maintenance=(url==maintenance_repo)
                # Unsafe 6.1.2 is published from maintenance-packages, not runtime.
                # Its pinned upstream uses LICENSE and does not necessarily have
                # the runtime repository's standalone third-party notice file.
                if maintenance:
                    need(package_id.lower()=='system.runtime.compilerservices.unsafe' and
                         version=='6.1.2' and commit.lower()=='f62ca0009b038cab4725a720f386623a969d73ad',
                         'Unreviewed maintenance-packages version/commit: '+package)
                base='https://raw.githubusercontent.com/'+url.removeprefix('https://github.com/')+'/'+commit+'/'+upstream_prefix[url]
                if not license_files:
                    doc=base+('LICENSE' if maintenance else 'LICENSE.TXT')
                    data=fetch(doc)
                    need(b'Permission is hereby granted' in data and b'Copyright' in data,
                         'Expected MIT license with copyright notice: '+doc)
                    (target/'LICENSE.TXT').write_bytes(data)
                    provenance['upstream_documents']['LICENSE.TXT']=doc
                if not notice_files:
                    doc=base+'THIRD-PARTY-NOTICES.TXT'
                    data=fetch(doc,optional=maintenance)
                    if data is not None:
                        (target/'THIRD-PARTY-NOTICES.TXT').write_bytes(data)
                        provenance['upstream_documents']['THIRD-PARTY-NOTICES.TXT']=doc
                    else:
                        # Only a 404 for this reviewed source is tolerated.
                        # Preserve every notice shipped in the NuGet package.
                        provenance['upstream_notice_not_found']=doc
                        print('No standalone upstream notice at:',doc,flush=True)
        else:
            need(bool(license_files),'No local license text for '+package+'; review its NuGet license before distribution')
        write(target/'license-provenance.json',json.dumps(provenance,indent=2)+'\n')
        print('License:',package,kind,value,flush=True)
    print('Third-party license and notice files:',dest)


def stage_examples(package):
    # Built-in examples are ordinary package assemblies, not Samples~ imports.
    examples=package/'Examples'
    for name in ('SimpleMotion','VoiceMotion','LLMChat'):
        source=CORE/'samples/Unity'/name
        dest=examples/name
        shutil.copytree(source,dest,ignore=shutil.ignore_patterns('*.md','*.md.meta'))
    tools=package/'Tools'
    tester=tools/'MotionTester'
    shutil.copytree(CORE/'demos/Unity/MotionTester',tester,ignore=shutil.ignore_patterns('*.md','*.md.meta','Fixtures'))
    notice=CORE/'demos/Unity/MotionTester/THIRD-PARTY-NOTICES.md'
    if notice.is_file():shutil.copy2(notice,tester/notice.name)
    studio=tools/'LLMChatStudio/Editor';studio.mkdir(parents=True)
    source=CORE/'tools/Unity/LLMChatStudio/Editor'
    shutil.copy2(source/'VoiceAvatarStudio.cs',studio/'VoiceAvatarStudio.cs')
    shutil.copy2(source/'VoiceAvatarStudio.cs.meta',studio/'VoiceAvatarStudio.cs.meta')
    def assembly(folder,name,refs,editor=False):
        data={'name':name,'references':refs,'autoReferenced':True,'overrideReferences':True,
              'precompiledReferences':['MotionAI.DotNet.dll','System.Text.Json.dll','Newtonsoft.Json.dll']}
        if editor:data['includePlatforms']=['Editor']
        write(folder/(name+'.asmdef'),json.dumps(data,indent=2)+'\n')
    assembly(examples,'MotionAI.Examples.Runtime',['MotionAI.Runtime'])
    for name in ('SimpleMotion','VoiceMotion','LLMChat'):
        assembly(examples/name/'Editor','MotionAI.Examples.'+name+'.Editor',['MotionAI.Runtime','MotionAI.Editor','MotionAI.Examples.Runtime'],True)
    assembly(studio,'MotionAI.LLMChatStudio.Editor',['MotionAI.Runtime','MotionAI.Editor','MotionAI.Examples.Runtime'],True)
    # Milo is stored once in the package and imported into Assets on first use.
    models=package/'Models';models.mkdir()
    shutil.copy2(CORE/'samples/Shared/assets/milo.vrm',models/'milo.vrm.bytes')
    shutil.copy2(CORE/'samples/Shared/assets/README.md',models/'ASSET-NOTICE.md')
    dest=tester/'Models';dest.mkdir(exist_ok=True)
    shutil.copy2(CORE/'demos/Unity/MotionTester/Fixtures/test-wave.vrma',dest/'test-wave.bytes')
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
        shutil.copytree(CORE/'adapters/Unity',UNITY,ignore=shutil.ignore_patterns('bin','obj','__pycache__'))
        stage_examples(UNITY)
        stage_dlls()
        stage_notices()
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
    path=WORK/f'jp.takago.motionai-{version}.tgz'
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
