#!/usr/bin/env python3
"""Offline host-side regression tests; no adb device or private settings needed."""
import importlib.util
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
from unittest.mock import patch

spec = importlib.util.spec_from_file_location('quest', Path(__file__).with_name('android-llmchat-config.py'))
quest = importlib.util.module_from_spec(spec)
spec.loader.exec_module(quest)
with tempfile.TemporaryDirectory() as tmp:
    base = Path(tmp)
    config = base / 'MotionAI-settings.json'
    tts = base / quest.TTS_NAME
    config.write_text(json.dumps({'motion': {'baseUrl': 'https://engine.example/v1'},
                                  'chat': {'url': 'wss://chat.example/v1/realtime', 'model': 'test'}}))
    valid = {'url': 'https://tts.example/v1/audio/speech', 'model': 'test', 'voice': '', 'apiKey': 'dummy', 'extension': True}
    tts.write_text(json.dumps(valid))
    assert json.loads(quest.normalized_tts_config(tts)) == valid
    calls, pushed = [], {}
    def fake_adb(args, check):
        calls.append(args[1:])
        if args[1] == 'push':
            path = Path(args[2])
            assert path.stat().st_mode & 0o777 == 0o600
            pushed[path.name] = json.loads(path.read_text())
    def run(*options, effect=fake_adb):
        calls.clear(); pushed.clear()
        with patch.dict(os.environ, {}, clear=True), patch.object(sys, 'argv', ['quest', '--adb', 'fake', '--config', str(config), *options]), patch.object(quest.subprocess, 'run', side_effect=effect):
            return quest.main()
    assert run() == 0
    assert set(pushed) == {'settings.json', quest.TTS_NAME}
    assert pushed[quest.TTS_NAME] == valid
    assert calls[0][:3] == ['shell', 'am', 'force-stop']
    assert calls[-1][:3] == ['shell', 'am', 'start']
    assert run('--tts-config', 'none') == 0 and set(pushed) == {'settings.json'}
    tts.unlink()
    assert run() == 0 and set(pushed) == {'settings.json'}
    assert run('--tts-config', str(tts)) == 1 and not calls
    for content in ['{}', '{"url":"http://tts.example/v1/audio/speech","model":"test"}', '{"url":"https://127.0.0.1/speech","model":"test"}', '{"url":"https://tts.example/speech","model":"test","MODEL":"duplicate"}', '{"url":"https://tts.example/speech","model":"test","apiKey":null}']:
        tts.write_text(content)
        assert run() == 1 and not calls
    tts.write_text(json.dumps(valid))
    def failed_push(args, check):
        fake_adb(args, check)
        if args[1] == 'push' and args[-1].endswith(quest.TTS_NAME):
            raise subprocess.CalledProcessError(1, args)
    assert run(effect=failed_push) == 1
    assert calls[-1][:3] == ['shell', 'rm', '-f']
    assert not any(c[:3] == ['shell', 'am', 'start'] for c in calls)
print('Quest TTS configuration host tests: PASS')
