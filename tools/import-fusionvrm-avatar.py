#!/usr/bin/env python3
"""Convert local FusionVRM preferences to MotionAI-DotNet v0.9.0 AvatarSettings."""
from chat_settings import group_chat
import argparse
import ipaddress
import json
import os
from pathlib import Path
from urllib.parse import urlsplit, urlunsplit


def config_path():
    xdg = Path(os.environ.get('XDG_CONFIG_HOME', '')).expanduser()
    return (xdg if xdg.is_absolute() else Path.home()/'.config')/'fusionvrm'/'config.json'


def fail(message):
    raise SystemExit(message)


def local(host):
    if host == 'localhost':
        return True
    try:
        return ipaddress.ip_address(host).is_loopback
    except ValueError:
        return False


def endpoint(value, schemes, label):
    if not isinstance(value, str):
        fail(label + ' がありません．')
    try:
        u = urlsplit(value.strip())
        if u.scheme not in schemes or not u.hostname or u.username is not None or u.fragment or (u.port is not None and not 0 < u.port <= 65535):
            raise ValueError()
    except ValueError:
        fail(label + ' の形式が正しくありません．')
    return u


def key(value, label):
    if not isinstance(value, str):
        fail(label + ' の形式が正しくありません．')
    value = value.strip()
    if any(not 33 <= ord(c) <= 126 for c in value):
        fail(label + ' の形式が正しくありません．')
    return value


def convert(raw, half_duplex=False, allow_insecure=False):
    motion = raw.get('motion_api', {})
    rt = raw.get('realtime', {})
    mu = endpoint(motion.get('url'), ('http', 'https'), 'motion_api.url')
    ru = endpoint(rt.get('url'), ('ws', 'wss'), 'realtime.url')
    path = mu.path.rstrip('/')
    if mu.query or not path.endswith('/v1/motions/generations'):
        fail('motion_api.url は /v1/motions/generations で終わる必要があります．')
    remote_http = mu.scheme == 'http' and not local(mu.hostname)
    remote_ws = ru.scheme == 'ws' and not local(ru.hostname)
    if (remote_http or remote_ws) and not allow_insecure:
        fail('暗号化されていないリモート接続が設定されています．信頼できるLANでのみ --allow-insecure を指定してください．')
    model = rt.get('model', '')
    if not isinstance(model, str) or not model.strip() or len(model) > 256 or any(ord(c)<32 for c in model):
        fail('FusionVRMでRealtimeモデルを設定してください．')
    profile = next((p for p in raw.get('characters', []) if p.get('id') == raw.get('active_character')), None)
    if raw.get('characters') and profile is None:
        fail('現在のキャラクターが特定できません．FusionVRMでキャラクターを選択して保存してください．')
    if profile is None:
        voice = rt.get('voice', '')
        prompt = rt.get('instructions', '日本語で自然に短く応答してください．')
    else:
        voice = profile.get('voice', '')
        prompt = profile.get('system_prompt', '日本語で自然に短く応答してください．')
    if not isinstance(voice, str) or not isinstance(prompt, str):
        fail('キャラクター設定が不正です．')
    result = {
        'motion': {
            'baseUrl': urlunsplit((mu.scheme, mu.netloc, path.removesuffix('/motions/generations'), '', '')),
            'apiKey': key(motion.get('api_key', ''), 'motion_api.api_key'),
            'generationModel': 'ardy', 'recognitionModel': 'mg-motionllm-m2t',
            'language': 'auto', 'outputLanguage': 'ja', 'stream': motion.get('stream', True),
            'allowInsecureRemoteHttp': remote_http, 'skipTlsVerification': False,
        },
        'chat': {
            'url': urlunsplit(ru), 'model': model.strip(),
            'apiKey': key(rt.get('api_key') or os.environ.get('VRM_REALTIME_API_KEY', ''), 'realtime.api_key'),
            'voice': voice, 'instructions': prompt, 'halfDuplex': half_duplex, 'aecEnabled': not half_duplex,
            'gatewayExtensions': ru.hostname != 'api.openai.com',
            'vadThreshold': rt.get('threshold', .45), 'prefixPaddingMs': rt.get('prefix_padding_ms', 1000),
            'silenceDurationMs': rt.get('silence_duration_ms', 250), 'speechStartMs': rt.get('speech_start_ms', 64),
            'transcriptionLanguage': 'ja', 'allowInsecureRemoteWs': remote_ws, 'skipTlsVerification': False,
        },
    }
    result["chat"] = group_chat(result["chat"])
    return result


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--source', type=Path, default=config_path())
    p.add_argument('--output', type=Path, default=Path('settings.json'))
    p.add_argument('--half-duplex', action='store_true')
    p.add_argument('--allow-insecure', action='store_true')
    args = p.parse_args()
    source, output = args.source.expanduser(), args.output.expanduser()
    try:
        raw = json.loads(source.read_text(encoding='utf-8'))
        data = convert(raw, args.half_duplex, args.allow_insecure)
        payload = (json.dumps(data, ensure_ascii=False, indent=2, allow_nan=False)+'\n').encode('utf-8')
        if len(payload)>65536:
            fail('変換結果が64 KiBを超えています．人格設定を短くしてください．')
    except (OSError, ValueError, TypeError, AttributeError) as e:
        fail('設定の読み込み・変換に失敗しました．('+type(e).__name__+')')
    try:
        fd = os.open(output, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
    except FileExistsError:
        fail('出力先が既に存在します．上書きしません．--output settings.local.json などを指定してください．')
    except OSError as e:
        fail('出力ファイルを作成できません．('+type(e).__name__+')')
    try:
        with os.fdopen(fd, 'wb') as f:
            f.write(payload)
    except BaseException:
        output.unlink(missing_ok=True)
        raise
    print(f'{output} を作成しました（APIキーは非表示，権限0600）．')
    for name in ('motion', 'chat'):
        if not data[name]['apiKey']:
            print(f'注意：{name} のAPIキーが空です．必要に応じて設定してください．')
    print('音声モード：'+('Half Duplex' if args.half_duplex else 'AEC Full Duplex（実験的）'))
    print('TLS証明書検証は有効です．出力ファイルをGitに登録しないでください．')


if __name__ == '__main__':
    main()
