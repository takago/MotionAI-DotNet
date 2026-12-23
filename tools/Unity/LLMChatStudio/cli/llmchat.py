#!/usr/bin/env python3
"""Create a private, generator-owned Unity project. No changes to user projects."""
import argparse, json, os, pathlib, shutil, subprocess, sys
ROOT=pathlib.Path(__file__).resolve().parents[4]
p=argparse.ArgumentParser();p.add_argument('action',choices=['prepare','build','run']);p.add_argument('--editor',default=os.environ.get('UNITY_EDITOR',''));p.add_argument('--vrm',default=str(ROOT/'samples/Shared/assets/milo.vrm'));p.add_argument('--univrm',default=os.environ.get('UNIVRM_VERSION','v0.131.4'));p.add_argument('--config',default=os.environ.get('MOTIONAI_SETTINGS','settings.json'));a=p.parse_args()
project=ROOT/'dist'/'LLMChatUnity'; marker=project/'.motionai-generated'; package=ROOT/'dist'/'Unity'
if project.exists() and not marker.is_file():sys.exit('Refusing to modify unrecognized project: '+str(project))
if not a.editor or not pathlib.Path(a.editor).is_file():sys.exit('Set UNITY_EDITOR to the Unity 6 Editor executable.')
editor=str(pathlib.Path(a.editor).resolve()); output=ROOT/'dist'/'LLMChatPlayer'/('LLMChat.exe' if os.name=='nt' else 'LLMChat.x86_64')
if a.action in ('prepare','build','run'):
    if not (package/'package.json').is_file():sys.exit('Run make unity first.')
    if not project.exists():
        project.parent.mkdir(exist_ok=True);subprocess.run([editor,'-batchmode','-nographics','-quit','-createProject',str(project),'-logFile',str(ROOT/'dist'/'unity-create.log')],check=True)
        marker.touch()
    assets=project/'Assets'/'VoiceAvatar';assets.mkdir(parents=True,exist_ok=True)
    shutil.copy2(pathlib.Path(a.vrm).resolve(),assets/'Avatar.vrm')
    # The SDK now includes VoiceAvatar in its normal runtime assembly.
    for old in (assets/'VoiceAvatar.cs',assets/'VoiceAvatar.cs.meta'):
        if old.exists():old.unlink()
    dest=assets/'Editor';dest.mkdir(exist_ok=True);shutil.copy2(ROOT/'tools/Unity/LLMChatStudio/cli/Editor/VoiceAvatarBuilder.cs',dest/'VoiceAvatarBuilder.cs')
    manifest=project/'Packages'/'manifest.json'; data=json.loads(manifest.read_text());deps=data.setdefault('dependencies',{})
    voice_package=ROOT/'external/VoiceEngine-DotNet/dist/Unity'
    if not (voice_package/'package.json').is_file():sys.exit('Run make unity first to generate both packages.')
    deps['jp.takago.voiceengine']='file:'+str(voice_package.resolve())
    deps['jp.takago.motionai']='file:'+str(package.resolve());deps['com.vrmc.gltf']='https://github.com/vrm-c/UniVRM.git?path=/Packages/UniGLTF#'+a.univrm;deps['com.vrmc.vrm']='https://github.com/vrm-c/UniVRM.git?path=/Packages/VRM10#'+a.univrm
    # Test Framework is a Unity core package. Prefer the installed editor version.
    if 'com.unity.test-framework' not in deps:
        builtins=pathlib.Path(editor).parent/'Data'/'Resources'/'PackageManager'/'BuiltInPackages'
        tf=builtins/'com.unity.test-framework'/'package.json'
        if tf.is_file():
            deps['com.unity.test-framework']=json.loads(tf.read_text())['version']
        elif os.environ.get('UNITY_TEST_FRAMEWORK_VERSION'):
            deps['com.unity.test-framework']=os.environ['UNITY_TEST_FRAMEWORK_VERSION']
        else:
            print('Test Framework version not found in Editor; relying on package dependencies.',file=sys.stderr)
    manifest.write_text(json.dumps(data,indent=2)+'\n')
if a.action in ('build','run'):
    # TMP is part of uGUI, but Unity 6.x still requires project-local Essentials.
    # Probe the actual registered package, import with the CLI in its own process,
    # then start the build with a fresh asset database. Only touch our generated project.
    tmp_settings=project/'Assets'/'TextMesh Pro'/'Resources'/'TMP Settings.asset'
    tmp_shaders=project/'Assets'/'TextMesh Pro'/'Shaders'
    if not (tmp_settings.is_file() and tmp_shaders.is_dir() and any(tmp_shaders.rglob('*.shader'))):
        result=project/'Library'/'MotionAI-TMP-Resources.txt'
        result.parent.mkdir(parents=True,exist_ok=True);result.unlink(missing_ok=True)
        common=[editor,'-batchmode','-nographics','-quit','-projectPath',str(project)]
        print('Resolving installed TMP Essential Resources...',flush=True)
        subprocess.run(common+['-executeMethod','VoiceAvatarBuilder.ResolveEmotionTextResources','-logFile',str(ROOT/'dist'/'unity-tmp-resolve.log')],env=dict(os.environ,MOTIONAI_TMP_RESOURCES_RESULT=str(result)),check=True)
        if not result.is_file():sys.exit('TMP resource discovery produced no result; inspect dist/unity-tmp-resolve.log')
        resource=result.read_text(encoding='utf-8-sig').strip()
        if resource!='READY':
            archive=pathlib.Path(resource)
            if not archive.is_file() or archive.name!='TMP Essential Resources.unitypackage':sys.exit('Invalid TMP Essentials path; inspect dist/unity-tmp-resolve.log')
            print('Importing TMP Essential Resources into generated project...',flush=True)
            subprocess.run(common+['-importPackage',str(archive),'-logFile',str(ROOT/'dist'/'unity-tmp-import.log')],check=True)
        result.unlink(missing_ok=True)
    output.parent.mkdir(parents=True,exist_ok=True);env=dict(os.environ,VOICEAVATAR_BUILD=str(output));log=ROOT/'dist'/'unity-llmchat.log'
    subprocess.run([editor,'-batchmode','-nographics','-quit','-projectPath',str(project),'-buildTarget','Win64' if os.name=='nt' else 'Linux64','-executeMethod','VoiceAvatarBuilder.Build','-logFile',str(log)],env=env,check=True)
    if not output.is_file():sys.exit('No Unity player; inspect '+str(log))
if a.action=='run':
    config=pathlib.Path(a.config).resolve();
    if not config.is_file():sys.exit('Missing avatar configuration: '+str(config))
    subprocess.run([str(output)],cwd=ROOT,env=dict(os.environ,MOTIONAI_SETTINGS=str(config)),check=True)
