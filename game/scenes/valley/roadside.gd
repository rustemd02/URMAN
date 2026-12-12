extends RefCounted
## A plough leaves a continuous ridge which tapers out at driveways. The old
## heaps along both sides of every road could float on a downhill section.
const UP=Vector3.UP
const PROFILE=[Vector2(.04,-.09),Vector2(.19,.12),Vector2(.38,.8),Vector2(.63,1.),Vector2(.98,.77),Vector2(1.48,.29),Vector2(2.07,-.12)]
var w
var snow=ShaderMaterial.new()
var panels=ShaderMaterial.new()

func build(world):
	w=world
	w.land_shader.set_shader_parameter("fallback_cars",not w.campaign)
	_snow_material()
	_local_patches()
	_windrows()
	_pass()
	_signs()

func _snow_material():
	snow.shader=Shader.new()
	snow.shader.code="""
shader_type spatial;
render_mode cull_disabled;
uniform vec2 map_origin;
uniform sampler2D powder : source_color, filter_linear_mipmap,repeat_enable;
uniform sampler2D grit : filter_linear_mipmap,repeat_enable;
varying vec2 world_uv;
void vertex(){ world_uv=(MODEL_MATRIX*vec4(VERTEX,1.)).xz-map_origin; }
void fragment(){
	float a=texture(powder,world_uv*.089).r;
	vec2 dust=texture(grit,world_uv*.71).rg;
	float shade=.61+.39*a+.09*(dust.y-.5);
	ALBEDO=COLOR.rgb*shade;
	ROUGHNESS=.82+.14*dust.x;
	SPECULAR=.26;
}"""
	snow.set_shader_parameter("map_origin",Vector2(w.global_position.x,w.global_position.z))
	snow.set_shader_parameter("powder",w.land_shader.get_shader_parameter("fresh"))
	snow.set_shader_parameter("grit",w.land_shader.get_shader_parameter("grit"))

func _local_patches():
	# Compact asymmetric cap with a buried, flared skirt. This also replaces
	# the mesh used by the already queued yard, tree and riverside batches.
	var s=SurfaceTool.new()
	s.begin(Mesh.PRIMITIVE_TRIANGLES)
	s.set_material(snow)
	s.set_smooth_group(0)
	s.add_vertex(Vector3(-.06,.39,.058))
	const N=12
	for ring in 4:
		for i in N:
			var a=TAU*i/N
			var r=[.158,.31,.48,.61][ring]*(1.+.117*sin(a*3.1)+.048*cos(a*5.))
			var y=[.35,.205,.048,-.26][ring]+.042*sin(2.*a+.5)+.028*cos(5.*a)
			s.add_vertex(Vector3(cos(a)*r-.055*(1.-r),y,sin(a)*r+.04))
			var q=1+N*ring+i
			var next=1+N*ring+(i+1)%N
			if ring==0:
				s.add_index(0)
				s.add_index(q)
				s.add_index(next)
			else:
				_faces(s,q-N,q,next,next-N)
	s.generate_normals()
	w.pieces.drift=s.commit()

func _faces(s:SurfaceTool,a:int,b:int,c:int,d:int):
	for k in [a,b,c,a,c,d]: s.add_index(k)

func _terrain_strip(s:SurfaceTool):
	var node=MeshInstance3D.new()
	node.mesh=s.commit()
	node.material_override=snow
	node.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	node.visibility_range_end=108. if w.low else 161.
	node.visibility_range_end_margin=12.
	w.visibility.append([node,161.,108.])
	w.add_child(node)

func _edge(p:Vector2):
	# Match the ground shader's linear sampling. Rounding the one-metre mask
	# directly can otherwise make the ploughed edge zigzag on diagonal roads.
	var a=p.floor()
	var f=p-a
	return lerpf(lerpf(w._field(a).r,w._field(a+Vector2.RIGHT).r,f.x),
		lerpf(w._field(a+Vector2.DOWN).r,w._field(a+Vector2.ONE).r,f.x),f.y)

func _windrows():
	# Short cullable sections share one material. No new collision on roads.
	for path in w.roads:
		var length=path.get_baked_length()
		var rows=ceili(length/2.)
		for first in range(0,rows,38):
			var s=SurfaceTool.new()
			s.begin(Mesh.PRIMITIVE_TRIANGLES)
			var k=0
			for i in range(first,mini(rows,first+38)+1):
				var t=minf(length,2.*i)
				var p=path.sample_baked(t,true)
				var side=(path.sample_baked(t+1.,true)-path.sample_baked(t-1.,true)).normalized().orthogonal()
				var guess=absf(w._field(p).r)+.52
				for hand in [-1,1]:
					var normal=side*hand
					var half_width=guess-clampf(_edge(p+normal*guess),.04,1.3)
					var q=p+normal*(half_width+.79)
					var d=w._field(q)
					var exposed=smoothstep(.08,.72,_edge(q))*smoothstep(.15,1.8,d.g)
					exposed*=smoothstep(20.,27.,absf(p.y-w._river_z(p.x)))
					exposed*=smoothstep(18.,26.,q.distance_to(w.market))
					exposed*=smoothstep(0.,4.,minf(t,length-t))
					var roll=sin(q.x*.124+q.y*.167)+.5*sin(q.x*.37-q.y*.63)
					var h=(.32+.086*roll+.058*sin(3.75*t+hand))*exposed
					var span=1.+.17*cos(.29*t+hand)+.07*sin(q.y+q.x)
					for j in PROFILE.size():
						var v=PROFILE[j]
						var offset=v.x*span+.092*roll
						var pt=p+normal*(half_width+offset)
						var y=v.y*h if v.y>0. else v.y
						y-=.065*(1.-exposed)+.02
						var slope=PROFILE[mini(j+1,PROFILE.size()-1)]-PROFILE[maxi(j-1,0)]
						var n=Vector3(-normal.x*h*slope.y,slope.x*span,-normal.y*h*slope.y)
						s.set_normal(n.normalized())
						var shade=[.56,.69,.88,1.,1.,.98,.97][j]
						s.set_color(Color(.76*shade,.84*shade,.96*shade))
						s.add_vertex(w._point(pt,y))
						if j and i>first:
							var prev=k-2*PROFILE.size()
							if hand<0: _faces(s,prev-1,k-1,k,prev)
							else: _faces(s,prev-1,prev,k,k-1)
						k+=1
			_terrain_strip(s)

func _pass():
	# A long ridge, pushed diagonally over the road by the prevailing wind.
	var s=SurfaceTool.new()
	s.begin(Mesh.PRIMITIVE_TRIANGLES)
	s.set_smooth_group(0)
	for i in 45:
		var x=i-22
		var height=(3.25+.58*sin(x*.31)+.17*cos(x*1.16))*(1.-smoothstep(12.,21.,absf(x)))
		for j in 17:
			var q=Vector2(46+x,w.PASS_Z+4.+j+1.53*sin(.29*x)+x*.083)
			var lip=pow(smoothstep(0.,6.,j)*(1.-smoothstep(6.,16.,j)),1.1)
			var depth=height*lip*(1.+.043*cos(x+j*.8))-.14
			s.set_color(Color(.76,.84,.96)*(1.-.26*lip*(1.-smoothstep(1.,6.,j))))
			s.add_vertex(w._point(q,depth))
			var k=i*17+j
			if j and i: _faces(s,k-18,k-1,k,k-17)
	s.generate_normals()
	_terrain_strip(s)
	w._solid(w._point(Vector2(46,w.PASS_Z+12.),1.),Vector3(32,3.8,7.))
	# Traditional slatted snow fences laid in staggered runs, well off the lane.
	for sign_x in [-1,1]:
		for band in 2:
			var prev
			for j in 6:
				var p=Vector2(46+sign_x*(12.+band*5.+j*.22),w.PASS_Z-3.+j*3.15+band*7.)
				var foot=w._point(p)
				w._box(foot+UP*.89,Vector3(.137,1.97,.135),"554b43")
				if j:
					for n in 7: w._beam(prev+UP*(.34+.23*n),foot+UP*(.34+.23*n),.128,"827062")
					w._beam(prev+UP*1.8,foot+UP*1.8,.141,"dce6f0")
				prev=foot
	for dx in [-4.25,4.25]:
		var base=w._point(Vector2(46+dx,w.PASS_Z))
		w._box(base+UP*.88,Vector3(.095,1.87,.095),"54595d")
		w._glow(base+UP*1.94,Vector3(.19,.23,.19),"ff993c")
		w._box(base+UP*2.08,Vector3(.245,.062,.245),"d8e6e9")

# Reference shapes and nominal size II in metres. GOST R 52290-2024,
# Appendix D, tables D.2, D.4, D.5. GOST R 52289-2019 section 5.1
# for lateral clearance and mounting. No lettering from a system font.
const MAIN=0 # 2.1
const GIVE_WAY=1 # 2.4
const CLOSED=2 # 3.2
const PARK=3 # 6.4

func _signs():
	panels.shader=Shader.new()
	panels.shader.code="""
shader_type spatial;
render_mode cull_disabled;
uniform int kind;
float rounded(vec2 p,vec2 extent,float r) {
	vec2 q=abs(p)-extent+r;
	return min(max(q.x,q.y),0.)+length(max(q,vec2(0.)))-r;
}
float fill_at(float sd,float width){
	return 1.-smoothstep(-width,width,sd);
}
void fragment(){
	vec2 p=(UV-.5)*vec2(1.,-1.);
	p*=kind==0 ? 1. : (kind==1 ? .9 : .7);
	float aa=max(.0006,fwidth(p.y)*.45+fwidth(p.x)*.36);
	vec3 red=vec3(.69,.018,.011);
	vec3 white=vec3(.94,.945,.94);
	vec3 dark=vec3(.012,.017,.024);
	vec3 paint=white;
	float dist;
	if(kind==0){
		vec2 q=vec2(p.x+p.y,p.x-p.y)*.707107;
		dist=rounded(q,vec2(.35),.045);
		paint=mix(dark,white,fill_at(dist+.012,aa));
		paint=mix(paint,vec3(.986,.612,.005),fill_at(rounded(q,vec2(.244),.018),aa));
	} else if(kind==1){
		p.y-=.129904;
		// Inverted equilateral plate, inscribed radius A * sqrt(3) / 6.
		vec2 q=vec2(abs(p.x),p.y);
		float side=dot(q,vec2(.866025,-.5));
		float r=.259808;
		vec2 top=vec2((r-.045)*1.73205,r-.045);
		vec2 bottom=vec2(0.,-2.*(r-.045));
		dist=max(q.y,side)-r;
		if(q.x>top.x && dot(q-top,vec2(-.5,-.866025))<0.) dist=length(q-top)-.045;
		if(dot(q-bottom,vec2(.5,.866025))<0.) dist=length(q-bottom)-.045;
		paint=mix(white,red,fill_at(dist+.014,aa));
		paint=mix(paint,white,fill_at(max(q.y,side)-.176,aa));
	} else if(kind==2){
		dist=length(p)-.35;
		paint=mix(white,red,fill_at(dist+.011,aa));
		paint=mix(paint,white,fill_at(dist+.085,aa));
	} else {
		dist=rounded(p,vec2(.35),.045);
		paint=mix(white,vec3(.011,.09,.42),fill_at(dist+.017,aa));
		float stem=rounded(p+vec2(.104,0.),vec2(.045,.236),.003);
		vec2 q=p-vec2(.024,.088);
		q.x=max(0.,q.x);
		float bowl=max(length(q)-.148,-p.x-.102);
		float inside=max(length(q)-.071,-p.x-.064);
		paint=mix(paint,white,fill_at(max(min(stem,bowl),-inside),aa));
	}
	if(dist>0.) discard;
	if(FRONT_FACING){
		ALBEDO=paint;
		EMISSION=paint*.092;
		ROUGHNESS=.42;
	} else {
		ALBEDO=vec3(.27,.29,.315)*(.91+.09*smoothstep(-.01,-.003,dist));
		ROUGHNESS=.71;
	}
}"""
	for kind in 4:
		var plate=QuadMesh.new()
		plate.size=Vector2.ONE*([1.,.9,.7,.7][kind])
		var material=panels.duplicate()
		material.set_shader_parameter("kind",kind)
		plate.material=material
		w.pieces["sign"+str(kind)]=plate
	var post=CylinderMesh.new()
	post.top_radius=.038
	post.bottom_radius=.038
	post.radial_segments=9
	post.rings=1
	post.height=1.
	var zinc=StandardMaterial3D.new()
	zinc.albedo_color=Color("92989b")
	zinc.roughness=.53
	zinc.metallic=.29
	post.material=zinc
	w.pieces["signpost"]=post
	# Priority on the central street and the approach to the river bridge.
	for x in [-124.,0.,72.,125.]:
		var crossing=Vector2(x,0.)
		_approach(0,crossing,1,MAIN,13.4)
		_approach(0,crossing,-1,MAIN,14.4)
	for data in [[1,0,0,-1],[2,72,0,-1],[4,-124,0,-1],[10,-124,0,-1],[3,125,-5,1],
		[3,-1,62,-1],[3,-1,62,1],[10,74,-69,1],[10,74,-69,-1]]:
		_approach(data[0],Vector2(data[1],data[2]),data[3],GIVE_WAY,7.15)
	_approach(1,Vector2(-1,62),1,MAIN,13.)
	_approach(1,Vector2(-1,62),-1,MAIN,13.)
	_approach(2,Vector2(74,-69),1,MAIN,12.)
	_approach(2,Vector2(74,-69),-1,MAIN,13.)
	_approach(1,Vector2(46,w.PASS_Z-1.),1,CLOSED,3.)
	_approach(0,Vector2(57,0),-1,PARK,5.7)
	# Mounted directly on the removable boom. The approach is along -Z.
	var portable=MeshInstance3D.new()
	portable.mesh=w.pieces["sign"+str(CLOSED)]
	portable.position=w._point(Vector2(72,-134),1.01)+Vector3.BACK*.09
	portable.visibility_range_end=110.
	w.river_gate.add_child(portable)

func _approach(index:int,crossing:Vector2,hand:int,kind:int,distance:float):
	var path:Curve2D=w.roads[index]
	var pivot=path.get_closest_offset(crossing)
	for s in [0.,1.5,-1.,3.,5.]:
		var t=pivot-hand*(distance+s)
		if t<1. or t>path.get_baked_length()-1.: continue
		var forward=(path.sample_baked(t+1.,true)-path.sample_baked(t-1.,true)).normalized()*hand
		var right=-forward.orthogonal()
		var p=path.sample_baked(t,true)
		var q=p+right*(absf(w._field(p).r)+1.55)
		var field=w._field(q)
		if field.r<1.07 or field.r>2.65 or field.g<.6: continue
		var basis=Basis(Vector3(right.x,0,right.y),UP,Vector3(-forward.x,0,-forward.y))
		var base=w._point(q)
		var centre=2.16+([.495,.39,.35,.35][kind])
		var support=centre+.11
		w._batch("signpost",Transform3D(Basis.IDENTITY.scaled(Vector3(1,support+.08,1)),base+UP*(support-.08)*.5))
		w._batch("sign"+str(kind),Transform3D(basis,base+UP*centre+basis.z*.081))
		for y in [-.11,.1]:
			w._box(base+UP*(centre+y)+basis.z*.055,Vector3(.32,.038,.049),"737a7e",basis)
		w._drift(q,1.31,.49,1.27)
		return
