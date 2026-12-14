"""Project the Arachne model to two animated motifs."""
from pathlib import Path
import math, json, zipfile, subprocess, sys, struct
import numpy as np
from PIL import Image, ImageDraw
root = Path(__file__).resolve().parent
cli = Path(sys.argv[1]).resolve()
parts = []
from math import pi,sin,cos,tau
from cmath import rect
from PIL import ImageFilter
from collections import defaultdict
# A continuous enamel ribbon with its outer edge in moonlight.
colors={'Ink':'#243d89','Ultramarine':'#385ac6','Azure':'#389bfa','Frost':'#92f8ff',
        'Pearl':'#fffbdd','Gold':'#ffad42','Honey':'#ffe58c','Aqua':'#38e2ce',
        'Lagoon':'#096998','Iris':'#795bd4','White':'#ffffff'}
paths=[]
def path(name,pts,widths,metal):
    indices=[]
    for a,b in zip(pts,pts[1:]):
        v=b-a
        c=(a+b)/2
        if abs(v)<1.e-6:raise ValueError(name)
        indices.append(len(parts))
        parts.append(dict(name=f'{name}_{len(parts)}',shape='cube',
            position=[c.real+offset,-c.imag,0],rotation=[0,0,-math.degrees(math.atan2(v.imag,v.real))],
            size=[abs(v),max(.002,(widths[len(indices)-1]+widths[len(indices)])/2),.008],
            material=dict(name=metal,metallic=.12,roughness=.62,color=colors[metal])))
    paths.append((offset,indices,widths,metal))
def stroke(name,fn,w,col,n=38):
    path(name,[fn(j/n) for j in range(n+1)],[w(j/n) for j in range(n+1)],col)
def glint(c,a,r,col):
    for j in range(2):
        v=rect(r*(1 if j==0 else .62),a+j*pi/2)
        path('Facet',[c-v,c-v*.19,c,c+v*.19,c+v],[0,.12*r,.41*r,.12*r,0],col)
def lozenge(c,a,r,col):
    v=rect(r,a)
    path('Inlay',[c-v,c,c+v],[0,r*.71,0],col)
def fleck(a,r,l,col):lozenge(rect(r,a),a+.31,l,col)
offset=-1.1
for j in range(5):
    phase=j*tau/5
    def wave(t,d=0):
        return rect(.146+.787*t+d,phase+4.47*t+.09*sin(t*tau))
    def env(t):return sin(pi*t)**.83*(.27+.94*t)
    stroke('Undertow',lambda t:wave(t,-.013*env(t)),lambda t:.055*env(t),'Ink',76)
    stroke('Silk',lambda t:wave(t,-.004*env(t)),lambda t:.030*env(t),'Azure',76)
    stroke('Crest',lambda t:wave(t,.007*env(t)),lambda t:.013*env(t),'Frost',76)
    stroke('Thread',lambda t:wave(.12+t*.78,.040*sin(pi*t)),lambda t:.007*sin(pi*t)**.55,'Frost',52)
    stroke('Echo',lambda t:wave(.33+.64*t,-.077*sin(pi*t)),lambda t:.009*sin(pi*t),'Iris',42)
    for idx,t in enumerate([.26,.49,.72,.86]):
        c=wave(t,.033)
        a=math.atan2(c.imag,c.real)
        lozenge(c,a+1.3,.026 if idx%2 else .017,'Honey' if idx==1 else 'White')
        if idx==1:glint(c,a,.062,'Pearl')
    # Staggered second marks on an incomplete clock ring.
    for k in range(9):
        a=phase+.055+k*tau/60
        r=.606
        path('Minute',[rect(r,a),rect(r+(.054 if k%5==0 else .024),a)],[.010,.004],'Honey' if k%5==0 else 'Frost')
    stroke('Orbit',lambda t:rect(.64,phase+.98*t),lambda t:.0045*sin(pi*t)**.42,'Frost',18)
    for k in range(6):
        fleck(phase+.132+k*.161,[.245,.47,.785,.38,.85,.31][k],.008+.003*(k%3),'Frost')
offset=1.1
for j in range(3):
    a=j*tau/3-.27
    # A fold turns into a point, with two separated gold edges.
    def petal(t,h=0):return rect(.32+.61*t**.75+h,a+2.31*t)
    def wing(t):return sin(pi*t)**.78*(.12+t)*(.8+.36*t)
    for shift,width,col in [(-.075,.24,'Ink'),(-.034,.172,'Lagoon'),(.009,.109,'Aqua'),(.046,.044,'Pearl')]:
        stroke('Fanfold',lambda t:petal(t,shift*wing(t)),lambda t:width*wing(t),col,50)
    stroke('Hem',lambda t:petal(.08+t*.92,.111*wing(t)),lambda t:.021*sin(pi*t)**.65,'Honey',46)
    stroke('Wake',lambda t:petal(.20+.76*t,-.233*wing(t)),lambda t:.043*wing(t),'Gold',38)
    stroke('Silhouette',lambda t:petal(.30+.66*t,-.274*wing(t)),lambda t:.014*wing(t),'Pearl',34)
    stroke('Beat',lambda t:rect(.861-.22*t,a+2.31+.45*t),lambda t:.013*sin(t*pi),'Gold',15)
    glint(petal(.94),a+2.31,.102,'White')
    for k in range(4):
        fleck(a+.09+k*.115,.78+.058*(k%3),.043-.005*k,'Honey')
    for k in range(4):
        fleck(a+.29+k*.33,.265+.088*(k%2),.032,'Frost')
    glint(rect(.56,a+1.17),a+1.17,.049,'Honey')
    lozenge(rect(.37,a),a+.97,.086,'Pearl')
(root/'parts.json').write_text(json.dumps(parts,indent=1))
def run(*args):
    subprocess.run([cli,*args],cwd=root,check=True,stdout=subprocess.PIPE)
import tempfile
with tempfile.TemporaryDirectory(dir=root) as tmp:
    draft=Path(tmp)/'duet.json'
    run("project","create","--name","Duchess - Hourglass and Waltz","--file",draft)
    run("part","add","--file",draft,"--from","parts.json")
    run("project","save","--file",draft,"--output","duet.arcd","--replace")
    draft.replace(root/'duet.json')
with zipfile.ZipFile(root/'duet.arcd') as z:
    data=z.read(next(i for i in z.namelist() if i.endswith('.glb')))
size=struct.unpack_from('<I',data,12)[0]
g=json.loads(data[20:20+size])
blob=data[28+size:]
def points(k):
    a=g['accessors'][k]
    v=g['bufferViews'][a['bufferView']]
    return np.ndarray((a['count'],3),'<f',buffer=blob,offset=v.get('byteOffset',0)+a.get('byteOffset',0),strides=(v.get('byteStride',12),4))

# Take the endpoints of each exported prism from the GLB. Reconstruct smooth
# tapered joins before rasterizing to avoid a staircase on long sweeping arcs.
segments={}
for node in g['nodes']:
    if 'mesh' not in node:continue
    mesh=g['meshes'][node['mesh']]
    p=points(mesh['primitives'][0]['attributes']['POSITION']).astype(float)
    if 'matrix' in node:
        m=np.array(node['matrix']).reshape(4,4).T
        p=p@m[:3,:3].T+m[:3,3]
    else:
        p*=node.get('scale',[1]*3)
        x,y,z,w=node.get('rotation',[0,0,0,1])
        q=np.array([x,y,z])
        p+=2*np.cross(q,np.cross(q,p)+w*p)
        p+=node.get('translation',[0]*3)
    k=int(node['name'].split('_')[-1])
    axis=rect(1,-math.radians(parts[k]['rotation'][2]))
    c=p[:,0]-1j*p[:,1]
    u=(c/axis).real
    segments[k]=(c.mean()+axis*(u.min()-u.mean()),c.mean()+axis*(u.max()-u.mean()))
assert len(segments)==len(parts)
N=2304
atlas=Image.open(root/'before.png').convert('RGBA')
prev=atlas.copy()
for target,cell in [(-1.1,11),(1.1,12)]:
    base=Image.new('RGBA',(N,N))
    brush=ImageDraw.Draw(base)
    for off,indices,widths,metal in paths:
        if off!=target:continue
        pts=[segments[i][0]-off for i in indices]+[segments[indices[-1]][1]-off]
        normals=[]
        for i,z in enumerate(pts):
            delta=pts[min(i+1,len(pts)-1)]-pts[max(i-1,0)]
            normals.append(.5j*widths[i]*delta/abs(delta))
        border=[z+n for z,n in zip(pts,normals)]+[z-n for z,n in zip(pts,normals)][::-1]
        brush.polygon([((z.real+1)*N/2,(z.imag+1)*N/2) for z in border],fill=colors[metal])
    tile=base.resize((384,384),Image.Resampling.LANCZOS)
    light=np.zeros((384,384,4))
    for blur,weight in [(8,.38 if cell==11 else .53),(3,.56 if cell==11 else .83),(0,1)]:
        img=tile.filter(ImageFilter.GaussianBlur(blur)) if blur else tile
        data=np.array(img,dtype=float)/255
        # Accumulate premultiplied light for the halo and preserve hard enamel edges.
        if blur:
            glow=data*weight
            glow[:,:,:3]*=[.37,.79,1.] if cell==11 else [1.,.74,.31]
            light+=glow
        else:
            light[:,:,:3]=data[:,:,:3]*data[:,:,3:]+light[:,:,:3]*(1-data[:,:,3:])
            light[:,:,3]=data[:,:,3]+light[:,:,3]*(1-data[:,:,3])
    light[:,:,:3]/=np.maximum(.0001,light[:,:,3:])
    if cell==11:
        light[:,:,3]*=.52+.48*light[:,:,0].clip(0,1)
    light[:2]=light[-2:]=light[:,:2]=light[:,-2:]=0
    result=Image.fromarray(np.uint8(np.clip(light,0,1)*255+.5))
    atlas.paste(result,(cell%4*384,cell//4*384))
changed=[i for i in range(16) if not np.array_equal(*[np.asarray(q).reshape(4,384,4,384,4)[i//4,:,i%4] for q in (prev,atlas)])]
print(len(parts),changed)
assert changed==[11,12]
atlas.save(root/'regalia.png')
