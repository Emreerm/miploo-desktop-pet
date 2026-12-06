import sys
from PIL import Image
src=Image.open(sys.argv[1]).convert('RGBA'); W,H=src.size; px=src.load()
skip=set(int(a) for a in sys.argv[2:])
# 1) matte from magenta excess
A=[[0]*W for _ in range(H)]
for y in range(H):
    for x in range(W):
        r,g,b,_=px[x,y]; m=min(r,b)-g
        A[y][x]=0 if m>=70 else 1
# 2) despill pixels near the cut edge (3px band)
band=set()
for y in range(H):
    for x in range(W):
        if A[y][x]:
            near=False
            for dy in range(-3,4):
                for dx in range(-3,4):
                    yy,xx=y+dy,x+dx
                    if 0<=yy<H and 0<=xx<W and not A[yy][xx]: near=True;break
                if near: break
            if near: band.add((x,y))
for y in range(H):
    for x in range(W):
        r,g,b,_=px[x,y]
        if not A[y][x]: px[x,y]=(0,0,0,0); continue
        if (x,y) in band:
            ex=max(0,min(r,b)-g)
            if ex>0:
                # pull red/blue back toward the fur hue: keep red a bit above green (warm), blue below
                r2=min(r,g+max(0,r-b)+8); b2=min(b,g)
                px[x,y]=(r2,g,b2,255)
cols=[any(px[x,y][3] for y in range(H)) for x in range(W)]
runs=[];s=None
for x,c in enumerate(cols+[False]):
    if c and s is None: s=x
    if not c and s is not None:
        if x-s>20: runs.append((s,x))
        s=None
frames=[]
for i,(a,b) in enumerate(runs):
    if i+1 in skip: continue
    f=src.crop((a,0,b,H)); frames.append(f.crop(f.getbbox()))
print('frames kept',len(frames))
cw=max(f.size[0] for f in frames)+8; ch=max(f.size[1] for f in frames)+8
out=[]
for f in frames:
    c=Image.new('RGBA',(cw,ch),(0,0,0,0)); c.alpha_composite(f,((cw-f.size[0])//2,ch-4-f.size[1])); out.append(c)
tag='_'.join(map(str,sorted(skip))) or 'all'
for name,BG in(('dark',(30,32,40,255)),('light',(235,238,242,255))):
    z=Image.new('RGBA',(cw*4,ch*2),BG)
    for i,c in enumerate(out[:8]): z.alpha_composite(c,((i%4)*cw,(i//4)*ch))
    z.resize((cw*4*2,ch*2*2),Image.NEAREST).save(f'clean_{name}_{tag}.png')
g=[]
for c in out:
    b=Image.new('RGBA',(cw*2,ch*2),(235,238,242,255)); b.alpha_composite(c.resize((cw*2,ch*2),Image.NEAREST)); g.append(b.convert('P',palette=Image.ADAPTIVE))
g[0].save(f'clean_{tag}.gif',save_all=True,append_images=g[1:],duration=110,loop=0)
