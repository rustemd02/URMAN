extends Node3D

const COUNT = 420
var spray = MultiMesh.new()
var jets = PackedVector3Array()
var sheet = ShaderMaterial.new()
var strike = AudioStreamPlayer3D.new()
var wash = AudioStreamPlayer3D.new()
var mist = CPUParticles3D.new()
var age = 9.

func _ready():
	strike.stream = load("res://assets/audio/act1/bath_spirit/spirit_wet_step.wav")
	wash.stream = load("res://assets/audio/act1/banya/water_scoop.wav")
	for sound in [strike,wash]:
		sound.unit_size = 8.
		sound.max_distance = 55.
		add_child(sound)
	strike.volume_db = -2.
	wash.volume_db = -4.
	var drop = SphereMesh.new()
	drop.radial_segments = 6
	drop.rings = 3
	var glass = StandardMaterial3D.new()
	glass.albedo_color = Color(.72,.86,.92,.72)
	glass.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	glass.roughness = .14
	glass.emission_enabled = true
	glass.emission = Color(.19,.24,.31)
	drop.material = glass
	spray.transform_format = MultiMesh.TRANSFORM_3D
	spray.mesh = drop
	spray.instance_count = COUNT
	spray.custom_aabb = AABB(Vector3(-5,-1,-5),Vector3(10,6,10))
	var drops = MultiMeshInstance3D.new()
	drops.multimesh = spray
	drops.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(drops)
	var shader = Shader.new()
	shader.code = """
shader_type spatial;
render_mode cull_disabled,unshaded,depth_draw_never;
uniform float age;
void fragment(){
	vec2 p=(UV-.5)*14.;
	float r=length(p);
	float n=sin(p.x*19.+age)*cos(31.*p.y)+.55*sin(dot(p,vec2(57.,33.))-age*3.);
	float wave=0.;
	for(int j=0;j<4;j++){
		float t=max(age-float(j)*.31,0.);
		float x=r-.24-t*1.52+.018*n;
		float peak=1.-smoothstep(.006,.058+.018*t,abs(x));
		wave+=peak*smoothstep(0.,.21,t)*exp(-t*.64)*(1.-.15*float(j));
	}
	float foam=(1.-smoothstep(.02,.31,abs(r-.26-1.48*age+.13*n)))*exp(-2.*age);
	float churn=(1.-smoothstep(.14,.81+age*.64,r+.15*n))*exp(-1.72*age);
	ALBEDO=mix(vec3(.22,.31,.39),vec3(.69,.78,.85),clamp(foam+churn+.16*n,0.,1.));
	ALPHA=clamp(wave*.65+foam+churn*.83,0.,.86)*(1.-smoothstep(3.35,4.35,age));
}
"""
	sheet.shader = shader
	var surface = MeshInstance3D.new()
	surface.mesh = PlaneMesh.new()
	surface.mesh.size = Vector2(14,14)
	surface.position.y = .036
	surface.material_override = sheet
	surface.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(surface)
	mist.emitting = false
	mist.one_shot = true
	mist.explosiveness = .94
	mist.amount = 25
	mist.lifetime = 1.48
	mist.direction = Vector3.UP
	mist.spread = 66.
	mist.initial_velocity_min = .46
	mist.initial_velocity_max = 1.55
	mist.gravity = Vector3(.4,-.54,.12)
	mist.mesh = QuadMesh.new()
	var haze = Shader.new()
	haze.code = """
shader_type spatial;
render_mode unshaded,depth_draw_never;
void vertex(){
	MODELVIEW_MATRIX=VIEW_MATRIX*mat4(INV_VIEW_MATRIX[0],INV_VIEW_MATRIX[1],INV_VIEW_MATRIX[2],MODEL_MATRIX[3]);
}
void fragment(){
	ALBEDO=vec3(.34,.45,.54);
	ALPHA=(1.-smoothstep(.03,.5,length(UV-.5)))*COLOR.a;
}
"""
	var vapor = ShaderMaterial.new()
	vapor.shader = haze
	mist.material_override = vapor
	mist.color_ramp = Gradient.new()
	mist.color_ramp.colors = PackedColorArray([Color(1,1,1,.16),Color(1,1,1,0)])
	mist.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(mist)
	hide()
	set_process(false)

func impact(pos:Vector3):
	global_position = pos
	age = 0.
	jets.clear()
	for i in COUNT:
		var theta = randf()*TAU
		var strength = .78+.18*sin(9.*theta)+.12*sin(15.*theta)
		var horizontal = randf_range(.65,3.8)
		var up = (7.2-horizontal*.89)*strength*randf_range(.63,1.18)
		jets.append(Vector3(cos(theta)*horizontal,up,sin(theta)*horizontal))
	strike.pitch_scale = randf_range(.56,.68)
	wash.pitch_scale = randf_range(.72,.83)
	strike.play()
	wash.play()
	mist.restart()
	mist.emitting = true
	show()
	set_process(true)
	_process(0.)

func _process(dt):
	age += dt
	sheet.set_shader_parameter("age",age)
	if age>4.35:
		hide()
		set_process(false)
		return
	if age>2.:
		spray.visible_instance_count = 0
		return
	var count = 0
	for i in COUNT:
		var t = age-float(i%19)*.009
		if t<0.: continue
		var v = jets[i]
		var point = Vector3(v.x,0,v.z).normalized()*.22+v*t-Vector3.UP*4.905*t*t
		if point.y<0.: continue
		var speed = v-Vector3.UP*9.81*t
		var axis = Basis(Quaternion(Vector3.UP,speed.normalized()))
		var radius = (.011+.003*(i%9))*(1.+2.8*exp(-t*9.))
		var size = Vector3(radius,radius+.013*speed.length(),radius)
		spray.set_instance_transform(count,Transform3D(axis.scaled_local(size),point))
		count+=1
	spray.visible_instance_count = count
