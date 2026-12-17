extends RefCounted

# A contemporary timber wicket with a two-slope cap. Construction reference:
# https://journals.rcsi.science/2619-1636/article/view/500522
# Colours, proportions and metalwork are scene design choices.
const UP := Vector3.UP
const IRON := "383932"
var world
var origin: Vector3
var rot: Basis

static func build(w) -> void:
	for i in w.lots.size():
		# Keep the suspended lamps and a few uncovered entries as they are.
		if i%3==1 or i%7==3:
			continue
		var lot = w.lots[i]
		var f: Vector2 = lot.front
		var gate: Vector2 = lot.fence_edge + f.orthogonal()*4.15
		var frame = new()
		frame.world = w
		# Stand behind the fence posts, clear of the lantern and its plinth.
		frame.origin = w._point(gate-f*0.39)
		frame.rot = Basis(UP,atan2(f.x,f.y))
		frame._build(i)

func _pt(x: float, y: float, z: float) -> Vector3:
	return origin + rot*Vector3(x,y,z)

func _box(x: float, y: float, z: float, sx: float, sy: float, sz: float, color: String, tilt := 0.0) -> void:
	world._box(_pt(x,y,z),Vector3(sx,sy,sz),color,rot*Basis(Vector3.RIGHT,tilt))

func _build(i: int) -> void:
	var paint: String = ["36635e","547476","735541","456577","5a7050"][i%5]
	var trim: String = ["c2bda5","89a898","a3b4ac","cdbb92"][i%4]
	var roof: String = ["485854","66453b","555856"][i%3]
	var shade := Color(paint).darkened(0.25).to_html(false)
	var h := 2.19 + 0.035*(i%4)
	var pitch := 0.43 + 0.04*(i%3)
	for s in [-1.0,1.0]:
		var x: float = s*0.70
		_box(x,h*0.5-0.045,0,0.158,h+0.09,0.178,paint)
		_box(x,0.104,0,0.175,0.26,0.19,IRON)
		_box(x,h-0.076,0,0.208,0.152,0.212,shade)
		_box(x,h-0.134,0,0.216,0.029,0.224,trim)
		for y in [0.41,1.04]:
			_box(x,y,0.2,0.078,0.085,0.26,shade)
		world._beam(_pt(x,h-0.36,0),_pt(x*0.6,h,0),0.075,paint)
		# Short rafters follow the ridge with a narrow metal drip edge.
		for e in [-1.0,1.0]:
			_box(x,h+0.18,e*0.196,0.075,0.085,0.45,shade,-e*pitch)
		_box(0,h+0.249,s*0.205,1.94,0.041,0.42/cos(pitch),roof,-s*pitch)
		_box(0,h+0.249-0.41*tan(pitch)-0.045,s*0.403,1.96,0.093,0.035,paint)
		_box(0,h+0.249-0.41*tan(pitch)-0.076,s*0.424,1.98,0.019,0.016,trim)
		for k in range(-2,3):
			_box(k*0.385,h+0.274,s*0.205,0.019,0.026,0.41/cos(pitch),roof,-s*pitch)
	_box(0,h+0.063,0,1.79,0.126,0.18,paint)
	_box(0,h+0.054,0.098,1.69,0.026,0.022,trim)
	_box(0,h+0.25+0.205*tan(pitch),0,1.99,0.066,0.081,roof)
	_leaf(i,paint,shade,trim)

func _leaf(i: int, paint: String, shade: String, trim: String) -> void:
	# Open inward, against the yard side; the walking boards stay clear.
	var x := 0.615
	var height := 1.53 + 0.085*(i%4)
	var bottom := 0.115
	var count := 10 + i%3
	var step := 1.215/count
	var rear := x+0.048
	for k in count:
		var z := -(k+0.5)*step
		var color := Color(paint).lerp(Color(shade),0.17+0.15*sin(i+7.13*k)).to_html(false)
		_box(x,bottom+height*0.5,z,0.036,height,step-0.004,color)
		for y in [bottom+0.19,bottom+height-0.19]:
			_box(x-0.021,y,z,0.008,0.012,0.012,IRON)
	_box(x,bottom+height,-0.608,0.074,0.045,1.24,trim)
	for y in [bottom+0.19,bottom+height-0.19]:
		_box(rear,y,-0.608,0.059,0.107,1.215,shade)
		_box(x-0.023,y,-0.196,0.013,0.046,0.415,IRON)
		_box(x-0.037,y,0.018,0.042,0.172,0.047,IRON)
	world._beam(_pt(rear,bottom+0.24,-0.082),_pt(rear,bottom+height-0.24,-1.13),0.067,shade)
	_box(x-0.024,0.98,-1.11,0.015,0.224,0.073,IRON)
	for y in [0.91,1.05]:
		_box(x-0.052,y,-1.11,0.07,0.019,0.021,IRON)
	_box(x-0.085,0.98,-1.11,0.02,0.16,0.021,"8e7854")
