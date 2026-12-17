extends RefCounted

const UP := Vector3.UP

static func _tri(t: SurfaceTool, a: Vector3, b: Vector3, c: Vector3, color: Color) -> void:
	t.set_color(color)
	t.set_normal((b-a).cross(c-a).normalized())
	t.add_vertex(a)
	t.add_vertex(b)
	t.add_vertex(c)

static func _flower(t: SurfaceTool, p: Vector3, axis: Vector3, r: float, col: Color, count: int) -> void:
	var u := axis.cross(Vector3.RIGHT if absf(axis.x)<0.85 else Vector3.BACK).normalized()
	var v := axis.cross(u)
	var core := Color("f6ae38").srgb_to_linear()
	for i in count:
		var a := TAU*i/count
		var d := (u*cos(a)+v*sin(a))*r
		var tangent := axis.cross(d)*sin(PI/count)*0.84
		var rim := p+d+axis*r*0.32
		var left := rim-tangent
		var right := rim+tangent
		var base := p+d*0.12
		_tri(t,base,left,right,col)
		_tri(t,left,rim+d*0.16,right,col.lightened(0.06))
		_tri(t,p+axis*r*0.23,p+d*0.29,p+d.rotated(axis,TAU/count)*0.29,core)

static func _clump(rng: RandomNumberGenerator, ix: int, mat: Material) -> ArrayMesh:
	var t := SurfaceTool.new()
	t.begin(Mesh.PRIMITIVE_TRIANGLES)
	t.set_material(mat)
	var pink := Color(["d24969","ef91a1","ae3656","ffd2bc","ee7585"][ix]).srgb_to_linear()
	var green := Color("61813c").srgb_to_linear()
	for j in 5:
		var tall := j==0 and ix<3
		var h := rng.randf_range(1.13,1.66) if tall else rng.randf_range(0.27,0.53)
		var p := Vector3(rng.randf_range(-0.15,0.15),-0.045,rng.randf_range(-0.15,0.15))
		var stem := Vector3(rng.randf_range(-0.09,0.09),h,rng.randf_range(-0.09,0.09))
		for axis in [Vector3.RIGHT,Vector3.BACK]:
			var width: Vector3 = axis*(0.008 if tall else 0.003)
			_tri(t,p-width,p+width,p+stem,green)
		for k in (10 if tall else 5):
			var dir := Vector3.RIGHT.rotated(UP,k*2.4+j)
			var base := p+stem*(k*0.066+0.07)
			var length := rng.randf_range(0.11,0.21)
			var middle := base+(dir*0.52+UP*0.52)*length
			var wing := dir.cross(UP)*length*(0.32 if tall else 0.095)
			var tip := base+(dir+UP*0.32)*length
			var tint := green*rng.randf_range(0.64,1.32)
			tint.a = 1.0
			_tri(t,base,middle-wing,tip,tint)
			_tri(t,base,tip,middle+wing,tint*Color(0.76,0.87,0.75))
		if tall:
			for k in 6:
				var dir := Vector3.RIGHT.rotated(UP,k*2.4)
				_flower(t,p+stem*(0.59+0.077*k)+dir*0.027,(dir+UP*0.46).normalized(),0.071-k*0.004,pink,5)
		else:
			_flower(t,p+stem,stem.normalized(),0.031,Color("fff5d9").srgb_to_linear(),8)
	t.index()
	return t.commit()

static func build(w) -> void:
	var rng := RandomNumberGenerator.new()
	rng.seed = 4193
	var mat := StandardMaterial3D.new()
	mat.vertex_color_use_as_albedo = true
	mat.cull_mode = BaseMaterial3D.CULL_DISABLED
	mat.roughness = 0.93
	for i in 5:
		w.pieces["flower_"+str(i)] = _clump(rng,i,mat)
	for lot in w.lots:
		var f: Vector2 = lot.front
		var edge: Vector2 = lot.get("fence_edge", lot.p+f*7.5)
		var palette := rng.randi_range(0,2)
		for bed in 3:
			var start := -8.67+bed*4.12+rng.randf_range(0.0,0.55)
			for j in 8:
				var tall := j%3==0
				var depth := rng.randf_range(0.34,0.48) if tall else rng.randf_range(0.57,0.85)
				var q := edge+f.orthogonal()*(start+j*0.415)+f*depth
				if w._field(q).r < 0.65:
					continue
				var rot := Basis(UP,rng.randf_range(0,TAU)).scaled(Vector3.ONE*rng.randf_range(0.81,1.15))
				w._batch("flower_"+str(palette if tall else rng.randi_range(3,4)),Transform3D(rot,w._point(q)))
