"""Fills a folder with a made-up history, for pictures and for trying the window: python tools/demo_history.py <folder>"""
import datetime as dt, pathlib, re, sqlite3, sys
root = pathlib.Path(__file__).resolve().parents[1]; d = pathlib.Path(sys.argv[1]); d.mkdir(parents=True, exist_ok=True)
for f in ('history.db', 'settings.json'): (d/f).unlink(missing_ok=True)
db = sqlite3.connect(d/'history.db'); db.executescript(re.search(r'Do\("""(.*?)"""', (root/'src/Core/Store.cs').read_text('utf-8'), re.S)[1])
now = dt.datetime.now(dt.timezone.utc)
def add(hours, kind, app, path=None, by=None, task=None, script=None, victim=None, full=0, sure='Sure', why='', lasted=None):
    t = (now - dt.timedelta(hours=hours)).strftime('%Y-%m-%dT%H:%M:%S.%f') + '0Z'
    db.execute('INSERT INTO incidents(time,kind,app,path,startedBy,task,script,victim,fullscreen,confidence,why,lasted) VALUES(?,?,?,?,?,?,?,?,?,?,?,?)', (t,kind,app,path,by,task,script,victim,full,sure,why,lasted))
over, idle, typing, click = 'came over a full-screen window without a switch', 'nobody touched the mouse or keyboard', 'came up while typing or moving the mouse, without a switch', 'a click or Enter just before may have opened it'
for h in (.2, 20, 45, 70, 71, 95, 120, 140): add(h, 'Steal', 'Updater', None, 'svchost', r'\Updater\Daily check', None, 'Blur', 1, 'Sure', over)
for h in (.7, 30, 60, 90): add(h, 'Flash', 'cmd', r'C:\Windows\System32\cmd.exe', 'svchost', r'\Backup\Nightly', r'C:\Tools\nightly sync.bat', 'chrome', 0, 'Sure', 'console window', .4)
for h in (26, 50): add(h, 'Steal', 'Launcher', None, 'explorer', None, None, 'chrome', 0, 'Likely', typing)
add(1.1, 'Steal', 'Chat', None, 'explorer', None, None, 'notepad', 0, 'None', click); add(33, 'Steal', 'Chat', None, 'explorer', None, None, 'notepad', 0, 'Sure', idle)
add(16, 'Wake', None, why='power button'); add(40, 'Wake', 'AMD USB 3.10 eXtensible Host Controller - 1.10 (Microsoft)', why='device'); add(64, 'Wake', None, sure='None', why='not recorded by Windows')
db.commit(); db.close()
