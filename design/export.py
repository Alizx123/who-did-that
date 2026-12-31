"""Renders identity.html with Edge into design/images and builds app.ico."""
import subprocess, tempfile, pathlib, concurrent.futures as cf
from PIL import Image, ImageChops
here = pathlib.Path(__file__).resolve().parent; out = here/'images'; out.mkdir(exist_ok=True)
edge = r'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe'
def shot(tag, h, name, clear=False):
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as t:
        subprocess.run([edge,'--headless=new','--disable-gpu','--hide-scrollbars',f'--user-data-dir={t}',f'--window-size=1360,{h}','--virtual-time-budget=8000',*(['--default-background-color=00000000'] if clear else []),f'--screenshot={out/name}',(here/'identity.html').as_uri()+'#'+tag],timeout=50,capture_output=True)
    im = Image.open(out/name)
    if not clear:
        bg = Image.new('RGB', im.size, im.convert('RGB').getpixel((2, im.height-2)))
        box = ImageChops.difference(im.convert('RGB'), bg).getbbox(); im.crop((0,0,im.width,min(im.height,box[3]+50))).save(out/name)
jobs=[('b1',800,'1-icon.png'),('b2',1300,'2-setup.png'),('b3',800,'3-windows.png'),('b4',1100,'4-app.png'),('b5',800,'5-colors.png'),('sheet',300,'_sheet.png',True),('tray',300,'_tray.png',True)]
with cf.ThreadPoolExecutor(3) as p: list(p.map(lambda j: shot(*j), jobs))
sheet=Image.open(out/'_sheet.png').convert('RGBA'); x=0; ims=[]
for s in (256,128,64,48,32,24,16): ims.append(sheet.crop((x,0,x+s,s))); x+=s
ims[0].save(here/'app.ico',sizes=[i.size for i in ims],append_images=ims[1:]); ims[0].save(here/'app-256.png'); (out/'_sheet.png').unlink()
sheet=Image.open(out/'_tray.png').convert('RGBA'); x=0; (here/'tray').mkdir(exist_ok=True)
for bar in ('dark','light'):
    for k in ('off','on','pause'):
        ims=[]
        for s in (16,20,24,32,48): ims.append(sheet.crop((x,0,x+s,s))); x+=s
        ims[-1].save(here/'tray'/f'{k}-{bar}.ico',sizes=[i.size for i in ims],append_images=ims[:-1])
sheet.crop((0,0,840,48)).save(out/'_tray.png')
print(sorted(Image.open(here/'app.ico').info['sizes']), [f.name for f in out.iterdir()])
