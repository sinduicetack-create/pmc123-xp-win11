from pathlib import Path
from mutagen.mp3 import MP3
from PIL import Image
import hashlib,io,sys,wave
game=Path(sys.argv[1])/'PM2WIN'
d=game/'BgmProfiles/A'
covers=set()
duration=0
for i in range(1,32):
 p=d/f'G{i:02}.mp3'
 m=MP3(p)
 assert m.tags.version==(2,3,0)
 for tag in ['TIT2','TALB','TRCK','TXXX']:
  assert m.tags.getall(tag)[0].encoding==1,tag
 assert str(m.tags['TIT2'])==f'曲目 G{i:02}'
 assert str(m.tags['TRCK'])==f'{i}/31'
 ap=m.tags.getall('APIC')[0]
 assert ap.type==3 and ap.mime=='image/jpeg'
 Image.open(io.BytesIO(ap.data)).verify()
 covers.add(hashlib.sha256(ap.data).hexdigest())
 assert m.info.bitrate==320000 and m.info.sample_rate==44100 and m.info.channels==2
 with wave.open(str(game/'Bgm'/f'G{i:02}.wav')) as w: expected=w.getnframes()/w.getframerate()
 assert abs(m.info.length-expected)<.1
 duration+=expected
 print(i,m.info.bitrate,m.info.length,flush=True)
assert len(covers)==1
print('total',duration)
