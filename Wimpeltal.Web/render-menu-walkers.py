"""Offline 3D walk cycles for the menu. Run with Python 3, numpy, Pillow,
moderngl and a GL 3.3 context. No meshes or shaders are needed in the browser.
Axes in the rig are forward, right, up. Units are centimetres.
"""
from pathlib import Path
from math import sin, cos, pi, sqrt, tau
from random import Random
import moderngl as gl
import numpy as np
from PIL import Image

W, H, N, SS = 112, 80, 20, 4
ctx = gl.create_standalone_context(require=330)
ctx.enable(gl.DEPTH_TEST)
vertex = """
#version 330
in vec2 uv;
in vec3 start, end, dye;
in vec4 dims;
uniform float angle;
uniform bool lamp;
out vec3 normal, color, point;
vec3 project(vec3 p) {
    return vec3((p.xy - vec2(.80,-.33)*p.z + vec2(74,0))/370., .6-p.z/400.);
}
void main() {
    vec3 axis = end-start;
    vec3 z = normalize(axis), x = normalize(cross(abs(z.y)<.98 ? vec3(0,1,0) : vec3(1,0,0),z));
    vec3 y = cross(z,x);
    float v=uv.y, r=mix(dims.x,dims.y,v), f=cos((v-.5)*3.141593);
    float t=dims.w==0. ? v : .5+.5*sin((v-.5)*3.141593);
    vec3 radial=x*cos(uv.x)+y*sin(uv.x)*dims.z;
    vec3 n=x*cos(uv.x)+y*sin(uv.x)/dims.z;
    vec3 pos=start+axis*t+radial*r*(dims.w==0. ? 1. : f);
    if(dims.w==0.) {
        if(v==0. || v==1.) {pos = start+axis*v;n=z*sign(v-.5);}
        else n += z*(dims.x-dims.y)/length(axis);
    } else n=n*f+z*(t-.5)*4.*r/length(axis);
    float c=cos(angle),s=sin(angle);
    mat3 rot=mat3(c,s,0,-s,c,0,0,0,1);
    point=rot*pos;
    normal=rot*n;
    color=dye;
    vec3 p=point;
    vec3 frame=vec3((p.x*.30+72.)/112., (p.z*.954-p.y*.3)*.30/80.+.20, .5-(p.y*.954+p.z*.3)/600.);
    gl_Position=vec4((lamp ? project(p)+vec3(.5,.5,0) : frame)*2.-1.,1.);
}
"""
shader = ctx.program(vertex_shader=vertex,fragment_shader="""
#version 330
in vec3 normal,color,point;
out vec4 outColor;
uniform bool lamp;
uniform sampler2DShadow shade;
void main(){
    if(lamp) return;
    bool ground = color.x<0.;
    vec2 uv=(point.xy-vec2(.80,-.33)*point.z+vec2(74,0))/370.+.5;
    float light=0.;
    for(int i=0;i<16;++i){
        float t=float(i)*2.39996;
        vec2 o=vec2(cos(t),sin(t))*sqrt(float(i)+.5)*(.0013+(ground?.002:.000));
        light+=texture(shade, vec3(uv+o,.6-point.z/400.-.005))*.0625;
    }
    if(ground){
        outColor=vec4(.155,.086,.14,(1.-light)*.44);
        return;
    }
    vec3 n=normalize(normal), l=normalize(vec3(.80,-.33,1.)),eye=vec3(0,.954,.30);
    float lambert=max(dot(l,n),0.);
    float edge=max(dot(n,eye),0.);
    float sky=.54+.21*n.z+.07*n.y;
    vec3 base=color*(vec3(.93,.99,1.18)*sky+vec3(1.,.89,.59)*light*(.21+lambert*.74));
    base+=vec3(.065,.033,.014)*(1.-n.z);
    base+=light*vec3(1.,.76,.39)*(.45*pow(1.-edge,2.)*lambert+.22*pow(max(dot(n,normalize(l+eye)),0.),12.));
    outColor=vec4(mix(vec3(.13,.055,.04),base,smoothstep(.08,.47,edge)),1.);
}
""")
rings= [0,.0001]+[i/10 for i in range(1,10)]+[.9999,1]
points=[(i*tau/20,f) for i in range(21) for f in rings]
indices=[i*len(rings)+j+k for i in range(20) for j in range(len(rings)-1)
         for k in (0,1,len(rings),1,len(rings)+1,len(rings))]
instances = ctx.buffer(reserve=512*13*4)
geometry = ctx.vertex_array(shader, [
    (ctx.buffer(np.float32(points)), '2f','uv'),
    (instances,'3f 3f 3f 4f /i','start','end','dye','dims')
], ctx.buffer(np.uint32(indices)))
shadow=ctx.depth_texture((640,640))
shadow.repeat_x=shadow.repeat_y=False
sun=ctx.framebuffer(depth_attachment=shadow)
cam=ctx.simple_framebuffer((W*SS,H*SS),components=4)
parts=[]

def shape(col,a,b,r1,r2,ratio=1,rounding=0):
    rgb=[v/255 for v in bytes.fromhex(col)] if col else [-1]*3
    parts.append((*a,*b,*rgb,r1,r2,ratio,rounding))

def oval(c,x,y,z,w,d,h):
    shape(c,(x,y,z-h),(x,y,z+h),w,w,d/w,1)

def limb(c,a,b,r,t=None):
    shape(c,a,b,r,t if t else r)

def bean(c,a,b,r,ratio=1):
    shape(c,a,b,r,r,ratio,1)

def render(angle):
    shader['angle']=angle
    limb(None,(0,0,-1),(0,0,0),650)
    instances.write(np.float32(parts))
    sun.use()
    sun.clear()
    shader['lamp']=True
    geometry.render(instances=len(parts)-1)
    cam.use()
    cam.clear()
    shadow.use()
    shader['lamp']=False
    geometry.render(instances=len(parts))
    parts.clear()
    # Ink the silhouette in the supersampled render. Keep ground shadows
    # translucent, and use the colour of the outline on subpixel edges.
    pixels=np.frombuffer(cam.read(components=4),np.uint8).reshape(H*SS,W*SS,4)[::-1].copy()
    solid=pixels[:,:,3]==255
    outline=np.zeros_like(solid)
    for dx,dy in ((2,0),(-2,0),(0,2),(0,-2),(1,1),(-1,-1),(1,-1),(-1,1)):
        outline |= np.roll(solid,(dy,dx),(0,1))
    pixels[outline & ~solid]=[52,26,17,230]
    return Image.fromarray(pixels).resize((W,H),Image.Resampling.LANCZOS)

skin,cheek,hair,ink='ffa463','ee7842','672c1a','2a1716'
shoe,boot,leather,brass='3d2120','794025','a44b22','ffbd38'
red,linen,wool,sea='b62b25','ffefc9','ffe4aa','038b93'
straw,amber='f5ae3f','d9701b'

def gait(t,stride):
    t%=1
    if t<.58:
        return (.29-t)*stride,0
    swing=(t-.58)/.42
    return -.29*stride*cos(swing*pi),sin(swing*pi)

def person(role,t):
    farmer=role=='reaper'
    merchant=role=='trader'
    carrier=role=='carpenter'
    coat=red if farmer else amber if merchant else sea if carrier else 'ad2b20'
    sway=sin(t*tau)
    swing=cos(t*tau)
    # Centre of mass highest on single support, lowest on double support.
    b=-2.3*cos(2*t*tau-.5)
    y=3*sway
    for side in (-1,1):
        a,lift=gait(t+.5*(side>0),116)
        d=side*10
        hip=(0,d+y,78+b)
        foot=(a,d,9+lift*13)
        dx,dz=a,foot[2]-hip[2]
        length=sqrt(dx*dx+dz*dz)
        bend=sqrt(max(0,38.5**2-(length/2)**2))
        knee=(a/2-bend*dz/length,d+y*.45,hip[2]+dz/2+bend*dx/length)
        limb('644132',hip,knee,12,8)
        oval('694230',*knee,9,9,9)
        limb(boot,foot,knee,6.8,8.5)
        cuff=tuple(u*.25+v*.75 for u,v in zip(foot,knee))
        limb(leather,cuff,(cuff[0],d,cuff[2]+6),9,10)
        oval(shoe,a+5,d,5.5+lift*13,14,8,5.5)
        oval(boot,a+5,d,8+lift*13,13,8,6)
    if farmer:
        shape(red,(-swing*4,y,23+b),(0,y,95+b),38,19,.78)
        shape('7b201a',(-swing*4,y,23+b),(-swing*4,y,27+b),38.5,37,.78)
        shape('ead3a2',(16-swing*4,y,32+b),(8,y,95+b),21,13,.89)
    else:
        shape(coat,(-2,y,62+b),(1,y,90+b),22,18,1.3)
    shape(coat,(0,y,82+b),(3,y,124+b),19,19,1.36)
    oval(coat,3,y,113+b,21,28,21)
    shape(shoe,(0,y,84+b),(0,y,94+b),21,21,1.38)
    oval(brass,21,y,90+b,3,7,5)
    if merchant:
        oval(leather,-9,y+26,80+b,12,7,13)
        oval(brass,-8,y+33,81+b,2,2,2)
        oval(red,1,y,126+b,25,30,10)
        bean(red,(-12,y,127+b),(-36,y,93+b+4*sway),11)
    if farmer:
        # Golden sheaf cradled across the chest. The heads fan out past the elbow.
        rng=Random(72)
        for _ in range(34):
            d=rng.uniform(-1,1)
            u=rng.uniform(-1,1)
            root=(19+6*d,y-26+6*u,81+b+5*d)
            tip=(49+13*d,y+24+13*u,140+b+rng.uniform(-9,6)+6*d)
            c=rng.choice([straw,'ffcf56','df9120','fff292'])
            limb(c,root,tip,1.25)
            bean(c,tip,(tip[0]+5*d+4,tip[1]+8,tip[2]+10+5*u),3.4)
        limb(leather,(27,y-6,106+b),(29,y-2,111+b),9)
    for side in (-1,1):
        d=y+side*28
        shoulder=(4+side*swing*3,d,119+b)
        elbow=(6+side*swing*12,d+side*3,93+b)
        wrist=(14+side*swing*24,d+side*3,71+b+8*swing**2)
        if farmer:
            elbow=(13,d+side*3,95+b)
            wrist=(34,y+side*9,108+b+side*7)
        if merchant and side==1:
            elbow=(-9,d,98+b)
            wrist=(-24+3*swing,d,79+b)
        if carrier and side==-1:
            elbow=(16,d-7,97+b)
            wrist=(26,d-5,122+b)
        sleeve=linen if farmer else coat
        oval(sleeve,*shoulder,12,12,12)
        limb(sleeve,shoulder,elbow,11,9)
        oval(wool if not carrier else '64bcb5',*elbow,10,10,8)
        limb(skin,elbow,wrist,7,5.4)
        oval(skin,*wrist,7.8,7.5,8)
        oval(skin,wrist[0]+3,wrist[1]-side*5,wrist[2]+4,4,4,5)
    if carrier:
        for i in range(2):
            z=132+b+i*11
            shape('d58a45',(-75,y-34,z),(61,y-34,z+4),6.5,6.5,1.9)
            limb('ffce73',(58,y-34,z+4),(62,y-34,z+4),6.5)
    if role=='woodcutter':
        limb(boot,(-22,y-24,68+b),(-43,y+8,169+b),3)
        shape('979ca3',(-42,y+5,151+b),(-44,y+8,167+b),10,16,.47)
        oval('d1b382',2,y,125+b,24,29,9)
    z=149+b-1.1*cos(2*t*tau)
    oval(hair,1,y,z+1,19,21,22)
    oval(skin,8,y,z,17,18,20)
    for side in (-1,1):
        oval(skin,4,y+side*18,z-1,4,4,6)
        oval(ink,22,y+side*9,z,2.1,2.2,3)
        oval(hair,21,y+side*10,z+5,2,5,1.6)
        oval(cheek,19,y+side*11,z-5,4,5,3.8)
        if farmer:
            for i in range(5):
                oval('8f421b',-4+3*i,y+side*18+2*sin(i),z-i*7,6,6,6)
    oval(cheek,25,y,z-4,5 if farmer else 7,5,5)
    oval(ink,22,y,z-10,2,5,1.6)
    if merchant or role=='woodcutter':
        beard='914421' if merchant else 'a6451b'
        oval(beard,14,y,z-15,16,19,13)
        for side in (-1,1):
            bean('b65c24',(29,y,z-8),(15,y+side*18,z-11),5)
        oval(ink,29,y,z-14,2,6,2)
    if merchant or farmer:
        felt=straw if farmer else 'bf6523'
        bean(felt,(2,y,z+6),(2,y,z+13),34 if farmer else 35)
        shape(felt,(2,y,z+10),(-1,y,z+25),22,16)
        oval(felt,-1,y,z+24,16,17,5)
        limb(red if farmer else shoe,(2,y,z+11),(1,y,z+17),22,20)
        oval(brass,4,y+21,z+14,4,3,4)
    elif carrier:
        oval(linen,-2,y,z+15,24,24,14)
        oval('c89e6d',3,y,z+10,22,23,5)
    else:
        oval(red,0,y,z+14,23,24,16)
        oval('d63525',4,y,z+11,24,25,6)
        bean(red,(1,y,z+22),(-26,y,z+15),10)


def donkey(t):
    coat,mane,muzzle='a09a92','423432','eee1c4'
    b=-1.8*cos(2*t*tau)
    for side in (-1,1):
        for end in (-1,1):
            x,y=end*41,side*12
            a,lift=gait(t+.5*(side>0)+.26*(end>0),116)
            joint=(x+.4*a+end*(4+lift*6),y,35+lift*9)
            ankle=(x+a,y,6+lift*13)
            limb(coat,(x,y,77+b),joint,11,6)
            oval(coat,*joint,6,6,7)
            limb(coat,joint,ankle,5,4)
            oval(ink,*ankle,8,7,6)
    swish=sin(t*tau)*16
    limb(mane,(-58,0,85+b),(-77,swish,43+b),3)
    oval(mane,-77,swish,41+b,5,5,12)
    oval(coat,0,0,77+b,65,23,30)
    oval(muzzle,0,0,64+b,42,19,18)
    dip=3*sin(2*t*tau)
    z=119+b+dip
    limb(mane,(32,0,87+b),(61,0,z+10),22,14)
    limb(coat,(37,0,83+b),(65,0,z),22,16)
    oval(coat,69,0,z,18,19,21)
    limb(coat,(69,0,z),(92,0,z-21),18,13)
    oval(muzzle,92,0,z-21,14,15,12)
    limb(leather,(84,0,z-15),(87,0,z-18),16)
    for d in (-1,1):
        tip=(48+5*sin(t*tau+d),d*18,z+49)
        bean(coat,(66,d*6,z+8),tip,7)
        bean('d08668',(71,d*6,z+15),(tip[0]+5,tip[1],tip[2]-5),4)
        oval(ink,77,d*16,z,4,3,4)
        oval(linen,78,d*18,z+1,1,1,1)
        oval(ink,102,d*9,z-19,3,2,3)
        limb(boot,(57,d*16,z+6),(88,d*15,z-18),2)
        oval(brass,88,d*15,z-18,3,2,3)
        oval(red,-5,23*d,88+b,33,8,27)
        oval(straw,-5,25*d,75+b,29,6,9)
        oval('c7854b',-5,28*d,103+b,27,17,23)
        for x in (-19,7):
            limb(boot,(x,39*d,88+b),(x,40*d,116+b),3)
            oval(brass,x,43*d,103+b,3,2,3)
    oval('e5bc7e',-4,0,117+b,27,25,17)
    oval(wool,-12,0,132+b,9,10,7)


def bake():
    roles=('trader','donkey','reaper','carpenter','woodcutter')
    sheet=Image.new('RGBA',(W*N,H*3*len(roles)))
    for row,role in enumerate(roles):
        direction=1 if row in (0,1,3) else -1
        for view in range(3):
            angle=(0 if direction>0 else pi)+(view-1)*.52
            for i in range(N):
                if role=='donkey':
                    donkey(i/N)
                else:
                    person(role,i/N)
                tile=render(angle)
                sheet.paste(tile,(W*i,(row*3+view)*H))
    sheet.save(Path(__file__).parent/'wwwroot'/'menu-walkers.webp',quality=92,method=5)


if __name__=='__main__':
    bake()
