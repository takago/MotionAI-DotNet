#!/usr/bin/env python3
"""Verify APK assets and private filenames (not a comprehensive secret scanner)."""
import argparse
from pathlib import Path
from zipfile import ZipFile
p=argparse.ArgumentParser();p.add_argument('apk',type=Path);p.add_argument('--llmchat',action='store_true');a=p.parse_args()
with ZipFile(a.apk) as z:
    names=z.namelist()
    for name in names:
        base=name.rsplit('/',1)[-1].lower()
        if base in {'settings.json','settings.local.json','avatar.json','avatar.local.json','avatar.settings.enc','engine.json','engine.local.json','engine.settings.enc','audio-setup-tts.json','avatar.tts.enc'} or base.startswith(('settings.json.','settings.local.json.','avatar.json.','avatar.local.json.','engine.json.','engine.local.json.','avatar.settings.enc.','engine.settings.enc.','audio-setup-tts.json.','avatar.tts.enc.')):
            raise SystemExit('Private settings filename in APK')
    for lib in ('libStereoKitC.so', 'libopenxr_loader.so'):
        name = 'lib/arm64-v8a/' + lib
        if names.count(name) != 1: raise SystemExit('Missing or duplicated native library: ' + name)
    if a.llmchat:
        if 'assets/avatar.vrm' not in names:raise SystemExit('Missing avatar.vrm asset')
        if not any(n.startswith('lib/arm64-v8a/') and n.endswith('.so') for n in names):raise SystemExit('Missing Android ARM64 libraries')
print('APK:',a.apk.resolve())
print('APK checks passed (not a comprehensive secret scan).')
