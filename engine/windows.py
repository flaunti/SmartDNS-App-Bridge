"""WinDivert 2.2 and Win32 bindings; imported safely for non-Windows tests."""
from __future__ import annotations
import ctypes as C
import ipaddress
import os
import socket
import struct
import threading
import time
from pathlib import Path

U8, U16, U32, U64, I64 = C.c_uint8, C.c_uint16, C.c_uint32, C.c_uint64, C.c_int64
PTR = C.c_void_p


class Flow(C.Structure):
    _fields_ = [('EndpointId', U64), ('ParentEndpointId', U64), ('ProcessId', U32),
                ('LocalAddr', U32 * 4), ('RemoteAddr', U32 * 4),
                ('LocalPort', U16), ('RemotePort', U16), ('Protocol', U8)]


class Reflect(C.Structure):
    _fields_ = [('Timestamp', I64), ('ProcessId', U32), ('Layer', U32), ('Flags', U64), ('Priority', C.c_int16)]


class Network(C.Structure):
    _fields_ = [('IfIdx', U32), ('SubIfIdx', U32)]


class Data(C.Union):
    _fields_ = [('Flow', Flow), ('Socket', Flow), ('Reflect', Reflect), ('Network', Network), ('raw', U8 * 64)]


class Address(C.Structure):
    _anonymous_ = ('data',)
    _fields_ = [('Timestamp', I64), ('bits', U32), ('Reserved2', U32), ('data', Data)]

    @property
    def outbound(self):
        return bool(self.bits & (1 << 17))

    @outbound.setter
    def outbound(self, value):
        self.bits = (self.bits | (1 << 17)) if value else (self.bits & ~(1 << 17))

    @property
    def event(self):
        return (self.bits >> 8) & 255

    @property
    def loopback(self):
        return bool(self.bits & (1 << 18))


assert C.sizeof(Address) == 80 and Address.data.offset == 16 and C.sizeof(Flow) == 64


def error():
    return C.WinError(C.get_last_error())


class Win32:
    def __init__(self):
        if os.name != 'nt' or C.sizeof(PTR) != 8:
            raise RuntimeError('Windows x64 is required')
        self.kernel = C.WinDLL('kernel32', use_last_error=True)
        self.ip = C.WinDLL('iphlpapi', use_last_error=True)
        self.shell = C.WinDLL('shell32', use_last_error=True)
        for name, args, rest in [
            ('OpenProcess', [U32, C.c_int, U32], PTR),
            ('QueryFullProcessImageNameW', [PTR, U32, C.c_wchar_p, C.POINTER(U32)], C.c_int),
            ('CloseHandle', [PTR], C.c_int),
            ('CreateMutexW', [PTR, C.c_int, C.c_wchar_p], PTR),
            ('CreateEventW', [PTR, C.c_int, C.c_int, C.c_wchar_p], PTR),
            ('OpenEventW', [U32, C.c_int, C.c_wchar_p], PTR),
            ('SetEvent', [PTR], C.c_int),
            ('WaitForSingleObject', [PTR, U32], U32),
        ]:
            fn = getattr(self.kernel, name)
            fn.argtypes, fn.restype = args, rest
        for name in ('GetExtendedTcpTable', 'GetExtendedUdpTable'):
            fn = getattr(self.ip, name)
            fn.argtypes = [PTR, C.POINTER(U32), C.c_int, U32, U32, U32]
            fn.restype = U32
        self.shell.IsUserAnAdmin.restype = C.c_int

    def process_path(self, pid):
        handle = self.kernel.OpenProcess(0x1000, False, pid)
        if not handle:
            return ''
        try:
            buf, size = C.create_unicode_buffer(32768), U32(32768)
            if not self.kernel.QueryFullProcessImageNameW(handle, 0, buf, C.byref(size)):
                return ''
            return buf.value
        finally:
            self.kernel.CloseHandle(handle)

    def table(self, version, tcp):
        fn = self.ip.GetExtendedTcpTable if tcp else self.ip.GetExtendedUdpTable
        size = U32(0)
        af, cls = (2 if version == 4 else 23), (5 if tcp else 1)
        result = fn(None, C.byref(size), False, af, cls, 0)
        if result not in (0, 122):
            raise OSError(result, 'IP Helper table size failed')
        for _ in range(3):
            buf = C.create_string_buffer(size.value)
            result = fn(buf, C.byref(size), False, af, cls, 0)
            if result == 122:
                continue
            if result:
                raise OSError(result, 'IP Helper table failed')
            raw = buf.raw
            count = struct.unpack_from('<I', raw)[0]
            width = (24 if tcp else 12) if version == 4 else (56 if tcp else 28)
            rows = []
            for i in range(count):
                row = raw[4 + i * width:4 + (i + 1) * width]
                if len(row) != width:
                    raise OSError('Truncated IP Helper table')
                if version == 4:
                    off = 4 if tcp else 0
                    local = str(ipaddress.IPv4Address(row[off:off + 4]))
                    lp = int.from_bytes(row[off + 4:off + 6], 'big')
                    remote = str(ipaddress.IPv4Address(row[12:16])) if tcp else None
                    rp = int.from_bytes(row[16:18], 'big') if tcp else None
                else:
                    local = str(ipaddress.IPv6Address(row[:16]))
                    lp = int.from_bytes(row[20:22], 'big')
                    remote = str(ipaddress.IPv6Address(row[24:40])) if tcp else None
                    rp = int.from_bytes(row[44:46], 'big') if tcp else None
                pid = int.from_bytes(row[-4:], 'little')
                rows.append((local, lp, remote, rp, pid))
            return rows
        raise OSError('IP Helper table changed too quickly')


class Divert:
    def __init__(self, path: Path):
        if os.name != 'nt':
            raise RuntimeError('WinDivert requires Windows')
        self.dll = C.WinDLL(str(path.resolve()), use_last_error=True)
        specs = [
            ('WinDivertOpen', [C.c_char_p, C.c_int, C.c_int16, U64], PTR),
            ('WinDivertRecv', [PTR, PTR, U32, C.POINTER(U32), C.POINTER(Address)], C.c_int),
            ('WinDivertSend', [PTR, PTR, U32, C.POINTER(U32), C.POINTER(Address)], C.c_int),
            ('WinDivertShutdown', [PTR, C.c_int], C.c_int),
            ('WinDivertClose', [PTR], C.c_int),
            ('WinDivertSetParam', [PTR, C.c_int, U64], C.c_int),
            ('WinDivertGetParam', [PTR, C.c_int, C.POINTER(U64)], C.c_int),
            ('WinDivertHelperCalcChecksums', [PTR, U32, C.POINTER(Address), U64], C.c_int),
            ('WinDivertHelperFormatIPv6Address', [C.POINTER(U32), C.c_char_p, U32], C.c_int),
        ]
        for name, args, rest in specs:
            fn = getattr(self.dll, name)
            fn.argtypes, fn.restype = args, rest

    def open(self, expr, layer, priority=0, flags=0):
        h = self.dll.WinDivertOpen(expr.encode('ascii'), layer, priority, flags)
        if h in (None, PTR(-1).value):
            raise error()
        return h

    def recv(self, handle):
        buf, n, addr = C.create_string_buffer(65575), U32(), Address()
        if not self.dll.WinDivertRecv(handle, buf, len(buf), C.byref(n), C.byref(addr)):
            raise error()
        return buf.raw[:n.value], addr

    def send(self, handle, data, addr, recalc=False):
        b = C.create_string_buffer(bytes(data))
        if recalc and not self.dll.WinDivertHelperCalcChecksums(b, len(data), C.byref(addr), 0):
            raise error()
        if not self.dll.WinDivertSend(handle, b, len(data), None, C.byref(addr)):
            raise error()

    def format_ip(self, words):
        b = C.create_string_buffer(64)
        if not self.dll.WinDivertHelperFormatIPv6Address(words, b, len(b)):
            raise error()
        ip = ipaddress.ip_address(b.value.decode('ascii'))
        return str(ip.ipv4_mapped or ip) if isinstance(ip, ipaddress.IPv6Address) else str(ip)

    def version(self, h):
        versions = []
        for parameter in (3, 4):
            n = U64()
            if not self.dll.WinDivertGetParam(h, parameter, C.byref(n)):
                raise error()
            versions.append(n.value)
        return tuple(versions)

    def close(self, h):
        if h:
            self.dll.WinDivertShutdown(h, 2)
            self.dll.WinDivertClose(h)


class Owners:
    """SOCKET/FLOW hints + authoritative IP Helper fallback for the SYN/event race."""
    def __init__(self, api, divert, targets):
        self.api, self.divert, self.targets = api, divert, targets
        self.lock = threading.RLock()
        self.hints = {}
        self.udp_cache = {}

    def observe(self, address):
        f = address.Flow
        if not f.LocalPort or f.Protocol not in (6, 17):
            return
        key = (self.divert.format_ip(f.LocalAddr), f.LocalPort,
               self.divert.format_ip(f.RemoteAddr), f.RemotePort, f.Protocol)
        with self.lock:
            if address.event in (2, 7):
                self.hints.pop(key, None)
            else:
                self.hints[key] = (f.ProcessId, time.monotonic())
            if len(self.hints) > 8192:
                now = time.monotonic()
                self.hints = {k: v for k, v in self.hints.items() if now - v[1] < 2}

    def target_pid(self, packet):
        tcp = packet.protocol == 6
        now = time.monotonic()
        if not tcp:
            cache_key = (packet.version, packet.src, packet.sport)
            with self.lock:
                cached = self.udp_cache.get(cache_key)
            if cached and now - cached[0] < .25:
                return cached[1]
        wildcard = '0.0.0.0' if packet.version == 4 else '::'
        rows = self.api.table(packet.version, tcp)
        owners = {pid for local, lp, remote, rp, pid in rows if lp == packet.sport and
                  local in (packet.src, wildcard) and
                  (not tcp or (remote == packet.dst and rp == packet.dport))}
        if tcp and not owners:
            key = (packet.src, packet.sport, packet.dst, packet.dport, packet.protocol)
            with self.lock:
                hit = self.hints.get(key) or self.hints.get((wildcard, *key[1:]))
            if hit and now - hit[1] < 1:
                owners = {hit[0]}
        if tcp and not owners:
            return -1  # Unknown, allow caller a bounded metadata-race retry.
        names = {pid: (Path(self.api.process_path(pid)).name.lower() if pid != os.getpid() else '') for pid in owners}
        # Shared UDP endpoint: do not block another application's QUIC.
        result = next(iter(owners)) if owners and all(name in self.targets for name in names.values()) else None
        if not tcp:
            with self.lock:
                if len(self.udp_cache) > 4096:
                    self.udp_cache.clear()
                self.udp_cache[cache_key] = (now, result)
        return result
