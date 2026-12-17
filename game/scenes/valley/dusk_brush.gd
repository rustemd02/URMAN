extends RefCounted

# Shared stems with folded leaves for the wet bank and garden edges.
const UP=Vector3.UP
var rng=RandomNumberGenerator.new()
var builder:SurfaceTool

func _tri(a:Vector3,b:Vector3,c:Vector3,tint:Color):
	var n=(b-a).cross(c-a).normalized()
	if n.y<0.: n=-n
	builder.set_normal(n)
	builder.set_color(tint)
	builder.add_vertex(a)
	builder.add_vertex(b)
	builder.add_vertex(c)

func _stem(a:Vector3,b:Vector3,r:float,tint:Color):
	var axis=(b-a).normalized()
	var side=axis.cross(Vector3.RIGHT).normalized()*r
	for j in 3:
		var next=side.rotated(axis,TAU/3.)
		_tri(a+side,a+next,b+next*.6,tint)
		_tri(a+side,b+next*.6,b+side*.6,tint)
		side=next

func _bush():
	var bark=Color("64533c").srgb_to_linear()
	for branch in 16:
		var dir=Vector3.RIGHT.rotated(UP,branch*2.4)
		var offset=rng.randf_range(.15,.65)
		var root=dir*.12-UP*.06
		var point=root+dir*offset+UP*(rng.randf_range(.86,1.31)-offset*.6)
		_stem(root,point,.012,bark)
		for j in 6:
			var start=root.lerp(point,.22+.125*j)
			var lateral=dir.rotated(UP,rng.randf_range(.58,1.66)*(1 if j%2 else -1))
			var end=start+(lateral+UP*rng.randf_range(.44,1.58))*rng.randf_range(.14,.28)
			_stem(start,end,.004,bark)
			for k in 9:
				var p=start.lerp(end,(k+1.)/9.)
				var along=lateral.rotated(UP,(.95 if k%2 else -.95)+rng.randf_range(-.7,.7))
				var length=rng.randf_range(.075,.16)
				var rise=rng.randf_range(-.42,.61)
				var fold=p+(along*.52+UP*(.24+rise*.52))*length
				var tip=p+(along+UP*rise)*length
				var wing=along.cross(UP)*length*.29
				var tint=Color("405022").lerp(Color("879349"),rng.randf()).srgb_to_linear()
				tint=tint.darkened(.4*(1.-smoothstep(.15,1.1,p.y)))
				for s in [-1,1]:
					var rim=fold+wing*s-UP*length*.077
					_tri(p,rim,fold,tint)
					_tri(rim,tip,fold,tint)

func _reeds():
	for j in 19:
		var dir=Vector3.RIGHT.rotated(UP,j*2.4)
		var foot=dir*rng.randf_range(.01,.17)-UP*.11
		var h=rng.randf_range(.68,1.57)
		var tip=foot+UP*h+dir*rng.randf_range(.06,.43)
		var mid=foot.lerp(tip,.57)-dir*.075+UP*.095
		var side=dir.cross(UP)*rng.randf_range(.009,.021)
		var tint=Color("435b2a").lerp(Color("958348"),rng.randf()).srgb_to_linear()
		_tri(foot-side,foot+side,mid-side,tint)
		_tri(foot+side,mid+side,mid-side,tint)
		_tri(mid-side,mid+side,tip,tint)
		if j%7==0:
			var stalk=foot+UP*(h+.16)+dir*.12
			_stem(foot,stalk,.008,tint)
			_stem(stalk-UP*.17,stalk,.028,Color("5c351f").srgb_to_linear())

func build(w):
	rng.seed=121733
	var mat=ShaderMaterial.new()
	mat.shader=preload("dusk_garden.gdshader")
	mat.set_shader_parameter("leaf",w.atlas_tiles.leaf)
	for key in ["bush","rush"]:
		builder=SurfaceTool.new()
		builder.begin(Mesh.PRIMITIVE_TRIANGLES)
		builder.set_material(mat)
		if key=="bush": _bush()
		else: _reeds()
		builder.index()
		var mesh=builder.commit()
		w.pieces[key]=mesh
		w.bounds[key]=mesh.get_aabb()
	# The shoulders taper before each wicket and retain the clear sight line
	# from the bend down to the seated figure.
	for i in w.lots.size():
		var lot=w.lots[i]
		var f:Vector2=lot.front
		for j in (1 if i%3==0 else 2):
			var q:Vector2=lot.fence_edge-f*.53+f.orthogonal()*(-4.3+j*5.96+.31*sin(i))
			w._place("bush",q,i*1.94+j,rng.randf_range(.88,1.49))
	for side in [-1.,1.]:
		for i in 78:
			var q:Vector2=w.pier_start+Vector2(rng.randf_range(-2.2,3.8),side*rng.randf_range(1.87,8.9))
			var shore:float=w._at(q)-w.WATER
			if shore<-.68 or shore>.66: continue
			w._place("rush",q,rng.randf_range(0,TAU),rng.randf_range(.64,1.32))
		for i in 15:
			var q=Vector2(29.+i*1.02,46.+side*rng.randf_range(2.4,6.1))
			if w._field(q).g<.64 or w._field(q).r<.6: continue
			w._place("bush",q,i*.73,rng.randf_range(.46,1.39))
