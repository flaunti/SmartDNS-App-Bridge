"""Desktop control plane: status snapshots and validated settings transactions."""
from __future__ import annotations
from collections import deque
import json
import os
from pathlib import Path
import tempfile
import threading
import time
import uuid
from core import Config, VERSION, normalize_host


def atomic_write(path: Path, data: bytes):
    path.parent.mkdir(parents=True, exist_ok=True)
    fd, name = tempfile.mkstemp(prefix='.' + path.name + '.', dir=path.parent)
    try:
        with os.fdopen(fd, 'wb') as stream:
            stream.write(data)
            stream.flush()
        os.replace(name, path)
    finally:
        Path(name).unlink(missing_ok=True)


class RuntimeState:
    def __init__(self, path: Path, gateway: str):
        self.path, self.gateway = path, gateway
        self.lock = threading.RLock()
        self.state, self.message = 'starting', ''
        self.started = time.time()
        self.run_id = uuid.uuid4().hex
        self.recent = deque(maxlen=24)

    def set(self, state, message=''):
        with self.lock:
            self.state, self.message = state, message

    def record(self, route, host, pid, result='ok', phase='', error=''):
        with self.lock:
            self.recent.appendleft({'time': time.time(), 'route': route, 'host': host or '',
                                    'pid': pid, 'result': result, 'phase': phase, 'error': str(error)[:500]})

    def write(self, counts=None, active=0):
        with self.lock:
            data = {'version': VERSION, 'run_id': self.run_id, 'pid': os.getpid(), 'gateway': self.gateway,
                    'started_at': self.started, 'heartbeat': time.time(), 'state': self.state,
                    'message': self.message, 'counts': dict(counts or {}),
                    'active_connections': active, 'recent': list(self.recent)}
        atomic_write(self.path, json.dumps(data, ensure_ascii=False).encode('utf-8'))
        return data


def save_settings(root: Path, payload):
    required = {'gateway_ipv4', 'processes', 'domains', 'block_quic'}
    if not isinstance(payload, dict) or not required <= set(payload) or set(payload) - required - {'launch_chatgpt'}:
        raise ValueError('Invalid settings payload')
    if not isinstance(payload['domains'], list) or any(not isinstance(s, str) for s in payload['domains']):
        raise ValueError('Domains must be a list')
    domains = tuple(dict.fromkeys(normalize_host(s) for s in payload['domains'] if s.strip()))
    config_path = root / 'config.json'
    old_config = config_path.read_bytes()
    config = json.loads(old_config.decode('utf-8-sig'))
    config.update({k: payload[k] for k in ('gateway_ipv4', 'processes', 'block_quic', 'launch_chatgpt') if k in payload})
    domain_path = (root / config.get('domain_file', 'domains.txt')).resolve()
    # Validate a complete candidate before touching either live file.
    with tempfile.TemporaryDirectory(prefix='appbridge-settings-') as temp:
        candidate = Path(temp)
        check = dict(config, domain_file='domains.txt')
        (candidate / 'config.json').write_text(json.dumps(check), encoding='utf-8')
        (candidate / 'domains.txt').write_text('\n'.join(domains) + '\n', encoding='utf-8')
        Config.load(candidate / 'config.json')
    old_domains = domain_path.read_bytes()
    new_domains = ('# AI domain suffixes; keep in sync with the VPS allowlist.\n' + '\n'.join(domains) + '\n').encode('utf-8')
    new_config = (json.dumps(config, ensure_ascii=False, indent=2) + '\n').encode('utf-8')
    atomic_write(domain_path, new_domains)
    try:
        atomic_write(config_path, new_config)
    except Exception:
        atomic_write(domain_path, old_domains)
        raise
    return Config.load(config_path)
