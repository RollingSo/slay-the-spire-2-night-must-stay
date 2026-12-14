"""Project the Arachne model to sixteen 384px emission sprites and a transition mask."""
from pathlib import Path
import math, json, zipfile, subprocess, sys, struct
import numpy as np
from PIL import Image, ImageDraw
root = Path(__file__).resolve().parent
cli = Path(sys.argv[1]).resolve()
parts = []
# Each cell spans two model units. Local y goes down.
def line(i,x,y,u,v,w,light=False):
    parts.append(dict(name=f"Tile{i:02}_{len(parts)}",shape='cube',
      position=[2*(i%4)-3+(x+u)/2,3-2*(i//4)-(y+v)/2,0],
      rotation=[0,0,-math.degrees(math.atan2(v-y,u-x))],
      size=[math.hypot(u-x,v-y)+.004,w,.015],
      material=dict(name='Pearl' if light else 'Ice',metallic=.1,roughness=.6,color='#ffffff' if light else '#72bcff')))
def polar(a,r):return (math.cos(a)*r,math.sin(a)*r)
def arc(i,r,start,span,width,count=40,spiral=0):
    last=polar(start,r-spiral)
    for j in range(1,count+1):
        t=j/count
        end=polar(start+span*t,r-spiral*(1-t))
        w=width*(.07+.93*math.sin(t*2.76)**1.4)
        line(i,*last,*end,w)
        line(i,*last,*end,w*.32,True)
        last=end
def ray(i,a,r,s,w):
    line(i,*polar(a,r),*polar(a,s),w)
    line(i,*polar(a,r),*polar(a,s),w*.32,True)
for j in range(60):
    ray(0,j*math.pi/30,.65 if j%5==0 else .77,.84,.032 if j%5==0 else .012)
for j in range(12):
    a=j*math.pi/6
    ray(0,a,.865,.96 if j%3==0 else .902,.021)
    ray(1,a,.21+(j*13%5)*.05,.94 if j%3==0 else .59+(j*7%4)*.06,.038)
    ray(1,a+.12,.52,.65,.048)
    ray(9,a,.72,.86,.027)
for i in (0,9,10):
    for j in range(4):
        arc(i,.859,j*math.pi/2,1.56,.029 if i==0 else .066,20)
for s in [-1,1]:
    line(2,-.51,0,.58,.205*s,.07)
    line(2,.58,.205*s,.93,0,.065)
    line(2,-.54,0,-.43,.55*s,.068,True)
    line(2,-.43,.55*s,-.28,.68*s,.04)
    line(3,-.72,0,.58,.102*s,.052)
    line(3,.58,.102*s,.94,0,.04)
    line(3,.94,0,.62,.48*s,.072,True)
    line(4,-.39,0,.36,.91*s,.044,True)
    line(4,.36,.91*s,.04,.63*s,.06)
    line(4,.04,.63*s,-.06,.36*s,.055)
    line(4,-.06,.36*s,-.39,0,.088)
    line(4,.36,.91*s,.68,0,.023,True)
    line(4,-.28,0,.15,.59*s,.033,True)
    line(4,.15,.59*s,.04,.63*s,.044,True)
    line(2,-.5,0,-.22,.215*s,.055,True)
    line(2,-.22,.215*s,.01,0,.055,True)
    line(2,-.36,0,-.28,.41*s,.058)
    line(2,-.28,.41*s,-.19,.44*s,.057,True)
    line(9,.15*s,.15,.35*s,.31,.035,True)
    line(9,.15*s,-.15,.35*s,-.31,.035,True)
line(2,-.94,0,.86,0,.084,True)
line(3,-.92,0,.89,0,.043,True)
arc(5,.78,-1.28,2.59,.29,54)
arc(5,.925,-1.04,1.88,.023)
arc(6,.82,-2.28,2.36,.18,52)
arc(6,.91,-1.91,1.84,.029)
arc(7,.82,-2.1,5.30,.105,80)
arc(7,.905,-1.7,4.62,.023,64)
for j in range(3):
    arc(8,.87,j*math.tau/3,1.93,.14,32,.26)
    arc(8,.94,j*math.tau/3+.33,1.58,.023,22,.09)
for j in range(5):
    arc(11,.95,j*math.tau/5,4.6,.033,68,.81)
for j in range(7):
    ray(12,j*.91,.45,.88,.062)
for i in (13,14):
    for s in [-1,1]:
        line(i,-.93,0,.41,s*(.16 if i==13 else .39),.07)
        line(i,.41,s*(.16 if i==13 else .39),.94,0,.05,True)
    line(i,-.81,0,.78,0,.16 if i==13 else .22,True)
    line(i,.20,0,.54,0,.26 if i==13 else .51,True)
for s in (-1,1):
    line(13,-.87,.48*s,-.23,.26*s,.033,True)
    line(13,-.12,.45*s,.68,.15*s,.047)
    line(13,.125,0,.25,.72*s,.054,True)
    line(13,.25,.72*s,.28,0,.036)
    line(14,-.73,-.48*s,-.60,0,.12,True)
    line(14,-.73,-.48*s,-.88,0,.12,True)
arc(15,.72,-1.55,2.81,.23,46,.49)
line(15,-.92,0,.74,0,.036,True)
(root/'parts.json').write_text(json.dumps(parts,indent=1))
def run(*args):
    subprocess.run([cli,*args],cwd=root,check=True,stdout=subprocess.PIPE)
import tempfile
with tempfile.TemporaryDirectory(dir=root) as tmp:
    draft=Path(tmp)/'regalia.json'
    run("project","create","--name","Duchess - Midnight Regalia","--file",draft)
    run("part","add","--file",draft,"--from","parts.json")
    run("project","save","--file",draft,"--output","regalia.arcd","--replace")
    draft.replace(root/'regalia.json')
with zipfile.ZipFile(root/'regalia.arcd') as z:
    data=z.read(next(i for i in z.namelist() if i.endswith('.glb')))
size=struct.unpack_from('<I',data,12)[0]
g=json.loads(data[20:20+size])
blob=data[28+size:]
def points(k):
    a=g['accessors'][k]
    v=g['bufferViews'][a['bufferView']]
    return np.ndarray((a['count'],3),'<f',buffer=blob,offset=v.get('byteOffset',0)+a.get('byteOffset',0),strides=(v.get('byteStride',12),4))
n=4608
im=Image.new('L',(n,n))
draw=ImageDraw.Draw(im)
for node in g['nodes']:
    if 'mesh' not in node: continue
    for prim in g['meshes'][node['mesh']]['primitives']:
        p=points(prim['attributes']['POSITION']).astype(float)
        if 'matrix' in node:
            m=np.array(node['matrix']).reshape(4,4).T
            p=p@m[:3,:3].T+m[:3,3]
        else:
            p*=node.get('scale',[1]*3)
            x,y,z,w=node.get('rotation',[0,0,0,1])
            q=np.array([x,y,z])
            p+=2*np.cross(q,np.cross(q,p)+w*p)
            p+=node.get('translation',[0]*3)
        xy=p[:,:2]*[n/8,-n/8]+n/2
        a=g['accessors'][prim['indices']]
        v=g['bufferViews'][a['bufferView']]
        idx=np.frombuffer(blob,{5121:'u1',5123:'<u2',5125:'<u4'}[a['componentType']],a['count'],v.get('byteOffset',0)+a.get('byteOffset',0))
        ink=115 if 'Ice' in g['materials'][prim['material']].get('name','') else 255
        for face in xy[idx].reshape(-1,3,2):
            draw.polygon(list(map(tuple,face)),fill=ink)

from PIL import ImageFilter,ImageChops
print(len(parts),im.getbbox())
# Offline radiance and bloom from the projected geometry
mask=im.resize((1536,1536),Image.Resampling.LANCZOS)
mask.crop((0,0,384,384)).save(root/'transition.png')
bloom=mask.filter(ImageFilter.GaussianBlur(4))
halo=mask.filter(ImageFilter.GaussianBlur(11))
alpha=ImageChops.add(ImageChops.add(mask.point(lambda a:min(255,a*1.9)),bloom),halo)
pixels=np.asarray(mask,dtype=float)/255
rgb=np.stack([42+213*pixels,110+145*pixels,210+45*pixels],axis=-1)
atlas=Image.fromarray(np.dstack((rgb,np.array(alpha))).astype('uint8'))
# Pack the two rotating blade bands and shards together for multi-target hits.
def tinted(i,color,scale,angle):
    x,y=i%4*384,i//4*384
    data=np.asarray(atlas.crop((x,y,x+384,y+384)),dtype=float)
    data[:,:,:3]*=np.asarray(color)/255
    layer=Image.fromarray(data.astype('uint8'))
    n=round(384*scale)
    out=Image.new('RGBA',(384,384))
    out.paste(layer.resize((n,n),Image.Resampling.LANCZOS),((384-n)//2,)*2)
    return out.rotate(angle,Image.Resampling.BICUBIC)
result=tinted(8,(255,208,107),1,0)
result.alpha_composite(tinted(8,(93,255,225),.86,14))
result.alpha_composite(tinted(12,(255,235,180),.9,0))
atlas.paste(result,(0,1152))
atlas.save(root/'regalia.png')
