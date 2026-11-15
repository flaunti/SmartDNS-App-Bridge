"""Download and verify the pinned Windows x64 runtime and its licenses."""
import hashlib
import io
import json
from pathlib import Path
import urllib.request
import zipfile

ROOT = Path(__file__).resolve().parents[1]


def download(entry):
    request = urllib.request.Request(entry['url'], headers={'User-Agent': 'SmartDNS-App-Bridge-build'})
    with urllib.request.urlopen(request, timeout=60) as response:
        data = response.read()
    if hashlib.sha256(data).hexdigest() != entry['sha256']:
        raise ValueError(f"SHA-256 mismatch: {entry['url']}")
    return data


def main():
    dependencies = json.loads((ROOT / 'dependencies.json').read_text())
    runtime, licenses = ROOT / 'runtime', ROOT / 'licenses'
    python = download(dependencies['python'])
    windivert = download(dependencies['windivert'])
    source = download(dependencies['windivert_source'])
    runtime.mkdir(exist_ok=True)
    licenses.mkdir(exist_ok=True)
    with zipfile.ZipFile(io.BytesIO(python)) as archive:
        for entry in archive.infolist():
            name = entry.filename
            if entry.is_dir() or name != Path(name).name or ':' in name or '\\' in name or name in ('.', '..'):
                raise ValueError(f'Unexpected path in Python archive: {name}')
            (runtime / name).write_bytes(archive.read(entry))
    paths = list(runtime.glob('python*._pth'))
    if len(paths) != 1:
        raise ValueError('Missing embedded Python path file')
    paths[0].write_bytes(f'{paths[0].stem}.zip\n.\n..\\engine\n..\n'.encode('ascii'))
    (licenses / 'Python-LICENSE.txt').write_bytes((runtime / 'LICENSE.txt').read_bytes())
    with zipfile.ZipFile(io.BytesIO(windivert)) as archive:
        base = 'WinDivert-' + dependencies['windivert']['version']
        for name in ('WinDivert.dll', 'WinDivert64.sys'):
            (runtime / name).write_bytes(archive.read(f'{base}/x64/{name}'))
        (licenses / 'WinDivert-LICENSE.txt').write_bytes(archive.read(f'{base}/LICENSE'))
    (licenses / 'WinDivert-2.2.2-source.zip').write_bytes(source)
    print('Windows x64 dependencies verified and staged.')


if __name__ == '__main__':
    main()
