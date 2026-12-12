extends Node3D
# Visual links follow VehicleController.BodyMotion wheel carriers, never tyre spin.
var links = []
var axles = []
var prior = []
var bent = []
var steel = StandardMaterial3D.new()
var spring = StandardMaterial3D.new()
var cylinder = CylinderMesh.new()
var coil_mesh = ArrayMesh.new()

func strut(parent, a, b, radius, mesh, mat):
    var item = MeshInstance3D.new()
    item.mesh = mesh
    item.material_override = mat
    item.visibility_range_end = 12.0
    parent.add_child(item)
    links.append([item,a,b,radius])
    return item

func spring_mesh():
    var st = SurfaceTool.new()
    st.begin(Mesh.PRIMITIVE_TRIANGLES)
    for i in 72:
        for j in 6:
            for index in [0,2,1,1,2,3]:
                var v = (i+(index>>1))/72.0
                var a = v*TAU*6
                var b = (j+(index&1))*TAU/6
                var radial = Vector3(cos(a),0,sin(a))
                var n = radial*cos(b)+Vector3.UP*sin(b)
                st.set_normal(n)
                st.add_vertex(radial*.84+Vector3.UP*(v-.5)+n*Vector3(.14,.032,.14))
    st.index()
    return st.commit()

func mount(wheels):
    steel.albedo_color = Color("373b3e")
    steel.metallic = .62
    steel.roughness = .58
    spring.albedo_color = Color("838685")
    spring.metallic = .65
    cylinder.top_radius = 1
    cylinder.bottom_radius = 1
    cylinder.height = 1
    cylinder.radial_segments = 10
    cylinder.rings = 0
    coil_mesh = spring_mesh()
    # Fixed subframe, upper spring seats and front A-arm inner pivots.
    for z in [-1.33,-1.03]:
        var crossmember = strut(self,Vector3(-.34,.26,z),Vector3(.34,.26,z),.033,cylinder,steel)
        crossmember.name = "CrossMember" + str(links.size())
    for side in [-1,1]:
        for z in [-1.33,-1.03]:
            strut(self,Vector3(side*.32,.26,z),Vector3(side*.32,.51,z),.031,cylinder,steel)
        for z in [-1.18,1.10]:
            strut(self,Vector3(side*.55,.60,z),Vector3(side*.55,.65,z),.079,cylinder,steel)
        strut(self,Vector3(side*.48,.30,.48),Vector3(side*.48,.49,.48),.032,cylinder,steel)
    for link in links: span(link,link[1],link[2])
    for pivot in wheels:
        var w = pivot.position
        var side = signf(w.x)
        var front = w.z<0
        var foot = Vector3(side*.55,.328,w.z)
        var top = foot+Vector3(0,.29,0)
        var first = links.size()
        strut(self,top,foot,.065,coil_mesh,spring)
        strut(self,top+Vector3(0,0,.097),foot+Vector3(0,0,.077),.024,cylinder,steel)
        strut(self,foot+Vector3(-side*.087,0,0),foot+Vector3(side*.12,0,0),.026,cylinder,steel)
        if front:
            strut(self,Vector3(side*.66,.26,w.z),Vector3(side*.66,.44,w.z),.036,cylinder,steel)
            for h in [.26,.44]:
                for z in [-.15,.15]:
                    strut(self,Vector3(side*.32,h,w.z+z),Vector3(side*.66,h,w.z),.018,cylinder,steel)
        else:
            strut(self,Vector3(side*.48,.30,.48),foot,.022,cylinder,steel)
        prior.append(Vector3.INF)
        bent.append(Vector3.ZERO)
        axles.append([pivot,w,first,links.size()])
    var axle = strut(self,Vector3(-.69,.345,1.1),Vector3(.69,.345,1.1),.049,cylinder,steel)
    axle.name = "RearAxle"
    _process(0)

func span(link,a,b):
    var axis = (b-a).normalized()
    var x = axis.cross(Vector3.FORWARD if absf(axis.z)<.94 else Vector3.UP).normalized()
    link[0].transform = Transform3D(Basis(x*link[3],b-a,x.cross(axis)*link[3]),(a+b)*.5)

func _process(_delta):
    var moved = false
    for i in axles.size():
        var pos = axles[i][0].position+bent[i]
        if prior[i].distance_squared_to(pos) > 0.00000004:
            prior[i] = pos
            moved = true
    if not moved: return
    var rear = []
    for idx in axles.size():
        var group=axles[idx]
        var d = group[0].position-group[1]+bent[idx]
        if group[1].z>0: rear.append(d)
        for i in range(group[2],group[3]):
            var link = links[i]
            span(link,link[1]+(d if i==group[2]+2 or (group[1].z<0 and i==group[2]+3) else Vector3.ZERO),link[2]+d)
    if rear.size()==2:
        var axle = links.back()
        span(axle,axle[1]+rear[0],axle[2]+rear[1])
