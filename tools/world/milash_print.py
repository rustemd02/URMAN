"""Pack ImageGen photo continuations without redrawing the original print."""
import numpy as np
from PIL import Image


def wrap(image, geometry, index, sheet_path, family):
    if not sheet_path.exists():
        return image, geometry
    pos,normals,uv,faces=geometry
    # Front print bounds in fractions of the model height from the base.
    # Preserve the original neck, lid, base and transparent bottle instead
    # of wrapping the generic sheet around exposed glass and metal.
    bands = {
        0:(.26,.59), 1:(.20,.52), 2:(.33,.58), 3:(.43,.65),
        4:(.28,.54), 5:(.15,.58), 6:(.13,.53), 7:(.34,.62),
        10:(.08,.73), 12:(.08,.73), 18:(.16,.91), 53:(.11,.48),
        61:(.31,.62), 64:(.06,.92), 65:(.08,.89), 66:(.04,.91),
        67:(.10,.88), 68:(.08,.79), 69:(.08,.79), 70:(.105,.73),
        71:(.14,.68), 75:(.11,.74), 77:(.11,.74), 81:(.10,.69),
        88:(.28,.68), 89:(.25,.62), 90:(.27,.66), 91:(.06,.96),
        93:(.07,.75), 95:(.06,.91), 102:(.085,.75),
    }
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
    elif index != 102 and family != 'r':
        # The silhouette builder emits whole horizontal rings followed by
        # detached caps. Keep each quad together even where a seal narrows.
        rings = 16 if family == 'p' else 12
        strips = (len(pos)//rings - 3)*rings*2
        sector = np.arange(strips)//2 % rings
        distance = np.minimum(sector, rings-1-sector)
        # Flexible bags carry the photograph all the way to the side seam.
        front = 4 if family == 'p' else 2
        rear[:strips] = distance >= (5 if family == 'p' else 4)
        side[:strips] = (distance >= front) & ~rear[:strips]
        side[strips:] = rear[strips:] = False
    if family=='r':
        # The camera-facing half of a 20-sector cylinder is the complete
        # original photograph. Never put the seam through the wordmark.
        # Outside the printed band the old projection interpolated across
        # the entire photo in the first rear sector, creating a bright
        # vertical streak. Match the same glass/rim sample on both halves.
        body_count = len(pos)-40
        rows = np.arange(body_count).reshape(-1,20)
        source[rows[:,6:15]] = source[rows[:,[4,3,2,1,0,19,18,17,16]]]
        strips = (len(pos)//20 - 3)*40
        sector = np.arange(strips)//2 % 20
        distance = np.minimum(sector, 19-sector)
        side[:] = rear[:] = False
        side[:strips] = (distance>=5)&(distance<7)
        rear[:strips] = distance>=7
    region=np.where(side,np.where(centre[:,0]>.5,2,3),np.where(rear,1,0))
    if index in bands:
        band=(tri[:,:,1].min(1)+tri[:,:,1].max(1))*.5
        bottom,top = bands[index]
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
            u=(theta-np.pi/2)/(np.pi/5)
            if zone==3: u=1-u
        # Viewed from the rear, +X is on the left.
        margin = .30 if index==102 else .245 if family=='r' else .23
        # On broad cartons give the back more of the sheet. For long
        # horizontal wrappers the fine print runs across the short edge.
        aspect = dims[0]/dims[1]
        sideways = aspect > 1.65 and family != 'r'
        if aspect > .78 and family != 'r' and not sideways:
            margin = max(.16, .5-.45*aspect)
        if index in (28,31,101,103): margin = .1
        left,width=[(0,0),(margin,1-2*margin),(0,margin),(1-margin,margin)][zone]
        v = 1-(y-y.min())/max(np.ptp(y),1e-6)
        if sideways and zone==1:
            u, v = v, 1-u
        # Leave a gutter for mip filtering at both edges of the sheet.
        tex[which,0]=(offset+size*np.clip(left+width*u,.018,.982))/atlas.width
        tex[which,1]=.003+.994*v
        if index == 102:
            # Align the lake horizon with the original front photograph.
            tex[which,1]=np.interp(tex[which,1],[0,.38,1],[0,.322,1])
    if not np.isfinite(tex).all() or tex.min()<0 or tex.max()>1 or not (part==1).any():
        raise ValueError(f'Invalid rear print UVs for {sheet_path.name}')
    return atlas,(pos[k],normals[k],tex.astype('<f4'),remap.reshape(-1,3).astype('<u2'))
