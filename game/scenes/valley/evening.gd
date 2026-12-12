extends RefCounted
# Small pools of warm light across the walking route. Halo sprites are
# depth-tested at the lamp, rendered additively, and share a single material.
var w
var halos=[]
var smoke=[]
const U=Vector3.UP
const brass="ffbc6a"
const amber="ff9c40"
const ice="dceafa"
const iron="343534"

func compose(root):
	w=root
	_rink()
	_shop()
	_gardens()
	_club()
	_south_side()
	_river_air()
	_tracks()
	_smoke()
	_sprites()

func _post(p:Vector2,side:float,h:float,dir:float):
	var base=w._point(p)
	var beam=Vector3(cos(dir),0.,sin(dir))*side
	var top=base+U*h
	w._box(base+U*h*.5,Vector3(.158,h,.158),iron)
	w._box(base+U*.52,Vector3(.25,1.04,.25),"5e574f")
	w._box(base+U*(h+.08),Vector3(.19,.13,.19),ice)
	w._beam(top-U*.18,top+beam*1.6,.078,iron)
	w._beam(top-U*.93,top+beam*1.18-U*.03,.049,iron)
	var lamp=top+beam*1.58-U*.08
	w._box(lamp,Vector3(.58,.14,.42),iron)
	w._box(lamp+U*.109,Vector3(.64,.093,.48),ice)
	w._glow(lamp-U*.117,Vector3(.49,.12,.33),brass)
	halos.append([lamp-U*.21,3.8,Color(1.,.51,.19,.63)])
	w.lamp_positions.append(lamp-U*.46)
	w._solid(base+U*2.,Vector3(.225,4.,.225))
	w._drift(p,1.8,.61,1.66)

func _garland(a:Vector3,b:Vector3,droop:float,n:int):
	var prev=a
	for j in range(1,n+1):
		var t=float(j)/n
		var point=a.lerp(b,t)-U*(droop*4.*t*(1.-t))
		w._beam(prev,point,.014,"332d28")
		if j<n:
			var length=.12+.055*cos(j*2.7)
			w._box(point-U*.045,Vector3(.026,length,.026),"533f34")
			var c=point-U*length
			w._glow(c,Vector3(.066,.082,.066),brass if j%5 else "f98b3d")
			halos.append([c,.57,Color(1.,.42,.09,.65)])
		prev=point

func _shop():
	# Fences terminate the two service yards; keep the two parking entrances open.
	w._fence(Vector2(24,-28),Vector2(24,-13),"4f6262",1.77,false)
	w._fence(Vector2(24,-29),Vector2(38,-29),"565846",1.75,false)
	w._fence(Vector2(50,-34),Vector2(65,-34),"536569",1.91,false)
	w._fence(Vector2(65,-33),Vector2(65,-12),"435752",1.84,true)
	w._place("shed",Vector2(31,-24),-.15,1.48,true)
	for j in 35:
		var p=Vector2(22+j*1.23,-36.-cos(j*3.1)*3.)
		w._batch("fir",Transform3D(Basis(U,j*1.632).scaled(Vector3.ONE*(11.+sin(j*3.46)*4.+cos(j*1.8)*3.)),w._point(p,-.16)))
	for pt in [[38.4,-20.3,11.],[36.1,-23.,8.5],[53.7,-23.9,14.],[56.65,-20.5,8.4],[62.7,-13.5,11.4],[26.,-14.,8.1],[39.,-29.,14.7],[51.8,-28.3,10.6]]:
		var p=Vector2(pt[0],pt[1])
		w._batch("needles",Transform3D(Basis(U,pt[0]*2.).scaled(Vector3.ONE*pt[2]),w._point(p,-.1)))
		w._solid(w._point(p,2.),Vector3(.29,4.,.29))
		w._drift(p,4.4,.69,3.9)
	_post(Vector2(28.3,-8.6),1.,5.82,.12)
	_post(Vector2(60.9,-8.65),-1.,5.42,-.07)
	_post(Vector2(-12.2,111.7),1.,3.2,0.)
	var s=w._point(w.market,.06)
	# A short strand along the awning and between its two brackets and trees.
	for side in [-1,1]:
		var anchor=s+Vector3(side*4.3,2.95,4.92)
		var post=s+Vector3(side*8.15,3.38,6.12)
		w._box(post-U*1.8,Vector3(.115,3.9,.115),"554736")
		_garland(anchor,post,.49,9)
		for j in range(9):
			var t=j/8.
			var loc=s+Vector3(side*(.92+3.1*t),2.53+.085*sin(t*PI*2.),5.17)
			w._glow(loc,Vector3(.053,.081,.055),brass)
			halos.append([loc,.42,Color(1.,.5,.18,.57)])
		var bulb=s+Vector3(side*3.66,2.07,5.08)
		w._box(bulb,Vector3(.24,.42,.18),iron)
		w._glow(bulb+Vector3(0,0,.098),Vector3(.183,.34,.075),brass)
		halos.append([bulb+Vector3(0,0,.18),1.53,Color(1.,.5,.18,.58)])
		w.lamp_positions.append(bulb+Vector3(0,-.3,1.11))
		for j in 8:
			var p=Vector2(45+side*(4.8+j*.92),-17.45+.56*cos(j))
			if side==1 and j>6: continue
			w._drift(p,2.7,.54+.31*sin(.96*j),2.36)
	# Entrance mat, bottle collection and stacked produce crates.
	w._bench(Vector2(40.,-16.38))
	for z in [-17.32,-16.72]:
		for j in (3 if z< -17. else 2):
			var c=w._point(Vector2(50.14,z),.17+.326*j)
			w._box(c,Vector3(.81,.324,.526),"5c422c")
			for i in [-1,0,1]:
				w._box(c+Vector3(0,.098*i,.269),Vector3(.8,.079,.032),"a87a4b")
			for x in [-.34,.34]:
				w._box(c+Vector3(x,0,.292),Vector3(.063,.31,.06),"745733")
			if j==(2 if z< -17. else 1): w._box(c+U*.19,Vector3(.8,.07,.53),ice)
	w._solid(w._point(Vector2(50.14,-17),.44),Vector3(.95,.88,1.17))
	var bin=w._point(Vector2(42,-16.5))
	for x in [-.24,.24]: w._box(bin+Vector3(x,.41,0),Vector3(.053,.86,.06),iron)
	w._box(bin+U*.44,Vector3(.44,.55,.44),"365352")
	w._box(bin+U*.735,Vector3(.49,.05,.49),iron)
	# Leave a cleared central aisle all the way to the doors.
	w._stroke(Vector2(45,-1),Vector2(45,-18),1.22,false)
	for p in [Vector2(26,-15),Vector2(61,-14),Vector2(-7,110),Vector2(-29,-9)]:
		for j in 9:
			var at=w._point(p+Vector2(cos(j)*.42,sin(j)*.39),.28)
			w._box(at,Vector3(.022,1.1+.2*sin(j),.025),"75503d",Basis(Vector3.FORWARD,.33*cos(j)))
			for n in 4:
				w._box(at+Vector3(.19*cos(j)+.073*cos(n),.54+.09*sin(n),.07*sin(n)),Vector3(.07,.058,.068),"b33626")

func _gardens():
	# Raised garden edges, warm gates, evergreen breaks in the skyline.
	for spec in [[-15,91,-18,91],[-35,39,-18,39],[35,77,55,77],[19,-48,42,-43],[-88,41,-56,42],[93,-36,116,-43],[25,36,53,35],[-67,-41,-86,-36]]:
		var a=Vector2(spec[0],spec[1])
		var b=Vector2(spec[2],spec[3])
		for j in 12:
			var p=a.lerp(b,j/12.)+Vector2(sin(j*.73)*1.6,cos(j*4.)*2.3)
			if not w._vacant(p,1.) or w._field(p).r<2: continue
			w._batch("fir",Transform3D(Basis(U,j*.6).scaled(Vector3.ONE*(8.+sin(j*2.)*3.)),w._point(p,-.15)))
	for p in [Vector2(-12,93),Vector2(-32,115),Vector2(-25,119),Vector2(-28,89),Vector2(14,86),Vector2(-6,121),Vector2(13,114),Vector2(16,123),Vector2(-47,-21),Vector2(-95,-21),Vector2(8,-11),Vector2(113,-48)]:
		if w._field(p).r<2 or w._field(p).g<.8: continue
		var scale_by=9.9+cos(p.x)*2.7
		w._batch("needles",Transform3D(Basis(U,p.y).scaled(Vector3.ONE*scale_by),w._point(p,-.13)))
		w._solid(w._point(p,1.8),Vector3(.23,3.6,.23))
		w._drift(p,2.96,.57,2.2)
	for x in [-95,-72,-53,-20,22,68]:
		var p=Vector2(x,7.5 if x>0 else -8.5)
		if w._field(p).r>1.3 and w._field(p).g>.2: _post(p,1.,4.6,PI*.5 if x<0 else -PI*.5)
	var base=w._point(w.home)
	_garland(base+Vector3(4.41,2.94,-4.4),base+Vector3(4.41,2.94,1.3),.31,13)
	for s in [-1,1]:
		var c=w._point(Vector2(-7,99.14+2.86*s))
		w._box(c+U*.98,Vector3(.31,2.07,.31),"2f5950")
		w._box(c+U*2.,Vector3(.39,.11,.39),iron)
		w._glow(c+U*2.22,Vector3(.19,.31,.19),brass)
		w._box(c+U*2.42,Vector3(.33,.11,.33),ice)
		halos.append([c+U*2.22,1.43,Color(1.,.45,.17,.48)])
	for q in w.lamp_positions:
		if q.y-w._at(Vector2(q.x,q.z))>4.9: halos.append([q+U*.26,3.2,Color(1.,.48,.21,.53)])

func _tracks():
	var mesh=PlaneMesh.new()
	mesh.size=Vector2(.115,.285)
	var mat=ShaderMaterial.new()
	mat.shader=Shader.new()
	mat.shader.code="""
shader_type spatial;
render_mode unshaded,blend_mix,depth_draw_never,cull_disabled;
void fragment(){
	vec2 p=UV-.5;
	float heel=length(vec2(p.x*1.15,(p.y-.302)*2.87));
	float toe=length(vec2(p.x,(p.y+.15)*1.54));
	float sole=min(heel,toe);
	ALBEDO=mix(vec3(.045,.065,.09),vec3(.11,.155,.19),step(.51,fract((UV.y+abs(p.x)*.12)*11.)));
	ALPHA=.46*(1.-smoothstep(.34,.5,sole))*(1.-smoothstep(8.,21.,-VERTEX.z));
}"""
	mesh.material=mat
	w.pieces.boot=mesh
	for spec in [[-15,107,-7,99],[-7,99,3,101],[42,-2,45,-18],[37,-9,45,-16],[52,-9,45,-16],[-1,71,6,84],[-32,-5,-32,-15],[72,-134,77,-132]]:
		var a=Vector2(spec[0],spec[1])
		var b=Vector2(spec[2],spec[3])
		var n=ceili(a.distance_to(b)*1.78)
		var side=(b-a).normalized().orthogonal()
		for i in n:
			var p=a.lerp(b,float(i)/n)+side*(.128*(1 if i%2 else -1)+sin(i*.28)*.14)
			w._batch("boot",Transform3D(Basis(U,-side.angle()+sin(i*1.31)*.17),w._point(p,.021)))

func _smoke():
	for lot in w.lots:
		if lot.far or sin(lot.p.x)<0: continue
		smoke.append(w._point(lot.p-lot.front.orthogonal()*1.5,5.3))
	smoke.append(w._point(w.home,9.7))
	smoke.append(w._point(Vector2(-30,109),4.4))

func _sprites():
	var mesh=QuadMesh.new()
	var mat=ShaderMaterial.new()
	mat.shader=Shader.new()
	mat.shader.code="""
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, skip_vertex_transform, fog_disabled;
varying float fade;
void vertex(){
	vec3 p=(VIEW_MATRIX*vec4(MODEL_MATRIX[3].xyz,1.)).xyz;
	fade=1.-smoothstep(30.,106.,length(p));
	VERTEX=p+vec3(VERTEX.xy*length(MODEL_MATRIX[0].xyz),.012);
}
void fragment(){
	float r=length(UV-.5)*2.;
	ALBEDO=COLOR.rgb*(.25*exp(-4.2*r)+.65*exp(-13.*r)+1.4*exp(-42.*r));
	ALPHA=COLOR.a*fade*(1.-smoothstep(.64,1.,r));
}"""
	mesh.material=mat
	w.pieces.halo=mesh
	for h in halos: w._batch("halo",Transform3D(Basis.IDENTITY.scaled(Vector3.ONE*h[1]),h[0]),h[2])
	var plume=QuadMesh.new()
	var fog=ShaderMaterial.new()
	fog.shader=Shader.new()
	fog.shader.code="""
shader_type spatial;
render_mode unshaded, depth_draw_never, cull_disabled, skip_vertex_transform;
varying float alpha;
void vertex(){
	vec3 q=MODEL_MATRIX[3].xyz;
	float t=fract(TIME*.086+float(INSTANCE_ID)*.13+q.x*.124);
	vec3 p=(VIEW_MATRIX*vec4(q+vec3(t*t*4.,t*6.4,t*1.2),1.)).xyz;
	VERTEX=p+vec3(VERTEX.xy*(.59+3.*t),0.);
	alpha=(1.-t)*smoothstep(0.,.11,t)*.121;
}
void fragment(){
	ALBEDO=vec3(.55,.61,.69);
	ALPHA=alpha*(1.-smoothstep(.0,.48,length(UV-.5)));
}"""
	plume.material=fog
	w.pieces.smoke=plume
	for p in smoke:
		for j in 8: w._batch("smoke",Transform3D(Basis.IDENTITY,p))

func _club():
	# Birch-lined square in front of the club. The lit fir is offset from
	# the steps, leaving the central approach clear from the high street.
	w._stroke(Vector2(-33,3),Vector2(-33,16),1.85,false)
	w._stroke(Vector2(-68,3),Vector2(-68,16),1.43,false)
	w._stroke(Vector2(-42,10),Vector2(-25,10),1.12,false)
	var p=Vector2(-39.6,12.4)
	var h=7.6
	var base=w._point(p)
	w._batch("needles",Transform3D(Basis(U,.8).scaled(Vector3.ONE*h),base-U*.12))
	w._solid(base+U*1.7,Vector3(.51,3.8,.51))
	w._drift(p,4.35,.91,4.)
	var bounds=w.bounds.needles
	var radius=minf(bounds.size.x,bounds.size.z)*h*.47
	for j in 94:
		var t=float(j)/94.
		var a=t*TAU*5.
		var r=radius*(.94-.81*t)*(.95+.07*cos(a*3.))
		var pos=base+Vector3(cos(a)*r,1.04+t*5.93+sin(a*2.)*.13,sin(a)*r)
		w._glow(pos,Vector3(.062,.092,.062),brass if j%7 else "ef6024")
		if j%2==0: halos.append([pos,.64,Color(1.,.51,.19,.68)])
	var last
	for x in [-43.5,-35.8,-28.3,-22.]:
		var post=Vector2(x,7.23)
		var c=w._point(post)
		w._box(c+U*1.97,Vector3(.122,4.05,.122),"474540")
		w._solid(c+U*1.97,Vector3(.14,4.05,.14))
		w._drift(post,1.41,.63,1.57)
		if last!=null: _garland(last,c+U*3.91,.73,16)
		last=c+U*3.91
	w.lamp_positions.append(w._point(Vector2(-38.,11.),2.4))
	for x in [-74.8,-60.6,-26.]:
		w._bench(Vector2(x,11.8))
	for p2 in [Vector2(-75.5,8),Vector2(-59.7,8),Vector2(76.8,-131.5),Vector2(143,-327.3)]:
		_post(p2,1.,3.7,PI*.5)

func _river_air():
	# Low streamers over the open current. One shared quad, no volumetric pass.
	var plane=QuadMesh.new()
	var mat=ShaderMaterial.new()
	mat.shader=Shader.new()
	mat.shader.code="""
shader_type spatial;
render_mode unshaded, depth_draw_never, cull_disabled, skip_vertex_transform;
varying float strength;
void vertex() {
	vec3 q=MODEL_MATRIX[3].xyz;
	float phase=TIME*.24+q.x*.46;
	q.x+=sin(phase)*2.;
	q.y+=.21*cos(phase);
	vec3 p=(VIEW_MATRIX*vec4(q,1.)).xyz;
	VERTEX=p+vec3(VERTEX.xy*vec2(16.+sin(phase)*3.,2.8),0.);
	strength=.145*smoothstep(3.,10.,length(p))*(1.-smoothstep(68.,120.,length(p)));
}
void fragment() {
	vec2 d=UV-.5;
	float density=1.-smoothstep(.015,.25,dot(d,d));
	ALBEDO=vec3(.39,.5,.68);
	ALPHA=strength*density*density;
}"""
	plane.material=mat
	w.pieces.mist=plane
	for i in range(-72,73):
		var x=i*4.76
		if absf(x-72.)<7.: continue
		var p=Vector3(x,.48-x*.004,w._river_z(x)+4.2*cos(x*3.78))
		w._batch("mist",Transform3D(Basis.IDENTITY,p))

func _south_side():
	# The surgery and the office sit high on the south bank. A pair of
	# cleared approaches, low timber returns and two sheltered waiting areas.
	for x in [20.,55.]:
		w._stroke(Vector2(x,2),Vector2(x,15),1.85,false)
		w._stroke(Vector2(x-6.,10.),Vector2(x+6.,10.),.92,false)
		for hand in [-1,1]:
			var p=Vector2(x+hand*2.35,7.45)
			var end=Vector2(x+hand*10.4,7.45)
			w._fence(p if hand<0 else end,end if hand<0 else p,"446363" if x==55. else "594745",.92,true)
			var c=w._point(p)
			w._box(c+U*.72,Vector3(.2,1.56,.2),iron)
			w._glow(c+U*1.6,Vector3(.153,.24,.153),brass)
			w._box(c+U*1.759,Vector3(.26,.092,.26),ice)
			halos.append([c+U*1.64,1.12,Color(1.,.51,.22,.52)])
			for j in 3:
				var q=p+Vector2(hand*(j*2.6+1.),-.24)
				w._drift(q,3.8,.53+.12*cos(q.x),1.34)
			var tree=Vector2(x+hand*8.46,10.36)
			var h=6.9+1.4*hand
			w._batch("needles",Transform3D(Basis(U,x*hand).scaled(Vector3.ONE*h),w._point(tree,-.12)))
			w._solid(w._point(tree,1.6),Vector3(.27,3.4,.27))
			w._drift(tree,3.33,.79,2.52)
		w._bench(Vector2(x+5.43,8.48))
		_post(Vector2(x-4.87,8.73),1.,3.82,.18)
		w.lamp_positions.append(w._point(Vector2(x+1.72,13.3),2.6))
	for j in 9:
		var p=Vector2(29.8+j*1.69,23.+2.15*cos(j*2.4))
		var h=8.1+3.*sin(j*3.46)
		w._batch("fir",Transform3D(Basis(U,p.y).scaled(Vector3.ONE*h),w._point(p,-.13)))

# Village rink on the flat lake shelf. Two gaps face the landing and east bank.
func _rink():
	var c=Vector3(184.,2.,66.)
	for hand in [-1,1]:
		for j in 9:
			var p=c+Vector3((j-4)*4.,0,hand*9.)
			_board(p,Basis.IDENTITY,4.,j)
		for j in 4:
			var p=c+Vector3(hand*18.,0,[-7.,-3.,3.,7.][j])
			_board(p,Basis(U,PI*.5),4.,j)
		for z in [hand*10.7]:
			var last=c+Vector3(-19.,4.7,z)
			for i in 5:
				var p=c+Vector3(-19.+9.5*i,0,z)
				w._box(p+U*2.39,Vector3(.16,4.78,.16),"554136")
				w._solid(p+U*2.39,Vector3(.16,4.78,.16))
				w._box(p+U*4.82,Vector3(.23,.1,.23),ice)
				if i>0: _garland(last,p+U*4.7,.72,12)
				last=p+U*4.7
				if i%2==1: w.lamp_positions.append(p+U*4.1)
		var goal=c+Vector3(hand*14.,0,0)
		for side in [-1,1]:
			var foot=goal+Vector3(0,0,side*1.1)
			w._beam(foot,foot+U*1.22,.084,"b63425")
			w._beam(foot+U*1.22,foot+Vector3(hand*.78,.05,0),.062,"923528")
		w._beam(goal+Vector3(0,1.22,-1.1),goal+Vector3(0,1.22,1.1),.084,"b63425")
		for i in 15:
			var q=goal+Vector3(0,0,i*.15-1.05)
			w._beam(q+U*1.2,q+Vector3(hand*.78,.04,0),.017,"bebdb7")
		for i in 8:
			var q=goal+Vector3(hand*.78*(1.-i/8.),.05+i*.144,0)
			w._beam(q+Vector3(0,0,-1.1),q+Vector3(0,0,1.1),.016,"bebdb7")
		w._solid(goal+Vector3(hand*.39,.61,0),Vector3(.82,1.22,2.24))
		w._bench(Vector2(163,66+hand*5))
		for j in 17:
			w._drift(Vector2(168+j*2,66+hand*(9.53+.22*sin(j))),3.4,.39+.12*cos(j*2.),1.84)
	# Steps down from the existing pier.
	for j in 2:
		var step=Vector3(158.25+.5*j,2.14-.07*j,66)
		var size=Vector3(.50,.28-.14*j,2.32)
		w._box(step,size,"817066")
		w._solid(step,size)

func _board(p:Vector3,axis:Basis,length:float,index:int):
	var size=Vector3(length-.016,.91,.105)
	w._box(p+U*.46,size,"bdc6c1" if index%3 else "abbab9",axis)
	w._solid(p+U*.46,size,axis)
	w._box(p+U*.91,Vector3(length,.086,.16),"9b382c",axis)
	w._box(p+U*.985,Vector3(length,.068,.168),ice,axis)
	w._box(p+U*.1,Vector3(length,.16,.128),"c18a44",axis)
