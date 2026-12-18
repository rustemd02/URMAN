extends RefCounted

# Measurements from the two 724 x 2172 cotton panels. Row = source Y,
# lateral edges and centres of the raised pleats, left to right.
const RIGHT=[
 [17,26,70,169,261,356,442,529,630,698],
 [106,26,84,169,261,359,446,529,630,698],
 [340,30,87,179,270,367,454,545,636,698],
 [640,54,112,209,291,378,468,555,637,690],
 [910,101,151,247,326,411,489,563,639,677],
 [1130,176,212,296,367,442,505,569,638,671],
 [1290,249,277,339,402,464,525,584,640,662],
 [1394,315,335,377,421,475,534,586,630,642],
 [1459,356,371,396,427,475,532,576,616,635],
 [1510,358,368,395,428,476,530,571,614,638],
 [1550,341,353,383,423,472,530,575,621,647],
 [1750,270,293,348,408,468,535,592,641,671],
 [1940,206,230,304,379,459,542,613,666,684],
 [2102,153,190,258,355,433,540,612,668,695]]
const LEFT=[
 [19,26,66,133,202,280,357,432,511,597,668,699],
 [100,24,64,126,199,282,353,430,516,598,671,698],
 [350,25,48,105,182,265,341,423,502,580,654,691],
 [640,26,49,102,181,250,329,399,479,554,626,662],
 [925,28,53,102,169,220,294,360,439,498,568,596],
 [1110,31,54,104,155,204,256,316,380,431,489,521],
 [1270,36,55,99,144,177,223,272,318,365,407,436],
 [1370,41,57,89,126,160,197,231,275,309,344,360],
 [1422,47,63,92,118,147,168,195,223,254,283,298],
 [1472,43,59,86,111,135,156,185,210,239,266,280],
 [1502,42,61,89,113,138,161,188,216,247,273,282],
 [1590,39,58,98,133,159,188,216,256,288,315,329],
 [1770,33,64,106,159,193,236,272,319,359,394,411],
 [1950,30,59,114,169,221,277,322,386,431,474,486],
 [2065,27,59,119,178,236,300,352,417,475,508,523]]
const L_HEM=[2136,2148,2140,2152,2152,2131,2133,2107,2114,2077,2065]
const R_HEM=[2102,2124,2144,2144,2146,2154,2134,2144,2129]
const WIDTH=.766
const STEPS=72
const SUB=10

static func build(left:bool, height:float, phase:float):
	var rows=LEFT if left else RIGHT
	var hem=L_HEM if left else R_HEM
	var texture=preload("drape_left.png") if left else preload("drape_right.png")
	var total=(hem.size()-1)*SUB
	var tool=SurfaceTool.new()
	tool.begin(Mesh.PRIMITIVE_TRIANGLES)
	var outline=PackedVector2Array()
	var hooks=PackedVector3Array()
	for j in STEPS+1:
		var v=j/float(STEPS)
		var progress=v/.78 if v<.78 else 1.+(v-.78)/.22*.46
		var sy=lerpf(19,1460,progress) if v<.78 else lerpf(1460,2116,(v-.78)/.22)
		var row=0
		while row<rows.size()-2 and rows[row+1][0]<sy: row+=1
		var a=rows[row]
		var b=rows[row+1]
		var f=clampf((sy-a[0])/float(b[0]-a[0]),0,1)
		var band=1.-smoothstep(.012,.029,abs(v-.78))
		var limit=Vector2.ZERO
		for i in total+1:
			var u=i/float(total)
			var n=mini(i/SUB,hem.size()-2)
			var s=i/float(SUB)-n
			var x=lerpf(lerpf(a[n+1],b[n+1],f),lerpf(a[n+2],b[n+2],f),s)
			var y=sy
			if v>.928: y+=(lerpf(hem[n],hem[n+1],s)-2116)*smoothstep(.928,1.,v)
			var peak=cos(TAU*s)
			if n==0: peak=-cos(PI*s)
			if n==hem.size()-2: peak=cos(PI*s)
			var lengthwise=sin(phase+u*5.+v*3.)
			var depth=(.038+.009*lengthwise)*peak
			depth=lerpf(depth,.052-.027*pow(abs(u*2.-1.),2.),band)
			depth+=.012*sin(v*5.+u*4.+phase)
			var lower=(y-sy)*height/2160.
			var px=(x/724.-.5)*WIDTH
			var pos=Vector3(px,-v*height-lower,depth)
			if i==0: limit.x=px
			if i==total: limit.y=px
			if j==0 and i%SUB==0 and i>0 and i<total: hooks.append(pos)
			tool.set_uv(Vector2(x/724.,y/2172.))
			tool.set_uv2(Vector2(u,v))
			tool.add_vertex(pos)
			if i>0 and j>0:
				var p=j*(total+1)+i
				for corner in [p-total-2,p-total-1,p,p-total-2,p,p-1]:
					tool.add_index(corner)
		outline.append(limit)
	tool.generate_normals()
	return [tool.commit(),texture,outline,hooks]
