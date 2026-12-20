#!/usr/bin/env python3
"""Create a private, generator-owned Unity project. No changes to user projects."""
import argparse, json, os, pathlib, shutil, subprocess, sys
ROOT=pathlib.Path(__file__).resolve().parents[2]
p=argparse.ArgumentParser();p.add_argument('action',choices=['prepare','build','run']);p.add_argument('--editor',default=os.environ.get('UNITY_EDITOR',''));p.add_argument('--vrm',default=str(ROOT/'samples/Shared/assets/milo.vrm'));p.add_argument('--univrm',default=os.environ.get('UNIVRM_VERSION','v0.125.0'));p.add_argument('--config',default=os.environ.get('AVATAR_CONFIG','avatar.json'));a=p.parse_args()
project=ROOT/'dist'/'VoiceAvatarUnity'; marker=project/'.motionai-generated'; package=ROOT/'dist'/'Unity'
if project.exists() and not marker.is_file():sys.exit('Refusing to modify unrecognized project: '+str(project))
if not a.editor or not pathlib.Path(a.editor).is_file():sys.exit('Set UNITY_EDITOR to the Unity 6 Editor executable.')
editor=str(pathlib.Path(a.editor).resolve()); output=ROOT/'dist'/'VoiceAvatarPlayer'/('VoiceAvatar.exe' if os.name=='nt' else 'VoiceAvatar.x86_64')
if a.action in ('prepare','build','run'):
    if not (package/'package.json').is_file():sys.exit('Run make unity first.')
    if not project.exists():
        project.parent.mkdir(exist_ok=True);subprocess.run([editor,'-batchmode','-nographics','-quit','-createProject',str(project),'-logFile',str(ROOT/'dist'/'unity-create.log')],check=True)
        marker.touch()
    assets=project/'Assets'/'VoiceAvatar';assets.mkdir(parents=True,exist_ok=True)
    shutil.copy2(pathlib.Path(a.vrm).resolve(),assets/'Avatar.vrm');shutil.copy2(ROOT/'samples/Unity/VoiceAvatar/VoiceAvatar.cs',assets/'VoiceAvatar.cs')
    dest=assets/'Editor';dest.mkdir(exist_ok=True);shutil.copy2(ROOT/'tools/unity/Editor/VoiceAvatarBuilder.cs',dest/'VoiceAvatarBuilder.cs')
    manifest=project/'Packages'/'manifest.json'; data=json.loads(manifest.read_text());deps=data.setdefault('dependencies',{})
    deps['jp.takago.motionai']='file:'+str(package.resolve());deps['com.vrmc.gltf']='https://github.com/vrm-c/UniVRM.git?path=/Assets/UniGLTF#'+a.univrm;deps['com.vrmc.vrm']='https://github.com/vrm-c/UniVRM.git?path=/Assets/VRM10#'+a.univrm
    manifest.write_text(json.dumps(data,indent=2)+'\n')
if a.action in ('build','run'):
    output.parent.mkdir(parents=True,exist_ok=True);env=dict(os.environ,VOICEAVATAR_BUILD=str(output));log=ROOT/'dist'/'unity-voiceavatar.log'
    subprocess.run([editor,'-batchmode','-nographics','-quit','-projectPath',str(project),'-buildTarget','Win64' if os.name=='nt' else 'Linux64','-executeMethod','VoiceAvatarBuilder.Build','-logFile',str(log)],env=env,check=True)
    if not output.is_file():sys.exit('No Unity player; inspect '+str(log))
if a.action=='run':
    config=pathlib.Path(a.config).resolve();
    if not config.is_file():sys.exit('Missing avatar configuration: '+str(config))
    subprocess.run([str(output)],cwd=ROOT,env=dict(os.environ,AVATAR_CONFIG=str(config)),check=True)
