extends RefCounted

# Centres measured from the LOD0 glass (hero) and window recesses (house).
# The order is street, left/right returns, rear pair and enclosed porch.
static func _pane(p:Vector3, yaw:float, width:float, height:float, offset:float) -> Transform3D:
	var rot:=Basis(Vector3.UP,yaw)
	return Transform3D(rot.scaled_local(Vector3(width,height,1.)),p+rot.z*offset)

static func _panes(key:String) -> Array[Transform3D]:
	var panes:Array[Transform3D]=[]
	if key=="hero":
		for x in [.808,2.658,4.508]:
			panes.append(_pane(Vector3(x,1.686,1.0485),0.,.96,1.30,.0265))
		panes.append(_pane(Vector3(-2.5245,1.686,-2.034),-PI/2,.96,1.30,.0265))
		panes.append(_pane(Vector3(5.8405,1.686,-1.734),PI/2,.96,1.30,.0265))
		for x in [-.892,4.208]:
			panes.append(_pane(Vector3(x,1.686,-6.3165),PI,.96,1.30,.0265))
		panes.append(_pane(Vector3(7.2205,1.57,-5.009),PI/2,.70,.96,.0265))
	else:
		for x in [-1.74,0,1.74]:
			panes.append(_pane(Vector3(x,1.655,1.115),0.,.96,1.45,.027))
		panes.append(_pane(Vector3(-2.815,1.66,-.45),-PI/2,1.,1.44,.038))
		panes.append(_pane(Vector3(2.815,1.66,0),PI/2,1.,1.44,.038))
		panes.append(_pane(Vector3(-2.815,1.66,-2.75),-PI/2,1.,1.44,.038))
		for x in [-.97,.97]:
			panes.append(_pane(Vector3(x,1.665,-4.315),PI,.96,1.43,.038))
		panes.append(_pane(Vector3(4.315,1.57,-3.175),PI/2,.70,.96,.038))
	return panes

# One sash design per facade. The three front windows are ordered in the
# house's local coordinates, so a walk down either lane is repeatable.
enum Sash { TALL, TRANSOM, SIX, OFFSET, HIGH, VENT }
enum Drapes { OPEN, TIED, CAFE, SHEER, BLIND, LEFT, RIGHT }
enum Sill { EMPTY, PLANT, LAMP, BOOKS, CAT }
const FRONTS = [
	[Sash.SIX,     [Drapes.TIED, Drapes.OPEN, Drapes.LEFT],   [Sill.PLANT, Sill.EMPTY, Sill.BOOKS]],
	[Sash.HIGH,    [Drapes.CAFE, Drapes.LEFT, Drapes.CAFE],   [Sill.EMPTY, Sill.LAMP, Sill.PLANT]],
	[Sash.OFFSET,  [Drapes.RIGHT, Drapes.TIED, Drapes.SHEER], [Sill.BOOKS, Sill.EMPTY, Sill.EMPTY]],
	[Sash.TALL,    [Drapes.BLIND, Drapes.RIGHT, Drapes.OPEN], [Sill.EMPTY, Sill.BOOKS, Sill.PLANT]],
	[Sash.VENT,    [Drapes.OPEN, Drapes.CAFE, Drapes.TIED],   [Sill.LAMP, Sill.EMPTY, Sill.PLANT]],
	[Sash.TRANSOM, [Drapes.SHEER, Drapes.TIED, Drapes.LEFT],  [Sill.EMPTY, Sill.PLANT, Sill.EMPTY]],
	[Sash.TALL,    [Drapes.RIGHT, Drapes.OPEN, Drapes.TIED],  [Sill.LAMP, Sill.CAT, Sill.BOOKS]],
	[Sash.SIX,     [Drapes.CAFE, Drapes.TIED, Drapes.OPEN],   [Sill.EMPTY, Sill.EMPTY, Sill.PLANT]],
	[Sash.TRANSOM, [Drapes.LEFT, Drapes.OPEN, Drapes.CAFE],   [Sill.PLANT, Sill.EMPTY, Sill.EMPTY]],
	[Sash.VENT,    [Drapes.TIED, Drapes.SHEER, Drapes.OPEN],  [Sill.EMPTY, Sill.EMPTY, Sill.LAMP]],
	[Sash.HIGH,    [Drapes.SHEER, Drapes.LEFT, Drapes.TIED],  [Sill.EMPTY, Sill.BOOKS, Sill.PLANT]],
	[Sash.OFFSET,  [Drapes.TIED, Drapes.OPEN, Drapes.BLIND],  [Sill.EMPTY, Sill.PLANT, Sill.EMPTY]],
	[Sash.TALL,    [Drapes.OPEN, Drapes.TIED, Drapes.SHEER],  [Sill.BOOKS, Sill.EMPTY, Sill.EMPTY]],
	[Sash.SIX,     [Drapes.LEFT, Drapes.OPEN, Drapes.RIGHT],  [Sill.PLANT, Sill.EMPTY, Sill.LAMP]],
	[Sash.VENT,    [Drapes.BLIND, Drapes.CAFE, Drapes.OPEN],  [Sill.EMPTY, Sill.EMPTY, Sill.PLANT]],
	[Sash.HIGH,    [Drapes.TIED, Drapes.RIGHT, Drapes.OPEN],  [Sill.EMPTY, Sill.EMPTY, Sill.CAT]],
]
const PALETTE = ["ffc583", "ffe3ae", "ffa465", "f9eed1", "ffb377", "ffd09f"]

static func apply(w) -> void:
	var people := preload("dusk_residents.gd").new()
	w.add_child(people)
	var glass := QuadMesh.new()
	var mat := ShaderMaterial.new()
	mat.shader = preload("dusk_window.gdshader")
	mat.set_shader_parameter("shadows_atlas",people.view.get_texture())
	mat.set_shader_parameter("droplets", w.atlas_tiles["glass"])
	mat.set_shader_parameter("linen", w.atlas_tiles["linen"])
	mat.set_shader_parameter("veneer",w.atlas_tiles["pine"])
	people.materials.append(mat)
	w.shift.window_material=mat
	glass.material = mat

	var houses := []
	var start := Vector3(w.START.x, 0, w.START.y)
	for key in ["hero","house"]:
		if not w.batches.has(key): continue
		var panes := _panes(key)
		for xf: Transform3D in w.batches[key].xf:
			var windows: Array[Transform3D] = []
			for local in panes:
				var pane := xf * local
				w.shift.register_pane(pane,xf)
				windows.append(pane)
			houses.append({"panes":windows, "lot":w.shift.owners[xf.origin],
				"dist":windows[1].origin.distance_squared_to(start)})
	houses.sort_custom(func(a,b): return a.dist < b.dist)
	for i in houses.size():
		_furnish(w, glass, houses[i].panes, houses[i].lot, i)

static func _furnish(w, glass:QuadMesh, panes:Array[Transform3D], lot:int, rank:int):
	# A single material for the whole street. Per-pane data stays unchanged
	# while the world transform bends and moves with the house.
	var mm := MultiMesh.new()
	mm.transform_format = MultiMesh.TRANSFORM_3D
	mm.use_colors = true
	mm.use_custom_data = true
	mm.mesh = glass
	mm.instance_count = panes.size()
	var design:Array = FRONTS[lot]
	# The corner window and the matching return on the side wall belong
	# to the same room. A rear window shares the left return.
	var split := -1 if rank==0 or lot%4==0 else (0 if lot%2==0 else 2)
	var main := Color(PALETTE[lot%PALETTE.size()])
	var kitchen := Color(PALETTE[(lot+2)%PALETTE.size()])
	for j in panes.size():
		var front := j<3
		var centre := j==1
		var tv := rank==0 and centre
		var porch := j==panes.size()-1
		var right := j==4 or j==panes.size()-2 or porch
		var wall := j if front else (2 if right else 0)
		var adjacent := wall==split
		var curtain:int = design[1][wall]
		var object_id:int = design[2][j] if front else (Sill.PLANT if j==4 and lot%3==0 else Sill.EMPTY)
		var resident := 0
		if tv: resident=3
		elif centre and rank%3==2 and object_id!=Sill.CAT: resident=1+rank%2
		var hue := kitchen if adjacent else main
		var energy := .93+.12*cos(lot*2.13)
		if adjacent: energy=.49+.24*sin(lot*2.7)
		if not front: energy*=.71
		if object_id==Sill.LAMP: energy=1.27
		if object_id==Sill.CAT: energy=maxf(energy,1.05)
		if tv:
			hue=Color("84bfff")
			energy=1.26
		elif rank==0:
			# Blue light from the set reaches the rest of the front room.
			hue=Color("a5c8e7")
			energy=.79 if front else .68
			if object_id==Sill.CAT: energy=1.04
			resident=4 if front else 5
		if porch: energy*=.35
		var col := hue.srgb_to_linear()*(energy*.5)
		col.a=1.
		mm.set_instance_color(j,col)
		var signature := (float(lot*9+j)+.5)/144.
		var cloth_color := (float(lot)+.5)/FRONTS.size()
		mm.set_instance_custom_data(j,Color(design[0]+signature,curtain+cloth_color,object_id,resident))
		mm.set_instance_transform(j,panes[j])
		if centre:
			if tv: w.tv_pos=panes[j].origin
			w.shift.add_spill(w,panes[j],rank,hue,energy)
	var node := MultiMeshInstance3D.new()
	node.multimesh=mm
	node.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	w.add_child(node)
