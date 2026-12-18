extends RefCounted

# A damped lattice in panel coordinates. Positive Z faces the room.
var node:MeshInstance3D
var width:float
var height:float
var tie:float
var offset=PackedFloat32Array()
var velocity=PackedFloat32Array()
var outline=PackedVector2Array()
var active=false
var material=ShaderMaterial.new()

func _init(panel:MeshInstance3D,tex:Texture2D,w:float,h:float,band:float=-1.):
	node=panel
	width=w
	height=h
	tie=band
	offset.resize(63)
	velocity.resize(63)
	material.shader=preload("cloth_motion.gdshader")
	material.set_shader_parameter("textile",tex)
	material.set_shader_parameter("width",width)
	material.set_shader_parameter("drape",tie>0)
	material.set_shader_parameter("repeats",Vector2.ONE if tie>0 else Vector2(w,h)*1.03)
	material.set_shader_parameter("displacement",offset)
	node.material_override=material
	node.extra_cull_margin=.26

func bounds(y:float)->Vector2:
	if outline.is_empty(): return Vector2(-width*.5,width*.5)
	var index=clampf(-y/height,0.,1.)*(outline.size()-1)
	var lo=mini(floori(index),outline.size()-2)
	return outline[lo].lerp(outline[lo+1],index-lo)

func hit(eye:Vector3,ray:Vector3):
	var origin=node.to_local(eye)
	var dir=node.global_basis.inverse()*ray
	if abs(dir.z)<.001: return INF
	var distance=-origin.z/dir.z
	var point=origin+dir*distance
	var edges=bounds(point.y)
	if distance<=0 or point.x<edges.x or point.x>edges.y or point.y>0 or point.y< -height: return INF
	return distance

func push(point:Vector3,force:float):
	var edges=bounds(point.y)
	if tie>0 and (point.x<edges.x or point.x>edges.y): return
	var uv=Vector2(inverse_lerp(edges.x,edges.y,point.x),-point.y/height)
	for i in range(9,63):
		var pos=Vector2((i%9)/8.,floorf(i/9.)/6.)
		var d=(pos-uv)*Vector2(width,height)
		var weight=maxf(0.,1.-d.length()/(.47 if tie>0 else .28))
		velocity[i]=clampf(velocity[i]+force*weight,-1.7,1.7)
	active=true

func step(dt:float):
	if not active: return
	var energy=0.
	var stiffness=74. if tie>0 else 178.
	var rest=18. if tie>0 else 70.
	var limit=.18 if tie>0 else .088
	for i in range(9,63):
		var x=offset[i]
		var sum=offset[i-9]+(offset[i+9] if i<54 else x)
		sum+=offset[i-1] if i%9>0 else x
		sum+=offset[i+1] if i%9<8 else x
		var tether=0.
		if tie>0:
			tether=1.-smoothstep(.0,.18,abs(floorf(i/9.)/6.-tie))
		velocity[i]+=dt*((sum-4.*x)*stiffness-(rest+tether*370.)*x-velocity[i]*(4.5+9.*tether))
	for i in range(9,63):
		offset[i]=clampf(offset[i]+dt*velocity[i],-limit,limit)
		energy+=abs(offset[i])+abs(velocity[i])
	if energy<.003:
		offset.fill(0.)
		velocity.fill(0.)
		active=false
	material.set_shader_parameter("displacement",offset)
