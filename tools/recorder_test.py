"""Runs the recorder for about 25 seconds next to Troublemaker and a temporary scheduled task, then scores what it wrote.
Needs the published recorder in app/ and a built Troublemaker. Small windows will take the focus for a moment."""
import datetime as dt, json, pathlib, sqlite3, subprocess, tempfile, time
root = pathlib.Path(__file__).resolve().parents[1]
rec = root/'app'/'WhoDidThatRecorder.exe'; trouble = root/'tools/Troublemaker/bin/Debug/net10.0-windows/Troublemaker.exe'
quiet = dict(creationflags=subprocess.CREATE_NO_WINDOW, capture_output=True, text=True)
d = pathlib.Path(tempfile.mkdtemp(prefix='wdt-')); truth = d/'truth.jsonl'; bat = d/'nightly sync.bat'
bat.write_text('@ping -n 1 -w 700 192.0.2.1 >nul\n')
p = subprocess.Popen([rec, '--data', d]); time.sleep(3)
try:
    subprocess.run([trouble, 'steal', '6', truth]); subprocess.run([trouble, 'flash', '6', truth])
    subprocess.run(['schtasks','/create','/f','/tn','WhoDidThatTest','/sc','once','/st','23:59','/tr',f'"{bat}"'], check=True, **quiet)
    try: subprocess.run(['schtasks','/run','/tn','WhoDidThatTest'], check=True, **quiet); time.sleep(4)
    finally: subprocess.run(['schtasks','/delete','/f','/tn','WhoDidThatTest'], **quiet)
finally: subprocess.run([rec, '--data', d, '--stop']); p.wait(10)
def when(s): return dt.datetime.strptime((s.rstrip('Z')+('' if '.' in s else '.0'))[:26], '%Y-%m-%dT%H:%M:%S.%f')
db = sqlite3.connect(d/'history.db')
rows = [(when(r[0]), *r[1:]) for r in db.execute("SELECT time,kind,app,startedBy,task,script FROM incidents WHERE kind IN ('Steal','Flash')")]
used = set(); score = {}
for t in map(json.loads, truth.read_text().splitlines()):
    if not t['Worked']: continue
    at = when(t['Time']); want = ('Steal','Troublemaker') if t['Kind']=='steal' else ('Flash','cmd')
    hit = next((i for i, r in enumerate(rows) if i not in used and r[1:3]==want and abs((r[0]-at).total_seconds())<1.5), None)
    s = score.setdefault(t['Kind'], [0,0]); s[1] += 1
    if hit is not None: used.add(hit); s[0] += 1
print('caught with the right name:', score)
task = [r for r in rows if r[4]=='\\WhoDidThatTest' and (r[5] or '').endswith('nightly sync.bat')]
print('scheduled task and script named:', bool(task))
for i, r in enumerate(rows):
    if i not in used and r not in task: print('  extra:', r)
print('errors:', db.execute('SELECT place,type FROM errors').fetchall(), ' run:', db.execute('SELECT awake,cpu,peak,ended FROM runs').fetchall()); db.close()
