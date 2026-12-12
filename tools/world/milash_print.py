"""Pack ImageGen photo continuations without redrawing the original print."""
import numpy as np
from PIL import Image


def wrap(image, geometry, index, sheet_path, family):
    if not sheet_path.exists():
        return image, geometry
    pos,normals,uv,faces=geometry
    bottle=family=='r' and index in [*range(8),10,12,18,53,61,75,77,88,89,90,93] or index==102
    # Keep one material and one draw per item. Omit unused studio background
    # outside the original UV bounds, with room for mip filtering.
    size = 768
    with Image.open(sheet_path) as master:
        sheet = master.convert('RGB').resize((size, size), Image.Resampling.LANCZOS)
    x0 = max(0, int(uv[:,0].min()*image.width)-8)
    x1 = min(image.width, int(uv[:,0].max()*image.width)+9)
    offset = (x1-x0+15)//16*16
    atlas = Image.new('RGB', (offset+size, size), 'white')
    atlas.paste(image, (-x0, 0))
    atlas.paste(sheet, (offset, 0))
    source = (uv*image.size-[x0,0])/atlas.size
    lo=pos.min(0)
    dims=np.ptp(pos,axis=0)
    xyz=(pos-lo)/dims
    tri=xyz[faces]
    normal=np.cross(tri[:,1]-tri[:,0],tri[:,2]-tri[:,0])
    centre=tri.mean(1)
    # Separate islands at the folds. Preserve the photographed face and all
    # raised mouldings on the food, tool and blister carriers.
    rear=(normal[:,2]<0)&(centre[:,2]<.5)
    side=(np.abs(normal[:,0])>np.abs(normal[:,2]))&(np.abs(normal[:,0])>np.abs(normal[:,1]))
    if index in [22,26,28,29,30,31,32,33,40,41,42,44,45,98,101,103]:
        rear=tri[:,:,2].max(1)<.00001
        side &= (tri[:,:,2].min(1)<.00001)
    if family=='r':
        angle=np.abs(np.arctan2(centre[:,0]-.5,centre[:,2]-.5))
        side=(angle>1.24)&(angle<2.21)
        rear=angle>=2.21
    region=np.where(side,np.where(centre[:,0]>.5,2,3),np.where(rear,1,0))
    if bottle:
        band=(tri[:,:,1].min(1)+tri[:,:,1].max(1))*.5
        bottom,top = {88:(.28,.65),89:(.27,.59),90:(.27,.66),
                      53:(.05,.59),102:(.085,.75)}.get(index,(.085,.75))
        region[(band>top)|(band<bottom)]=0
    keys, remap=np.unique(faces.astype(int)+len(pos)*region[:,None],return_inverse=True)
    part,k=np.divmod(keys,len(pos))
    tex=source[k].copy()
    for zone in (1,2,3):
        which=part==zone
        if not which.any(): continue
        x,y,z=xyz[k[which]].T
        u=1-x if zone==1 else 1-z if zone==2 else z
        if zone!=1 and family!='r' and np.ptp(u)>.001:
            u=(u-u.min())/np.ptp(u)
        if zone==1 and (family in ('p','r') or index==102):
            for height in np.unique(y):
                band=y==height
                left=x[band].min()
                width=np.ptp(x[band])
                if width>.04: u[band]=1-(x[band]-left)/width
        if family=='r' and zone!=1:
            theta=np.arctan2(abs(x-.5),z-.5)
            u=(theta-1.256637)/.942478
            if zone==3: u=1-u
        # Viewed from the rear, +X is on the left.
        margin = .30 if index==102 else .245 if family=='r' else .23
        # On broad cartons give the back more of the sheet. For long
        # horizontal wrappers the fine print runs across the short edge.
        aspect = dims[0]/dims[1]
        sideways = aspect > 1.65 and family != 'r'
        if aspect > .78 and family != 'r' and not sideways:
            margin = max(.035, .5-.45*aspect)
        if index in (28,31,101,103): margin = .1
        left,width=[(0,0),(margin,1-2*margin),(0,margin),(1-margin,margin)][zone]
        v = 1-(y-y.min())/max(np.ptp(y),1e-6)
        if sideways and zone==1:
            u, v = v, 1-u
        tex[which,0]=(offset+size*(left+width*np.clip(u,.002,.998)))/atlas.width
        tex[which,1]=.003+.994*v
        if index == 102:
            # Align the lake horizon with the original front photograph.
            tex[which,1]=np.interp(tex[which,1],[0,.38,1],[0,.322,1])
    if not np.isfinite(tex).all() or tex.min()<0 or tex.max()>1 or not (part==1).any():
        raise ValueError(f'Invalid rear print UVs for {sheet_path.name}')
    return atlas,(pos[k],normals[k],tex.astype('<f4'),remap.reshape(-1,3).astype('<u2'))
