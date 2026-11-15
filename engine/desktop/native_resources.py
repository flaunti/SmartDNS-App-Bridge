"""Build explicit Win32 resources and verify the actual PE, using only stdlib.

Mono mcs accepts -win32manifest but can omit RT_MANIFEST. Supplying a complete
.res avoids that path; verification also runs for the Windows csc build.
Format: https://learn.microsoft.com/windows/win32/menurc/resource-file-formats
"""
from pathlib import Path
import struct as S
import sys
import xml.etree.ElementTree as ET


def pad(data):
    return data + b'\0' * (-len(data) % 4)


def resource(kind, name, data):
    header = S.pack('<IIHHHHIHHII', len(data), 32, 0xffff, kind,
                    0xffff, name, 0, 0x1030, 0, 0, 0)
    return header + pad(data)


def block(key, value=b'', children=(), text=False):
    body = pad(S.pack('<HHH', 0, len(value)//2 if text else len(value), int(text))
               + (key+'\0').encode('utf-16-le')) + value
    for child in children:
        body = pad(body) + child
    return S.pack('<H', len(body)) + body[2:]


def build(source, output):
    manifest = (source/'app.manifest').read_bytes()
    version = ET.fromstring(manifest).find('{urn:schemas-microsoft-com:asm.v1}assemblyIdentity').get('version')
    a,b,c,d = map(int, version.split('.'))
    fixed = S.pack('<13I', 0xfeef04bd, 0x10000, a<<16|b, c<<16|d,
                   a<<16|b, c<<16|d, 0x3f, 0, 0x40004, 1, 0, 0, 0)
    strings = {'FileDescription':'SmartDNS App Bridge', 'FileVersion':version,
               'ProductName':'SmartDNS App Bridge', 'ProductVersion':version,
               'OriginalFilename':'AppBridge.exe', 'CompanyName':'Flaunti'}
    table = block('040904B0', children=[block(k,(v+'\0').encode('utf-16-le'),text=True) for k,v in strings.items()],text=True)
    ver = block('VS_VERSION_INFO', fixed, [block('StringFileInfo',children=[table],text=True),
                block('VarFileInfo',children=[block('Translation',S.pack('<HH',0x409,1200))],text=True)])
    data = resource(0,0,b'') + resource(24,1,manifest) + resource(16,1,ver)
    ico = (source/'AppBridge.ico').read_bytes()
    reserved,kind,count = S.unpack_from('<HHH',ico)
    if reserved or kind!=1:
        raise ValueError('Expected ICO')
    group = S.pack('<HHH',0,1,count)
    for i in range(count):
        entry = ico[6+i*16:22+i*16]
        size,offset = S.unpack_from('<II',entry,8)
        data += resource(3,i+1,ico[offset:offset+size])
        group += entry[:12] + S.pack('<H',i+1)
    data += resource(14,32512,group)
    output.write_bytes(data)


def pe_resources(path):
    raw = path.read_bytes()
    pe = S.unpack_from('<I',raw,0x3c)[0]
    if raw[pe:pe+4]!=b'PE\0\0':
        raise ValueError('Invalid PE signature')
    machine,sections = S.unpack_from('<HH',raw,pe+4)
    optsize = S.unpack_from('<H',raw,pe+20)[0]
    opt = pe+24
    if machine!=0x8664 or S.unpack_from('<H',raw,opt)[0]!=0x20b:
        raise ValueError('Expected x64 PE32+')
    if S.unpack_from('<H',raw,opt+68)[0]!=2:
        raise ValueError('Expected Windows GUI subsystem')
    def file_offset(rva):
        for i in range(sections):
            vs,va,size,offset = S.unpack_from('<IIII',raw,opt+optsize+i*40+8)
            if va<=rva<va+max(vs,size):
                return offset+rva-va
        raise ValueError('Resource RVA outside sections')
    rva = S.unpack_from('<I',raw,opt+112+2*8)[0]
    if not rva:
        raise ValueError('Missing PE resources')
    base = file_offset(rva)
    found = {}
    def walk(offset, ids):
        named,number = S.unpack_from('<HH',raw,base+offset+12)
        for i in range(named+number):
            name,target = S.unpack_from('<II',raw,base+offset+16+i*8)
            key = ids+(name,)
            if target&0x80000000:
                walk(target&0x7fffffff,key)
            else:
                address,size = S.unpack_from('<II',raw,base+target)
                start = file_offset(address)
                found[key] = raw[start:start+size]
    walk(0,())
    return found


def verify(path):
    resources = pe_resources(path)
    manifests = [v for k,v in resources.items() if k[:2]==(24,1)]
    if len(manifests)!=1:
        raise ValueError('EXE must contain exactly one RT_MANIFEST / ID 1')
    xml = ET.fromstring(manifests[0])
    level = xml.find('.//{urn:schemas-microsoft-com:asm.v3}requestedExecutionLevel')
    if level is None or level.get('level')!='requireAdministrator':
        raise ValueError('EXE must request requireAdministrator')
    for kind in (3,14,16):
        if not any(k[0]==kind for k in resources):
            raise ValueError('Missing icon/version resource '+str(kind))
    return manifests[0]


if __name__=='__main__':
    if len(sys.argv)!=3 or sys.argv[1] not in ('build','verify'):
        raise SystemExit('Usage: native_resources.py build OUTPUT.res | verify AppBridge.exe')
    if sys.argv[1]=='build':
        build(Path(__file__).resolve().parent,Path(sys.argv[2]))
    else:
        verify(Path(sys.argv[2]))
        print('Verified x64 GUI EXE: embedded RT_MANIFEST #1 requires administrator; icon and version resources present.')
