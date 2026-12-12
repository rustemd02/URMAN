"""Short combed facial hair for the MakeHuman heads, in mm around the eye anchor."""
import numpy as np

# Last group in the beard mesh; keep off the articulated lower jaw.
MOUSTACHE_VERTICES = (8312, 1440)



def _unit(a):
    return a / np.maximum(1.e-10, np.linalg.norm(a, axis=-1, keepdims=True))


def _smooth(x):
    v=np.clip(x,0,1)
    return v*v*(3-2*v)


class _Jaw:
    """Unwrap only the front and sides. Sample the outermost skin crossing
    behind each follicle, keeping the lips and inner mouth separate."""
    def __init__(self, face, triangles, centre):
        x,y,z=((face-centre)*1000+[0,0,54]).T
        u=np.arctan2(x,z)*92+155
        v=10-y
        r=np.hypot(x,z)
        depth=np.zeros((152,311))
        verts=np.stack((u,v,r),axis=1)[triangles]
        lo=verts.min(axis=1)
        hi=verts.max(axis=1)
        use=((lo[:,0]<310)&(hi[:,0]>0)&(lo[:,1]<151)&(hi[:,1]>0)&
             (hi[:,2]>23)&(hi[:,0]-lo[:,0]<80))
        for tri in verts[use]:
            x0,y0=np.maximum(0,np.ceil(tri[:,:2].min(0)).astype(int))
            x1,y1=np.minimum([311,152],np.floor(tri[:,:2].max(0)).astype(int)+1)
            if x1<=x0 or y1<=y0: continue
            (x,y,z),(a,b,c),(d,e,f)=tri
            a-=x; b-=y; c-=z
            d-=x; e-=y; f-=z
            det=a*e-b*d
            if abs(det)<1.e-8: continue
            dx=np.arange(x0,x1)-x
            dy=np.arange(y0,y1)[:,None]-y
            s,t=(dx*e-dy*d)/det,(dy*a-dx*b)/det
            view=depth[y0:y1,x0:x1]
            np.maximum(view,np.where((s>=0)&(t>=0)&(s+t<=1),z+s*c+t*f,0),out=view)
        # Fill sampling gaps at the lip seam from the adjacent skin.
        for _ in range(3):
            mids=depth[1:-1]
            mids[:]=np.maximum(mids,np.where(mids<3,np.maximum(depth[:-2],depth[2:]),0))
        self.depth=depth

    def point(self, angle, y, lift, comb=0.):
        x=np.clip(angle*92+155,0,309.999)
        h=np.clip(y+10,0,150.999)
        i,j=x.astype(int),h.astype(int)
        u,v=x-i,h-j
        d=self.depth
        r=((1-u)*((1-v)*d[j,i]+v*d[j+1,i])+u*((1-v)*d[j,i+1]+v*d[j+1,i]))+lift
        return np.stack((r*np.sin(angle),-y-comb,r*np.cos(angle)-54),axis=-1)


class _Brush:
    def __init__(self, face, triangles, centre, near, grey):
        self.centre=centre
        self.jaw=_Jaw(face,triangles,centre)
        self.near=near
        self.rng=np.random.default_rng(38 if grey else 62)
        self.points=[]
        self.faces=[]
        self.colours=[]
        self.offset=0

    def grid(self,p,col):
        # Independent rows of tapered hair ribbons or a continuous undercoat.
        n,l,m,_=p.shape
        idx=np.arange(n*l*m).reshape(n,l,m)[:,:-1,:-1].ravel()
        tri=np.vstack((np.stack((idx,idx+1,idx+m),1),np.stack((idx+1,idx+m+1,idx+m),1)))
        self.faces.append(tri+self.offset)
        self.points.append(p.reshape(-1,3))
        self.colours.append(np.broadcast_to(col,p.shape).reshape(-1,3))
        self.offset+=l*m*n

    def comb(self,p,radius,col,rounded=False):
        tangent=_unit(np.gradient(p,axis=1))
        guide=p+[0,0,54]
        guide[:,:,1]=np.minimum(0,p[:,:,1]+99)*.75
        side=_unit(np.cross(tangent,guide))
        normal=_unit(np.cross(side,tangent))
        cross=np.array([-.96,.12,1.]) if rounded else np.array([-1.,1.])
        off=side[:,:,None,:]*cross[None,None,:,None]
        off+=normal[:,:,None,:]*(1-cross**2)[None,None,:,None]*.32
        verts=p[:,:,None,:]+radius[:,:,None,None]*off
        tone=1.-.27*np.abs(cross) if rounded else np.array([.92,1.])
        self.grid(verts,col[:,:,None,:]*tone[None,None,:,None])

    def build(self):
        if self.offset>=65536: raise ValueError('Beard exceeds uint16 range')
        p=np.concatenate(self.points)*.001+self.centre
        linear=(np.clip(np.concatenate(self.colours),0,255)/255.)**2.2
        return p,np.concatenate(self.faces).astype(np.uint16),np.column_stack((linear,np.ones(len(p))))


def _moustache(brush,grey):
    """Hairs spread from the philtrum in two fans. Each starts in the skin
    below the nostrils, then bows over the lip and tapers past its neighbours."""
    rng=brush.rng
    first=brush.offset
    for side in (-1,1):
        for layer in range(3 if brush.near else 2):
            count=([54,85,125] if brush.near else [35,37])[layer]
            length=(8 if brush.near else 5) if layer<2 else 6
            t=np.linspace(0,1,length)[None,:]
            def noise(s): return rng.normal(size=(count,1))*s
            u=np.clip((np.arange(count)[:,None]+.5)/count+noise(.008),0,1)
            start=.014+u*(.337 if grey else .295)+noise(.010)
            end=.006+u*(.518 if grey else .416)+noise(.013)
            angle=side*(start+(end-start)*(.95*t+.05*t*t)+
                        (noise(.009)+.022*np.sin(u*np.pi)+.003*u)*np.sin(np.pi*t))
            y0=56.2+7.7*u**2.05-1.1*np.sin(np.pi*u)+noise(.54+layer*.5)+1.55*np.exp(-(u/.09)**2)
            y1=(69.7+11.1*u**2.33 if grey else 66.1+9.4*u**2.32)
            y1+=1.2*np.sin(u*np.pi)+noise(.63+.39*layer)-.72*side*u+1.6*np.sin(8*u)*u+.6*side*np.sin(u*6)
            y=y0+(y1-y0)*t
            dense=(.80+.20*np.sin(np.pi*u))*(1-.38*u**6)
            bow=(5.8 if grey else 3.4)*dense*(.69+.22*layer)+noise(.44)
            lift=-.47+(bow+.47)*np.sin(np.pi*t*.81)**.82
            lift+=noise(.4)*t+(.7 if grey else .14)*t
            # At the free ends the hair crosses the lip seam, independent
            # from the receding lower lip. Keep the final tangent smooth.
            sampled=np.minimum(y,67.5+.7*u)
            p=brush.jaw.point(angle,sampled,lift,y-sampled)
            width=([1.13,.53,.18] if brush.near else [1.32,.68])[layer]
            width*=1. if grey else .89
            radius=width*np.clip(1+noise(.18),.56,1.45)*(1-.97*t**2.3)
            if grey:
                base=np.array([1.,.959,.887])
                shade=np.clip([119,160,184][layer]+noise(31)+noise(5)*t,61,237)
            else:
                base=np.array([1.,.80,.65])
                shade=np.clip([44,56,66][layer]+noise(18)+noise(4)*t,24,107)
            colour=base*(shade*(.55+.45*np.sin(.76*np.pi*t)+.06*t))[:,:,None]
            brush.comb(p,radius,colour,brush.near and layer==0)


    if brush.offset-first != MOUSTACHE_VERTICES[0 if brush.near else 1]:
        raise ValueError('Update moustache vertex count for jaw binding')


def _line(a):
    u=np.abs(a)
    # Soul patch, bare hollows beside it, cheek, sideburn, ear.
    top=np.interp(u,[0,.065,.13,.20,.27,.325,.37,.45,.56,.77,.94,1.1,1.21,1.29,1.36,1.42,1.5,1.55],
                  [87.5,88,92.5,96.5,94,84,76,71,67,61,55,47,37,18,1,-2,4,29])
    bottom=np.interp(u,[0,.2,.39,.61,.8,1.,1.2,1.36,1.5,1.55],
                     [118,117,115,112,108,102,94,86,74,60])
    return top,bottom


def _beard(brush):
    rng=brush.rng
    # Short, dense shadow below the longer strands. It turns under the chin
    # along the jaw, finishing inside the face rather than at a visible rim.
    a=np.linspace(1.54,-1.54,161 if brush.near else 93)[None,:]
    top,bottom=_line(a)
    top=top+1.4*np.sin(a*147)+.5*np.sin(a*43)
    t=np.array([0,.045,.095,.16,.29,.48,.68,.81,.9,.95,1.])[:,None]
    y=top+(bottom-top)*t
    density=_smooth((1.55-np.abs(a))*9)*_smooth(t*5.5)*_smooth((1-t)*8)
    extent=1.3+2.55*np.cos(a)**2
    lift=-1.05+density*(1.60+extent*t+.23*np.sin(110*a+4*t))
    p=brush.jaw.point(a,y,lift,3.8*t*density*np.cos(a)**2)
    shade=(44+6*np.cos(75*a+4*t)+3*np.sin(219*a+7*t))[:,:,None]
    fade=(_smooth((.40-t)*3.2)+.58*_smooth((t-.75)*5))[:,:,None]
    col=shade*[1.,.78,.65]+np.array([84.,45.,31.])*fade
    brush.grid(p[None,:,:,:],col[None,:,:,:])
    # Narrow overlapping sideburns sit between the swept temple hair and
    # the softer cheek growth. Embed both ends in the adjacent layers.
    for sign in (-1,1):
        count=56 if brush.near else 19
        t=np.linspace(0,1,6 if brush.near else 4)[None,:]
        u=rng.uniform(0,1,(count,1))
        a=sign*(1.29+.233*u-.020*t+.006*np.sin(t*7.+14.*u))
        y=6.+3.*u+t*(27.+6.*u+rng.normal(0,3,(count,1)))
        lift=(1.34+.42*np.cos(62*u))*np.sin(t*np.pi)**.64-.19
        p=brush.jaw.point(a,y,lift)
        radius=(.57 if brush.near else .94)*(.12+np.sin(t*np.pi)**.60)
        tone=np.clip(rng.normal(42.,12.,(count,1)),19.,79.)
        col=(tone*(.8+.2*np.sin(t*np.pi)))[:,:,None]*[1.,.79,.65]
        brush.comb(p,radius,col)
    # Interleaved bands of soft cover, broken ends and scattered short
    # follicles across the transition into the unshaved cheek.
    for layer,count in enumerate([860,1460,860] if brush.near else [390,260,150]):
        def noise(s): return rng.normal(size=(count,1))*s
        a=rng.uniform(-1.535,1.535,(count,1))
        top,bottom=_line(a)
        n=5 if layer==0 else (4 if layer==1 else 3)
        if not brush.near: n-=1 if n>3 else 0
        t=np.linspace(0,1,n)[None,:]
        f=rng.uniform(-.06,.92,(count,1)) if layer!=2 else rng.uniform(-.14,.12,(count,1))
        y0=top+f*(bottom-top)+noise(1.2)
        length=np.maximum(2.,[16.,12.,6.][layer]+noise([3.,3.,1.8][layer]))
        length*=.82+.26*np.cos(a)**2
        end=np.minimum(y0+length,bottom+noise(1.7))
        y=y0+np.maximum(2.,end-y0)*t
        swirl=-.042*np.sin(2.4*a)+.012*np.sin(18*a)
        angle=a+(swirl+noise(.018))*t*(end-y0)/13+noise(.008)*np.sin(np.pi*t)
        growth=_smooth((y-top+2.)/13.)*_smooth((1.59-np.abs(a))*8)
        height=1.2+(1.6+3.7*np.cos(a)**2)*np.clip(f+.3,0,1)
        lift=-.36+(.90+.20*layer)*(height+noise(.61))*np.sin(t*2.35)*growth
        lift+=.6*np.sin(t*np.pi)
        drop=t*(1.3+3.3*np.cos(a)**2)*_smooth((y-bottom+13.)/12.)
        p=brush.jaw.point(angle,y,lift,drop)
        width=([1.13,.40,.22] if brush.near else [1.65,.71,.45])[layer]
        radius=width*np.clip(1.+noise(.24),.4,1.55)*(1-.96*t**1.8)
        value=np.clip([51.,63.,74.][layer]+noise(16)+rng.uniform(0,1,(count,1))**36*70,23,156)
        value=value*(.66+.34*np.sin(t*2.39))
        value+=.55*(1.-growth)*np.maximum(0.,126.-value)
        colour=value[:,:,None]*[1.,.792,.646]
        brush.comb(p,radius,colour,brush.near and layer==0)


def whiskers(face,triangles,centre,surface,near):
    brush=_Brush(face,triangles,centre,near,True)
    _moustache(brush,True)
    return brush.build()


def trimmed_beard(face,triangles,centre,surface,near):
    brush=_Brush(face,triangles,centre,near,False)
    _beard(brush)
    _moustache(brush,False)
    return brush.build()
