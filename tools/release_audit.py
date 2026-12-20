#!/usr/bin/env python3
"""Static release checks. Not a substitute for Unity or Android runtime testing."""
import json, re, struct, xml.etree.ElementTree as ET
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def need(ok, msg):
    if not ok: raise SystemExit('AUDIT FAILED: '+msg)
def files(folder, pattern): return sorted(p for p in (root/folder).rglob(pattern) if not {'bin','obj','__pycache__'}.intersection(p.relative_to(root).parts))
core=root/'src/MotionAI.DotNet'
version=ET.parse(core/'MotionAI.DotNet.csproj').findtext('.//Version')
need(bool(version and re.fullmatch(r'\d+\.\d+\.\d+',version)), 'Core version must be a stable x.y.z version')
for p in files('src','*.cs'):
    need(not re.search(r'\bUnityEngine\b|\busing\s+StereoKit\b|\bunityFreshness\b|\bstrictWait\b',p.read_text()),str(p)+' contains platform-specific code')
for p in files('src','*.csproj'):
    tree=ET.parse(p)
    need(not list(tree.iter('ProjectReference')),str(p)+' depends on another project')
    need(all(x.get('Include')=='System.Text.Json' for x in tree.iter('PackageReference')),str(p)+' has an unexpected dependency')
need(not (root/'.gitmodules').exists(),'Unexpected .gitmodules')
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
        if p.is_relative_to(root/'adapters'): need(target.is_relative_to(core),'Adapter depends on non-Core project')
    if p in (core/'MotionAI.DotNet.csproj',root/'adapters/StereoKit/MotionAI.StereoKit.csproj'):
        need(tree.findtext('.//Version')==version,str(p)+' has unexpected release version')
need((root/'adapters/Unity/package.json.meta').is_file(),'Missing UPM package.json.meta')
package=json.loads((root/'adapters/Unity/package.json').read_text())
need(package['name']=='jp.takago.motionai' and package['version']==version,'UPM identity/version mismatch')
android=ET.parse(root/'demos/StereoKit/MotionAI.StereoKit.Demo.Android/MotionAI.StereoKit.Demo.Android.csproj')
need(android.findtext('.//ApplicationDisplayVersion')==version,'Android display version mismatch')
need((android.findtext('.//ApplicationVersion') or '').isdigit() and int(android.findtext('.//ApplicationVersion'))>0,'Invalid Android versionCode')
need(set(package['dependencies'])=={'com.unity.nuget.newtonsoft-json'},'Unexpected Unity package dependencies')
for x in package['samples']:
    src=x['path'].replace('Samples~/','')
    need((root/'samples/Unity'/src).is_dir() or (root/'demos/Unity'/src).is_dir(),'Missing UPM sample '+src)
guids={}
for d in ('adapters/Unity','samples/Unity','demos/Unity'):
    for p in files(d,'*.meta'):
        m=re.search(r'^guid:\s*([0-9a-f]{32})\s*$',p.read_text(),re.M)
        if not m:continue
        need(m[1] not in guids,'Duplicate Unity GUID: '+str(p)+' and '+str(guids.get(m[1])))
        guids[m[1]]=p
need((root/'adapters/Unity/LICENSE').read_text()==(root/'LICENSE').read_text(),'UPM must preserve Core license')
for p in files('.','*.md'):
    if any(x in p.relative_to(root).parts for x in ('.git','dist','generated')) or 'LEGACY' in p.name:continue
    for link in re.findall(r'\]\(([^)]+)\)',p.read_text()):
        if re.match(r'https?://|#|mailto:',link):continue
        target=link.split('#')[0]
        need(not target or (p.parent/target).exists(),'Broken documentation link: '+str(p)+': '+link)
b=(root/'samples/StereoKit/assets/milo.vrm').read_bytes()
n=struct.unpack_from('<I',b,12)[0]
meta=json.loads(b[20:20+n])['extensions']['VRMC_vrm']['meta']
print('Milo VRM metadata:',json.dumps(meta,ensure_ascii=False))
if meta.get('allowRedistribution') is not True:print('REVIEW REQUIRED before publication: Milo VRM and animation redistribution authorization.')
print('Static structure, dependency boundaries, project references, package identity, GUIDs, license and documentation links: PASS')
