import ctypes
import ipaddress
import json
import os
from pathlib import Path
import random
import socket
import ssl
import struct
import sys
import tempfile
import threading
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from core import Config, NeedMore, domain_matches, normalize_host, parse_client_hello, parse_packet, reply_key, reverse_key
from relay import relay
from windows import Address, Flow, Owners, Win32


def tls_hello(host='chatgpt.com', ech=False, fragment=None):
    name = host.encode('ascii')
    names = b'\x00' + struct.pack('!H', len(name)) + name
    sni = struct.pack('!H', len(names)) + names
    extensions = struct.pack('!HH', 0, len(sni)) + sni
    if ech:
        extensions += struct.pack('!HH', 0xfe0d, 3) + b'abc'
    body = b'\x03\x03' + bytes(32) + b'\x00' + b'\x00\x02\x13\x01' + b'\x01\x00'
    body += struct.pack('!H', len(extensions)) + extensions
    handshake = b'\x01' + len(body).to_bytes(3, 'big') + body
    chunks = [handshake] if fragment is None else [handshake[:fragment], handshake[fragment:]]
    return b''.join(b'\x16\x03\x01' + struct.pack('!H', len(p)) + p for p in chunks)


def packet(version, src=None, dst=None, sport=50000, dport=443, flags=2, proto=6):
    src = src or ('192.0.2.20' if version == 4 else '2001:db8::20')
    dst = dst or ('203.0.113.40' if version == 4 else '2001:db8::40')
    if proto == 6:
        transport = struct.pack('!HHIIBBHHH', sport, dport, 123, 0, 0x50, flags, 65535, 0, 0)
    else:
        transport = struct.pack('!HHHH', sport, dport, 8, 0)
    if version == 4:
        ip = struct.pack('!BBHHHBBH4s4s', 0x45, 0, 20 + len(transport), 1, 0x4000, 64, proto, 0,
                         socket.inet_pton(socket.AF_INET, src), socket.inet_pton(socket.AF_INET, dst))
    else:
        ip = struct.pack('!IHBB16s16s', 6 << 28, len(transport), proto, 64,
                         socket.inet_pton(socket.AF_INET6, src), socket.inet_pton(socket.AF_INET6, dst))
    return ip + transport


class TLSTests(unittest.TestCase):
    def test_standard_hello(self):
        self.assertEqual(parse_client_hello(tls_hello()).host, 'chatgpt.com')

    def test_subdomain(self):
        self.assertEqual(parse_client_hello(tls_hello('auth.openai.com')).host, 'auth.openai.com')

    def test_every_tcp_split(self):
        data = tls_hello()
        for end in range(len(data)):
            with self.assertRaises(NeedMore):
                parse_client_hello(data[:end])
        self.assertEqual(parse_client_hello(data).host, 'chatgpt.com')

    def test_every_record_split(self):
        for n in range(1, len(tls_hello()) - 5):
            self.assertEqual(parse_client_hello(tls_hello(fragment=n)).host, 'chatgpt.com')

    def test_grease_does_not_disable_routing(self):
        hello = parse_client_hello(tls_hello(ech=True))
        self.assertTrue(hello.ech)
        self.assertTrue(domain_matches(hello.host, ('chatgpt.com',)))

    def test_unknown_ech_cover_is_direct(self):
        hello = parse_client_hello(tls_hello('cloudflare-ech.com', ech=True))
        self.assertFalse(domain_matches(hello.host, ('chatgpt.com',)))

    def test_real_openssl_hello(self):
        incoming, outgoing = ssl.MemoryBIO(), ssl.MemoryBIO()
        ctx = ssl.create_default_context()
        client = ctx.wrap_bio(incoming, outgoing, server_side=False, server_hostname='auth.openai.com')
        with self.assertRaises(ssl.SSLWantReadError):
            client.do_handshake()
        self.assertEqual(parse_client_hello(outgoing.read()).host, 'auth.openai.com')

    def test_plaintext(self):
        self.assertIsNone(parse_client_hello(b'GET / HTTP/1.1\r\n').host)

    def test_random_input_never_crashes(self):
        rng = random.Random(1234)
        for _ in range(1500):
            raw = bytearray(tls_hello())
            for _ in range(rng.randrange(1, 8)):
                raw[rng.randrange(len(raw))] = rng.randrange(256)
            try:
                parse_client_hello(bytes(raw))
            except NeedMore:
                pass


from fixtures import fixture_config


class RoutingTests(unittest.TestCase):
    def test_domain_boundaries(self):
        for host in ('chatgpt.com', 'ws.chatgpt.com', 'A.CHATGPT.COM.'):
            self.assertTrue(domain_matches(host, ('chatgpt.com',)))
        for host in (None, 'evilchatgpt.com', 'chatgpt.com.evil.test', 'google.com'):
            self.assertFalse(domain_matches(host, ('chatgpt.com',)))

    def test_invalid_suffix(self):
        for host in ('*.openai.com', 'https://chatgpt.com', '-x.com', 'x..com', 'x/com'):
            with self.assertRaises(ValueError):
                normalize_host(host)

    def test_config(self):
        c = fixture_config()
        self.assertEqual(c.gateway, '8.8.8.8')
        self.assertEqual(c.processes, frozenset(('chatgpt.exe', 'codex.exe')))

    def test_unconfigured_release_requires_a_gateway(self):
        with self.assertRaisesRegex(ValueError, 'Set the gateway IPv4'):
            Config.load(Path(__file__).resolve().parents[2] / 'config.json')

    def test_bad_config(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            (root / 'domains.txt').write_text('chatgpt.com\n')
            for patch_value in ({'gateway_ipv4':'127.0.0.1'}, {'gateway_ipv4':'203.0.113.42'}, {'gateway_ipv4':'224.0.0.1'}, {'processes':['C:\\ChatGPT.exe']},
                                {'block_quic':'false'}, {'capture_priority':0}, {'listen_port':443}, {'typo':1}):
                d = {'gateway_ipv4':'8.8.8.8', 'processes':['ChatGPT.exe']} | patch_value
                p = root / 'config.json'; p.write_text(json.dumps(d))
                with self.assertRaises(ValueError):
                    Config.load(p)


class PacketTests(unittest.TestCase):
    def test_ipv4_and_ipv6_reflection(self):
        for version in (4, 6):
            p = parse_packet(packet(version))
            key = p.key
            p.reflect(18888)
            q = parse_packet(p.raw)
            self.assertEqual((q.src,q.sport,q.dst,q.dport),(key[4],key[3],key[2],18888))
            response = parse_packet(packet(version, key[2], key[4], 18888, key[3], flags=18))
            self.assertEqual(response.key, reply_key(key,18888))
            response.reflect(443,reply=True)
            self.assertEqual(parse_packet(response.raw).key, reverse_key(key))

    def test_fragment_is_passed_unmodified(self):
        raw = bytearray(packet(4)); struct.pack_into('!H',raw,6,0x2000)
        self.assertIsNone(parse_packet(raw))

    def test_ipv6_fragment_is_passed_unmodified(self):
        raw = bytearray(packet(6)); raw[6] = 44
        self.assertIsNone(parse_packet(raw))

    def test_ipv6_extension(self):
        raw = bytearray(packet(6)); raw[6] = 0; raw[40:40] = bytes((6,0,0,0,0,0,0,0))
        p = parse_packet(raw)
        self.assertEqual(p.transport,48)
        self.assertEqual(p.dport,443)

    def test_udp(self):
        for version in (4,6):
            p = parse_packet(packet(version,proto=17))
            self.assertEqual((p.protocol,p.dport),(17,443))

    def test_short_packet(self):
        for n in range(40):
            self.assertIsNone(parse_packet(packet(4)[:n]))

    def test_ctypes_layout(self):
        self.assertEqual(ctypes.sizeof(Address),80)
        self.assertEqual(Address.data.offset,16)
        self.assertEqual(Flow.LocalPort.offset,52)
        a=Address(); a.bits=1<<18; a.outbound=True
        self.assertTrue(a.outbound); self.assertTrue(a.loopback)
        a.outbound=False; self.assertFalse(a.outbound); self.assertTrue(a.loopback)


class OwnerTests(unittest.TestCase):
    class API:
        def __init__(self, rows, names): self.rows,self.names=rows,names
        def table(self,*_): return self.rows
        def process_path(self,pid): return self.names.get(pid,'')

    def test_dynamic_pid_and_non_target(self):
        p=parse_packet(packet(4))
        rows=[(p.src,p.sport,p.dst,p.dport,500)]
        api=self.API(rows,{500:'codex.exe'})
        owners=Owners(api,None,{'codex.exe','chatgpt.exe'})
        self.assertEqual(owners.target_pid(p),500)
        api.rows[0]=(*rows[0][:4],999); api.names[999]='ChatGPT.exe'
        self.assertEqual(owners.target_pid(p),999)
        api.names[999]='browser.exe'
        self.assertIsNone(owners.target_pid(p))

    def test_full_tuple_not_just_port(self):
        p=parse_packet(packet(4))
        api=self.API([(p.src,p.sport,'198.51.100.4',443,500)],{500:'codex.exe'})
        self.assertEqual(Owners(api,None,{'codex.exe'}).target_pid(p),-1)

    def test_udp_shared_endpoint_not_blocked(self):
        p=parse_packet(packet(4,proto=17))
        api=self.API([(p.src,p.sport,None,None,500),('0.0.0.0',p.sport,None,None,600)],
                     {500:'codex.exe',600:'browser.exe'})
        self.assertIsNone(Owners(api,None,{'codex.exe'}).target_pid(p))

    def test_own_upstream_is_not_target(self):
        p=parse_packet(packet(4))
        api=self.API([(p.src,p.sport,p.dst,p.dport,500)],{500:'python.exe'})
        self.assertIsNone(Owners(api,None,{'codex.exe'}).target_pid(p))

    def test_ip_helper_table_layout(self):
        for version in (4,6):
            for tcp in (True,False):
                if version==4:
                    addr=socket.inet_pton(socket.AF_INET,'192.0.2.5')
                    row=(struct.pack('<I',3) if tcp else b'')+addr+b'\xc3\x50\x00\x00'
                    if tcp: row+=socket.inet_pton(socket.AF_INET,'203.0.113.8')+b'\x01\xbb\x00\x00'
                    row+=struct.pack('<I',1234)
                else:
                    row=socket.inet_pton(socket.AF_INET6,'2001:db8::5')+bytes(4)+b'\xc3\x50\x00\x00'
                    if tcp: row+=socket.inet_pton(socket.AF_INET6,'2001:db8::8')+bytes(4)+b'\x01\xbb\x00\x00'+struct.pack('<I',3)
                    row+=struct.pack('<I',1234)
                raw=struct.pack('<I',1)+row
                def table(buf,size,*_):
                    ctypes.cast(size,ctypes.POINTER(ctypes.c_uint32))[0]=len(raw)
                    if buf is None: return 122
                    ctypes.memmove(buf,raw,len(raw)); return 0
                fake=type('FakeIP',(),{})(); fake.GetExtendedTcpTable=table; fake.GetExtendedUdpTable=table
                api=object.__new__(Win32); api.ip=fake
                rows=api.table(version,tcp)
                self.assertEqual(rows[0][1],50000); self.assertEqual(rows[0][4],1234)
                if tcp: self.assertEqual(rows[0][3],443)


class RelayTests(unittest.TestCase):
    def test_large_stream_and_half_close(self):
        left, a=socket.socketpair(); b,right=socket.socketpair()
        stop=threading.Event(); failures=[]
        payload=bytes(range(256))*8192
        def run_relay():
            try: relay(a,b,stop)
            except Exception as e: failures.append(e)
        def server():
            try:
                data=bytearray()
                while True:
                    chunk=right.recv(8192)
                    if not chunk: break
                    data.extend(chunk)
                if data!=payload: raise AssertionError('Payload changed')
                right.sendall(b'reply-after-eof'); right.shutdown(socket.SHUT_WR)
            except Exception as e: failures.append(e)
        worker=threading.Thread(target=run_relay); server_thread=threading.Thread(target=server)
        worker.start(); server_thread.start()
        try:
            left.settimeout(10); left.sendall(payload); left.shutdown(socket.SHUT_WR)
            result=bytearray()
            while True:
                chunk=left.recv(4096)
                if not chunk: break
                result.extend(chunk)
            self.assertEqual(result,b'reply-after-eof')
        finally:
            stop.set()
            for s in (left,a,b,right): s.close()
            worker.join(2); server_thread.join(2)
        self.assertFalse(worker.is_alive()); self.assertFalse(server_thread.is_alive()); self.assertEqual(failures,[])




class EngineTests(unittest.TestCase):
    def engine(self, frames, owner=42):
        from bridge import Bridge
        from collections import Counter
        bridge=object.__new__(Bridge)
        bridge.c=fixture_config()
        bridge.lock=threading.RLock(); bridge.stop=threading.Event(); bridge.ready=True
        bridge.sessions={}; bridge.replies={}; bridge.uplinks={}; bridge.count=Counter()
        bridge.high='capture'; bridge.low='bypass'; bridge.last_cleanup=0
        class Divert:
            def __init__(self): self.frames=iter(frames); self.sent=[]
            def recv(self,_): return next(self.frames)
            def send(self,h,data,address,recalc=False): self.sent.append((h,bytes(data),address.outbound,recalc))
        class Owner:
            def target_pid(self,_): return owner
        bridge.divert=Divert(); bridge.owners=Owner()
        return bridge

    def address(self,outbound=True):
        a=Address(); a.outbound=outbound; return a

    def run_engine(self,engine):
        with self.assertRaises(StopIteration): engine.packets()

    def test_target_syn_and_data_are_reflected_below_zapret(self):
        p=packet(4); data=packet(4,flags=24)
        e=self.engine([(p,self.address()),(data,self.address())]); self.run_engine(e)
        self.assertEqual(len(e.sessions),1)
        for h,raw,out,recalc in e.divert.sent:
            self.assertEqual(h,'bypass'); self.assertFalse(out); self.assertTrue(recalc)
            self.assertEqual(parse_packet(raw).dport,18888)

    def test_normal_application_goes_through_normal_priority(self):
        raw=packet(4); e=self.engine([(raw,self.address())],owner=None); self.run_engine(e)
        self.assertFalse(e.sessions); self.assertEqual(e.divert.sent,[('capture',raw,True,False)])

    def test_gateway_both_directions_skip_zapret(self):
        raw=packet(4,dst='8.8.8.8'); p=parse_packet(raw)
        inbound=packet(4,src=p.dst,dst=p.src,sport=443,dport=p.sport,flags=18)
        e=self.engine([(raw,self.address()),(inbound,self.address(False))])
        e.uplinks[p.key]=(None,float('inf')); self.run_engine(e)
        self.assertEqual([s[0] for s in e.divert.sent],['bypass','bypass'])
        self.assertFalse(e.sessions)

    def test_quic_drops_target_only(self):
        raw=packet(6,proto=17)
        for owner in (42,None):
            e=self.engine([(raw,self.address())],owner=owner); self.run_engine(e)
            self.assertEqual(len(e.divert.sent),0 if owner else 1)

    def test_remote_proxy_access_is_dropped(self):
        raw=packet(4,dport=18888)
        e=self.engine([(raw,self.address(False))]); self.run_engine(e)
        self.assertFalse(e.divert.sent)

    def test_reply_has_original_peer_identity(self):
        original=packet(6); p=parse_packet(original)
        reply=packet(6,src=p.src,dst=p.dst,sport=18888,dport=p.sport,flags=18)
        e=self.engine([(original,self.address()),(reply,self.address())]); self.run_engine(e)
        h,raw,out,recalc=e.divert.sent[-1]
        self.assertEqual(parse_packet(raw).key,reverse_key(p.key))
        self.assertEqual((h,out,recalc),('bypass',False,True))


class ReuseTests(unittest.TestCase):
    engine=EngineTests.engine
    address=EngineTests.address
    run_engine=EngineTests.run_engine
    def test_non_target_reuse_does_not_inherit_target_nat(self):
        original=packet(4)
        e=self.engine([(original,self.address())]); self.run_engine(e)
        self.assertEqual(len(e.sessions),1)
        new=bytearray(original); struct.pack_into('!I',new,24,999)
        class Owner:
            def target_pid(self,_): return None
        e.owners=Owner(); e.divert.frames=iter([(bytes(new),self.address())])
        self.run_engine(e)
        self.assertFalse(e.sessions); self.assertFalse(e.replies)
        self.assertEqual(e.divert.sent[-1],('capture',bytes(new),True,False))


class OwnershipFailureTests(unittest.TestCase):
    def test_unknown_then_lookup_failure_passes_original_syn(self):
        raw=packet(4)
        e=EngineTests.engine(self,[(raw,EngineTests.address(self))])
        class Owner:
            calls=0
            def target_pid(self,_):
                self.calls+=1
                if self.calls==1: return -1
                raise OSError('lookup failed')
        e.owners=Owner()
        with patch('bridge.LOG.exception'):
            with self.assertRaises(StopIteration): e.packets()
        self.assertFalse(e.sessions)
        self.assertEqual(e.divert.sent,[('capture',raw,True,False)])


if __name__=='__main__': unittest.main()
