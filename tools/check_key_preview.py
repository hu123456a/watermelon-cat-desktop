"""Verify the production preview's focus, key badges, timeout and focus loss."""
import argparse
import ctypes as c
import subprocess
import time
from pathlib import Path

from record_desktop_audit import bounded_wait, send_key, send_mouse, user, w


def run(executable, result):
    result.mkdir(parents=True, exist_ok=False)
    user.SetProcessDpiAwarenessContext(c.c_void_p(-4))
    process=subprocess.Popen([str(executable),"--preview-test",str(result)])
    hwnd=None
    try:
        hwnd,x,y=map(int,bounded_wait(lambda: (result/"layout.tsv").read_text(),14).split("\t"))
        owner=w.DWORD()
        user.GetWindowThreadProcessId(hwnd,c.byref(owner))
        if owner.value!=process.pid:
            raise RuntimeError("Unexpected preview window")
        bounded_wait(lambda: user.GetForegroundWindow()==hwnd,5)

        def status():
            values=(result/"status.tsv").read_text().split("\t")
            return tuple(map(int,values)) if len(values)==5 else ()

        def press(vk):
            if user.GetForegroundWindow()!=hwnd:
                raise RuntimeError("Preview lost focus before test input")
            send_key(vk,0)
            time.sleep(.04)
            send_key(vk,2)

        bounded_wait(lambda: status()==(0,0,0,0,0))
        press(90)
        time.sleep(.16)
        assert status()==(0,0,0,0,0), "Preview accepted input before opt-in"

        if user.WindowFromPoint(w.POINT(x,y))!=hwnd:
            raise RuntimeError("Enable button is covered")
        vx,vy,vw,vh=(user.GetSystemMetrics(n) for n in range(76,80))
        send_mouse(0xc001,round((x-vx+.5)*65536/vw),round((y-vy+.5)*65536/vh))
        send_mouse(2)
        time.sleep(.04)
        send_mouse(4)
        bounded_wait(lambda: status()==(0,1,0,0,0),4)

        for index,vk in enumerate((72,65,32),1):
            press(vk)
            bounded_wait(lambda: status()==(index,1,1,1,0),3)
        bounded_wait(lambda: status()==(3,1,0,0,0),3)
        press(72)
        bounded_wait(lambda: status()==(4,1,1,1,0),3)
        (result/"switch-focus").touch()
        bounded_wait(lambda: status()==(4,0,0,0,1),3)
        (result/"pass.txt").write_text("PASS: opt-in, H/A/Space in preview and pet badge, expiration, foreground loss\n")
        print((result/"pass.txt").read_text(),end="")
    finally:
        if hwnd is not None and process.poll() is None:
            user.PostMessageW(hwnd,0x10,0,0)
        try:
            process.wait(6)
        except subprocess.TimeoutExpired:
            process.terminate()
            process.wait(4)


if __name__=="__main__":
    parser=argparse.ArgumentParser()
    parser.add_argument("executable",type=Path)
    parser.add_argument("result",type=Path)
    args=parser.parse_args()
    run(args.executable.resolve(strict=True),args.result.resolve())
