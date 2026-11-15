"""Build a portable Windows ZIP from the checked-out source and runtime."""
import argparse
import hashlib
import json
from pathlib import Path
import sys
import zipfile

root = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root / 'engine'))
sys.path.insert(0, str(root / 'engine' / 'desktop'))
from core import VERSION
from native_resources import verify

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--output', type=Path, default=root.parent / f'SmartDNS-App-Bridge-v{VERSION}-Windows-x64.zip')
output = parser.parse_args().output.resolve()
if root in output.parents and output.parent != root / 'dist':
    raise SystemExit('Choose an output outside the source tree or directly inside dist/')
verify(root / 'AppBridge.exe')
if json.loads((root / 'config.json').read_text(encoding='utf-8-sig'))['gateway_ipv4'] != '':
    raise SystemExit('Release config must have an empty gateway_ipv4')
top = ('AppBridge.exe', 'AppBridge.exe.config', 'config.json', 'dependencies.json', 'domains.txt', 'LICENSE.txt', 'README.md')
files = [root / name for name in top]
for name in ('docs', 'engine', 'licenses', 'runtime', 'tools'):
    files.extend(p for p in (root / name).rglob('*') if p.is_file() and not any(
        part.startswith('.') or part == '__pycache__' for part in p.relative_to(root).parts
    ) and p.suffix not in ('.pyc', '.pyo'))
for name in ('runtime/python.exe', 'runtime/python313.zip', 'runtime/WinDivert.dll', 'runtime/WinDivert64.sys',
             'licenses/Python-LICENSE.txt', 'licenses/WinDivert-LICENSE.txt', 'licenses/WinDivert-2.2.2-source.zip'):
    if not (root / name).is_file():
        raise SystemExit(f'Missing package component: {name}')
files.sort()
checksums = ''.join(f'{hashlib.sha256(p.read_bytes()).hexdigest()}  {p.relative_to(root).as_posix()}\n' for p in files)
output.parent.mkdir(parents=True, exist_ok=True)
with zipfile.ZipFile(output, 'w', compression=zipfile.ZIP_DEFLATED, compresslevel=6) as archive:
    for p in files:
        archive.write(p, 'SmartDNS-App-Bridge/' + p.relative_to(root).as_posix())
    archive.writestr('SmartDNS-App-Bridge/SHA256SUMS.txt', checksums)
with zipfile.ZipFile(output) as archive:
    if archive.testzip() is not None:
        raise ValueError('Corrupt release ZIP')
digest = hashlib.sha256(output.read_bytes()).hexdigest()
output.with_name(output.name + '.sha256').write_text(f'{digest}  {output.name}\n', encoding='ascii')
print(f'{output} | {output.stat().st_size} bytes | SHA256 {digest}')
