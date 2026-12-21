#!/usr/bin/env python3
"""Create a private, generator-owned Unity project. No changes to user projects."""
import argparse, json, os, pathlib, shutil, subprocess, sys
ROOT=pathlib.Path(__file__).resolve().parents[4]
p=argparse.ArgumentParser();p.add_argument('action',choices=['prepare','build','run']);p.add_argument('--editor',default=os.environ.get('UNITY_EDITOR',''));p.add_argument('--vrm',default=str(ROOT/'samples/Shared/assets/milo.vrm'));p.add_argument('--univrm',default=os.environ.get('UNIVRM_VERSION','v0.131.4'));p.add_argument('--config',default=os.environ.get('AVATAR_CONFIG',os.environ.get('MOTIONAI_SETTINGS','settings.json')));a=p.parse_args()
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
    output.parent.mkdir(parents=True,exist_ok=True);env=dict(os.environ,VOICEAVATAR_BUILD=str(output));log=ROOT/'dist'/'unity-llmchat.log'
    subprocess.run([editor,'-batchmode','-nographics','-quit','-projectPath',str(project),'-buildTarget','Win64' if os.name=='nt' else 'Linux64','-executeMethod','VoiceAvatarBuilder.Build','-logFile',str(log)],env=env,check=True)
    if not output.is_file():sys.exit('No Unity player; inspect '+str(log))
if a.action=='run':
    config=pathlib.Path(a.config).resolve();
    if not config.is_file():sys.exit('Missing avatar configuration: '+str(config))
    subprocess.run([str(output)],cwd=ROOT,env=dict(os.environ,AVATAR_CONFIG=str(config)),check=True)
