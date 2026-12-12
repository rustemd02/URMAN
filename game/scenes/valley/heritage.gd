extends RefCounted
## The former trading street. Original facade studies for the winter village.
## The public rooms are closed in this driving scene.
const SNOW = "eef4ff"
const IVORY = "ebdaba"
const SHADE = "463c36"
const EAVES = "304d46"
const IRON = "2d3539"
const STONE = "89786b"
const WALL = 0
const BRICK = 1
const SIDING = 2

var village
var base: Vector3
var face: Transform3D
var shell: SurfaceTool
var finish: ShaderMaterial
var windows := 0

func build(world):
	village = world
	# All three shells use one material and one draw per building. Profiles,
	# lights and trim belong to the same batches as the rest of the street.
	var shader := Shader.new()
	shader.code = """
shader_type spatial;
uniform sampler2D grain : source_color, repeat_enable, filter_linear_mipmap;
varying vec3 point;
varying vec3 axis;
void vertex() {
	point = VERTEX;
	axis = NORMAL;
}
void fragment() {
	vec3 color = COLOR.rgb;
	if (UV.x > .5) {
		bool brick = UV.x < 1.5;
		vec2 p = vec2(abs(axis.x) > .5 ? point.z : point.x, point.y);
		vec2 cell = p * (brick ? vec2(3.72, 12.2) : vec2(.25, 6.7));
		vec2 aa = fwidth(cell);
		if (brick) cell.x += .5 * mod(floor(cell.y), 2.);
		float wear = texture(grain, p * vec2(.43, .69)).r;
		float grain_factor = .89 + .42 * wear;
		vec2 id = floor(cell);
		float value = fract(sin(dot(vec2(brick ? id.x : 0., id.y),vec2(12.4,87.7))) * 31975.);
		float clarity = 1. - smoothstep(.16, .95, aa.y);
		vec2 edge = abs(fract(cell)-.5);
		vec2 line = smoothstep(vec2(.481,.455) - aa * .55, vec2(.5) + aa * .55, edge);
		color *= grain_factor * (1. + (value-.5) * clarity * .25);
		color = mix(color, brick ? vec3(.34,.255,.18) : color*.28,
			clarity * (brick ? max(line.x,line.y)*.66 : line.y));
	}
	ALBEDO = color;
	ROUGHNESS = .87;
}
"""
	finish = ShaderMaterial.new()
	finish.shader = shader
	finish.set_shader_parameter("grain", load("res://assets/textures/realism_20260929/public_red_brick_source_v1_basecolor.png"))
	_museum()
	_archive()
	_mansion()
	village = null

func _begin(at: Vector2):
	base = village._point(at)
	shell = SurfaceTool.new()
	shell.begin(Mesh.PRIMITIVE_TRIANGLES)
	shell.set_material(finish)
	_front()

func _end(label: String):
	var mesh := MeshInstance3D.new()
	mesh.name = label
	mesh.mesh = shell.commit()
	mesh.position = base
	village.add_child(mesh)

# Local X across the frontage, Y up, Z out from the wall in metres.
func _front(angle = 0., depth = 5.):
	var r := Basis(Vector3.UP, angle)
	face = Transform3D(r, base + r.z * depth)

func _trim(x, y, z, width, height, depth, paint, slope = 0.):
	var rot := face.basis * Basis(Vector3.BACK, slope)
	village._box(face * Vector3(x,y,z), Vector3(width,height,depth), paint, rot)

func _light(x, y, z, width, height, depth, paint):
	village._glow(face * Vector3(x,y,z), Vector3(width,height,depth), paint, face.basis)

func _triangle(a: Vector3, b: Vector3, c: Vector3, outside: Vector3, paint: String, kind = WALL):
	var n := (c-a).cross(b-a).normalized()
	var flip := n.dot(outside) < 0.
	shell.set_normal(-n if flip else n)
	shell.set_color(Color(paint).srgb_to_linear())
	shell.set_uv(Vector2(kind,0))
	shell.add_vertex(a)
	shell.add_vertex(c if flip else b)
	shell.add_vertex(b if flip else c)

func _quad(a, b, c, d, outside, paint, kind = WALL):
	_triangle(a,b,c,outside,paint,kind)
	_triangle(c,d,a,outside,paint,kind)

func _walls(w, bottom, top, color, kind, depth = 10.):
	for side in [-1,1]:
		var z = side*depth*.5
		var x = side*w*.5
		_quad(Vector3(-x,bottom,z),Vector3(x,bottom,z),Vector3(x,top,z),Vector3(-x,top,z),Vector3.BACK*side,color,kind)
		_quad(Vector3(x,bottom,z),Vector3(x,bottom,-z),Vector3(x,top,-z),Vector3(x,top,z),Vector3.RIGHT*side,color,kind)

func _foundation(width, height):
	village._box(base+Vector3.UP*.09,Vector3(width+.18,.78,10.18),"71695f")
	village._box(base+Vector3.UP*.48,Vector3(width+.29,.11,10.29),STONE)
	village._solid(base+Vector3.UP*(height*.5-.12),Vector3(width+.15,height+.24,10.15))

func _hip(width, eave, rise, metal):
	# A continuous hip, with actual sloped faces and a separate snowy lip.
	var x = width*.5+.52
	var z = 5.54
	var left := Vector3(-(x-z),eave+rise,0)
	var right := Vector3(x-z,eave+rise,0)
	for sign_ in [-1,1]:
		var a := Vector3(-x,eave,z*sign_)
		var b := Vector3(x,eave,z*sign_)
		_quad(a,b,right,left,Vector3.UP,SNOW)
		var c := Vector3(x*sign_,eave,z)
		var d := Vector3(x*sign_,eave,-z)
		var apex := right if sign_==1 else left
		_triangle(c,d,apex,Vector3.UP,"dfe8f3")
		village._box(base+Vector3(0,eave-.13,z*sign_),Vector3(x*2,.24,.14),metal)
		village._box(base+Vector3(x*sign_,eave-.13,0),Vector3(.14,.24,z*2),metal)
		village._box(base+Vector3(0,eave-.015,z*sign_),Vector3(x*2+.06,.117,.18),SNOW)
		village._box(base+Vector3(x*sign_,eave-.015,0),Vector3(.18,.117,z*2),SNOW)
		village._beam(base+c,base+apex,.071,"d8e1e9")
		village._beam(base+d,base+apex,.071,"d8e1e9")
	village._box(base+Vector3.UP*(eave-.23),Vector3(width+.94,.12,11.),"544c40")
	village._box(base+Vector3.UP*(eave-.34),Vector3(width+.47,.17,10.47),metal)
	village._box(base+Vector3.UP*(eave+rise),Vector3((x-z)*2+.14,.12,.18),SNOW)

func _stack(x, z, bottom, top):
	var origin := base+Vector3(x,0,z)
	village._box(origin+Vector3.UP*((bottom+top)*.5),Vector3(.65,top-bottom,.54),"895543")
	village._box(origin+Vector3.UP*(top-.15),Vector3(.78,.24,.66),"693d30")
	village._box(origin+Vector3.UP*top,Vector3(.86,.12,.75),STONE)
	village._box(origin+Vector3.UP*(top+.07),Vector3(.89,.07,.78),SNOW)
	village._box(origin+Vector3.UP*(top+.12),Vector3(.45,.04,.32),"27282b")

func _sash(x, y, width, height, tint, lit, timber = false, fancy = false):
	windows += 1
	var half = width*.5
	var top = y+height*.5
	var bottom = y-height*.5
	_trim(x,y,.032,width+.23,height+.21,.068,SHADE)
	if lit:
		_light(x,y,.081,width-.08,height-.09,.038,"ffb067" if windows%3 else "ffcc89")
		# Half-closed curtains in the lit rooms, set behind the glazing bars.
		_light(x+width*.315,y,.105,width*.22,height-.1,.017,"c8753b")
		if windows%2:
			_light(x-width*.32,y,.105,width*.21,height-.1,.017,"cf8046")
	else:
		_trim(x,y,.079,width-.08,height-.09,.037,"2a3943" if windows%2 else "394752")
		_trim(x,top-.29,.104,width-.08,.48,.018,"526574")
	for side in [-1,1]:
		_trim(x+side*half,y,.13,.114,height+.1,.125,tint)
		_trim(x,y+side*height*.5,.13,width+.13,.118,.123,tint)
		if timber:
			_trim(x+(half+.115)*side,y-.025,.103,.119,height+.26,.112,tint)
			_trim(x+(half+.134)*side,y,.165,.027,height+.08,.024,"b99c6b")
	_trim(x,y,.132,.048,height,.072,tint)
	_trim(x,top-.54,.133,width+.025,.067,.088,tint)
	_trim(x,bottom-.116,.146,width+.43,.134,.31,tint if timber else STONE)
	_trim(x,bottom-.044,.247,width+.46,.061,.17,SNOW)
	if timber:
		_trim(x,top+.138,.127,width+.42,.18,.165,tint)
		_trim(x,top+.258,.175,width+.57,.083,.237,"bca577")
		_trim(x,top+.315,.178,width+.61,.073,.25,SNOW)
		if fancy:
			for side in [-1,1]:
				_trim(x+side*(half+.111),bottom-.25,.132,.14,.21,.139,tint)
				_trim(x+side*width*.29,top+.137,.218,.36,.065,.028,"49766d")
			_trim(x,top+.14,.213,.108,.108,.04,"47706a",PI*.25)
	elif fancy:
		# Segmental relieving arch in the brickwork above the opening.
		var radius = half+.115
		for k in range(-4,5):
			var t = k/4.5
			_trim(x+t*radius,top+.245-.135*t*t,.118,radius*.216,.24 if k else .296,.21,
				"b86746" if k%2 else "d5956a",atan(-.27*t/radius))
		for side in [-1,1]:
			_trim(x+(half+.119)*side,y,.079,.119,height+.178,.117,"a15a42")

func _entry(x, width, color):
	var half = width*.5
	_trim(x,1.56,.058,width+.27,2.38,.2,SHADE)
	for side in [-1,1]:
		var leaf = x+side*width*.25
		_trim(leaf,1.53,.168,half-.02,2.25,.085,color)
		for y in [.86,1.99]:
			_trim(leaf,y,.221,half-.18,.81,.053,"3e332a")
			_trim(leaf,y,.249,half-.245,.72,.036,color)
		_trim(x+side*(half+.085),1.53,.173,.162,2.34,.23,IVORY)
		_trim(x+side*.104,1.38,.284,.037,.226,.083,"d2ae66")
	_trim(x,2.795,.137,width+.36,.28,.192,IVORY)
	_light(x,2.786,.242,width,.17,.036,"ffd291")
	for i in [-1,0,1]:
		_trim(x+i*.35,2.791,.261,.038,.193,.041,IRON)
	for i in 3:
		var step = .142*(3-i)
		_trim(x,step*.5,.722+i*.168,width+.84,step,1.53+i*.336,STONE)
		_trim(x,step-.021,1.471+i*.336,width+.88,.061,.088,"aba598")
		for side in [-1,1]:
			_trim(x+side*(half+.187),step+.029,1.31+i*.336,.43,.075,.36,SNOW)
	village._solid(face*Vector3(x,.174,1.03),Vector3(width+.81,.35,2.15),face.basis)
	# Pressed metal awning with two wrought-iron triangular brackets.
	var angle := .195
	var tilt := face.basis*Basis(Vector3.RIGHT,angle)
	var size := Vector3(width+1.32,.11,1.74)
	village._box(face*Vector3(x,3.225,.82),size,EAVES,tilt)
	village._box(face*Vector3(x,3.332,.837),size+Vector3(.052,.025,.025),SNOW,tilt)
	_trim(x,3.028,1.66,width+1.38,.145,.12,EAVES)
	for side in [-1,1]:
		var a = x+side*(half+.37)
		_trim(a,2.71,.042,.062,.965,.13,IRON)
		_trim(a,3.0,.786,.06,.062,1.57,IRON)
		var start: Vector3 = face*Vector3(a,2.234,.09)
		village._beam(start,face*Vector3(a,3.0,1.41),.054,IRON)
		_trim(a,2.86,.51,.041,.272,.05,IRON)
		_trim(a,2.924,.871,.041,.148,.05,IRON)
	# Framed lamps beneath the awning. All light panes share the village batch.
	for side in [-1,1]:
		var a = x+side*(half+.372)
		_trim(a,2.013,.071,.18,.346,.166,IRON)
		_light(a,2.024,.191,.157,.257,.16,"ffc57f")
		for dy in [-.144,.144]:
			_trim(a,2.024+dy,.183,.24,.055,.219,IRON)
		for dx in [-.078,.078]:
			_trim(a+dx,2.024,.263,.018,.304,.019,IRON)

func _drains(width, eave, stand_off):
	# Run the eaves gutter back to two downpipes at the corner pilasters.
	_trim(0,eave-.207,.617,width+1.1,.087,.107,"4f5c59")
	for side in [-1,1]:
		var x = (width*.5-.124)*side
		var head := Vector3(x,eave-.336,.609)
		var bend := Vector3(x,eave-.774,stand_off)
		var foot := Vector3(x,.41,stand_off)
		_trim(x,eave-.294,.611,.196,.17,.176,"4d5957")
		village._beam(face*head,face*bend,.108,"596966")
		_trim(x,(foot.y+bend.y)*.5,stand_off,.107,bend.y-foot.y,.107,"596966")
		village._beam(face*foot,face*(foot+Vector3(0,-.196,.29)),.11,"52615d")
		for j in 3:
			_trim(x,lerpf(foot.y,bend.y,.1+j*.41),stand_off*.5,.135,.066,stand_off+.134,IRON)

func _cornice(width, y):
	for course in 3:
		var ledge = .14+course*.13
		village._box(base+Vector3.UP*(y+.107*course),Vector3(width+ledge,.114,10.+ledge),
			"bf8e6d" if course==1 else "9b5743")
	village._box(base+Vector3.UP*(y+.301),Vector3(width+.45,.076,10.45),SNOW)
	for k in range(-floori(width/.66),floori(width/.66)+1):
		_trim(k*.33,y-.111,.085,.173,.149,.174,"b97957")

func _museum():
	_begin(Vector2(-32,-22))
	_foundation(15.,7.53)
	_walls(15.,.505,3.94,"a45c44",BRICK)
	_walls(15.,3.91,7.55,"437169",SIDING)
	_cornice(15.,3.593)
	_hip(15.,7.81,2.9,EAVES)
	_stack(4.47,-1.23,7.7,11.38)
	_stack(-4.52,1.38,7.7,10.92)
	for i in range(-3,4):
		var x = i*2.135
		if i!=0: _sash(x,1.999,1.19,1.843,IVORY,i in [2,3],false,true)
		_sash(x,5.592,1.178,1.875,IVORY,i in [-2,-1],true,true)
		if i!=0:
			_trim(x,.251,.105,.51,.194,.053,"392e2b")
			for j in range(-2,3):
				_trim(x+j*.087,.251,.143,.019,.205,.026,"736c5a")
	for x in [-7.34,-1.53,1.53,7.34]:
		_trim(x,2.,.09,.312,3.05,.206,"af694f")
		for y in [.647,3.373]:
			_trim(x,y,.13,.434,.183,.225,"ce9973")
	for x in [-7.422,7.422]:
		_trim(x,5.67,.075,.22,3.42,.156,"d1b587")
		_trim(x,5.67,.171,.089,3.35,.055,IVORY)
	for k in range(-14,15):
		_trim(k*.51,7.264,.17,.145,.303,.32,"bea577")
	_trim(0,7.144,.071,15.2,.095,.138,IVORY)
	_entry(0.,1.61,"594438")
	_drains(15.,7.81,.346)
	_dormer(7.5,2.71,1.38,.97,0.,"49776b")
	_sides(7.5,1.98,1.74,5.64)
	_end("MerchantHouseMuseum")

func _sides(radius, center, height, upper = 0., wood = false):
	for i in [1,2,3]:
		_front(i*PI*.5,5. if i==2 else radius)
		var count = 2 if i==2 else 1
		for k in range(-count,count+1):
			var x = k*2.89 if i!=2 else k*radius*.36
			_sash(x,center,1.087,height,IVORY, i==1 and k==0,wood)
			if upper>0.: _sash(x,upper,1.054,1.73,IVORY,i==3 and k==1,true)
	_front()

func _archive():
	_begin(Vector2(-56,-20))
	_foundation(13.,4.67)
	_walls(13.,.51,4.708,"964736",BRICK)
	_cornice(13.,4.163)
	_hip(13.,4.865,1.95,"654a40")
	_stack(-3.05,-1.39,4.68,7.36)
	for x in [-5.097,-2.712,2.712,5.097]:
		_sash(x,2.144,1.459,2.184,"abbbac",x<0.,false,true)
		_trim(x,1.856,.145,1.465,.038,.089,"aba994")
		_trim(x,.748,.064,1.569,.25,.115,"bc785a")
	for x in [-6.364,-1.47,1.47,6.364]:
		_trim(x,2.294,.112,.351,3.568,.226,"8d4a39")
		for j in 9:
			_trim(x,.719+j*.387,.17,.449,.316,.231,"b76745")
		_trim(x,3.937,.193,.554,.207,.27,"d5946c")
	for level in 3:
		var span = 3.353-level*.466
		_trim(0,4.796+level*.382,.339,span,.45,.36,"ac583a")
		_trim(0,4.991+level*.382,.339,span+.16,.088,.47,"e5c4a0")
	_trim(0,5.804,.35,2.755,.134,.55,SNOW)
	for x in [-1.471,1.471]:
		_trim(x,4.922,.345,.339,.968,.469,"924932")
		_trim(x,5.408,.345,.461,.106,.57,"d08b67")
		_trim(x,5.494,.345,.473,.067,.586,SNOW)
	_entry(0.,1.655,"415d59")
	_drains(13.,4.865,.361)
	_sides(6.5,2.149,2.0)
	_end("FormerTradingHouseArchive")

func _mansion():
	_begin(Vector2(-80,-19))
	_foundation(11.,4.16)
	_walls(11.,.495,4.211,"917151",SIDING)
	_hip(11.,4.429,2.87,"4e5547")
	_stack(-2.01,-1.36,4.27,8.059)
	_dormer(4.19,5.431,2.124,.962,0.,"7a593f")
	for x in [-4.324,-2.375,-.425,1.524]:
		_sash(x,2.205,1.137,1.883,"b6d2bf",x<0.,true,true)
	for x in [-5.389,5.389]:
		_trim(x,2.326,.048,.213,3.59,.131,"486961")
		_trim(x,2.326,.135,.071,3.673,.044,"a4b99e")
	for k in range(-10,11):
		_trim(k*.504,3.874,.139,.109,.281,.292,"8da593")
	_trim(0,3.71,.103,11.21,.113,.171,"cadcc3")
	_entry(3.844,1.33,"435f57")
	_drains(11.,4.429,.297)
	_sides(5.5,2.16,1.764,0.,true)
	_end("BoardedMezzanineHouse")

func _dormer(bottom, width, wall, rise, x, paint):
	# The cross gable overlaps the main roof down to the bearing wall.
	var y = bottom+wall
	var edge = width*.5
	var z = 5.31
	var ridge := Vector3(x,y+rise,z)
	_quad(Vector3(x-edge,bottom,z),Vector3(x+edge,bottom,z),Vector3(x+edge,y,z),Vector3(x-edge,y,z),Vector3.BACK,paint,SIDING)
	_triangle(Vector3(x-edge,y,z),Vector3(x+edge,y,z),ridge,Vector3.BACK,paint,SIDING)
	for side in [-1,1]:
		var xo = x+side*edge
		_quad(Vector3(xo,bottom,z),Vector3(xo,y,z),Vector3(xo,y,0),Vector3(xo,bottom,0),Vector3.RIGHT*side,paint,SIDING)
		var eave := Vector3(xo+side*.19,y-.091,z+.28)
		var peak := ridge+Vector3.BACK*.28
		_quad(eave,peak,Vector3(x,y+rise,0),Vector3(eave.x,eave.y,0),Vector3.UP,SNOW)
		village._beam(base+eave,base+peak,.174,EAVES)
		village._beam(base+eave+Vector3.UP*.099,base+peak+Vector3.UP*.099,.102,SNOW)
		village._beam(base+eave,base+Vector3(eave.x,eave.y,0),.125,EAVES)
	_front(0,z)
	if width>4.:
		for i in [-1,0,1]:
			_sash(x+i*1.551,bottom+1.07,.885,1.202,"d8dfc7",i==1,true)
	else:
		_trim(x,bottom+.987,.087,1.217,.923,.176,IVORY)
		_trim(x,bottom+.987,.181,1.064,.75,.052,IRON)
		for k in range(-3,4):
			_trim(x,bottom+.987+k*.092,.219,1.04,.051,.071,"738479")
	_front()
