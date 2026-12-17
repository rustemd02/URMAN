extends RefCounted

# Offsets measured along tangent.cross(UP). The flat strip includes both verges.
const STRIP = [-175.,-112.,-76.,-48.,-30.,-18.,-11.,-7.,0.,7.,11.,18.,30.,48.,76.,112.,175.]
const STEP = 5.0

static func rise(s:float, offset:float) -> float:
	var a = absf(offset)
	var wave = sin(s*.012+offset*.034)*.36 + cos(s*.021-offset*.041)*.17
	return smoothstep(7.,42.,a)*(wave*6.+1.2) + smoothstep(38.,175.,a)*(27.+wave*39.)

static func build(w) -> Curve3D:
	# Western orchard ridge, broad agricultural valley, southern uplands, home.
	var points = [
		Vector2(-336,70),Vector2(-485,70),Vector2(-860,155),Vector2(-1270,-65),
		Vector2(-1820,-128),Vector2(-2420,120),Vector2(-2830,65),Vector2(-3440,-258),
		Vector2(-3960,-276),Vector2(-4570,48),Vector2(-5100,105),Vector2(-5540,565),
		Vector2(-5470,1110),Vector2(-5660,1780),Vector2(-5500,2420),Vector2(-5640,3060),
		Vector2(-5450,3710),Vector2(-4810,4230),Vector2(-4050,4360),Vector2(-3320,4200),
		Vector2(-2620,4460),Vector2(-2060,4420),Vector2(-1320,4110),Vector2(-650,4160),
		Vector2(-20,3760),Vector2(70,3140),Vector2(-210,2510),Vector2(-170,1920),
		Vector2(76,1320),Vector2(-94,615),Vector2(-94,336)
	]
	var path = Curve3D.new()
	path.bake_interval = 2.
	var knots = PackedVector3Array()
	for i in points.size():
		var p = points[i]
		var y = 31.+sin(i*1.52)*13.+cos(i*.69)*17.
		if i<2: y=w._at(points[0])
		if i>=points.size()-2: y=w._at(points[-1])
		knots.append(Vector3(p.x,y,p.y))
	for i in knots.size():
		var a = knots[maxi(0,i-1)]
		var b = knots[mini(knots.size()-1,i+1)]
		var handle = (b-a)*.16
		if i==1: handle=Vector3(-65,0,0)
		if i==knots.size()-2: handle=Vector3(0,0,-94)
		path.add_point(knots[i],-handle,handle)
	var mat = ShaderMaterial.new()
	mat.shader=load("res://scenes/valley/ground.gdshader")
	mat.set_shader_parameter("span",-1.)
	mat.set_shader_parameter("grass",load(w.PAINT+"grass_verge_v2_albedo.png"))
	mat.set_shader_parameter("soil",load(w.PAINT+"damp_earth_v2_albedo.png"))
	mat.set_shader_parameter("stone",load(w.PAINT+"mossy_stone_v2_albedo.png"))
	var length = path.get_baked_length()
	print("District asphalt: ",roundi(length)," m")
	var count = ceili(length/STEP)
	for start in range(0,count,100):
		_chunk(w,path,mat,start,mini(start+100,count),length/count)
	return path

static func _chunk(w,path:Curve3D,mat:ShaderMaterial,start:int,end:int,step:float):
	var st = SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	st.set_material(mat)
	var length = path.get_baked_length()
	var width = STRIP.size()
	for i in range(start,end+1):
		var s = i*step
		var point = path.sample_baked(s)
		var side = (path.sample_baked(minf(length,s+1))-path.sample_baked(maxf(0,s-1))).cross(Vector3.UP).normalized()
		var seam = minf(s,length-s)
		var half_width = lerpf(2.2 if s<length*.5 else 3.6,3.5,smoothstep(0,90,seam))
		for j in width:
			var offset:float = STRIP[j]
			var v = point+side*offset
			v.y += rise(s,offset)
			if seam<55:
				var edge = Vector2(-336,70-offset) if s<length*.5 else Vector2(-94+offset,336)
				v.y = lerpf(w._at(edge),v.y,smoothstep(0,55,seam))
			st.set_uv(Vector2(absf(offset)-half_width,10.))
			st.add_vertex(v)
			if i==start or j==0: continue
			var k = (i-start)*width+j
			for idx in [k-width-1,k-1,k,k-width-1,k,k-width]:
				st.add_index(idx)
	st.generate_normals()
	var land = MeshInstance3D.new()
	land.mesh=st.commit()
	land.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	w.add_child(land)
	var col = CollisionShape3D.new()
	col.shape=land.mesh.create_trimesh_shape()
	w.terrain_body.add_child(col)
