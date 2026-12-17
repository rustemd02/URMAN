extends RefCounted

const UP := Vector3.UP

static func build(w, i: int, edge: Vector2, side: Vector2, f: Vector2, paint: String) -> Vector2:
	if not w.pieces.has("nail_head"):
		var iron := StandardMaterial3D.new()
		iron.albedo_color = Color("66594a")
		iron.metallic = 0.72
		iron.roughness = 0.44
		var head := SphereMesh.new()
		head.radius = 0.0058
		head.height = 0.0116
		head.radial_segments = 8
		head.rings = 2
		head.material = iron
		w.pieces["nail_head"] = head
	w.lots[i]["fence_edge"] = edge
	var style := i%4
	var stain := Color(paint).lerp(Color("877560"),0.21).to_html(false)
	_line(w,edge-side*6,edge+side*3.45,f,stain,style,false)
	_line(w,edge+side*4.85,edge+side*6,f,stain,style,false)
	_line(w,edge-side*6,edge-side*6-f*11.6,-side,"795e46",style,true)
	return edge

static func _line(w, a: Vector2, b: Vector2, out: Vector2, paint: String, style: int, flank: bool) -> void:
	var direction := (b-a).normalized()
	var rot := Basis(UP,-direction.angle())
	var segs := ceili(a.distance_to(b)/2.36)
	var span := a.distance_to(b)/segs
	var outward := Vector3(out.x,0,out.y)
	var stone := style==2 and not flank
	var post := 0.205 if stone else 0.14
	var dark := Color(paint).darkened(0.18).to_html(false)
	var trim := "acaa95" if style==1 else dark
	var top := 1.28 if flank else (1.055 + style*0.024)
	var rng := RandomNumberGenerator.new()
	rng.seed = hash(a)
	for j in segs+1:
		var q := a+direction*span*j
		if not (flank and j==0):
			var h := 1.425 if flank else 1.275
			w._box(w._point(q,h/2-0.058),Vector3(post,h+0.016,post),"9d8269" if stone else dark,rot)
			w._box(w._point(q,h-0.061),Vector3(post+0.025,0.038,post+0.025),trim,rot)
			w._box(w._point(q,h-0.021),Vector3(post+0.052,0.042,post+0.052),"54463d",rot)
			w._box(w._point(q,0.105),Vector3(post+0.028,0.26,post+0.028),"73695b",rot)
		if j==segs:
			break
		var end := q+direction*span
		var p0: Vector3 = w._point(q)
		var p1: Vector3 = w._point(end)
		var slope := atan2(p1.y-p0.y,span)
		var pitch := rot*Basis(Vector3.BACK,slope)
		var mid := (p0+p1)*0.5
		var length := p0.distance_to(p1)
		w._solid(mid+UP*top*0.49,Vector3(length,top+0.07,0.157),pitch)
		if stone:
			w._box(mid+UP*0.08,Vector3(length,0.27,0.15),"918674",pitch)
			w._box(mid+UP*0.22,Vector3(length,0.045,0.17),"c4b59c",pitch)
		for y in [0.34,top-0.24]:
			var shift := UP*float(y)-outward*0.037
			w._beam(p0+shift,p1+shift,0.077,dark)
		if flank:
			for k in 6:
				w._box(mid+UP*(0.16+k*0.203)+outward*0.026,Vector3(length-post,0.183,0.046),paint if k%3 else dark,pitch)
			continue
		var count := roundi((span-post)/(0.136 if style==1 else 0.168))
		var step := (span-post)/count
		var width := step*(0.86 if style==2 else 0.74)
		for k in count:
			var u := (k+0.5)/count
			var x := post*0.5+u*(span-post)
			var base := p0.lerp(p1,x/span)+outward*0.025
			var crown := top + rng.randf_range(-0.011,0.011)
			if style==0: crown += 0.048*sin(PI*u)
			if style==1: crown -= 0.068*sin(PI*u)
			if style==3: crown += 0.017 if k%2==0 else -0.009
			var foot := 0.25 if stone else 0.069
			var color := Color(paint).lerp(Color(dark),rng.randf_range(0.0,0.63)).to_html(false)
			var board_rot := rot*Basis(Vector3.BACK,rng.randf_range(-0.008,0.008))
			var centre := base+UP*((foot+crown)*0.5)
			w._box(centre,Vector3(width,crown-foot,0.044),color,board_rot)
			if style==0:
				w._box(centre+board_rot.y*((crown-foot)*0.5-0.001),Vector3(width*0.707,width*0.707,0.043),color,board_rot*Basis(Vector3.BACK,PI/4))
			for y in [0.34,top-0.24]:
				var pos := centre+board_rot.y*(float(y)-(foot+crown)*0.5+rng.randf_range(-0.006,0.006))
				pos += board_rot.x*rng.randf_range(-0.011,0.011)+outward*0.022
				w._batch("nail_head",Transform3D(rot.scaled_local(Vector3(1,1,0.46)),pos))
		if style==2:
			w._box(mid+UP*(top+0.011),Vector3(length-post,0.048,0.098),trim,pitch)
