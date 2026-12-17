extends RefCounted

static func _tuft(rng:RandomNumberGenerator,leaf_tile:Texture2D) -> ArrayMesh:
	var shader = Shader.new()
	shader.code = """
shader_type spatial;
render_mode cull_disabled;
uniform sampler2D blade : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
void vertex() {
	vec3 pos = (MODEL_MATRIX * vec4(VERTEX,1.)).xyz;
	float gust = sin(dot(pos.xz,vec2(.67,.28))+TIME*1.72)
		+ .33*sin(pos.z*2.7+TIME*3.4+pos.x);
	vec2 bend = vec2(.39,.17)*gust*pow(max(VERTEX.y,0.),2.);
	VERTEX.xz += vec2(dot(MODEL_MATRIX[0].xz,bend),dot(MODEL_MATRIX[2].xz,bend));
}
void fragment() {
	vec3 veins = texture(blade, UV).rgb;
	ALBEDO = COLOR.rgb * (.42+veins*3.1);
	ROUGHNESS = .94;
}
"""
	var mat = ShaderMaterial.new()
	mat.shader = shader
	mat.set_shader_parameter("blade",leaf_tile)
	var tool = SurfaceTool.new()
	tool.begin(Mesh.PRIMITIVE_TRIANGLES)
	tool.set_material(mat)
	for i in 15:
		var root = Vector3(rng.randf_range(-.116,.116),-.021,rng.randf_range(-.116,.116))
		var across = Vector3.RIGHT.rotated(Vector3.UP,rng.randf_range(0,TAU))
		var bow = across.cross(Vector3.UP)*rng.randf_range(.014,.082)
		var h = rng.randf_range(.092,.33)
		var width = rng.randf_range(.003,.009)
		var mid = root+Vector3.UP*h*.61+bow*.26
		var tip = root+Vector3.UP*h+bow
		var base = Color(.28,.34,.19)
		var leaf = Color.WHITE.lerp(Color(1.,.72,.39),rng.randf()*.65)
		tool.set_normal((Vector3.UP+bow*1.6).normalized())
		for j in [0,1,2,2,1,3,2,3,4]:
			var point = [root,mid,tip][j>>1]
			var edge = width if j<2 else width*.67 if j<4 else 0.
			var u = .5 if j==4 else float(j%2)
			tool.set_uv(Vector2(.24+fmod(i*.19,.39)+u*.042,.17+float(j>>1)*.32))
			tool.set_color(base if j<2 else leaf if j<4 else Color(1.,1.,.87))
			tool.add_vertex(point+across*edge*(1 if j%2 else -1))
	return tool.commit()

static func _stone(gravel_tile:Texture2D) -> ArrayMesh:
	var tool = SurfaceTool.new()
	tool.begin(Mesh.PRIMITIVE_TRIANGLES)
	var mat = StandardMaterial3D.new()
	mat.albedo_texture = gravel_tile
	mat.texture_repeat = true
	mat.roughness=1.
	mat.cull_mode=BaseMaterial3D.CULL_DISABLED
	tool.set_material(mat)
	for i in 6:
		var a = Vector3(.9,0,0).rotated(Vector3.UP,i*TAU/6.)
		var b = Vector3(.9,0,0).rotated(Vector3.UP,(i+1)*TAU/6.)
		var top = Vector3(.13,.56,.05)
		tool.set_normal((Vector3.UP+a*.5).normalized())
		for p in [a,top,b]:
			tool.set_uv(Vector2(.87,.158)+Vector2(p.x,p.z)*.017)
			tool.add_vertex(p)
	return tool.commit()

static func build(w):
	var rng = RandomNumberGenerator.new()
	rng.seed = 15218
	w.pieces["grass"] = _tuft(rng,w.atlas_tiles["leaf"])
	w.pieces["pebble"] = _stone(w.atlas_tiles["gravel"])
	# Irregular seed clusters follow the narrow planted strip. Reject
	# crossings and gates against the whole distance map, not just this path.
	for path in w.roads:
		var length:float = path.get_baked_length()
		var s = .08
		while s<length-.08:
			var centre:Vector2 = path.sample_baked(s)
			var n:Vector2 = (path.sample_baked(s+.08)-path.sample_baked(s-.08)).normalized().orthogonal()
			for signum in [-1,1]:
				var side = n*signum
				var density = .5+.21*sin(s*2.7+signum)+.24*cos(s*1.42-signum)
				for k in rng.randi_range(2,5):
					var lateral = rng.randf_range(.598,1.30)
					var p = centre+side*lateral+n.orthogonal()*rng.randf_range(-.12,.12)
					var d = w._field(p)
					if d.g<.11 or d.r<-.04 or w._at(p)<w.WATER+.1: continue
					var patch = .46+.19*sin(p.x*1.62+p.y*.41)+.15*cos(p.y*1.82)+.17*rng.randf()
					var tint = Color("59692e").lerp(Color("ac994e"),patch)
					var h = rng.randf_range(.51,1.22)*(.22+smoothstep(.58,1.31,lateral))*(.48+.85*density)
					var basis = Basis(Vector3.UP,rng.randf()*TAU).scaled_local(Vector3(rng.randf_range(.54,1.12),h,rng.randf_range(.61,1.15)))
					w._batch("grass",Transform3D(basis,w._point(p)),tint.srgb_to_linear())
				if rng.randf()>.36: continue
				var q = centre+side*rng.randf_range(.13,.82)
				for chip in rng.randi_range(1,4):
					var pos = q+Vector2(rng.randf_range(-.1,.1),rng.randf_range(-.1,.1))
					if w._at(pos)<w.WATER+.1: continue
					var r = .009+.033*pow(rng.randf(),2.)
					var spin = Basis(Vector3.UP,rng.randf()*TAU).scaled_local(Vector3(r,r*.61,r*rng.randf_range(.4,.96)))
					w._batch("pebble",Transform3D(spin,w._point(pos,-.001)))
			s+=rng.randf_range(.085,.24)
