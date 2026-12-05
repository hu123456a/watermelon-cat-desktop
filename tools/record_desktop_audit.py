"""Exercise Windows input and record the visible audit window, including the OS cursor."""
import argparse
import ctypes as c
from ctypes import wintypes as w
import json
import math
import os
from pathlib import Path
import subprocess
import threading
import time

import imageio_ffmpeg


user = c.windll.user32
kernel = c.windll.kernel32
psapi = c.windll.psapi
user.WindowFromPoint.argtypes = [w.POINT]
user.WindowFromPoint.restype = w.HWND
user.GetForegroundWindow.restype = w.HWND
user.GetWindowThreadProcessId.argtypes = (w.HWND, c.POINTER(w.DWORD))
user.PostMessageW.argtypes = (w.HWND, w.UINT, w.WPARAM, w.LPARAM)
kernel.OpenProcess.restype = w.HANDLE
kernel.OpenProcess.argtypes = (w.DWORD, w.BOOL, w.DWORD)
kernel.GetProcessTimes.argtypes = (w.HANDLE,) + (c.POINTER(w.FILETIME),)*4
kernel.CloseHandle.argtypes = (w.HANDLE,)


class MouseInput(c.Structure):
    _fields_=[("dx",w.LONG),("dy",w.LONG),("data",w.DWORD),("flags",w.DWORD),("time",w.DWORD),("extra",c.c_size_t)]


class KeyboardInput(c.Structure):
    _fields_=[("vk",w.WORD),("scan",w.WORD),("flags",w.DWORD),("time",w.DWORD),("extra",c.c_size_t)]


class Payload(c.Union):
    _fields_=[("mouse",MouseInput),("keyboard",KeyboardInput)]


class Input(c.Structure):
    _fields_=[("kind",w.DWORD),("data",Payload)]


user.SendInput.argtypes=(w.UINT,c.POINTER(Input),c.c_int)


def send_mouse(flags,x=0,y=0):
    event=Input(0,Payload(mouse=MouseInput(x,y,0,flags,0,0)))
    if user.SendInput(1,c.byref(event),c.sizeof(event))!=1:
        raise RuntimeError("Windows rejected the mouse event")


def send_key(vk,flags):
    event=Input(1,Payload(keyboard=KeyboardInput(vk,0,flags,0,0)))
    if user.SendInput(1,c.byref(event),c.sizeof(event))!=1:
        raise RuntimeError("Windows rejected the keyboard event")


class Memory(c.Structure):
    _fields_ = [("cb", w.DWORD),("faults",w.DWORD)]+[(name,c.c_size_t) for name in
        ("peak_working","working","peak_paged","paged","peak_nonpaged","nonpaged",
         "pagefile","peak_pagefile","private")]


psapi.GetProcessMemoryInfo.argtypes = (w.HANDLE,c.POINTER(Memory),w.DWORD)


def readings(pid, stop, output):
    handle = kernel.OpenProcess(0x1010, False, pid)
    if not handle:
        return
    previous = None
    rows=[]
    elapsed=w.FILETIME()
    exited=w.FILETIME()
    kernel_time=w.FILETIME()
    user_time=w.FILETIME()
    memory=Memory()
    memory.cb=c.sizeof(memory)
    try:
        while not stop.wait(.58):
            now=time.perf_counter()
            if not kernel.GetProcessTimes(handle,c.byref(elapsed),c.byref(exited),c.byref(kernel_time),c.byref(user_time)):
                break
            cpu=sum((item.dwHighDateTime<<32)+item.dwLowDateTime for item in (kernel_time,user_time))/1e7
            if previous and psapi.GetProcessMemoryInfo(handle,c.byref(memory),memory.cb):
                rows.append((now,(cpu-previous[1])/(now-previous[0])*100/(os.cpu_count() or 1),
                             memory.working/2**20,memory.private/2**20))
            previous=now,cpu
    finally:
        kernel.CloseHandle(handle)
        output.write_text("clock\tcpu_percent\tworking_mib\tprivate_mib\n"+"".join(
            "\t".join(f"{n:.3f}" for n in row)+"\n" for row in rows),encoding="utf-8")


def bounded_wait(get, timeout=10):
    end=time.perf_counter()+timeout
    while time.perf_counter()<end:
        try:
            result=get()
            if result:
                return result
        except (OSError,ValueError):
            pass
        time.sleep(.04)
    raise RuntimeError("Timed out waiting for the audit window or state")


def record(executable, output, backend):
    output.mkdir(parents=True,exist_ok=False)
    user.SetProcessDpiAwarenessContext(c.c_void_p(-4))
    start=Path(output,"layout.tsv")
    actor=subprocess.Popen([str(executable),"--desktop-audit",str(output)])
    background=movie=None
    stop=threading.Event()
    monitor=threading.Thread(target=readings,args=(actor.pid,stop,output/"resources.tsv"),daemon=True)
    monitor.start()
    virtual_x,virtual_y,virtual_w,virtual_h=(user.GetSystemMetrics(axis) for axis in range(76,80))
    ffmpeg=imageio_ffmpeg.get_ffmpeg_exe()
    segments=[]
    logfile=(output/"ffmpeg.log").open("w",encoding="utf-8")

    def belongs(handle):
        pid=w.DWORD()
        if handle:
            user.GetWindowThreadProcessId(handle,c.byref(pid))
        return pid.value==actor.pid

    def current():
        path=output/"state.tsv"
        for attempt in range(12):
            try:
                values=path.read_text().split("\t")
                if len(values)==15:
                    break
            except PermissionError:
                time.sleep(.009)
        else:
            raise OSError("Audit state is temporarily unavailable")
        t,action,x,y,width,height,drag,through,count,board,drool,eye,head,rub,jump=values
        return dict(t=float(t),action=action,x=int(x),y=int(y),w=int(width),h=int(height),drag=int(drag),
                    through=int(through),count=int(count),board=float(board),drool=float(drool),eye=float(eye),
                    head=float(head),rub=float(rub),jump=float(jump))

    def wait_state(predicate, timeout=8):
        return bounded_wait(lambda: (state if predicate(state:=current()) else None),timeout)

    def target(x,y):
        return user.WindowFromPoint(w.POINT(round(x),round(y)))

    def move(x,y):
        if not (left+2 <= x < left+width-2 and top+2 <= y < top+height-2):
            raise RuntimeError(f"Input target left capture area: {x}, {y}")
        if not belongs(target(x,y)):
            raise RuntimeError("Audit target is covered by a different application")
        nx=round((round(x)-virtual_x+.5)*65536/virtual_w)
        ny=round((round(y)-virtual_y+.5)*65536/virtual_h)
        send_mouse(0xc001,nx,ny)

    def click(x,y):
        move(x,y)
        send_mouse(2)
        time.sleep(.038)
        send_mouse(4)

    def key(code,gap):
        if user.GetForegroundWindow()!=host:
            raise RuntimeError("Safe desktop-audit input window lost focus")
        send_key(code,0)
        time.sleep(.019)
        send_key(code,2)
        time.sleep(gap)

    def point(px,py,state=None):
        s=state or current()
        return s["x"]+s["w"]*px/344,s["y"]+s["h"]*py/344

    def pet_point(candidates):
        def pick():
            state=current()
            for px,py in candidates:
                x,y=point(px,py,state)
                handle=target(x,y)
                if handle!=host and belongs(handle):
                    return x,y
            return None
        return bounded_wait(pick,3)

    def mark(name):
        print(name,flush=True)
        segments.append([name,time.perf_counter()-origin,None])

    def end():
        segments[-1][2]=time.perf_counter()-origin

    def await_entrance():
        end_at=time.perf_counter()+8
        while time.perf_counter()<end_at:
            if current()["action"] in ("idle","blink"):
                return
            move(left+27+int(time.perf_counter()*2)%2*3,top+121)
            time.sleep(.22)
        raise RuntimeError("Entrance never reached its standing pose")

    try:
        host,left,top,width,height,enable_x,enable_y,pass_x,pass_y=map(int,bounded_wait(lambda: start.read_text()).split("\t"))
        if not belongs(host):
            raise RuntimeError("Invalid audit HWND")
        check=[(left+14,top+14),(left+width-15,top+14),(left+14,top+height-15),(left+width-15,top+height-15)]
        try:
            bounded_wait(lambda: all(belongs(target(x,y)) for x,y in check),2)
        except RuntimeError:
            raise RuntimeError(f"Recording area is obstructed: host={host}, foreground={user.GetForegroundWindow()}, hits={[target(x,y) for x,y in check]}")
        move(left+28,top+121)
        progress=output/"recording-progress.txt"
        width-=width%2
        height-=height%2
        origin=time.perf_counter()
        if backend=="dxgi":
            if user.GetSystemMetrics(80)!=1:
                raise RuntimeError("DXGI single-output capture requires one monitor; use the GDI backend here")
            crop=(f"ddagrab=framerate=60:draw_mouse=1:dup_frames=0:offset_x={left+10}:"
                  f"offset_y={top+10}:video_size={width-20}x{height-20}")
            source=["-f","lavfi","-i",crop,"-vf","hwdownload,format=bgra"]
        else:
            source=["-f","gdigrab","-framerate","60","-draw_mouse","1","-offset_x",str(left+10),"-offset_y",str(top+10),
                    "-video_size",f"{width-20}x{height-20}","-i","desktop"]
        movie=subprocess.Popen([ffmpeg,"-y","-hide_banner","-loglevel","warning","-progress",str(progress),
            *source,"-c:v","libx264","-threads","3","-preset","ultrafast",
            "-crf","18","-pix_fmt","yuv420p","-fps_mode","vfr",str(output/"desktop-master.mp4")],stdin=subprocess.PIPE,stderr=logfile)
        bounded_wait(lambda: "frame=" in progress.read_text(),6)
        gpu=(output/"gpu.tsv").open("w",encoding="utf-8")
        cmd=("$ProgressPreference='SilentlyContinue'; "
             "Get-Counter '\\GPU Engine(*)\\Utilization Percentage' -Continuous -SampleInterval 1 | "
             f"ForEach-Object {{ $c=$_.CounterSamples | Where-Object {{$_.InstanceName -like 'pid_{actor.pid}_*'}}; "
             "if($c){($c | Measure-Object -Property CookedValue -Sum).Sum} else {'no-engine-instance'} }")
        background=subprocess.Popen(["powershell","-NoProfile","-Command",cmd],stdout=gpu,stderr=subprocess.DEVNULL,
                                    creationflags=subprocess.CREATE_NO_WINDOW)
        mark("01-入场和转身")
        await_entrance()
        time.sleep(.35)
        end()

        click(enable_x,enable_y)
        mark("02-鼠标全向追踪")
        cx,cy=point(170,151)
        for i in range(197):
            angle=i*math.tau/97
            move(cx+103*math.cos(angle),cy+101*math.sin(angle))
            time.sleep(.018)
        move(cx+110,cy-42)
        time.sleep(.53)
        end()

        mark("03-从普通打字到砸键盘")
        for code in (72,65,32,72,65):
            key(code,.30)
        for i in range(32):
            key((72,65,32)[i%3],.05)
        wait_state(lambda s:s["action"] in ("rageA","rageB","type6"),2)
        time.sleep(.28)
        move(left+128,top+139)
        wait_state(lambda s:s["action"] in ("idle","blink","bored"),5)
        end()

        mark("04-点击头部")
        click(*pet_point([(170,140),(169,158),(157,130),(182,151)]))
        time.sleep(.19)
        click(*pet_point([(171,143),(166,158),(158,132),(182,150)]))
        wait_state(lambda s:s["action"] in ("tap","stomp"),4)
        time.sleep(2.6)
        end()

        mark("05-抚摸和开心")
        s=current()
        for i in range(122):
            px=170+52*math.sin(i*.16)
            move(*point(px,119,s))
            time.sleep(.028)
        wait_state(lambda a:a["action"]=="pet",2.2)
        time.sleep(.50)
        end()

        mark("06-困倦趴下和流口水")
        wait_state(lambda s:s["drool"]>.72,22)
        time.sleep(.65)
        end()

        mark("07-点击睡猫后撑地起身")
        click(*pet_point([(148,233),(161,245),(151,209),(139,258)]))
        wait_state(lambda s:s["action"] in ("deepWake","sleepWake"),4)
        wait_state(lambda s:s["action"] in ("tap","stomp"),4)
        time.sleep(1.10)
        end()

        mark("08-拖拽挣扎和落地")
        wx,wy=pet_point([(168,248),(167,232),(183,248)])
        move(wx,wy)
        send_mouse(2)
        try:
            for i in range(44):
                move(wx-i*3.5,wy-i*1.15)
                time.sleep(.025)
            wait_state(lambda s:s["drag"]==1,2)
            time.sleep(.38)
        finally:
            send_mouse(4)
        wait_state(lambda s:s["drag"]==0,2)
        time.sleep(.70)
        end()

        mark("09-自然待机")
        for i in range(8):
            move(left+120+i%2*3,top+147)
            time.sleep(.83)
        end()

        mark("10-透明窗口与点击穿透")
        center=point(169,245)
        count=current()["count"]
        first=target(*center)
        if first==host or not belongs(first):
            raise RuntimeError("Opaque part of the cat did not capture the hit")
        click(*center)
        if current()["count"]!=count:
            raise RuntimeError("Background registered a click through an opaque part")
        click(pass_x,pass_y)
        enabled=wait_state(lambda s:s["through"]==1,3)
        prior=enabled["count"]
        if target(*center)!=host:
            raise RuntimeError("Full click-through did not expose the backdrop")
        click(*center)
        wait_state(lambda s:s["count"]>prior,3)
        time.sleep(.9)
        end()
        (output/"segments.json").write_text(json.dumps(segments,ensure_ascii=False),encoding="utf-8")
    finally:
        (output/"segments.json").write_text(json.dumps([scene for scene in segments if scene[2]!=None],
                                                       ensure_ascii=False),encoding="utf-8")
        if movie:
            if movie.poll() is None:
                movie.communicate(b"q\n",timeout=12)
        logfile.close()
        stop.set()
        monitor.join(2)
        if background:
            background.terminate()
            background.wait()
            gpu.close()
        if actor.poll() is None:
            if start.exists() and belongs(int(start.read_text().split("\t")[0])):
                user.PostMessageW(int(start.read_text().split("\t")[0]),0x10,0,0)
            try:
                actor.wait(6)
            except subprocess.TimeoutExpired:
                actor.terminate()
                actor.wait(3)
    for name,begin,finish in segments:
        subprocess.run([ffmpeg,"-y","-loglevel","error","-ss",f"{max(0,begin-.33):.3f}",
                        "-i",str(output/"desktop-master.mp4"),"-t",f"{finish-begin+.13:.3f}",
                        "-c:v","libx264","-threads","3","-pix_fmt","yuv420p","-preset","fast",
                        "-crf","19","-movflags","+faststart",str(output/(name+".mp4"))],check=True)


if __name__=="__main__":
    parser=argparse.ArgumentParser()
    parser.add_argument("executable",type=Path)
    parser.add_argument("output",type=Path)
    parser.add_argument("--capture-backend",choices=("gdi","dxgi"),default="gdi")
    args=parser.parse_args()
    record(args.executable.resolve(strict=True),args.output.resolve(),args.capture_backend)
