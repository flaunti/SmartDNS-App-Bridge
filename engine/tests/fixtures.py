"""Offline fixtures: the gateway is never contacted by these tests."""
import json
from pathlib import Path
import tempfile

from core import Config


def fixture_config():
    bundled = Path(__file__).resolve().parents[2]
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        settings = json.loads((bundled / 'config.json').read_text())
        settings['gateway_ipv4'] = '8.8.8.8'
        (root / 'config.json').write_text(json.dumps(settings))
        (root / 'domains.txt').write_bytes((bundled / 'domains.txt').read_bytes())
        return Config.load(root / 'config.json')
