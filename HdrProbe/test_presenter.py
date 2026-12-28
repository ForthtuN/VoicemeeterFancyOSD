"""Windows CI: exercise the production IPC reader without a display driver."""
import os
import struct
import subprocess
import sys

exe = os.path.abspath(sys.argv[1])
def header(w, h, x=0, y=0):
    return struct.pack("<4i", w, h, x, y)
def verify(payload, expected):
    result = subprocess.run([exe, "--protocol-check"], input=payload, cwd=os.path.dirname(exe), timeout=15)
    if result.returncode != expected:
        raise AssertionError((expected, result.returncode, len(payload)))

verify(b"", 0)
verify(header(7, 5, -17, 44) + bytes(7 * 5 * 4) + header(3, 10) + bytes(120) + header(0, 0), 0)
verify(header(2, 1) + bytes(4), 3)
verify(header(-1, 1), 3)
verify(header(4096, 4096), 3)
verify(header(0, 4), 3)
print("Six native IPC cases passed (not an RTX HDR or GPU draw test).")
