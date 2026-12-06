"""Portable protocol/routing core. No Windows side effects."""
from __future__ import annotations
import ipaddress
import json
import struct
from dataclasses import dataclass
from pathlib import Path

VERSION = '0.1.10'


def normalize_host(value: str) -> str:
    value = value.strip().rstrip('.').lower()
    if not value or '*' in value or ':' in value or '/' in value:
        raise ValueError(f'Invalid DNS suffix: {value!r}')
    value = value.encode('idna').decode('ascii')
    if len(value) > 253 or any(not p or len(p) > 63 or p[0] == '-' or p[-1] == '-' or
                              any(not (c.isalnum() or c == '-') for c in p) for p in value.split('.')):
        raise ValueError(f'Invalid DNS suffix: {value!r}')
    return value


def domain_matches(host: str | None, suffixes) -> bool:
    if not host:
        return False
    host = normalize_host(host)
    return any(host == s or host.endswith('.' + s) for s in suffixes)


@dataclass(frozen=True)
class Config:
    gateway: str
    processes: frozenset[str]
    domains: tuple[str, ...]
    port: int = 18888
    block_quic: bool = True
    high: int = 30000
    low: int = -30000
    hello_timeout: float = 5
    connect_timeout: float = 12
    max_connections: int = 128
    launch_chatgpt: bool = False

    @classmethod
    def load(cls, path: Path):
        d = json.loads(path.read_text(encoding='utf-8-sig'))
        allowed = {'gateway_ipv4', 'processes', 'domain_file', 'listen_port', 'block_quic',
                   'capture_priority', 'bypass_priority', 'hello_timeout', 'connect_timeout', 'max_connections', 'launch_chatgpt'}
        if set(d) - allowed:
            raise ValueError(f'Unknown configuration keys: {set(d) - allowed}')
        gateway = d.get('gateway_ipv4')
        if not isinstance(gateway, str) or not gateway.strip():
            raise ValueError('Set the gateway IPv4 in Settings before starting App Bridge')
        ip = ipaddress.IPv4Address(gateway.strip())
        if not ip.is_global or ip.is_multicast or ip.is_reserved:
            raise ValueError('gateway_ipv4 must be a public IPv4 address')
        processes = d['processes']
        if not isinstance(processes, list) or not processes or any(
            not isinstance(p, str) or '/' in p or '\\' in p or not p.lower().endswith('.exe') for p in processes):
            raise ValueError('processes must contain executable basenames')
        domain_path = (path.parent / d.get('domain_file', 'domains.txt')).resolve()
        domains = tuple(dict.fromkeys(normalize_host(line.split('#')[0]) for line in
                                     domain_path.read_text(encoding='utf-8-sig').splitlines() if line.split('#')[0].strip()))
        if not domains:
            raise ValueError('Domain list is empty')
        port = d.get('listen_port', 18888)
        high, low = d.get('capture_priority', 30000), d.get('bypass_priority', -30000)
        if type(port) is not int or not 1024 <= port <= 65535 or port == 443:
            raise ValueError('listen_port must be 1024..65535')
        if any(type(x) is not int for x in (high, low)) or not -30000 <= low < 0 < high <= 30000:
            raise ValueError('Invalid WinDivert priorities')
        block = d.get('block_quic', True)
        if type(block) is not bool:
            raise ValueError('block_quic must be true or false')
        launch = d.get('launch_chatgpt', False)
        if type(launch) is not bool:
            raise ValueError('launch_chatgpt must be true or false')
        hello, connect = d.get('hello_timeout', 5), d.get('connect_timeout', 12)
        maximum = d.get('max_connections', 128)
        if not 1 <= hello <= 30 or not 1 <= connect <= 60 or type(maximum) is not int or not 1 <= maximum <= 512:
            raise ValueError('Invalid timeout or max_connections')
        return cls(str(ip), frozenset(p.lower() for p in processes), domains, port, block, high, low,
                   float(hello), float(connect), maximum, launch)


class NeedMore(Exception):
    pass


@dataclass(frozen=True)
class Hello:
    host: str | None
    ech: bool = False
    reason: str = 'sni'


def parse_client_hello(data: bytes) -> Hello:
    """Read ClientHello across TLS records. NeedMore until first handshake is complete.

    Returns DIRECT for non-TLS/invalid input. Does not consume or rewrite bytes.
    ECH/GREASE does not hide an allowlisted outer SNI; unknown covers stay DIRECT.
    """
    if len(data) < 5:
        raise NeedMore
    handshake = bytearray()
    pos = 0
    while True:
        if len(data) - pos < 5:
            raise NeedMore
        typ, major, minor, size = struct.unpack_from('!BBBH', data, pos)
        if typ != 22 or major != 3 or size > 18432 or not size:
            return Hello(None, reason='non-clienthello')
        if len(data) - pos < 5 + size:
            raise NeedMore
        handshake.extend(data[pos + 5:pos + 5 + size])
        if len(handshake) >= 4:
            length = int.from_bytes(handshake[1:4], 'big')
            if handshake[0] != 1 or length > 131072:
                return Hello(None, reason='non-clienthello')
            if len(handshake) >= length + 4:
                break
        pos += 5 + size
    h = bytes(handshake[4:4 + length])
    try:
        p = 34  # legacy_version + random
        p += 1 + h[p]
        cipher_len = struct.unpack_from('!H', h, p)[0]
        p += 2 + cipher_len
        p += 1 + h[p]
        if p == len(h):
            return Hello(None, reason='no-extensions')
        ext_len = struct.unpack_from('!H', h, p)[0]
        p += 2
        end = p + ext_len
        if end != len(h):
            raise ValueError('extension length')
        host, ech = None, False
        seen = set()
        while p < end:
            kind, n = struct.unpack_from('!HH', h, p)
            p += 4
            if p + n > end or kind in seen:
                raise ValueError('invalid extension')
            seen.add(kind)
            ext = h[p:p + n]
            p += n
            if kind == 0xfe0d:
                ech = True
            if kind == 0:
                if len(ext) < 2 or int.from_bytes(ext[:2], 'big') != len(ext) - 2:
                    raise ValueError('sni list length')
                q = 2
                while q < len(ext):
                    t = ext[q]
                    z = struct.unpack_from('!H', ext, q + 1)[0]
                    q += 3
                    if not z or q + z > len(ext):
                        raise ValueError('sni name length')
                    if t == 0:
                        if host is not None:
                            raise ValueError('duplicate hostname')
                        host = normalize_host(ext[q:q + z].decode('ascii'))
                    q += z
        return Hello(host, ech=ech, reason=('sni-ech-or-grease' if ech else 'sni') if host else 'no-sni')
    except (IndexError, struct.error, ValueError, UnicodeError):
        return Hello(None, reason='invalid-clienthello')


@dataclass
class Packet:
    raw: bytearray
    version: int
    protocol: int
    transport: int
    src: str
    dst: str
    sport: int
    dport: int
    flags: int = 0
    seq: int = 0

    @property
    def key(self):
        return self.version, self.protocol, self.src, self.sport, self.dst, self.dport

    def reflect(self, port: int, *, reply=False):
        start, width = (12, 4) if self.version == 4 else (8, 16)
        a = bytes(self.raw[start:start + width])
        self.raw[start:start + width] = self.raw[start + width:start + 2 * width]
        self.raw[start + width:start + 2 * width] = a
        struct.pack_into('!H', self.raw, self.transport + (0 if reply else 2), port)


def parse_packet(data: bytes | bytearray) -> Packet | None:
    b = bytearray(data)
    if len(b) < 20:
        return None
    v = b[0] >> 4
    if v == 4:
        n = (b[0] & 15) * 4
        if n < 20 or len(b) < n or struct.unpack_from('!H', b, 6)[0] & 0x3fff:
            return None  # no fragmented packets
        proto = b[9]
        src, dst = str(ipaddress.IPv4Address(bytes(b[12:16]))), str(ipaddress.IPv4Address(bytes(b[16:20])))
    elif v == 6:
        if len(b) < 40:
            return None
        src, dst = str(ipaddress.IPv6Address(bytes(b[8:24]))), str(ipaddress.IPv6Address(bytes(b[24:40])))
        proto, n = b[6], 40
        for _ in range(8):
            if proto in (6, 17):
                break
            if proto not in (0, 43, 60) or n + 2 > len(b):
                return None  # fragments, AH, ESP unsupported
            proto, n = b[n], n + (b[n + 1] + 1) * 8
        else:
            return None
    else:
        return None
    minimum = 20 if proto == 6 else 8
    if proto not in (6, 17) or len(b) < n + minimum:
        return None
    sport, dport = struct.unpack_from('!HH', b, n)
    flags, seq = (b[n + 13], struct.unpack_from('!I', b, n + 4)[0]) if proto == 6 else (0, 0)
    return Packet(b, v, proto, n, src, dst, sport, dport, flags, seq)


def reply_key(key, port):
    v, proto, local, lport, remote, rport = key
    return v, proto, local, port, remote, lport


def reverse_key(key):
    v, proto, src, sport, dst, dport = key
    return v, proto, dst, dport, src, sport
