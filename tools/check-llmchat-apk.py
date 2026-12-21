#!/usr/bin/env python3
import sys
from pathlib import Path
from zipfile import ZipFile
p=Path(sys.argv[1])
with ZipFile(p) as z:
    names=z.namelist()
    for name in names:
        base=name.rsplit('/',1)[-1].lower()
        if base in {'avatar.json','avatar.local.json','avatar.settings.enc','engine.json','engine.local.json','engine.settings.enc'} or base.startswith(('avatar.json.','engine.json.')):
            raise SystemExit('Private settings filename in APK')
    if 'assets/avatar.vrm' not in names:raise SystemExit('Missing avatar.vrm asset')
    if not any(n.startswith('lib/arm64-v8a/') and n.endswith('.so') for n in names):raise SystemExit('Missing Android ARM64 libraries')
print('APK:',p.resolve())
print('Asset / ARM64 / private filename checks passed (not a comprehensive secret scan).')
