"""Test desktop typing effects on a separate Windows editor process."""
import argparse
import ctypes as c
import subprocess
import time
from pathlib import Path

from record_desktop_audit import bounded_wait,send_key,send_mouse,user,w


def run(executable,directory):
    directory.mkdir(parents=True,exist_ok=False)
    user.SetProcessDpiAwarenessContext(c.c_void_p(-4))
    pet=subprocess.Popen([str(executable),"--typing-effects-audit",str(directory)])
    editor=None
    hwnd=None
    try:
        bounded_wait(lambda: (directory/"state.tsv").read_text(),15)
        editor=subprocess.Popen([str(executable),"--typing-editor-fixture",str(directory)])
        hwnd,nx,ny,px,py,rx,ry=map(int,bounded_wait(lambda: (directory/"editor.tsv").read_text(),12).split("\t"))
        owner=w.DWORD()
        user.GetWindowThreadProcessId(hwnd,c.byref(owner))
        assert owner.value==editor.pid, "Expected the dedicated editor fixture"

        def click(x,y):
            bounded_wait(lambda: user.WindowFromPoint(w.POINT(x,y))==hwnd,3)
            vx,vy,vw,vh=(user.GetSystemMetrics(n) for n in range(76,80))
            send_mouse(0xc001,round((x-vx+.5)*65536/vw),round((y-vy+.5)*65536/vh))
            send_mouse(2)
            time.sleep(.028)
            send_mouse(4)
            bounded_wait(lambda: user.GetForegroundWindow()==hwnd,4)

        def press(code):
            if user.GetForegroundWindow()!=hwnd:
                raise RuntimeError("Fixture is no longer in the foreground")
            send_key(code,0)
            time.sleep(.06)
            send_key(code,2)

        def state():
            raw=(directory/"state.tsv").read_text().split("\t")
            return tuple(map(int,raw)) if len(raw)==6 else (-1,)*6

        click(nx,ny)
        bounded_wait(lambda: (value:=state())[0]==1 and value[4]==1,8)
        press(72)
        press(65)
        bounded_wait(lambda: (value:=state())[1]>0 and value[2]>=2 and value[3]>=1,5)
        click(px,py)
        bounded_wait(lambda: state()[:2]==(0,0),4)
        approved=state()[3]
        pulses=state()[2]
        press(75)
        bounded_wait(lambda: state()[2]>pulses,3)
        time.sleep(.25)
        assert state()[:2]==(0,0) and state()[3]==approved, "Password event produced a displayed glyph"
        click(rx,ry)
        press(65)
        time.sleep(.25)
        assert state()[:2]==(0,0) and state()[3]==approved, "Read-only editor produced a displayed glyph"
        click(nx,ny)
        bounded_wait(lambda: state()[0]==1,6)
        press(32)
        bounded_wait(lambda: (value:=state())[1]>0 and value[3]>approved,5)
        bounded_wait(lambda: state()[1]==0,4)
        (directory/"pass.txt").write_text("PASS: native Raw Input, external editable field, password and read-only blocking, scope clearing and glyph expiration\n")
        print((directory/"pass.txt").read_text(),end="")
    finally:
        if hwnd and editor is not None and editor.poll() is None:
            user.PostMessageW(hwnd,0x10,0,0)
        for process in (editor,pet):
            if process is not None and process.poll() is None:
                if process is pet:
                    process.terminate()
                try:
                    process.wait(4)
                except subprocess.TimeoutExpired:
                    process.terminate()
                    process.wait()


if __name__=="__main__":
    parser=argparse.ArgumentParser()
    parser.add_argument("executable",type=Path)
    parser.add_argument("result",type=Path)
    args=parser.parse_args()
    run(args.executable.resolve(strict=True),args.result.resolve())
