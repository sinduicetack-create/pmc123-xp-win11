# DSM score -> type 0 MIDI -> GeneralUser GS -> MP3. Source audio is never overwritten.
import sys, pathlib as pl, wave, struct as st, subprocess as sp, hashlib
import numpy as np
import lameenc, mido
game = pl.Path(sys.argv[1])
output = pl.Path(sys.argv[2])
lab = pl.Path.cwd()
def parse(i):
 b=(game/f'G{i:02}.wav').read_bytes(); assert b[:4]==b'RIFF' and b[8:12]==b'DSMF'
 data=[]; samples=[None]; p=12
 while p+8<=len(b):
  t,n=st.unpack_from('<4sI',b,p); a=b[p+8:p+8+n]; p+=8+n; assert len(a)==n
  if t==b'SONG':h=a
  elif t==b'INST':
   f,flags,v,ln,start,end,ptr,hz,name=st.unpack_from('<13sHBIIIII28s',a)
   samples.append(dict(name=name.split(b'\0')[0].decode('cp437'),vol=v,ln=ln,loop=flags&1,rate=hz,flags=flags,raw=a[64:]))
  elif t==b'PATT':
   rows=[[] for _ in range(64)]
   pos=2; row=0
   while pos<len(a) and row<64:
    flag=a[pos];pos+=1
    if not flag:row+=1;continue
    x=[flag&15]
    for f in (128,64,32,16):
     if flag&f:
      if f==16:x.append(tuple(a[pos:pos+2]));pos+=2
      else:x.append(a[pos]);pos+=1
     else:x.append(None)
    rows[row].append(x)
   data.append(rows)
 assert len(h)==192 and len(data)==st.unpack_from('<H',h,40)[0]
 norders=st.unpack_from('<H',h,36)[0]
 return h,list(h[64:64+norders]),samples,data

RATE=44100
WINDOW=18.0
GM=[
 ('pizzicato',45),('string ensemble',48),('synth string',50),('power ensemble',48),('violin',40),('cello',42),('voice ooh',53),('synth voices',54),('choir',52),('fingered',33),('slap bass',36),('fretless',35),('acoustic bass',32),('bass grand',0),('grand piano',0),('acoustic piano',0),('electric piano',4),('harpsichord',6),('vibes',11),('xylophone',13),('organ mallet',12),('elec organ',16),('dream bells',14),('fantasia bell',88),('flute',73),('clarinet',71),('jazz guitar',26),('solo guitar',27),('vibrato solo',80),('acoustic guitar',24),('trombone',57),('synth brass',62),('trumpet',56),('atmosphere',99),('afterthought',88),('chiff',83),('pulse',80)]
DRUM=[('bass drum',36),('snare',38),('closed hihat',42),('open hihat',46),('low tom',45),('mid tom',47),('high tom',50),('cymbal',49),('claves',75),('eltom',47)]
def midi(n, out, pitch_shift=0):
 h,orders,samples,pats=parse(n)
 speed,bpm=h[46],h[47]
 lanes=[i for i in range(16) if i!=9]
 E=[]; used={}; state=[{'i':0,'p':None,'v':0,'note':None,'t':0,'pan':None} for i in lanes]
 def ev(t,typ,**kw):
  msg=mido.Message(typ,**kw); E.append((round(t*960),len(E),msg))
 def off(q,t):
  current=q['note']
  if current:
   ch,n,_,_=current; ev(t,'note_off',channel=ch,note=n,velocity=0);q['note']=None
 def program(idx):
  name=samples[idx]['name'].lower()
  for token,k in DRUM:
   if token in name:return ('perc',k)
  for token,k in GM:
   if token in name:return ('gm',k)
  used[(idx,name,'fallback')]=0
  return ('gm',0)
 def start(idx, pitch, volume, tr, t, pan, is_retrigger=True):
  kind,prg=program(idx); q=state[tr]; ch=lanes[tr] if kind=='gm' else 9
  if kind=='gm':
   if q['p']!=prg:ev(t,'program_change',channel=ch,program=prg);q['p']=prg;ev(t,'control_change',channel=ch,control=11,value=127)
   if q['pan']!=pan:ev(t,'control_change',channel=ch,control=10,value=pan);q['pan']=pan
   note=pitch
  else: note=prg
  vol=max(1,min(112,round(100*(volume/64)**.65)))
  ev(t,'note_on',channel=ch,note=note,velocity=vol)
  used[(idx,samples[idx]['name'],kind)]=prg
  q['note']=(ch,note,idx,pitch)
  q['t']=t
 t=.04; oi=0; row=0
 pans=[int(max(12,min(115,p))) if p<=128 else 64 for p in h[48:64]]
 while oi<len(orders) and t<WINDOW+.04:
  pi=orders[oi]
  if pi>=len(pats):oi+=1;row=0;continue
  jump=None;br=None
  for tr,note,idx,vol,fx in pats[pi][row]:
   if tr>=len(state):continue
   q=state[tr]
   cmd,arg=fx or (None,0)
   if idx:
    if idx>=len(samples):continue
    q['i']=idx;q['v']=samples[idx]['vol']
   if vol is not None:q['v']=vol
   if cmd==12:q['v']=min(64,arg)
   if cmd==8:pans[tr]=max(12,min(115,arg)); ev(t,'control_change',channel=lanes[tr],control=10,value=pans[tr]);q['pan']=pans[tr]
   if cmd==15 and arg:
    if arg<=31:speed=arg
    else:bpm=arg
   if cmd==11:jump=arg
   if cmd==13:br=min(63,(arg>>4)*10+(arg&15))
   if (note or cmd==12 or vol is not None) and not q['v']:off(q,t);continue
   if note and note>108:off(q,t);continue
   if note and q['i'] and samples[q['i']]['ln']:
    pitch=max(0,min(127,note+23+pitch_shift))
    if cmd==3 and q['note'] and q['note'][0]!=9:
     # Tracker slides are not copied as an authentic MIDI controller.
     # Keep the destination pitch.
     pass
    off(q,t); start(q['i'],pitch,q['v'],tr,t,pans[tr])
   elif cmd==12 and q['note'] and q['note'][0]!=9:
    # Tracker's instantaneous volume effects are kept as MIDI expression.
    ev(t,'control_change',channel=lanes[tr],control=11,value=min(127, max(30,int(q['v']*2))))
  t+=speed*2.5/bpm
  row+=1
  if jump is not None or br is not None or row==64:
   oi=jump if jump is not None else oi+1;row=br or 0
 for q in state:off(q,min(t,WINDOW+.04))
 tr=mido.MidiTrack(); tr.append(mido.MetaMessage('set_tempo',tempo=500000,time=0))
 last=0
 for tick,_,msg in sorted(E,key=lambda a:a[:2]): tr.append(msg.copy(time=tick-last));last=tick
 tr.append(mido.MetaMessage('end_of_track',time=max(0,round((WINDOW+.45)*960)-last)))
 mf=mido.MidiFile(type=0,ticks_per_beat=480);mf.tracks.append(tr);mf.save(out)
def gs(source,wout):
 exe=next(lab.glob('fluid/**/fluidsynth.exe')); sf=lab/'GeneralUser-GS.sf2'
 args=[str(exe),'-ni','-r',str(RATE),'-F',wout.name,'-o','synth.gain=0.45','-o','synth.reverb.active=0','-o','synth.chorus.active=0',sf.name,source.name]
 sp.run(args,check=True,capture_output=True)
 with wave.open(wout.name) as f:
  assert (f.getframerate(),f.getnchannels(),f.getsampwidth())==(RATE,2,2)
  v=np.frombuffer(f.readframes(round(WINDOW*RATE)),dtype='<i2').astype(float).reshape(-1,2)/32768.
 return v

GM=[('big organ',19),('pipe organ',19),('percussive organ',17),('celesta',8),('chiff pad',83),('chorused pulse',80),('epiano',4),('ice rain',96),('marimba',12),('nylon guitar',24),('orch hit',55),('oscar',81),('piccolo',72),('recorder',74),('synth bass',38),('tuba',58),('sea',122)]+GM
DRUM=[('electric tom',47)]+DRUM

def normalize(a,target):
 power=np.sqrt(np.mean(np.square(a)))
 peak=np.max(np.abs(a))
 if power<.0004: raise RuntimeError('silent rendition')
 a=a*min(target/power,.84/peak)
 f=int(.12*RATE)
 a[-f:]*=np.linspace(1,0,f)[:,None]
 assert np.isfinite(a).all()
 return (a*32767).astype('<i2')

def sequence_duration(track):
 h,orders,samples,pats=parse(track)
 speed,bpm=h[46],h[47]; oi=0; row=0; t=0; seen=set()
 while oi<len(orders):
  if (oi,row,speed,bpm) in seen:break
  seen.add((oi,row,speed,bpm))
  pi=orders[oi]
  if pi>=len(pats):oi+=1;row=0;continue
  jump=None;br=None
  for ch,n,j,v,eff in pats[pi][row]:
   k,n=eff if eff else (-1,0)
   if k==15 and n:
    if n<=31:speed=n
    else:bpm=n
   if k==11:jump=n
   if k==13:br=min(63,(n>>4)*10+(n&15))
  t+=speed*2.5/bpm
  row+=1
  if jump is not None or br is not None or row==64:
   oi=jump if jump is not None else oi+1;row=br or 0
 return t


def tag_frame(name, payload):
 return name.encode('ascii')+st.pack('>Ixx',len(payload))+payload

def id3(n,cover):
 fields={'TIT2':f'曲目 G{n:02}','TRCK':f'{n}/31','TALB':'美少女夢工場 2 · 精訊黃金版 MIDI 重演',
         'TXXX':'音色與來源\x00A · GeneralUser GS 2.0.3 · FluidSynth 2.6.4 · 原版 DSM 曲譜重建'}
 frames=b''.join(tag_frame(k,b'\x01'+v.encode('utf-16')) for k,v in fields.items())
 frames+=tag_frame('APIC',b'\x00image/jpeg\x00\x03\x00'+cover)
 return b'ID3\x03\x00\x00'+bytes((len(frames)>>shift)&127 for shift in (21,14,7,0))+frames

def encode(n):
 global WINDOW
 with wave.open(str(game/f'G{n:02}.wav')) as src:
  assert src.getsampwidth()==1
  expected=round(src.getnframes()*RATE/src.getframerate())
  b=(np.frombuffer(src.readframes(src.getnframes()),dtype=np.uint8).astype(float)-128)/128
 target=min(.115,max(.07,np.sqrt(np.mean(b*b))*.70))
 WINDOW=round(sequence_duration(n+31)+.10,3)
 assert 3<WINDOW<500
 mid=pl.Path('score.mid')
 raw=pl.Path('render.wav')
 midi(n+31,mid)
 source=normalize(gs(mid,raw),target)
 raw.unlink()
 mid.unlink()
 assert len(source)==round(WINDOW*RATE)
 codec=lameenc.Encoder()
 codec.set_in_sample_rate(RATE)
 codec.set_channels(2)
 codec.set_bit_rate(320)
 codec.set_quality(2)
 remaining=expected
 dst=output/f'G{n:02}.mp3'
 with dst.open('wb') as f:
  f.write(id3(n,pl.Path('cover.jpg').read_bytes()))
  while remaining>0:
   size=min(len(source),remaining)
   part=source[:size].copy()
   if remaining!=expected:
    ramp=min(size,int(RATE*.018))
    part[:ramp]=(part[:ramp]*np.linspace(0,1,ramp)[:,None]).astype('<i2')
   if size==remaining:
    ramp=min(size,int(RATE*.10))
    part[-ramp:]=(part[-ramp:]*np.linspace(1,0,ramp)[:,None]).astype('<i2')
   for j in range(0,size,65536):
    f.write(codec.encode(part[j:j+65536].tobytes()))
   remaining-=size
  f.write(codec.flush())
 data=dst.read_bytes()
 pos=len(id3(n,pl.Path('cover.jpg').read_bytes()))
 frames=0
 while pos+4<=len(data):
  assert data[pos:pos+2]==b'\xff\xfb' and data[pos+2]&0xfc==0xe0,'Expected 320k MPEG-1 Layer III'
  pos+=1044+((data[pos+2]>>1)&1)
  frames+=1
 assert pos==len(data) and abs(frames*1152-expected)<3456
 print(dst.name,hashlib.sha256(data).hexdigest(),flush=True)

for number in range(1,32):
 encode(number)
