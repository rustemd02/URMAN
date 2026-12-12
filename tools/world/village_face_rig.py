"""Use MPFB's CC0 default facial hierarchy and HM08 vertex weights.

Body clips continue to address the original 65 joints. Facial controls
are children of the head. All facial joints use head-local axes so that
the existing clips and hands need no change of basis or retargeting.
"""
import json
import numpy as np


class PortraitRig:
    def __init__(self, pack, vertex_ids):
        path=pack/'mpfb-data/src/mpfb/data/rigs/standard'
        if not path.exists():
            path=pack/'rigs/standard'
        self.rig=json.loads((path/'rig.default.json').read_text())
        data=json.loads((path/'weights.default.json').read_text())
        if data['license'] != 'CC0':
            raise ValueError('Check the MPFB rig license before redistribution')
        # Retain indirect parents such as oris02, even if the child has
        # all the vertex influence. Use the existing head and neck bones.
        self.names=['head']
        for name in self.names:
            self.names.extend(n for n,config in self.rig.items() if config.get('parent')==name
                              and not n.startswith('tongue'))
        self.weights=np.zeros((vertex_ids.max()+1,len(self.names)+1),'f')
        for index,name in enumerate(self.names+['neck03']):
            for v,w in data['weights'][name]:
                if v<len(self.weights):
                    self.weights[v,index]+=w
        for name in ['neck02','neck01','spine01']:
            for v,w in data['weights'][name]:
                if v<len(self.weights):
                    self.weights[v,-1]+=w
        self.weights=self.weights[vertex_ids]
        self.weights[self.weights.sum(1)<1.e-5,-1]=1.
        self.weights/=self.weights.sum(1,keepdims=True)
        self.index={}

    def attach(self,doc,hero,head,ids,arr,put):
        skin=next(s for s in doc['skins'] if s['name']==hero+'_Rig')
        joints=skin['joints']
        inverse=arr(skin['inverseBindMatrices']).reshape(-1,4,4).transpose(0,2,1)
        rest=np.linalg.inv(inverse[6])
        frames={'head':rest}
        indices={'head':6}
        matrices=list(inverse)
        for name in self.names[1:]:
            b=self.rig[name]
            pose=b['head']
            if pose['strategy']=='CUBE':
                pivot=head[ids(pose['cube_name'])].mean(0)
            else:
                pivot=head[pose['vertex_index']]
            matrix=rest.copy()
            matrix[:3,3]=pivot
            frames[name]=matrix
            local=np.linalg.inv(frames[b['parent']])@matrix
            node=dict(name='Face_'+name.replace('.','_'),translation=local[:3,3].tolist())
            parent=doc['nodes'][joints[indices[b['parent']]]]
            parent.setdefault('children',[]).append(len(doc['nodes']))
            indices[name]=len(joints)
            joints.append(len(doc['nodes']))
            doc['nodes'].append(node)
            matrices.append(np.linalg.inv(matrix))
        inverse=np.array(matrices,'f').transpose(0,2,1)
        skin['inverseBindMatrices']=put(inverse.reshape(-1,16))
        self.index[hero]=np.array([indices[n] for n in self.names]+[5],np.uint16)

    def bind(self,hero,primitive,values,put):
        strongest=np.argsort(-values,axis=1,kind='stable')[:,:4]
        weight=np.take_along_axis(values,strongest,axis=1)
        attrs=primitive['attributes']
        attrs['JOINTS_0']=put(self.index[hero][strongest])
        attrs['WEIGHTS_0']=put((weight/np.maximum(weight.sum(1,keepdims=True),1.e-9)).astype('f'))

    def jaw(self,hero):
        return int(self.index[hero][self.names.index('jaw')])


def refine(points,triangles,uv,pigment,expressions,weights,ids,near):
    """Loop subdivision on shared anatomical vertices with independent UVs.

    Subdivide the native face, neck, colour, weights and all expressions
    with one stencil. Never weld the upper lip to the lower one.
    """
    _,first,shared=np.unique(ids,return_index=True,return_inverse=True)
    shared=shared.reshape(-1)
    n=len(first)
    pairs=np.stack([triangles,np.roll(triangles,-1,axis=1)],axis=2).reshape(-1,2)
    uv_pairs,lookup=np.unique(np.sort(pairs,axis=1),axis=0,return_inverse=True)
    edges,edge_index,count=np.unique(np.sort(shared[pairs],axis=1),axis=0,
                                      return_inverse=True,return_counts=True)
    _,representative=np.unique(np.sort(pairs,axis=1),axis=0,return_index=True)
    edge_index=edge_index.reshape(-1)
    left,right=edges.T
    degree=np.bincount(edges.ravel(),minlength=n)
    edge_mask=count==2
    border=np.zeros(n,bool)
    border[edges[~edge_mask].ravel()]=True
    opposite=shared[np.roll(triangles,1,axis=1).ravel()]
    beta=np.where(degree==3,3./16,3./(8*np.maximum(1,degree)))
    beta[border]=0
    if not near:
        beta*=.64

    def apply(values):
        source=values[first]
        total=np.zeros_like(source)
        np.add.at(total,left,source[right])
        np.add.at(total,right,source[left])
        p=source+beta[:,None]*(total-source*degree[:,None])
        if not near:
            return p[shared]
        neighbours=np.zeros((len(edges),source.shape[1]))
        np.add.at(neighbours,edge_index,source[opposite])
        midpoint=(source[left]+source[right])*.5
        midpoint[edge_mask]=midpoint[edge_mask]*.75+neighbours[edge_mask]*.125
        return np.vstack((p[shared],midpoint[edge_index[representative]]))

    if near:
        a,b,c=triangles.T
        ab,bc,ca=lookup.reshape(-1,3).T+len(points)
        triangles=np.vstack([np.column_stack(t) for t in
                             [(a,ab,ca),(ab,b,bc),(ca,bc,c),(ab,bc,ca)]])
        uv=np.vstack((uv,uv[uv_pairs].mean(1)))
    return (apply(points),triangles,uv,apply(pigment),
            {key:apply(value) for key,value in expressions.items()},apply(weights))
