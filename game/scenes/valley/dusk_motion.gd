extends Node

const WALK = 1.75
const RUN = 4.65
const EYES = 1.63

var w
var body:CharacterBody3D
var stride = 0.
var sway = 0.
var gaze = 0.
var lean = 0.
var eye_y = 0.

func _ready():
	w = get_parent()
	body = w.driver
	body.floor_snap_length = .34
	body.floor_stop_on_slope = true
	body.floor_constant_speed = true
	body.floor_max_angle = deg_to_rad(43.)
	eye_y = body.position.y+EYES
	w.camera.position = body.position+Vector3.UP*EYES
	w.camera.rotation = Vector3(w.pitch,w.yaw,0.)

func _physics_process(dt):
	if w.mode!=1 or Input.mouse_mode!=Input.MOUSE_MODE_CAPTURED:
		body.velocity = Vector3.ZERO
		return
	var axes = Input.get_vector("move_left","move_right","move_forward","move_backward")
	var speed = RUN if Input.is_physical_key_pressed(KEY_SHIFT) else WALK
	var wish = Vector3(axes.x,0,axes.y).rotated(Vector3.UP,w.yaw)
	if body.is_on_floor():
		var grade = -wish.dot(body.get_floor_normal())
		speed *= 1.-clampf(grade*.55,0.,.32)
	var planar = Vector3(body.velocity.x,0,body.velocity.z)
	var accel = 12. if axes.is_zero_approx() else 9.5
	if not body.is_on_floor(): accel=3.5
	planar = planar.move_toward(wish*speed,dt*accel)
	# Keep the tangential component when brushing the waterline.
	var p = Vector2(body.position.x,body.position.z)
	var step = Vector2(planar.x,planar.z)*dt
	if not w._safe(p+step):
		if w._safe(p+Vector2(step.x,0.)):
			planar.z=0.
		elif w._safe(p+Vector2(0.,step.y)):
			planar.x=0.
		else:
			planar=Vector3.ZERO
	# On the pier the deck collider provides support at its actual height.
	body.rotation.y = w.yaw
	body.velocity = planar+Vector3.UP*maxf(-24.,minf(body.velocity.y,0.)-dt*19.)
	body.move_and_slide()
	_push(planar,dt)
	_view(dt)

func _push(planar:Vector3,dt:float):
	for i in body.get_slide_collision_count():
		var contact = body.get_slide_collision(i)
		var prop = contact.get_collider() as RigidBody3D
		if not prop or prop.freeze: continue
		var normal = contact.get_normal()
		if absf(normal.y)>.55: continue
		var direction = -Vector3(normal.x,0,normal.z).normalized()
		var closing = (planar-prop.linear_velocity).dot(direction)
		if closing<=0.: continue
		var impulse = minf(75.*dt,closing*prop.mass*.38)
		prop.apply_impulse(direction*impulse,contact.get_position()-prop.global_position)

func _view(dt:float):
	var v = body.get_real_velocity()
	var speed = Vector2(v.x,v.z).length() if body.is_on_floor() else 0.
	var run = smoothstep(WALK,RUN,speed)
	var blend = 1.-exp(-dt*12.)
	sway = lerpf(sway,clampf(speed/WALK,0.,1.),blend)
	stride = fmod(stride+dt*speed*PI/lerpf(.81,1.31,run),TAU)
	var slope = atan2(v.y,maxf(.25,speed)) if body.is_on_floor() else 0.
	gaze = lerpf(gaze,clampf(slope*.105,-.05,.05),1.-exp(-dt*5.))
	var right = Vector3.RIGHT.rotated(Vector3.UP,w.yaw)
	lean = lerpf(lean,clampf(-v.dot(right)*.003,-.012,.012),blend)
	var target = body.position.y+EYES
	eye_y = lerpf(clampf(eye_y,target-.12,target+.12),target,1.-exp(-dt*18.))
	var bob = sin(2.*stride)*(.016+.009*run)*sway
	w.camera.position = body.position+right*(sin(stride)*.016*sway)
	w.camera.position.y = eye_y+bob
	w.camera.rotation = Vector3(clampf(w.pitch+gaze,-1.49,1.49),w.yaw,lean+.003*sin(stride)*sway)
