"""Bounded, backpressured TCP relay preserving half-closes."""
import selectors
import socket
import time


def relay(a, b, stop, idle_timeout=7200):
    sockets = (a, b)
    buffers = {a: bytearray(), b: bytearray()}
    eof = {a: False, b: False}
    shut = {a: False, b: False}
    last = time.monotonic()
    for s in sockets:
        s.setblocking(False)
    with selectors.DefaultSelector() as sel:
        while not stop.is_set() and time.monotonic() - last < idle_timeout:
            for source, dest in ((a, b), (b, a)):
                if eof[source] and not buffers[dest] and not shut[dest]:
                    try:
                        dest.shutdown(socket.SHUT_WR)
                    except OSError:
                        pass
                    shut[dest] = True
            if all(eof.values()) and not any(buffers.values()):
                return
            for source, dest in ((a, b), (b, a)):
                mask = 0
                if not eof[source] and len(buffers[dest]) < 262144:
                    mask |= selectors.EVENT_READ
                if buffers[source]:
                    mask |= selectors.EVENT_WRITE
                try:
                    current = sel.get_key(source)
                except KeyError:
                    current = None
                if mask and current:
                    sel.modify(source, mask)
                elif mask:
                    sel.register(source, mask)
                elif current:
                    sel.unregister(source)
            for key, mask in sel.select(.5):
                source = key.fileobj
                dest = b if source is a else a
                if mask & selectors.EVENT_READ:
                    try:
                        chunk = source.recv(65536)
                    except BlockingIOError:
                        chunk = None
                    if chunk is not None:
                        last = time.monotonic()
                        if chunk:
                            buffers[dest].extend(chunk)
                        else:
                            eof[source] = True
                if mask & selectors.EVENT_WRITE:
                    try:
                        n = source.send(buffers[source])
                    except BlockingIOError:
                        n = 0
                    if n:
                        del buffers[source][:n]
                        last = time.monotonic()
