"""V2 Windows regression suite. Python 3.9+, standard library."""
import os, sys, subprocess, time, datetime, json, argparse, ctypes, csv
from pathlib import Path
root=Path(__file__).resolve().parent
unity=root/'Unity'
cpp=root/'CPP'
editor=Path(os.getenv('UNITY_EDITOR',r'C:\Program Files\Unity\Hub\Editor\2022.3.62f3\Editor\Unity.exe'))
traffic='Stationary,HardBrake,StopGo,Follow,CutIn,Adjacent,ParkFree,ParkSecond,ParkFull,ParkBlocked'
jobs={'Bus':'','Watchdog':'','Traffic':'traffic 60 '+traffic,'Straight':'straight 60',
      'Market':'south 60 Market','North':'north 60 North','East':'default 60 East','City':'default 60'}
def live(folder,job):
    from TestReport import plot,titles
    from html import escape
    plan=json.loads((folder/'plan.json').read_text())
    d=folder/job
    path=d/('traffic.csv' if job=='Traffic' else 'drive.csv')
    info='Unity ve C++ hazırlanıyor…' if job!='Bus' else 'C++ iletişimi sınanıyor…'
    chart=''
    title=titles.get(job,job)
    if path.exists():
        try:
            with path.open() as f:
                g=[r for r in csv.DictReader(f) if r.get('hits') is not None]
            q=g[-1]
            if job=='Traffic':
                name=q['case']
                title=f"{traffic.split(',').index(name)+1}/10 · {titles[name]}"
                g=[r for r in g if r['case']==name]
            info=f"{q['time']} sn · {q['speed']} km/sa · {q['mode']} · {q['hits']} temas"
            if 'remaining' in q:info+=f" · GPS hedefine {q['remaining']} m"
            chart=plot(g)
        except (ValueError,IndexError,KeyError,OSError,TypeError):pass
    html=f"""<!doctype html><html lang="tr"><meta charset="utf-8"><meta http-equiv="refresh" content="5"><title>V2 · Test sürüyor</title>
<style>body{{font:18px/1.5 Segoe UI,sans-serif;color:#18344c;max-width:820px;margin:6vh auto;padding:3%;background:#f0f5f8}}progress{{width:100%;accent-color:#11745f}}section{{background:white;border-radius:12px;padding:20px;margin:20px auto}}</style>
<small>SELFDRIVINGSYSTEM V2 · GRUP {plan.index(job)+1} / {len(plan)}</small>
<progress max="{len(plan)}" value="{plan.index(job)}"></progress><h1>{escape(title)}</h1>
<section>{escape(info)}{chart}</section><small>Son örnek {datetime.datetime.now():%H:%M:%S} · Bu sayfa 5 saniyede bir yenilenir. Test sonunda rapor açılır.</small></html>"""
    (folder/'Canli.html').write_text(html,encoding='utf8')

def run(name,folder):
    folder.mkdir()
    env=os.environ.copy()
    env.update(V2_TEST_DIR=str(folder),V2_SPEED_CAP='60',PYTHONOPTIMIZE='0')
    log=folder/'unity.log'
    (folder/'scenario.txt').write_text(jobs[name],encoding='ascii')
    method='V2PlayTest.Run' if name=='Watchdog' else 'V2RouteTest.Run'
    cmd=[str(editor),'-batchmode','-executeMethod',method,'-projectPath',str(unity),'-logFile',str(log)]
    if name=='Bus': cmd=[sys.executable,'-B',str(cpp/'SmokeTest.py')]
    with (folder/'process.log').open('wb') as out:
        p=subprocess.Popen(cmd,cwd=root,env=env,stdout=out,stderr=subprocess.STDOUT,creationflags=subprocess.CREATE_NO_WINDOW)
        try:
            deadline=time.monotonic()+(300 if name=='Bus' else 600)
            while True:
                try:
                    rc=p.wait(timeout=5)
                    break
                except subprocess.TimeoutExpired:
                    if time.monotonic()>deadline:raise
                    try:live(folder.parent,name)
                    except OSError:pass
                    path=folder/('traffic.csv' if name=='Traffic' else 'drive.csv')
                    if path.exists():
                        try:
                            with path.open() as f: row=list(csv.DictReader(f))[-1]
                            print(' ',row.get('case',name),row['time'],'s',row['mode'],row['speed'],'km/h',flush=True)
                        except (IndexError,KeyError,OSError):pass
                    else:print('  Yukleniyor...',flush=True)
        except (subprocess.TimeoutExpired,KeyboardInterrupt) as ex:
            if p.poll() is None:
                subprocess.run(['taskkill','/PID',str(p.pid),'/T','/F'],capture_output=True)
                p.wait(timeout=20)
            if isinstance(ex,KeyboardInterrupt): raise
            rc=124
    (folder/'exit.txt').write_text(str(rc))
    return rc

def main():
    ap=argparse.ArgumentParser()
    ap.add_argument('cases',choices=list(jobs)+['All'],nargs='+')
    ap.add_argument('--open',action='store_true')
    args=ap.parse_args(sys.argv[1:] or ['All'])
    k=ctypes.WinDLL('kernel32',use_last_error=True)
    k.CreateMutexW.restype=ctypes.c_void_p
    gate=k.CreateMutexW(None,False,'SelfDriveTestRunner_V2')
    if not gate or ctypes.get_last_error()==183:sys.exit('Test zaten calisiyor.')
    k.OpenMutexW.restype=ctypes.c_void_p
    if k.OpenMutexW(0x100000,False,'SelfDriveGate_V2'):
        sys.exit('Once V2 Play ve C++ uygulamasini kapatin.')
    selected=list(jobs) if 'All' in args.cases else list(dict.fromkeys(args.cases))
    for path in (editor,cpp/'build/Release/yolop_arge.exe',cpp/'yolopv2.pt',unity/'Assets/Scenes/SampleScene.unity'):
        if not path.is_file():sys.exit('Dosya bulunamadi: '+str(path))
    if (unity/'Temp/UnityLockfile').exists():
        sys.exit('V2 Unity projesini kaydedip kapatin. UnityLockfile mevcut.')
    folder=root/'TestRuns'/datetime.datetime.now().strftime('%Y%m%d-%H%M%S-%f')
    folder.mkdir(parents=True)
    (folder/'plan.json').write_text(json.dumps(selected))
    print('Kayitlar:',folder,flush=True)
    for i,name in enumerate(selected,1):
        print(f'[{i}/{len(selected)}] {name} ...',flush=True)
        live(folder,name)
        if i==1 and args.open:
            try:os.startfile(folder/'Canli.html')
            except OSError:print('Canli.html dosyasini tarayicida acabilirsiniz.')
        try:rc=run(name,folder/name)
        except (KeyboardInterrupt,OSError) as exc:
            print('Durduruldu',exc)
            break
        print('  Cikis kodu',rc,flush=True)
        if rc==124 or (name=='Bus' and rc!=0):break
        if name!='Bus' and not (folder/name/'unity.log').exists():break
        if (unity/'Temp/UnityLockfile').exists():break
    from TestReport import report
    ok=report(folder)

    return 0 if ok else 1
if __name__=='__main__':sys.exit(main())



