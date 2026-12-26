"""Windows V2 IPC smoke test. Run with Unity Play stopped."""
import ctypes as ct, mmap, struct, subprocess, time, os, math
from pathlib import Path
k=ct.WinDLL('kernel32',use_last_error=True)
k.CreateMutexW.restype=ct.c_void_p
gate=ct.c_void_p(k.CreateMutexW(None,False,'SelfDriveGate_V2'))
if not gate or ct.get_last_error()==183:
    raise SystemExit('Stop V2 Play before testing')
def mapping(name,n):
    return mmap.mmap(-1,n,tagname='SelfDrive'+name+'RAM_V2')
img=mapping('Image',2*1280*720*3)
ctrl=mapping('Control',40)
gps=mapping('GPS',16008)
base=Path(__file__).resolve().parent
os.environ['PATH']=str(Path.home()/'Downloads/opencv/build/x64/vc16/bin')+';'+os.environ['PATH']
si=subprocess.STARTUPINFO()
si.dwFlags|=subprocess.STARTF_USESHOWWINDOW
proc=subprocess.Popen([str(base/'build/Release/yolop_arge.exe')],startupinfo=si)
def check(i,count,distance):
    assert k.WaitForSingleObject(gate,2000)==0
    try:
        struct.pack_into('ff',gps,0,1,count)
        if 1<=count<=1000: struct.pack_into('ffff',gps,8+16*(count-1),0,distance,0,0)
        struct.pack_into('6f4I',ctrl,0,0,55,0,0,0,0,i,0,i,2)
    finally: k.ReleaseMutex(gate)
    end=time.monotonic()+60
    while time.monotonic()<end:
        if proc.poll() is not None: raise RuntimeError('exe exit '+hex(proc.returncode & 0xffffffff))
        assert k.WaitForSingleObject(gate,2000)==0
        try:
            steer,speed=struct.unpack_from('ff',ctrl)
            ack=struct.unpack_from('I',ctrl,28)[0]
        finally:k.ReleaseMutex(gate)
        if ack==i:
            print('frame',ack,'points',count,'steer',steer,'km/h',speed,flush=True)
            assert math.isfinite(steer) and abs(steer)<=1 and speed==0
            return
        time.sleep(.02)
    raise TimeoutError('No reply')
try:
    check(1,1001,0)
    check(2,1,0)
    check(3,1000,100)
    check(4,0,0)
finally:
    if proc.poll() is None: proc.terminate()
    proc.wait()
