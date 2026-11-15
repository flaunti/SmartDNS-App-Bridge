"""SmartDNS App Bridge v0.1 — Windows x64 transparent TLS passthrough."""
from __future__ import annotations
import argparse
import ctypes as C
import json
import logging
from logging.handlers import RotatingFileHandler
import os
from pathlib import Path
import signal
import socket
import ssl
import subprocess
import sys
import threading
import time
from dataclasses import dataclass

from core import Config, Hello, NeedMore, VERSION, domain_matches, parse_client_hello, parse_packet, reply_key, reverse_key
from control import RuntimeState, save_settings
from relay import relay
from windows import Divert, Owners, Win32

ROOT = Path(__file__).resolve().parents[1]
EVENT = r'Global\SmartDNS.AppBridge.v0.1.Stop'
MUTEX = r'Global\SmartDNS.AppBridge.v0.1.Mutex'
LOG = logging.getLogger('appbridge')


@dataclass
class Session:
    key: tuple
    pid: int
    seq: int
    last: float
    closed: float = 0
    accepted: bool = False


class Bridge:
    def __init__(self, config, api, stop, status=None):
        self.c, self.api, self.stop = config, api, stop
        self.status = status
        self.divert = Divert(ROOT / 'runtime' / 'WinDivert.dll')
        self.owners = Owners(api, self.divert, config.processes)
        self.lock = threading.RLock()
        self.sessions, self.replies, self.uplinks = {}, {}, {}
        self.listeners, self.sockets, self.handles, self.threads = [], set(), [], []
        self.capacity = threading.BoundedSemaphore(config.max_connections)
        self.count = {'gateway': 0, 'direct': 0, 'quic_dropped': 0, 'errors': 0, 'resets': 0, 'canceled': 0}
        self.high = self.low = None
        self.ready = False
        self.failure = None
        self.firewall_added = False
        self.last_cleanup = 0

    def fail(self, message):
        self.failure = message
        if self.status:
            self.status.set('error', message)
        LOG.error(message)
        self.stop.set()

    def spawn(self, target, name, *args):
        def guarded():
            try:
                target(*args)
            except Exception:
                if not self.stop.is_set():
                    LOG.exception('Worker failed: %s', name)
                    self.fail(f'Critical worker stopped: {name}')
        t = threading.Thread(target=guarded, name=name, daemon=True)
        self.threads.append(t)
        t.start()
        return t

    def firewall(self, action):
        powershell = str(Path(os.environ['SystemRoot']) / 'System32' / 'WindowsPowerShell' / 'v1.0' / 'powershell.exe')
        result = subprocess.run([powershell, '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass',
                                 '-File', str(ROOT / 'engine' / 'firewall.ps1'), '-Action', action,
                                 '-Program', sys.executable, '-Port', str(self.c.port)],
                                capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=30,
                                creationflags=getattr(subprocess, 'CREATE_NO_WINDOW', 0))
        if result.returncode:
            raise RuntimeError(f'Temporary firewall rule {action} failed: {result.stderr.strip()}')

    def start(self):
        # Keep endpoint protection active before binding a wildcard listener.
        p = self.c.port
        expr = f'((tcp and (tcp.DstPort == 443 or tcp.SrcPort == 443 or tcp.SrcPort == {p} or tcp.DstPort == {p})) or (outbound and udp.DstPort == 443))'
        reflect = self.divert.open('true', 4, 0, 1 | 4)
        self.handles.append(reflect)
        self.spawn(self.reflections, 'reflect', reflect)
        self.low = self.divert.open('false', 0, self.c.low, 8)
        self.handles.append(self.low)
        self.high = self.divert.open(expr, 0, self.c.high)
        self.handles.append(self.high)
        if self.divert.version(self.high) != (2, 2):
            raise RuntimeError(f'WinDivert driver must be 2.2, got {self.divert.version(self.high)}')
        for parameter, value in ((0, 8192), (1, 1000), (2, 16 * 1024 * 1024)):
            if not self.divert.dll.WinDivertSetParam(self.high, parameter, value):
                raise C.WinError(C.get_last_error())
        # Capture metadata before applications reconnect. Flow + socket events complement table fallback.
        for layer, expression, name in ((3, '(protocol == 6 or protocol == 17)', 'socket'),
                                        (2, '(protocol == 6 or protocol == 17)', 'flow')):
            h = self.divert.open(expression, layer, 0, 1 | 4)
            self.handles.append(h)
            self.spawn(self.metadata, name, h)
        self.spawn(self.packets, 'network')
        self.firewall_added = True  # Ensure cleanup even if the command partially succeeds.
        self.firewall('Add')
        for family, host in ((socket.AF_INET, '0.0.0.0'), (socket.AF_INET6, '::')):
            listener = socket.socket(family, socket.SOCK_STREAM)
            try:
                listener.setsockopt(socket.SOL_SOCKET, socket.SO_EXCLUSIVEADDRUSE, 1)
                if family == socket.AF_INET6:
                    listener.setsockopt(socket.IPPROTO_IPV6, socket.IPV6_V6ONLY, 1)
                listener.bind((host, self.c.port))
                listener.listen(128)
                listener.settimeout(.5)
                self.listeners.append(listener)
            except Exception:
                listener.close()
                raise
        for listener in self.listeners:
            self.spawn(self.accept, 'accept', listener)
        if self.stop.wait(.3):
            raise RuntimeError(self.failure or 'Stopped during initialization')
        self.ready = True
        LOG.info('READY v%s | gateway=%s:443 | applications=%s | IPv4+IPv6 | priority=%s/%s',
                 VERSION, self.c.gateway, ', '.join(sorted(self.c.processes)), self.c.high, self.c.low)
        LOG.info('Restart ChatGPT/Codex completely now. DNS is unchanged.')
        if self.status:
            self.status.set('running')

    def reflections(self, handle):
        while not self.stop.is_set():
            _, a = self.divert.recv(handle)
            r = a.Reflect
            if r.ProcessId == os.getpid() or r.Layer != 0 or a.event != 8:
                continue
            name = self.api.process_path(r.ProcessId)
            LOG.info('Other WinDivert NETWORK handle: pid=%d priority=%d app=%s', r.ProcessId, r.Priority, name or '?')
            if not self.c.low < r.Priority < self.c.high:
                self.fail('WinDivert priority conflict. Stop the conflicting packet tool or change its priority; bridge is stopping.')

    def metadata(self, handle):
        while not self.stop.is_set():
            _, a = self.divert.recv(handle)
            self.owners.observe(a)

    def clean(self):
        now = time.monotonic()
        if now - self.last_cleanup < 10:
            return
        self.last_cleanup = now
        with self.lock:
            for key, (_, deadline) in list(self.uplinks.items()):
                if now > deadline:
                    self.uplinks.pop(key, None)
            for key, s in list(self.sessions.items()):
                if (s.closed and now - s.closed > 120) or (not s.accepted and now - s.last > 120):
                    self.sessions.pop(key, None)
                    self.replies.pop(reply_key(key, self.c.port), None)

    def packets(self):
        # Stay alive during shutdown until all proxy sockets have emitted FIN/RST.
        while True:
            raw, address = self.divert.recv(self.high)
            packet = parse_packet(raw)
            self.clean()
            if packet is None:
                self.divert.send(self.high, raw, address)
                continue
            key = packet.key
            with self.lock:
                uplink = key in self.uplinks or reverse_key(key) in self.uplinks
                reply = self.replies.get(key) if address.outbound else None
                session = self.sessions.get(key) if address.outbound else None
            if uplink:
                self.divert.send(self.low, raw, address)
                continue
            if packet.protocol == 6 and address.outbound and packet.sport == self.c.port:
                if reply:
                    packet.reflect(443, reply=True)
                    address.outbound = False
                    self.divert.send(self.low, packet.raw, address, recalc=True)
                # Replies from unsolicited attempts have no valid NAT mapping.
                continue
            if packet.protocol == 6 and packet.dport == self.c.port:
                # This is not a public proxy. Only our injected packets can reach the listener.
                continue
            if not address.outbound or address.loopback:
                self.divert.send(self.high, raw, address)
                continue
            if packet.protocol == 17:
                if self.c.block_quic:
                    try:
                        pid = self.owners.target_pid(packet)
                    except OSError:
                        pid = None
                        LOG.exception('UDP owner lookup failed; packet passed directly')
                    if pid:
                        self.count['quic_dropped'] += 1
                        continue
                self.divert.send(self.high, raw, address)
                continue
            syn = packet.flags & 2 and not packet.flags & 16
            if syn and packet.dport == 443 and session and session.seq != packet.seq:
                # Tuple reuse must never inherit the previous process's routing decision.
                with self.lock:
                    self.sessions.pop(key, None)
                    self.replies.pop(reply_key(key, self.c.port), None)
                session = None
            if self.ready and not self.stop.is_set() and syn and packet.dport == 443 and (not session or session.seq != packet.seq):
                pid = None
                try:
                    # Retry unknown ownership only; known non-target SYNs are never delayed.
                    for attempt in range(3):
                        pid = self.owners.target_pid(packet)
                        if pid != -1:
                            break
                        time.sleep(.005)
                    if pid == -1:
                        pid = None
                        LOG.warning('SYN owner unavailable; passed DIRECT: %s:%d -> %s:443',
                                    packet.src, packet.sport, packet.dst)
                except OSError:
                    pid = None
                    LOG.exception('TCP owner lookup failed; connection passed directly')
                if pid:
                    if len(self.sessions) >= 4096:
                        LOG.error('NAT session limit reached; new target SYN dropped')
                        continue
                    session = Session(key, pid, packet.seq, time.monotonic())
                    with self.lock:
                        self.sessions[key] = session
                        self.replies[reply_key(key, self.c.port)] = session
            if session:
                session.last = time.monotonic()
                packet.reflect(self.c.port)
                address.outbound = False
                self.divert.send(self.low, packet.raw, address, recalc=True)
            else:
                self.divert.send(self.high, raw, address)

    def accept(self, listener):
        while not self.stop.is_set():
            try:
                client, remote = listener.accept()
            except socket.timeout:
                continue
            except OSError:
                if self.stop.is_set():
                    return
                raise
            local = client.getsockname()
            version = 4 if listener.family == socket.AF_INET else 6
            key = (version, 6, local[0], remote[1], remote[0], 443)
            with self.lock:
                session = self.sessions.get(key)
                valid = session and not session.accepted
                if valid:
                    session.accepted = True
            if not valid or not self.capacity.acquire(False):
                client.close()
                if valid:
                    session.closed = time.monotonic()
                    LOG.warning('Concurrent connection limit reached')
                continue
            with self.lock:
                self.sockets.add(client)
            # Connection threads are removed after completion; do not retain one object per historical connection.
            threading.Thread(target=self.connection, args=(client, session), daemon=True, name='TLS relay').start()

    def read_hello(self, client):
        data = bytearray()
        deadline = time.monotonic() + self.c.hello_timeout
        while len(data) < 131072:
            remaining = deadline - time.monotonic()
            if remaining <= 0:
                return bytes(data), Hello(None, reason='hello-timeout')
            client.settimeout(remaining)
            try:
                part = client.recv(min(16384, 131072 - len(data)))
            except socket.timeout:
                return bytes(data), Hello(None, reason='hello-timeout')
            if not part:
                raise ConnectionError('Client closed before ClientHello')
            data.extend(part)
            try:
                return bytes(data), parse_client_hello(data)
            except NeedMore:
                pass
        return bytes(data), Hello(None, reason='hello-too-large')

    def connection(self, client, session):
        upstream = None
        uplink_key = None
        hello = None
        route_name, phase = 'PENDING', 'client_hello'
        try:
            data, hello = self.read_hello(client)
            gateway = domain_matches(hello.host, self.c.domains)
            route_name = 'GATEWAY' if gateway else 'DIRECT'
            phase = 'connect'
            target = self.c.gateway if gateway else session.key[4]
            family = socket.AF_INET if gateway or session.key[0] == 4 else socket.AF_INET6
            upstream = socket.socket(family, socket.SOCK_STREAM)
            upstream.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
            client.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
            upstream.settimeout(self.c.connect_timeout)
            with self.lock:
                self.sockets.add(upstream)
            if gateway:
                # Bind before connect so the SYN can be identified without any PID/event race.
                with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as route:
                    route.connect((target, 443))
                    local_ip = route.getsockname()[0]
                upstream.bind((local_ip, 0))
                uplink_key = (4, 6, local_ip, upstream.getsockname()[1], target, 443)
                with self.lock:
                    self.uplinks[uplink_key] = (session, float('inf'))
            upstream.connect((target, 443))
            if data:
                upstream.sendall(data)
            phase = 'relay'
            self.count['gateway' if gateway else 'direct'] += 1
            LOG.info('%s | pid=%d | %s | %s -> %s:443 | %s', route_name, session.pid,
                     hello.host or '(SNI unavailable)', session.key[4], target, hello.reason)
            if hello.ech and not gateway:
                LOG.info('ECH/GREASE extension with unlisted outer SNI: DIRECT; encrypted inner SNI cannot be classified')
            if self.status:
                self.status.record(route_name, hello.host, session.pid)
            relay(client, upstream, self.stop)
        except (OSError, ConnectionError, ValueError) as exc:
            if not self.stop.is_set():
                reset = getattr(exc, 'winerror', None) in (10053, 10054, 10058) or isinstance(exc, (ConnectionResetError, BrokenPipeError))
                canceled = phase == 'client_hello' and (reset or isinstance(exc, ConnectionError))
                result = 'canceled' if canceled else ('reset' if reset and phase == 'relay' else 'error')
                self.count[{'canceled': 'canceled', 'reset': 'resets', 'error': 'errors'}[result]] += 1
                log = LOG.warning if result == 'error' else LOG.debug
                log('Connection %s | route=%s | phase=%s | pid=%d | host=%s | original=%s:443 | %s',
                    result, route_name, phase, session.pid, hello.host if hello else '?', session.key[4], exc)
                if self.status:
                    self.status.record(route_name, hello.host if hello else '', session.pid, result, phase, exc)
        except Exception:
            self.count['errors'] += 1
            LOG.exception('Connection handler failed')
        finally:
            for s in (client, upstream):
                if s:
                    try:
                        s.close()
                    except OSError:
                        pass
                    with self.lock:
                        self.sockets.discard(s)
            session.closed = time.monotonic()
            if uplink_key:
                # Keep FIN/retransmissions out of zapret for the TCP close interval.
                with self.lock:
                    current = self.uplinks.get(uplink_key)
                    if current and current[0] is session:
                        self.uplinks[uplink_key] = (session, time.monotonic() + 120)
            self.capacity.release()

    def shutdown(self):
        self.stop.set()
        for s in self.listeners:
            s.close()
        with self.lock:
            sockets = list(self.sockets)
        for s in sockets:
            try:
                s.shutdown(socket.SHUT_RDWR)
            except OSError:
                pass
            s.close()
        # Network worker has to stay alive while sockets emit FIN/RST.
        time.sleep(.2)
        for h in reversed(self.handles):
            self.divert.close(h)
        for t in self.threads:
            t.join(1)
        if self.firewall_added:
            try:
                self.firewall('Remove')
            except Exception:
                LOG.exception('Could not remove the temporary firewall rule; see README cleanup command')
        LOG.info('Stopped. Counters: %s. zapret/winws and DNS settings were not changed.', self.count)


def setup_logging(background=False):
    folder = ROOT / 'logs'
    folder.mkdir(exist_ok=True)
    fmt = logging.Formatter('%(asctime)s %(levelname)s %(message)s', '%Y-%m-%d %H:%M:%S')
    file = RotatingFileHandler(folder / 'bridge.log', maxBytes=2_000_000, backupCount=3, encoding='utf-8')
    handlers = [file]
    if not background and sys.stdout is not None:
        console = logging.StreamHandler(sys.stdout)
        console.setLevel(logging.INFO)
        handlers.append(console)
    for handler in handlers:
        handler.setFormatter(fmt)
        LOG.addHandler(handler)
    LOG.setLevel(logging.DEBUG)


def diagnose(config, api):
    print(f'SmartDNS App Bridge {VERSION} | Windows x64')
    print(f'Administrator: {bool(api.shell.IsUserAnAdmin())}')
    print(f'Gateway: {config.gateway}:443 | domains: {", ".join(config.domains)}')
    print(f'Applications: {", ".join(sorted(config.processes))}')
    print('TLS passthrough probe: chatgpt.com through gateway (certificate validation enabled)')
    ctx = ssl.create_default_context()
    try:
        with socket.create_connection((config.gateway, 443), timeout=12) as raw:
            with ctx.wrap_socket(raw, server_hostname='chatgpt.com') as tls:
                print(f'PASS: {tls.version()} | {tls.cipher()[0]} | certificate valid for chatgpt.com')
    except (OSError, ssl.SSLError) as exc:
        print(f'FAIL: gateway TLS probe: {exc}')
        return 1
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    group = parser.add_mutually_exclusive_group()
    group.add_argument('--stop', action='store_true')
    group.add_argument('--diagnose', action='store_true')
    group.add_argument('--save-settings', action='store_true', help='Save validated desktop settings from stdin')
    group.add_argument('--check', action='store_true', help='Validate configuration only')
    parser.add_argument('--background', action='store_true')
    args = parser.parse_args()
    if args.check:
        config = Config.load(ROOT / 'config.json')
        print(f'Configuration OK | v{VERSION} | {len(config.domains)} suffixes')
        return 0
    # Initialize before loading Windows APIs, config, or checking elevation:
    # a background launch must retain failures from these early stages too.
    if not (args.stop or args.diagnose or args.save_settings):
        setup_logging(args.background)
    api = Win32()
    if args.stop:
        event = api.kernel.OpenEventW(2, False, EVENT)
        if not event:
            print('Bridge is not running in this Windows session.')
            return 1
        try:
            if not api.kernel.SetEvent(event):
                raise C.WinError(C.get_last_error())
        finally:
            api.kernel.CloseHandle(event)
        print('Stop requested for SmartDNS App Bridge. winws is untouched.')
        return 0
    if args.save_settings:
        settings_mutex = api.kernel.CreateMutexW(None, False, MUTEX)
        if not settings_mutex:
            raise C.WinError(C.get_last_error())
        try:
            if C.get_last_error() == 183:
                raise RuntimeError('Stop the bridge before editing settings')
            save_settings(ROOT, json.loads(sys.stdin.read(131072)))
            print('Settings saved')
            return 0
        finally:
            api.kernel.CloseHandle(settings_mutex)
    config = Config.load(ROOT / 'config.json')
    if args.diagnose:
        return diagnose(config, api)
    if not api.shell.IsUserAnAdmin():
        raise RuntimeError('Administrator privileges required. Open AppBridge.exe and approve the Windows UAC prompt.')
    mutex = api.kernel.CreateMutexW(None, False, MUTEX)
    if not mutex:
        raise C.WinError(C.get_last_error())
    if C.get_last_error() == 183:
        api.kernel.CloseHandle(mutex)
        raise RuntimeError('SmartDNS App Bridge is already running in this Windows session')
    event = None
    bridge = None
    stop = threading.Event()
    status = RuntimeState(ROOT / 'logs' / 'status.json', config.gateway)
    try:
        event = api.kernel.CreateEventW(None, True, False, EVENT)
        if not event:
            raise C.WinError(C.get_last_error())
        status.write()
        bridge = Bridge(config, api, stop, status)
        def publish():
            while not stop.wait(1):
                try:
                    with bridge.lock:
                        counts = dict(bridge.count)
                        active = sum(1 for s in bridge.sessions.values() if s.accepted and not s.closed)
                    status.write(counts, active)
                except OSError:
                    LOG.debug('Status snapshot temporarily unavailable', exc_info=True)
        threading.Thread(target=publish, daemon=True, name='desktop status').start()
        def poll_stop():
            while not stop.wait(.1):
                if api.kernel.WaitForSingleObject(event, 0) == 0:
                    stop.set()
        watcher = threading.Thread(target=poll_stop, daemon=True)
        watcher.start()
        signal.signal(signal.SIGINT, lambda *_: stop.set())
        signal.signal(signal.SIGTERM, lambda *_: stop.set())
        bridge.start()
        while not stop.wait(.5):
            pass
        return 1 if bridge.failure else 0
    except Exception as exc:
        status.set('error', str(exc))
        raise
    finally:
        previous_state = status.state
        if previous_state != 'error':
            status.set('stopping')
        try:
            status.write(dict(bridge.count) if bridge else {})
        except OSError:
            LOG.debug('Could not publish stopping status', exc_info=True)
        if bridge:
            bridge.shutdown()
        if previous_state != 'error':
            status.set('stopped')
        try:
            status.write(dict(bridge.count) if bridge else {})
        except OSError:
            LOG.debug('Could not publish final status', exc_info=True)
        stop.set()
        if event:
            api.kernel.CloseHandle(event)
        api.kernel.CloseHandle(mutex)


def run():
    try:
        return main()
    except KeyboardInterrupt:
        return 0
    except Exception as exc:
        if LOG.handlers:
            LOG.exception('Startup failed')
        if sys.stderr is not None:
            print(f'ERROR: {exc}', file=sys.stderr)
        return 1


if __name__ == '__main__':
    raise SystemExit(run())
