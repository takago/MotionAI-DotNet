#!/usr/bin/env python3
"""Explicitly migrate private settings in place, with owner-only backup; never print secrets."""
import argparse, json, os, tempfile
from pathlib import Path
from chat_settings import unique, group_chat


def pairs(items):
    result = {}
    for k, v in items:
        if k.lower() in (x.lower() for x in result): raise ValueError('Duplicate settings field')
        result[k] = v
    return result


def migrate(path):
    if path.is_symlink() or not path.is_file(): raise ValueError('Expected regular private file')
    raw = path.read_bytes()
    if len(raw) > 65536: raise ValueError('Settings exceed 64 KiB')
    doc = json.loads(raw.decode('utf-8-sig'), object_pairs_hook=pairs)
    fields = unique(doc)
    key, chat = fields['chat']
    grouped = group_chat(chat)
    if chat == grouped: return False
    doc[key] = grouped
    payload = (json.dumps(doc, ensure_ascii=False, indent=2, allow_nan=False)+'\n').encode('utf-8')
    if len(payload) > 65536: raise ValueError('Settings exceed 64 KiB')
    backup = path.with_name(path.name+'.pre-v0920.bak')
    with os.fdopen(os.open(backup, os.O_WRONLY|os.O_CREAT|os.O_EXCL, 0o600), 'wb') as f:
        f.write(raw); f.flush(); os.fsync(f.fileno())
    fd, name = tempfile.mkstemp(prefix='.motionai-settings-', dir=path.parent)
    try:
        with os.fdopen(fd,'wb') as f:
            f.write(payload); f.flush(); os.fsync(f.fileno())
        if path.is_symlink() or path.read_bytes()!=raw: raise ValueError('Settings changed; reload')
        os.replace(name,path)
    finally:
        if os.path.exists(name): os.unlink(name)
    return True


def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('path',nargs='?',type=Path,default=Path('settings.json'));args=p.parse_args()
    try:
        changed=migrate(args.path)
    except (OSError, ValueError, TypeError, KeyError):
        print('Migration failed; check settings format, permissions, and whether a backup already exists. No credentials printed.');return 1
    print('Migrated; original saved as settings.json.pre-v0920.bak (or corresponding input name).' if changed else 'Already grouped; no changes.')
    return 0
if __name__=='__main__':raise SystemExit(main())
