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
		var tangent := axis.cross(d)*sin(PI/count)*.72
		var bowl := p+d*.59+axis*r*.21
		var last := p+d*.05
		for j in 9:
			var theta := (j+1)*TAU/9
			var point := bowl-d*.56*cos(theta)+tangent*sin(theta)+axis*r*(.12*sin(2*theta)-.18*cos(theta))
			_tri(t,bowl,last,point,col.darkened(.16+.16*cos(theta)))
			last=point
		_tri(t,p+axis*r*0.23,p+d*0.29,p+d.rotated(axis,TAU/count)*0.29,core)

static func _clump(rng: RandomNumberGenerator, ix: int, mat: Material) -> ArrayMesh:
	var t := SurfaceTool.new()
	t.begin(Mesh.PRIMITIVE_TRIANGLES)
	t.set_material(mat)
	var pink := Color(["a94a5b","da9393","883953","e0cab5","e09172"][ix]).srgb_to_linear()
	var green := Color(["576936","556f43","506635","718045","587146"][ix]).srgb_to_linear()
	for j in 5:
		var tall := j==0 and ix<3
		var h := rng.randf_range(1.13,1.66) if tall else rng.randf_range(0.19,0.44)
		var p := Vector3(rng.randf_range(-0.108,0.108),-0.045,rng.randf_range(-0.108,0.108))
		var stem := Vector3(rng.randf_range(-0.048,0.048),h,rng.randf_range(-0.048,0.048))
		for axis in [Vector3.RIGHT,Vector3.BACK]:
			var width: Vector3 = axis*(0.008 if tall else 0.003)
			_tri(t,p-width,p+width,p+stem,green)
		for k in (10 if tall else 5):
			var dir := Vector3.RIGHT.rotated(UP,k*2.4+j)
			var base := p+stem*(k*0.066+0.07)
			var length := rng.randf_range(0.078,0.147)
			var middle := base+(dir*0.52+UP*0.52)*length
			var wing := dir.cross(UP)*length*(0.32 if tall else 0.095)
			var tip := base+(dir+UP*0.32)*length
			var tint := green*rng.randf_range(0.64,1.32)
			tint.a = 1.0
			var previous := base
			for n in 10:
				var turn := TAU*(n+1)/10
				var point := base+(tip-base)*(.5-.5*cos(turn))+wing*sin(turn)*(.94+.09*cos(turn*5))
				_tri(t,middle,previous,point,tint.darkened(.11+.08*sin(turn)))
				previous=point
		if tall:
			for k in 6:
				var dir := Vector3.RIGHT.rotated(UP,k*2.4)
				_flower(t,p+stem*(0.59+0.077*k)+dir*0.027,(dir+UP*0.46).normalized(),0.053-k*0.003,pink,5)
		elif j%3==0:
			_flower(t,p+stem,stem.normalized(),0.021,Color("eae1c9").srgb_to_linear(),8)
	# Low arching leaves fill the shadow beneath the larger stems.
	for i in 19:
		var dir := Vector3.RIGHT.rotated(UP,i*2.4)
		var base := dir*rng.randf_range(0.03,0.135)-UP*0.024
		var knee := base+dir*0.045+UP*rng.randf_range(0.082,0.18)
		var wing := dir.cross(UP)*rng.randf_range(0.009,0.024)
		var tip := knee+dir*rng.randf_range(0.033,0.098)-UP*0.038
		_tri(t,base,knee-wing,knee+wing,green.darkened(0.32))
		_tri(t,knee-wing,tip,knee+wing,green)
	t.index()
	return t.commit()

static func build(w) -> void:
	var rng := RandomNumberGenerator.new()
	rng.seed = 4193
	var mat := ShaderMaterial.new()
	mat.shader=preload("dusk_garden.gdshader")
	mat.set_shader_parameter("leaf",w.atlas_tiles.leaf)
	for i in 5:
		w.pieces["flower_"+str(i)] = _clump(rng,i,mat)
	for lot in w.lots:
		var f: Vector2 = lot.front
		if not lot.has("fence_edge"):
			continue
		var edge: Vector2 = lot.fence_edge
		var palette := rng.randi_range(0,2)
		# 1.32 m to the path centre, leaving 0.69 m on the verge.
		# Keep the entire crown inside this strip and clear of both posts.
		var x := -5.57
		while x < 3.03:
			var depth := rng.randf_range(0.267,0.396)
			var q := edge+f.orthogonal()*x+f*depth
			var rot := Basis(UP,rng.randf_range(0,TAU)).scaled_local(Vector3(0.77,rng.randf_range(0.63,1.08),0.77))
			w._batch("flower_"+str(rng.randi_range(3,4)),Transform3D(rot,w._point(q)))
			x += rng.randf_range(0.16,0.255)
			if rng.randf()<0.08:
				x += rng.randf_range(0.12,0.59)
		for bed in rng.randi_range(1,3):
			var start := -5.36+bed*2.72+rng.randf_range(0.03,1.36)
			for j in rng.randi_range(2,5):
				var q := edge+f.orthogonal()*(start+j*0.21)+f*rng.randf_range(0.267,0.342)
				var rot := Basis(UP,rng.randf_range(0,TAU)).scaled_local(Vector3(0.78,rng.randf_range(0.75,1.11),0.78))
				w._batch("flower_"+str(palette),Transform3D(rot,w._point(q)))
