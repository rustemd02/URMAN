extends RefCounted

static func _tuft(rng:RandomNumberGenerator) -> ArrayMesh:
	var shader = Shader.new()
	shader.code = """
shader_type spatial;
render_mode cull_disabled;
void vertex() {
	vec3 pos = (MODEL_MATRIX * vec4(VERTEX,1.)).xyz;
	float gust = sin(dot(pos.xz,vec2(.67,.28))+TIME*1.72)
		+ .33*sin(pos.z*2.7+TIME*3.4+pos.x);
	vec2 bend = vec2(.27,.12)*gust*pow(max(VERTEX.y,0.),2.);
	VERTEX.xz += vec2(dot(MODEL_MATRIX[0].xz,bend),dot(MODEL_MATRIX[2].xz,bend));
}
void fragment() {
	ALBEDO = COLOR.rgb;
	ROUGHNESS = .94;
}
"""
	var mat = ShaderMaterial.new()
	mat.shader = shader
	var tool = SurfaceTool.new()
	tool.begin(Mesh.PRIMITIVE_TRIANGLES)
	tool.set_material(mat)
	for i in 23:
		var root = Vector3(rng.randf_range(-.29,.29),-.035,rng.randf_range(-.29,.29))
		var across = Vector3.RIGHT.rotated(Vector3.UP,rng.randf_range(0,TAU))
		var bow = across.cross(Vector3.UP)*rng.randf_range(.04,.19)
		var h = rng.randf_range(.14,.46)
		var width = rng.randf_range(.007,.018)
		var mid = root+Vector3.UP*h*.61+bow*.26
		var tip = root+Vector3.UP*h+bow
		var base = Color(.28,.34,.19)
		var leaf = Color.WHITE.lerp(Color(1.,.72,.39),rng.randf()*.65)
		tool.set_normal((Vector3.UP+bow*1.6).normalized())
		for j in [0,1,2,2,1,3,2,3,4]:
			var point = [root,mid,tip][j>>1]
			var edge = width if j<2 else width*.67 if j<4 else 0.
			tool.set_color(base if j<2 else leaf if j<4 else Color(1.,1.,.87))
			tool.add_vertex(point+across*edge*(1 if j%2 else -1))
	return tool.commit()

static func _stone() -> ArrayMesh:
	var tool = SurfaceTool.new()
	tool.begin(Mesh.PRIMITIVE_TRIANGLES)
	var mat = StandardMaterial3D.new()
	mat.albedo_color = Color("948571")
	mat.roughness=1.
	mat.cull_mode=BaseMaterial3D.CULL_DISABLED
	tool.set_material(mat)
	for i in 6:
		var a = Vector3(.9,0,0).rotated(Vector3.UP,i*TAU/6.)
		var b = Vector3(.9,0,0).rotated(Vector3.UP,(i+1)*TAU/6.)
		var top = Vector3(.13,.56,.05)
		tool.set_normal((Vector3.UP+a*.5).normalized())
		for p in [a,top,b]: tool.add_vertex(p)
	return tool.commit()

static func build(w):
	var rng = RandomNumberGenerator.new()
	rng.seed = 15218
	w.pieces["grass"] = _tuft(rng)
	w.pieces["pebble"] = _stone()
	for index in mini(w.roads.size(),2):
		var path:Curve2D = w.roads[index]
		var count = floori(path.get_baked_length()/.34)
		for j in range(1,count):
			var s = j*.34
			var centre = path.sample_baked(s)
			var n = (path.sample_baked(s+.2)-path.sample_baked(s-.2)).normalized().orthogonal()
			for signum in [-1,1]:
				var side = n*signum
				var bank = centre+side*3.
				bank -= side*w._field(bank).r
				for k in 10:
					var p = bank+side*(.21+k*.39+rng.randf_range(-.17,.17))+n.orthogonal()*rng.randf_range(-.16,.16)
					var d = w._field(p)
					if d.g<.29 or d.r<.14 or w._at(p)<w.WATER+.1: continue
					var patch = .5+.26*sin(p.x*.62+p.y*.41)+.22*cos(p.y*.82)
					var tint = Color("657637").lerp(Color("ccb666"),patch*.77+rng.randf()*.21)
					var h = rng.randf_range(.64,1.3)*(.24+smoothstep(.15,1.55,d.r))*(.73+.54*patch)
					var basis = Basis(Vector3.UP,rng.randf()*TAU).scaled_local(Vector3(.93,h,.93))
					w._batch("grass",Transform3D(basis,w._point(p)),tint.srgb_to_linear())
				var q = bank+side*rng.randf_range(-.18,1.14)
				var field = w._field(q)
				if field.r<-.18 or field.g<.18 or w._at(q)<w.WATER+.1: continue
				var r = rng.randf_range(.023,.084)
				var spin = Basis(Vector3.UP,rng.randf()*TAU).scaled_local(Vector3(r,r*.85,r*.68))
				w._batch("pebble",Transform3D(spin,w._point(q,-.004)))
