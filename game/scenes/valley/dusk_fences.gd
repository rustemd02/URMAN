extends RefCounted

const UP := Vector3.UP

# The road field is sampled on a half-metre grid. Include the post radius.
static func _clear(w, a: Vector2, b: Vector2) -> bool:
	var steps := ceili(a.distance_to(b)*6)
	for j in steps+1:
		if w._field(a.lerp(b,float(j)/steps)).r < 0.32:
			return false
	return true

static func build(w, i: int, edge: Vector2, side: Vector2, f: Vector2, paint: String) -> Vector2:
	var preferred := edge
	for n in 7:
		var candidate := preferred - f*(0.2*n)
		if _clear(w,candidate-side*9,candidate+side*9):
			edge = candidate
			break
	w.lots[i]["fence_edge"] = edge
	var style := i%4
	_line(w,edge-side*9,edge+side*3.6,f,paint,style,false)
	_line(w,edge+side*7.6,edge+side*9,f,paint,style,false)
	_line(w,edge-side*9,edge-side*9-f*14,-side,"795e46",style,true)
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
	var trim := "d1c5a6" if style==1 else dark
	var top := 1.28 if flank else 1.115
	for j in segs+1:
		var q := a+direction*span*j
		if not (flank and j==0) and w._field(q).r>=0.32:
			var h := 1.425 if flank else 1.275
			w._box(w._point(q,h/2-0.058),Vector3(post,h+0.016,post),"9d8269" if stone else dark,rot)
			w._box(w._point(q,h-0.061),Vector3(post+0.025,0.038,post+0.025),trim,rot)
			w._box(w._point(q,h-0.021),Vector3(post+0.052,0.042,post+0.052),"54463d",rot)
			w._box(w._point(q,0.105),Vector3(post+0.028,0.26,post+0.028),"73695b",rot)
		if j==segs:
			break
		var end := q+direction*span
		if not _clear(w,q,end):
			continue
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
			var crown := top
			if style==0: crown += 0.095*sin(PI*u)
			if style==1: crown -= 0.128*sin(PI*u)
			if style==3: crown += 0.047 if k%2==0 else -0.02
			var foot := 0.25 if stone else 0.069
			var color := dark if (k+j*3)%7==0 else paint
			w._box(base+UP*((foot+crown)*0.5),Vector3(width,crown-foot,0.044),color,rot)
			if style==0 or style==3:
				w._box(base+UP*(crown-0.001),Vector3(width*0.707,width*0.707,0.043),color,rot*Basis(Vector3.BACK,PI/4))
			for y in [0.34,top-0.24]:
				w._box(base+UP*float(y)+outward*0.024,Vector3(0.015,0.015,0.007),"463d33",rot)
		if style==2:
			w._box(mid+UP*(top+0.011),Vector3(length-post,0.048,0.098),trim,pitch)
