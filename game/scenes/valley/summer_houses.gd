extends RefCounted

# Local +Z faces the street. All dimensions in metres.
var world
var origin: Vector3
var angle: float

static func build(w, x: float, z: float, yaw: float, kind: String, variant: int) -> void:
	var house = new()
	house.world = w
	house.origin = Vector3(x, 0, z)
	house.angle = yaw
	house.facade(kind, variant)

func block(x: float, y: float, z: float, width: float, height: float, depth: float, tint: String, roll := 0.0) -> void:
	var p := origin + Vector3(x, y, z).rotated(Vector3.UP, angle)
	world.box(p.x, p.y, p.z, width, height, depth, tint, angle, roll)

func facade(kind: String, variant: int) -> void:
	var civic := kind in ["hotel", "museum"]
	var villa := kind == "villa"
	var storeys := 3 if kind == "hotel" else (2 if civic or villa else 1)
	var half := 7.0 if civic else (5.8 if villa else 4.7)
	var front := 4.0 if civic else 3.6
	var level := 3.65 if civic else 3.05
	var top := 0.32 + level * storeys
	var paint: String = ["708b83","9b8763","3d6c6d","71818c","56714c","806245"][posmod(variant, 6)]
	var wall := "a45b43" if civic else ("e2c6a0" if villa else paint)
	var trim := "f3dfb7" if civic else "ebdfc6"
	var metal: String = ["46585a","77473d","496c64"][posmod(variant, 3)]
	block(0, 0.16, 0, half*2+0.2, 0.32, front*2+0.2, "817467")
	block(0, (top+0.32)/2, 0, half*2, top-0.32, front*2, wall)
	for side in [-1, 1]:
		for face in [-1, 1]:
			block(side*(half-0.13), top/2, face*front, 0.32, top, 0.21, trim)
	# Stepped attic infill follows the pitch under both sheets.
	var slope := 0.28 if civic else 0.43
	var rise := half*slope
	for row in 12:
		block(0, top+(row+0.5)*rise/12, 0, half*2*(1.0-row/12.0), rise/12, front*2, wall)
	for side in [-1, 1]:
		block(side*(half+0.46)/2, top+(half-0.46)*slope/2, 0, (half+0.46)*sqrt(1+slope*slope)+0.06, 0.18, front*2+0.94, metal, -side*atan(slope))
	block(0, top+rise, 0, 0.24, 0.25, front*2+1, metal)
	block(-half*0.42, top+rise*0.52, -1.7, 0.64, rise+0.7, 0.68, "965341")
	block(-half*0.42, top+rise+0.35, -1.7, 0.8, 0.16, 0.84, "694b41")
	for floor_index in storeys:
		var base := 0.32 + floor_index*level
		block(0, base+level-0.15, 0, half*2+0.38, 0.21, front*2+0.38, trim)
		var bays := 3 if civic else 2
		for i in range(-bays,bays+1):
			if i == 0 and floor_index == 0:
				continue
			var x := i*half/(bays+0.65)
			var y := base+level*0.52
			var pane := "f3c27b" if posmod(i+floor_index+variant, 5)==0 else "49626a"
			for side in [-1,1]:
				block(x,y,side*(front+0.04),1.35,1.93,0.12,trim)
				block(x,y,side*(front+0.115),1.12,1.69,0.05,pane)
			block(x,y,front+0.15,0.065,1.74,0.055,trim)
			block(x,y+0.3,front+0.15,1.13,0.07,0.06,trim)
			block(x,y-0.95,front+0.14,1.51,0.11,0.31,trim)
			if civic:
				block(x,y+1,front+0.14,1.56,0.14,0.27,trim)
				block(x,y+1.12,front+0.17,0.26,0.29,0.22,trim)
		for side in [-1,1]:
			for j in [-1,0,1]:
				block(side*(half+0.05),base+1.6,j*2.35,0.13,1.92,1.32,trim)
				block(side*(half+0.13),base+1.6,j*2.35,0.05,1.69,1.1,"44565b")
	block(0,1.52,front+0.08,1.65,2.4,0.18,"633f30")
	for side in [-1,1]:
		block(side*0.39,1.92,front+0.19,0.58,1.08,0.05,"d9b685")
		block(side*1.03,1.54,front+1.31,0.14,2.52,0.14,trim)
	block(0,0.08,front+1,2.72,0.16,2,"a79d88")
	block(0,0.24,front+0.78,2.46,0.16,1.56,"c3b39d")
	if kind == "cafe":
		for stripe in range(-9,10):
			block(stripe*0.45,2.78,front+0.85,0.45,0.16,1.75,trim if stripe%2 else "b75842")
	else:
		block(0,2.82,front+0.85,2.84,0.18,1.72,metal)
