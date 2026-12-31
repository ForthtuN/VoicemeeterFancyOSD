"""Windows CI: exercise the production IPC reader without a display driver."""
import os
import struct
import subprocess
import sys

exe = os.path.abspath(sys.argv[1])
def header(w, h, x=0, y=0, radius=0, outline=None):
    # Flagged radius fields announce the optional full ARGB outline value.
    shape = radius if outline is None else radius | 0x4000
    return struct.pack("<4i", w | (shape << 16), h, x, y) + (
        b"" if outline is None else struct.pack("<I", outline))
def verify(payload, expected, mode="--protocol-check"):
    result = subprocess.run([exe, mode], input=payload, cwd=os.path.dirname(exe), timeout=15)
    if result.returncode != expected:
        log_path = os.path.join(os.path.dirname(exe), "hdr-hwnd-presenter.log")
        if os.path.exists(log_path):
            with open(log_path, encoding="utf-8", errors="replace") as log:
                print(log.read(), flush=True)
        raise AssertionError((expected, result.returncode, len(payload)))

verify(b"", 0)
verify(header(7, 5, -17, 44) + bytes(7 * 5 * 4) + header(3, 10) + bytes(120) + header(0, 0), 0)
verify(header(2, 1) + bytes(4), 3)
verify(header(-1, 1), 3)
verify(header(4096, 4096), 3)
verify(header(0, 4), 3)
verify(b"\x01", 3)
verify(header(1,1) + bytes(4) + header(7,5)[:9], 3)
verify(header(7, 5, radius=3), 3)  # Radius cannot exceed half the smaller dimension.
verify(header(0, 0, radius=1), 3)
verify(header(7, 5, radius=-1), 3)
verify(header(7, 5, radius=2, outline=0xFFF19B53) + bytes(140), 0)
verify(header(7, 5, radius=2, outline=0xFFF19B53)[:18], 3)
verify(header(7, 5, radius=2, outline=0x80F19B53) + bytes(140), 3)
print("Fourteen native IPC cases passed (not an RTX HDR or GPU draw test).")

# Actual hidden HWND and swapchain, with serialized corner, size and position changes.
# Repeated frames and hidden/reopened frames of the same radius must not recreate regions.
def frame(w, h, radius, x=12, y=34, outline=0xFFF19B53):
    # Include partial/empty/full alpha, reflecting real rounded WPF coverage.
    pixels = bytes([42, 78, 121, 128, 0, 0, 0, 0, 65, 50, 90, 255, 40, 35, 70, 230])
    return header(w, h, x, y, radius, outline) + (pixels * ((w * h + 3) // 4))[:w*h*4]

verify(frame(72, 192, 17) + frame(72, 192, 17, outline=0xFFFFFFFF)
       + frame(72, 192, 17, outline=0) + frame(72, 192, 9) + frame(72, 192, 0)
       + frame(110, 288, 0) + frame(110, 288, 25, -17, 44)
       + header(0, 0) + frame(110, 288, 25, -17, 44)
       + frame(380, 192, 17) + frame(380, 192, 0) + header(0, 0),
       0, "--frame-check")
with open(os.path.join(os.path.dirname(exe), "hdr-hwnd-presenter.log"), encoding="utf-8", errors="replace") as log:
    changes = [line.strip() for line in log if line.startswith("window region ")]
expected = [
    "window region applied 72x192 radius=17",
    "window region applied 72x192 radius=9",
    "window region cleared",
    "window region applied 110x288 radius=25",
    "window region applied 380x192 radius=17",
    "window region cleared",
]
if changes != expected:
    raise AssertionError((expected, changes))
print("Hidden HWND: original/rounded/square regions, unchanged-frame caching, resize/DPI geometry, outline-color coverage (all pixels, custom color, border=0), hide/EOF and actual swapchain draw succeeded.")
