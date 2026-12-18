extends RefCounted

# A wall, all its glass and the spill in front of it share one transform
# about the sill. Keep a rest pose, including for a second trip to the pond.
var homes=[]
var owners={}
var surfaces=[]
var env:Environment
var sun:DirectionalLight3D
var target:Vector3
var screen_light:SpotLight3D
var window_material:ShaderMaterial
var tv_level=1.
var film_time=0.
# Irregular cuts, with a bright scene interrupted by brief dark shots.
const FILM = [.48,.48,.53,.93,.97,.86,.27,.39,.61,.57,1.,.51,.7,.3,.3,.82,.59,.65]
var active=false
var time=0.

func register_house(rest:Transform3D, ground:Vector3):
	owners[rest.origin]=homes.size()
	homes.append({"foot":ground,"front":rest.basis.z.normalized(),"parts":[],"lights":[]})

func register_pane(pane:Transform3D,rest:Transform3D):
	owners[pane.origin]=owners[rest.origin]

func bind(w):
	env=w.dusk_env
	sun=w.get_child(1)
	for node in w.get_children():
		if not node is MultiMeshInstance3D: continue
		var mm:MultiMesh=node.multimesh
		if mm.mesh!=w.pieces.hero and mm.mesh!=w.pieces.house and not mm.mesh is QuadMesh: continue
		for i in mm.instance_count:
			var xf=mm.get_instance_transform(i)
			if not owners.has(xf.origin): continue
			homes[owners[xf.origin]].parts.append([mm,i,xf])
	for key in ["hero","house","shed","barn"]:
		var mesh=w.pieces[key]
		for i in mesh.get_surface_count():
			var mat=mesh.surface_get_material(i)
			if mat is ShaderMaterial: surfaces.append(mat)
	owners.clear()

func add_spill(w,pane:Transform3D,idx:int,hue:Color,energy:float):
	var f=pane.basis.z.normalized()
	var cone=SpotLight3D.new()
	w.add_child(cone)
	cone.position=pane.origin+f*.23
	cone.look_at(cone.position+f-Vector3.UP*.52,Vector3.UP)
	cone.spot_range=6.5
	cone.spot_angle=39.
	cone.spot_angle_attenuation=1.5
	cone.spot_attenuation=1.25
	cone.light_color=hue
	cone.light_energy=1.23 if idx==0 else energy*1.93
	cone.light_volumetric_fog_energy=.19
	cone.shadow_enabled=true
	cone.shadow_blur=1.62
	cone.shadow_bias=.046
	cone.shadow_normal_bias=.55
	cone.shadow_opacity=.74
	cone.distance_fade_enabled=true
	cone.distance_fade_shadow=6.
	cone.distance_fade_begin=12.
	cone.distance_fade_length=5.
	if idx==0: screen_light=cone
	var home=homes[owners[pane.origin]]
	home.lights.append([cone,cone.position,cone.light_color,cone.light_energy,idx==0])

func update(w,dt:float):
	var amount:float=w.dread
	time+=dt
	film_time+=dt
	var frame=film_time*2.39+.32*sin(film_time*1.72)
	var scene=FILM[floori(frame)%FILM.size()]
	var flutter=.059*sin(film_time*17.2)+.039*sin(film_time*31.7)
	var level=.25+.99*scene+flutter-.23*amount*maxf(0.,sin(film_time*5.7))
	tv_level=lerpf(tv_level,level,1.-exp(-dt*21.))
	window_material.set_shader_parameter("film",Vector2(tv_level,floorf(frame)))
	# Keep the normal street static, apart from the television.
	if amount==0. and not active:
		if screen_light: screen_light.light_energy=1.65*tv_level
		return
	if not active:
		target=w.camera.position
		time=0.
	active=amount>0.
	target=target.lerp(w.camera.position,1.-exp(-dt*1.52))
	var dark=smoothstep(.04,.94,amount)
	env.fog_density=lerpf(.0042,.032,dark)
	env.fog_light_color=Color("465d7c").lerp(Color("214043"),dark)
	env.ambient_light_color=Color("a7c2ef").lerp(Color("83bcbd"),dark)
	env.ambient_light_energy=lerpf(.134,.116,dark)
	env.adjustment_saturation=lerpf(.91,.67,dark)
	env.adjustment_contrast=lerpf(1.03,1.073,dark)
	env.volumetric_fog_density=lerpf(.002,.012,dark)
	sun.light_energy=lerpf(.33,.183,dark)
	for mat in surfaces: mat.set_shader_parameter("dread",amount)
	for i in homes.size():
		var house=homes[i]
		var f:Vector3=house.front
		var foot:Vector3=house.foot
		var side=f.cross(Vector3.UP)
		var beat=i*4.32
		var reach=smoothstep(.14+.13*sin(beat),.94,amount)
		var gaze=clampf((target-foot).dot(side)/7.,-1.,1.)
		var breathe=sin(time*1.13+beat)*.041+sin(time*.51+beat)*.055
		var height=1.+reach*(.54+.22*cos(beat)+breathe)
		# The foundation stays in place. Eaves cant towards the walker,
		# with the two sides of the street moving at different rates.
		var up=Vector3.UP*height+reach*(f*(.29+.082*sin(beat)+breathe)+side*(.21*gaze+.095*cos(beat)))
		var basis=Basis(Vector3.RIGHT,up,Vector3.BACK)
		var delta=Transform3D(basis,foot-basis*foot)
		for entry in house.parts:
			entry[0].set_instance_transform(entry[1],delta*entry[2])
		for item in house.lights:
			var lamp:SpotLight3D=item[0]
			lamp.position=delta*item[1]
			lamp.light_color=item[2].lerp(Color("a7d7c2"),dark)
			lamp.light_energy=item[3]*(1.34*tv_level if item[4] else 1.)*(1.+dark*.6)
