extends RefCounted
## The long side of a plot runs across the street. Local +Z always points
## out of the front gate, towards the road, and +X towards the driveway.
const U = Vector3.UP
const SNOW = "e3ecf7"
const PAINT = ["497267","6c808c","754e3c","4b453d"]
const KIT = "res://assets/models/act1/urman_village_exterior_kit.glb"
var world
var rng = RandomNumberGenerator.new()
var panels = []
var wood: ShaderMaterial
var cube = BoxMesh.new().surface_get_arrays(0)

func build(w):
	world = w
	rng.seed = 19031963
	_complete_houses()
	_make_panels()
	for i in w.lots.size():
		_house(i,w.lots[i])
	_infill()

func _complete_houses():
	# VariantAPbr deliberately omits the original glass, snow and four
	# corners. Bring them back in dwelling space, excluding the parcel offset.
	var source = load(KIT).instantiate()
	var dwelling = source.find_child("VillageParcel_VariantA_TimberGable_Dwelling",true,false)
	var groups = {}
	for part in dwelling.get_children():
		if not part is MeshInstance3D: continue
		var name = String(part.name)
		if not ("Glass" in name or "RoofSnow" in name or "_Corner_" in name): continue
		for i in part.mesh.get_surface_count():
			var material = part.mesh.surface_get_material(i)
			if not groups.has(material):
				var tool = SurfaceTool.new()
				tool.begin(Mesh.PRIMITIVE_TRIANGLES)
				tool.set_material(material)
				groups[material] = tool
			groups[material].append_from(part.mesh,i,part.transform)
	for tool in groups.values():
		for key in ["house","house_dark"]:
			tool.commit(world.pieces[key])
	source.free()

	var shader = Shader.new()
	shader.code = """
shader_type spatial;
uniform sampler2D frost : source_color, repeat_enable, filter_linear_mipmap;
uniform float occupied;
varying vec3 local;
varying float seed;
void vertex() {
	local = VERTEX;
	seed = fract(sin(dot(MODEL_MATRIX[3].xz, vec2(.187,.573))) * 938.57);
}
void fragment() {
	vec2 p = vec2(local.x + local.z, local.y);
	float weave = texture(frost,p * vec2(.68,.75)).r;
	float folds = .5+.5*cos(p.x*39.+seed*21.);
	float lamp = .78+.22*cos(p.x*4.+seed*6.);
	float side_light = smoothstep(.18,.93,fract(seed*7.31));
	float gauze = .70+.30*smoothstep(.08,.33,abs(fract(p.x*.61+seed)-.5));
	lamp *= gauze*(.92+.59*side_light);
	float tint = .68+.41*weave+.17*folds;
	vec3 linen = mix(vec3(1.,.36,.09),vec3(1.,.65,.32),seed);
	ALBEDO = mix(vec3(.045,.078,.115),vec3(.29,.159,.079),occupied)*tint;
	EMISSION = linen*tint*lamp*occupied*1.42;
	ROUGHNESS = .25+.2*weave;
}
"""
	var frost = load("res://assets/textures/painterly/frost_window_v1_albedo.png")
	for key in ["house","hero","house_dark","hero_dark"]:
		var mesh = world.pieces[key]
		world.bounds[key] = mesh.get_aabb()
		for i in mesh.get_surface_count():
			var mat = mesh.surface_get_material(i)
			if not mat: continue
			var slot = mat.resource_name
			# The lit copy may have been duplicated without its imported name.
			if slot.is_empty() and not key.ends_with("_dark"):
				var original = world.pieces[key+"_dark"].surface_get_material(i)
				if original: slot = original.resource_name
			if "Glass" in slot or "Window" in slot:
				var glass = ShaderMaterial.new()
				glass.shader = shader
				glass.set_shader_parameter("frost",frost)
				glass.set_shader_parameter("occupied",0. if key.ends_with("_dark") else 1.)
				mesh.surface_set_material(i,glass)
			elif "RoofSnow" in slot:
				var snow = mat.duplicate()
				snow.albedo_texture = load("res://assets/textures/painterly/snow_roof_v1_albedo.png")
				snow.albedo_color = Color.WHITE
				snow.roughness = .89
				mesh.surface_set_material(i,snow)

func _house(i,lot):
	var p = lot.p
	var f = lot.front
	var side = f.orthogonal()
	var angle = atan2(f.x,f.y)
	var axis = Basis(U,angle)
	var dark = i%5!=0 if lot.far else i%7==6
	var key = "hero" if (i%5 in [0,2]) else "house"
	var scale_by = rng.randf_range(.89,.965) if key=="hero" else rng.randf_range(1.02,1.135)
	var location = p-side*(1.93 if key=="hero" else 1.56)+f*rng.randf_range(-.42,.49)
	var model = key+"_dark" if dark else key
	var bounds = world.bounds[model]
	var center = world._point(location,-.04)
	var origin = center-axis*Vector3(bounds.get_center().x,bounds.position.y,bounds.get_center().z)*scale_by
	world._batch(model,Transform3D(axis.scaled_local(Vector3.ONE*scale_by),origin))
	# Keep the contacts on the walls. Roof overhangs and open space beside
	# the porch shouldn't stop a walk or scrape a turning car.
	if key=="hero":
		_footing(origin,axis,scale_by,Vector2(1.658,-2.634),8.43,7.44)
		_footing(origin,axis,scale_by,Vector2(6.6,-5.01),1.5,2.7)
		world._solid(origin+axis*Vector3(-1.16,.145,1.61)*scale_by,Vector3(1.97,.29,1.14)*scale_by,axis)
	else:
		_footing(origin,axis,scale_by,Vector2(0,-1.6),6.02,5.82)
		_footing(origin,axis,scale_by,Vector2(3.75,-3.18),1.51,2.68)
	var shed = "shed" if i%3==0 else "barn"
	world._place_dark(shed,p+side*5.7-f*5.95,angle,4.52/maxf(world.bounds[shed].size.x,world.bounds[shed].size.z),true)
	var style = 3 if lot.far else posmod(i+floori(p.x*.13),3)
	var edge = p+f*6.66
	var left = edge-side*9.18
	var right = edge+side*9.18
	var height = rng.randf_range(.95,1.16)
	_line(left,edge+side*3.86,style,height)
	_line(edge+side*8.15,right,style,height)
	_line(left-f*13.9,left,3,1.15)
	_line(right,right-f*13.9,3,1.15)
	# Gateposts are separate from the pickets, leaving the full lane open.
	for a in [3.86,8.15]:
		var base = world._point(edge+side*a)
		world._box(base+U*.87,Vector3(.24,1.89,.25),"5a4939",axis)
		world._box(base+U*1.7,Vector3(.293,.14,.29),PAINT[style],axis)
		world._box(base+U*1.85,Vector3(.31,.1,.33),SNOW,axis)
	var post = world._point(edge+side*3.42+f*.132)
	world._box(post+U*1.05,Vector3(.48,.33,.23),"385c72",axis)
	world._box(post+U*1.24,Vector3(.54,.075,.29),SNOW,axis)
	world._box(post+U*1.12+axis.z*.118,Vector3(.31,.031,.013),"202f36",axis)
	if i%2: world._place("logs",p-side*7.52-f*2,angle,.59)
	if i%7==1: world._place("well",p-side*7.55+f*3.7,angle,.77)
	world._tree(p-side*7.84+f*1.17,rng.randf_range(6.6,11.))
	if i%3==0: world._tree(p-side*7.96-f*5.59,rng.randf_range(7.,12.))

func _footing(origin,rot,scale_by,p,width,depth):
	var c = origin+rot*Vector3(p.x,0,p.y)*scale_by
	world._solid(c+U*1.44*scale_by,Vector3(width,3.3,depth)*scale_by,rot)
	world._box(c-U*.25*scale_by,Vector3(width*.994,.55,depth*.994)*scale_by,"5f584e",rot)

# One instanced bay per span. The rails face the garden. Boards and exposed
# caps face the street. All styles share the wood shader and its texture.
func _make_panels():
	wood = ShaderMaterial.new()
	wood.shader = Shader.new()
	wood.shader.code = """
shader_type spatial;
uniform sampler2D grain : source_color, repeat_enable, filter_linear_mipmap;
void fragment() {
	vec3 wear = texture(grain,UV).rgb;
	vec3 tint = COLOR.rgb*(.82+wear*.78);
	float weather = .21*smoothstep(.22,.62,wear.r);
	ALBEDO = mix(tint,vec3(.39,.331,.274),weather);
	ROUGHNESS = .87;
}
"""
	wood.set_shader_parameter("grain",load("res://assets/textures/painterly/weathered_wood_boards_v3_albedo.png"))
	for style in PAINT.size():
		var frame = SurfaceTool.new()
		frame.begin(Mesh.PRIMITIVE_TRIANGLES)
		frame.set_material(wood)
		var count = 15 if style!=3 else 11
		var gap = 2.2/count
		var tone = Color(PAINT[style]).srgb_to_linear()
		for j in count:
			var x = gap*(j+.5)
			var crown = .115*sin(x*PI/2.2) if style==0 else .03*cos(x*PI/1.1)
			var high = 1.15+crown+.013*sin(j*91.)
			var board = tone*(.90+.17*absf(sin(j*2.7)))
			board.a = 1.
			_piece(frame,Vector3(x,high*.5-.043,.039),Vector3(gap*(.76 if style<2 else .945),high+.086,.042),board)
			if style<2:
				_piece(frame,Vector3(x,high+.011,.039),Vector3(gap*.77,.028,.064),Color(SNOW).srgb_to_linear())
		for y in [.29,.927]:
			_piece(frame,Vector3(1.1,y,-.021),Vector3(2.2,.091,.077),Color("675345").srgb_to_linear())
		if style>=2:
			_piece(frame,Vector3(1.1,1.173,.04),Vector3(2.2,.081,.099),tone)
			_piece(frame,Vector3(1.1,1.229,.04),Vector3(2.2,.045,.112),Color(SNOW).srgb_to_linear())
		_piece(frame,Vector3(0,.582,-.11),Vector3(.138,1.39,.141),Color("615044").srgb_to_linear())
		_piece(frame,Vector3(0,1.262,-.11),Vector3(.165,.092,.17),tone)
		_piece(frame,Vector3(0,1.328,-.11),Vector3(.181,.06,.18),Color(SNOW).srgb_to_linear())
		frame.index()
		var key = "palisade"+str(style)
		world.pieces[key] = frame.commit()
		panels.append(key)

func _piece(tool,center,size,color):
	var arrays = cube
	var pos = arrays[Mesh.ARRAY_VERTEX]
	var norms = arrays[Mesh.ARRAY_NORMAL]
	for index in arrays[Mesh.ARRAY_INDEX]:
		var p = pos[index]*size+center
		var uv = Vector2(p.x+p.z,p.y)
		tool.set_uv((uv if size.x<size.y else Vector2(uv.y,uv.x))*.78)
		tool.set_color(color)
		tool.set_normal(norms[index])
		tool.add_vertex(p)

func _line(a,b,style,height):
	var length = a.distance_to(b)
	var dir = (b-a).normalized()
	var count = maxi(1,roundi(length/2.2))
	var normal = Vector3(-dir.y,0.,dir.x)
	var axis = Basis(U,-dir.angle())
	var prev = world._point(a)
	for j in count:
		var end = world._point(a.lerp(b,float(j+1)/count))
		var basis = Basis((end-prev)/2.2,U*height,normal)
		world._batch(panels[style],Transform3D(basis,prev))
		prev = end
	# Split collision on long stretches so one pitched segment can't leave
	# an invisible wall above a descending shoulder.
	var sections = ceili(length/7.)
	for j in sections:
		var p = a.lerp(b,(j+.5)/sections)
		world._solid(world._point(p,.5*height),Vector3(length/sections,1.25*height,.135),axis)

func _infill():
	# Continue coherent rows only. Preserve every cross street and pedestrian
	# cut-through, even where adjoining gardens turn around the same bend.
	for lot in world.lots:
		var f = lot.front
		var side = f.orthogonal()
		var a = lot.p+side*9.18+f*6.66
		var nearest = 10.4
		var end = a
		for other in world.lots:
			if f.dot(other.front)<.916: continue
			var b = other.p-other.front.orthogonal()*9.18+other.front*6.66
			var displacement = b-a
			if displacement.dot(side)<.95 or absf(displacement.dot(f))>3.32: continue
			if displacement.length()<nearest:
				nearest = displacement.length()
				end = b
		if end==a: continue
		var clear = true
		for j in range(1,11):
			var p = a.lerp(end,j/11.)
			var field = world._field(p)
			if field.r<1.46 or field.g<.49:
				clear = false
				break
		if clear: _line(a,end,3,1.08)
