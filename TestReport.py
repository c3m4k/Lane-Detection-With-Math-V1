"""Read only fresh evidence from one test run."""
import csv, json, math, re, sys
from pathlib import Path
from html import escape
from TamTest import traffic
targets={'East':('East P2',75.15,112.7),'Market':('Market P2',-16.788,83.97),'North':('North P1',-34.883,112.7),
         'ParkFree':('P1',60,-5.4),'ParkSecond':('P2',80,-5.4)}
titles={'Bus':'C++ ve paylaşımlı bellek','Watchdog':'Bağlantı kesilmesi','Stationary':'Duran araç','StopGo':'Dur ve yeniden kalk','HardBrake':'Öndeki aracın ani freni','Follow':'Hareketli aracı takip','CutIn':'Şeride giren araç','Adjacent':'Yan şeritteki araç','ParkFree':'İlk boş cep','ParkSecond':'İkinci boş cep','ParkFull':'Tüm cepler dolu','ParkBlocked':'Manevra sırasında engel','Straight':'320 m düz yol','City':'Kavşaklar ve GPS hedefi','Market':'Market','East':'Doğu','North':'Kuzey'}
def read(p):return p.read_text(encoding='utf-8-sig',errors='replace') if p.exists() else ''
def assess(name,g):
    q=g[-1]
    modes={p['mode'] for p in g}
    v=float(q['speed'])
    x=float(q['x'])
    peak=max(float(p['speed']) for p in g)
    gap=min(float(p['gap']) for p in g)
    hit=max(int(p['hits']) for p in g)
    trig=any(p.get('trigger')=='True' for p in g)
    stop=v<0.5
    info=f"{q['time']} sn · {peak:.1f} km/sa azami · {hit} temas · {q['mode']}"
    checks={'temassız sürüş':hit==0,'hareket':peak>3,'hız ≤ 62':peak<=62}
    if 'ack' in q:
        checks.update({'C++ yanıtı':int(q['ack'])>30,'güncel komut':q['stale']=='0','durma':stop})
        if name!='Straight':
            checks['LiDAR dönüşü']=any(int(p['returns'])>0 for p in g)
    if name in targets:
        bay,a,b=targets[name]
        err=math.hypot(x-a,float(q['z'])-b)
        checks.update({bay:q['bay']==bay,'park tamamlandı':stop and q['mode']=='Parked' and 'Parking' in modes,'merkez ≤ 0,5 m':err<=.5,'açı ±5°':abs(float(q['yaw'])-90)<=5})
        if name in ('East','Market'):checks['dolu cep görüldü']=any(int(p['occupied'])>0 for p in g)
        info+=f" · {q['bay']} · sapma {err:.2f} m"
    elif name in ('Straight','City'):
        rem=float(q['remaining'])
        err=max(float(p['error']) for p in g)
        checks.update({'hedef < 2 m':rem<2,'rota takibi':err<(1 if name=='Straight' else 3),'fren':float(q['brake'])>0})
        if name=='Straight':
            checks['60 km/sa yakınında seyir']=sum(58<=float(p['speed'])<=62 for p in g)>=10
        else:
            checks['virajda hız düşürme']=any(abs(float(p['steer']))>10 and 0<float(p['target'])<25 and float(p['remaining'])>10 for p in g)
        info+=f' · kalan {rem:.2f} m · en büyük sapma {err:.2f} m'
    elif name=='ParkFull':
        checks['park etmeden geç ve dur']=x>135 and stop and q['bay']=='-' and 'Parking' not in modes
    elif name=='ParkBlocked':
        checks['engelde dur']=stop and q['mode']=='Parking blocked' and 47<=x<56
    elif name=='Adjacent':
        checks['gereksiz fren olmadan geç']=x>72 and peak>40 and not modes.intersection({'AEB','Stopped','Following'})
    else:
        info+=f' · en yakın {gap:.2f} m'
        checks['mesafe ve takip']=1<gap<40 and 'Following' in modes
        if name in ('StopGo','CutIn','HardBrake'):checks['olay tetiklendi']=trig
        if name in ('Stationary','HardBrake'):
            checks['önünde dur']=stop and q['mode']=='Stopped' and 1<float(q['gap'])<7
        if name=='StopGo':checks['tekrar kalk']='Stopped' in modes and x>65 and v>5
        if name=='CutIn':checks['acil fren ve takip']='AEB' in modes and x>104 and v<18 and any(float(p['brake'])>0 and p['trigger']=='True' for p in g)
        if name=='Follow':checks['takip hızına ulaş']=x>105 and abs(v-21.6)<5
    return info,checks

def plot(g):
    end=max(.01,float(g[-1]['time']))
    out='<svg style="width:100%;display:block" viewBox="0 0 720 155" aria-label="Hız grafiği">'
    for v in [0,30,60]:
        y=133-v*2
        out+=f'<path d="M30 {y}H705" stroke="#d8e0e7"/><text x="4" y="{y+4}" font-size="12">{v}</text>'
    for key,color in [('applied','#7757bc'),('speed','#007665')]:
        pts=' '.join(f"{30+675*float(p['time'])/end:.1f},{133-2*float(p[key]):.1f}" for p in g)
        out+=f'<polyline points="{pts}" fill="none" stroke="{color}" stroke-width="2"/>'
    return out+f'<text x="30" y="151" font-size="12">0 sn</text><text x="705" text-anchor="end" y="151" font-size="12">{end:g} sn</text></svg><small>Hız (km/sa) · <b style="color:#007665">Ölçülen</b> · <b style="color:#7757bc">Uygulanan hedef</b></small><br>'

def report(folder):
    rows=[]
    charts={}
    for job in json.loads(read(folder/'plan.json')):
        d=folder/job
        rc=read(d/'exit.txt').strip()
        bus=job=='Bus'
        log='process.log' if bus else 'unity.log'
        txt=read(d/log)
        file='traffic.csv' if job=='Traffic' else 'drive.csv'
        data=list(csv.DictReader(read(d/file).splitlines()))
        for name in (traffic.split(',') if job=='Traffic' else [job]):
            info=''
            checks={'çıkış kodu 0':rc=='0'}
            if not bus:checks['Unity sonucu']=bool(re.search(r'^V2_RESULT=0 ',txt,re.M))
            try:
                if bus:
                    info='1001, 1, 1000 ve 0 GPS noktası · 4 yanıt ve sıfır hız komutu'
                    checks['GPS sınırları']=re.findall(r'frame \d+ points (\d+) ',txt)==['1001','1','1000','0']
                elif job=='Watchdog':
                    info='Hareket halinde bağlantı kesildiğinde motor torku sıfır ve fren etkin'
                    checks['30 yanıt']=bool(re.search(r'V2_RESULT=0 replies=30\b',txt))
                else:
                    g=[p for p in data if p.get('case',name)==name]
                    info,tests=assess(name,g)
                    checks.update(tests)
                    charts[name]=plot(g)
                    if job=='Traffic':checks['senaryo tamamlandı']=f'CASE {name} ' in txt
            except (IndexError,ValueError,KeyError,TypeError) as exc:
                checks['geçerli ölçüm']=False
                info='Ölçüm eksik veya okunamadı'
            result=('GEÇTİ' if all(checks.values()) else 'KALDI') if rc else 'EKSİK'
            if not rc or rc!='0':info=f'Çıkış kodu {rc or "yok"}'
            rows.append((job,name,result,info,checks,log,file if data else ''))
            print({'GEÇTİ':'PASS','KALDI':'FAIL','EKSİK':'MISSING'}[result],name,','.join(k for k,v in checks.items() if not v))
    count=sum(r[2]=='GEÇTİ' for r in rows)
    content=f"""<!DOCTYPE html><html lang="tr"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>V2 | Sistem testi</title><style>body{{font:16px/1.5 Segoe UI,sans-serif;background:#f1f4f7;color:#172e41;margin:40px auto;max-width:980px;padding:0 4%}}article{{display:grid;grid-template-columns:85px auto;gap:12px;background:white;margin:8px 0;padding:15px;border-radius:9px}}h1{{font-size:32px;margin:5px 0}}small,summary{{color:#4e657a}}a{{color:#005c80}}summary{{cursor:pointer}}.ok{{color:#007156}}.fail{{color:#b63219}}h2{{font-size:19px;margin-top:28px}}</style>
<body><small>SELFDRIVINGSYSTEM V2 · {folder.name}</small><h1>{count} / {len(rows)} test geçti</h1>
<p>Her satırda ölçümleri, kabul koşullarını ve ham kayıtları açabilirsin. Temas sayısı ana aracın gövdesine aittir.</p>"""
    for job,name,status,info,tests,log,file in rows:
        if name in ('Bus','Watchdog','Stationary','ParkFree','Straight','Market','North','East','City'):
            section={'Bus':'İletişim','Watchdog':'Güvenli duruş','Stationary':'Trafik','ParkFree':'Park pisti','Straight':'Hız ve fren','Market':'Şehir'}.get(name)
            if section:content+=f'<h2>{section}</h2>'
        content+=f'<article><b class="{"ok" if status=="GEÇTİ" else "fail"}">{status}</b><div><strong>{titles[name]}</strong> · {name}<br>{escape(info)}'
        if status=='KALDI':content+='<br><b class="fail">'+escape(', '.join(k for k,v in tests.items() if not v))+'</b>'
        content+='<details><summary>Kontroller ve kayıtlar</summary>'
        content+=charts.get(name,"")
        for k,v in tests.items():content+=('✓ ' if v else '✗ ')+escape(k)+'<br>'
        for f in [log,file,'route.csv','city.png']:
            if f and (folder/job/f).is_file():content+=f'<a href="{job}/{f}">{f}</a> &nbsp; '
        content+='</details></div></article>'
    content+='<p>Unity simülasyon sonuçlarıdır. Kamera sınıflandırma doğruluğu, gerçek sensör hataları ve diğer araçların kendi aralarındaki temaslar ölçülmez.</p></body></html>'
    (folder/'Rapor.html').write_text(content,encoding='utf8')
    (folder/'results.json').write_text(json.dumps(rows,ensure_ascii=False,indent=2),encoding='utf8')
    print(folder/'Rapor.html')
    if (folder/'Canli.html').exists():
        (folder/'Canli.html').write_text('<meta http-equiv="refresh" content="0;url=Rapor.html"><a href="Rapor.html">Rapor</a>',encoding='utf8')
    return count==len(rows) and count>0
if __name__=='__main__':sys.exit(0 if report(Path(sys.argv[1])) else 1)

