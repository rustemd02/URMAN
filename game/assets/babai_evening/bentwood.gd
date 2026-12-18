extends RefCounted

# A continuous steam-bent hoop sweeps down into both rear legs.
static func build(c):
	var tool=SurfaceTool.new()
	tool.begin(Mesh.PRIMITIVE_TRIANGLES)
	var hoop=[]
	for i in 33:
		var angle=i*PI/32.
		hoop.append(Vector3(.19*cos(angle),.687+.231*sin(angle),.173+.055*sin(angle)))
	for side in [-1,1]:
		var rear=[Vector3(.191*side,.0,.222),Vector3(.181*side,.12,.19),Vector3(.168*side,.291,.152),Vector3(.168*side,.433,.14),Vector3(.18*side,.551,.153)]
		if side<0:
			rear.reverse()
			hoop.append_array(rear)
		if side>0:
			rear.append_array(hoop)
			hoop=rear
		var front=[Vector3(.17*side,0,-.164),Vector3(.155*side,.135,-.15),Vector3(.144*side,.38,-.144),Vector3(.144*side,.43,-.144)]
		_tube(tool,front,.018,.024)
	_tube(tool,hoop,.018,.018)
	var inside=[]
	for i in 25:
		var angle=i*PI/24.
		inside.append(Vector3(.113*cos(angle),.435+.394*sin(angle),.158+.067*sin(angle)))
	_tube(tool,inside,.013,.013)
	var brace=[]
	for i in 49:
		var a=TAU*i/48.
		brace.append(Vector3(.204*cos(a),.247,.204*sin(a)))
	_tube(tool,brace,.012,.012)
	var profile=[[0.,.397],[.192,.397],[.209,.402],[.215,.411],[.215,.44],[.21,.45],[.201,.454],[.186,.453],[.18,.449],[.172,.454],[.147,.452],[.064,.447],[0.,.447]]
	for i in 56:
		for j in profile.size()-1:
			for h in [0,1,2,2,1,3]:
				var ang=(i+h%2)*TAU/56.
				var p=profile[j+(h>>1)]
				var q=Vector3(p[0]*cos(ang),p[1],p[0]*sin(ang))
				tool.set_uv(Vector2(.5,.5)+Vector2(q.x,q.z)*2.12 if j>=6 else Vector2((i+h%2)/14.,(p[1]-.38)*2.))
				tool.add_vertex(q)
	tool.generate_normals()
	tool.index()
	var group=MultiMeshInstance3D.new()
	group.multimesh=MultiMesh.new()
	group.multimesh.transform_format=MultiMesh.TRANSFORM_3D
	group.multimesh.mesh=tool.commit()
	group.multimesh.instance_count=12
	group.material_override=c.mat(c.LINEN,3,Vector2.ONE,.33)
	c.add_child(group)
	group.name="Bentwood"
	var slot=0
	for z in [2.25,5.34,3.68]:
		for side in [-1,1]:
			for place in [-1,1]:
				var yaw=(0. if side==1 else PI)+[.04,-.07,.03,.12,-.09,.025,-.04,.02][slot%8]
				var pos=Vector3((.57 if z==3.68 else 3.04)+place*.41,0,z+side*.72)
				group.multimesh.set_instance_transform(slot,Transform3D(Basis(Vector3.UP,yaw),pos))
				slot+=1

static func _tube(t,path,a,b):
	var right=Vector3.RIGHT
	var section=[]
	var length=0.
	for i in path.size():
		var axis=(path[mini(i+1,path.size()-1)]-path[maxi(0,i-1)]).normalized()
		if absf(axis.dot(right))>.99: right=Vector3.UP
		var across=axis.cross(right).normalized()
		right=across.cross(axis).normalized()
		if i>0: length+=path[i].distance_to(path[i-1])
		var ring=[]
		for j in 13:
			var angle=j*TAU/12.
			var radius=lerpf(a,b,float(i)/(path.size()-1))
			var point=path[i]+radius*(right*cos(angle)+across*sin(angle))
			ring.append([point,Vector2(length*1.52,j/48.)])
		if i>0:
			for j in 12:
				for h in [0,2,1,2,3,1]:
					var item=(section if h<2 else ring)[j+h%2]
					t.set_uv(item[1])
					t.add_vertex(item[0])
		section=ring
