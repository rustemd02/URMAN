extends RefCounted

var cup:RigidBody3D
var surface:MeshInstance3D
var steam:MeshInstance3D
var previous=Vector3.ZERO
var sway=Vector3.ZERO
var rate=Vector3.ZERO
var fill=.78
var samples=PackedVector3Array()
var heights=PackedFloat32Array()
var slope=Vector3.ZERO
var age=0.
var stream:MeshInstance3D

func _init(body,liquid,plume,flow):
	cup=body
	surface=liquid
	steam=plume
	stream=flow
	# Equal-volume samples inside the turned porcelain profile.
	for i in 32:
		var y=.018+(i+.5)*.068/32.
		var r=lerpf(.032,.043,(y-.020)/.011) if y<.031 else lerpf(.043,.049,(y-.031)/.021) if y<.052 else lerpf(.049,.051,(y-.052)/.034)
		var count=roundi(40.*r*r/.002601)
		for j in count:
			var a=(j+i*.33)*2.399963
			samples.append(Vector3(cos(a)*r*sqrt((j+.5)/count),y-.0465,sin(a)*r*sqrt((j+.5)/count)))
	heights.resize(samples.size())

func step(dt,cafe):
	stream.hide()
	if fill<=0.: return
	age+=dt
	steam.material_override.set_shader_parameter("heat",maxf(0.,1.-age/360.)*minf(1.,fill*6.))
	var velocity=cup.linear_velocity
	var target=((velocity-previous)/maxf(dt,.001)).limit_length(4.)*.075
	previous=velocity
	rate+=dt*((target-sway)*155.-rate*5.8)
	sway+=dt*rate
	var up=cup.global_basis.inverse()*(Vector3.UP+sway).normalized()
	up=up.normalized()
	if up.y<.015:
		fill=0.
		steam.hide()
		surface.hide()
		return
	if slope.distance_squared_to(up)>.000004:
		slope=up
		for i in samples.size(): heights[i]=up.dot(samples[i])
		heights.sort()
	var horizontal=Vector3(up.x,0,up.z)
	var rim=.0395*up.y-.051*horizontal.length()
	var capacity=float(heights.bsearch(rim))/samples.size()
	if fill>capacity:
		var lost=minf(fill-capacity,dt*(.24+2.*(fill-capacity)))
		fill-=lost
		var lip=cup.to_global(Vector3.UP*.0395-horizontal.normalized()*.052)
		cafe._pour(lip,lost,stream)
	if fill<.004:
		fill=0.
		steam.hide()
		surface.hide()
		return
	var level=minf(rim,heights[clampi(int(fill*samples.size()),0,samples.size()-1)])
	surface.material_override.set_shader_parameter("level",level)
	surface.material_override.set_shader_parameter("up",up)
	steam.position=up*(level+.15)
