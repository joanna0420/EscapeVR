import numpy as np, trimesh, math, os
from manifold3d import Manifold, CrossSection, JoinType
OUT='/mnt/project-files/3d-mount/stl/'
os.makedirs(OUT,exist_ok=True)
SEG=64
def box(x0,y0,z0,dx,dy,dz): return Manifold.cube([dx,dy,dz]).translate([x0,y0,z0])
def cylz(cx,cy,z0,h,r,seg=SEG): return Manifold.cylinder(h,r,r,seg).translate([cx,cy,z0])
def cyly(cx,y0,cz,h,r,seg=SEG): return Manifold.cylinder(h,r,r,seg).rotate([-90,0,0]).translate([cx,y0,cz])
def rbox(x0,y0,z0,dx,dy,dz,r):
    cs=CrossSection.square([dx-2*r,dy-2*r]).offset(r,JoinType.Round,circular_segments=32).translate([r,r])
    return Manifold.extrude(cs,dz).translate([x0,y0,z0])
def save(m,name):
    mesh=m.to_mesh(); v=np.array(mesh.vert_properties)[:,:3]; f=np.array(mesh.tri_verts)
    t=trimesh.Trimesh(v,f); t.export(OUT+name+'.stl')
    b=t.bounds; print(name, 'watertight',t.is_watertight, 'size', np.round(b[1]-b[0],1), 'vol', round(t.volume/1000,1),'cm3')
    return t
parts={}

# ---------- 1a start seal hood (no bottom, drops over module plugged in breadboard) ----------
hood=rbox(0,0,0,26,24,40,3)
roof=Manifold.extrude(CrossSection.square([26,24],True),8,0,0,[0.15,0.15]).translate([13,12,40])
hood=hood+roof
hood=hood-box(4,2.5,-1,18,30,36)                          # cavity open bottom+back (module 13 wide)
hood=hood-(cyly(13,-1,13,5,8.5)+cyly(13,-1,20,5,8.5)+box(4.5,-1,13,17,5,7))   # front slot d17, centre z13~20
ring=(cyly(13,-0.2,13,1,11.5)+cyly(13,-0.2,20,1,11.5)+box(1.5,-0.2,13,23,1,7))
ring=ring-(cyly(13,-1,13,3,9.6)+cyly(13,-1,20,3,9.6)+box(3.4,-1,13,19.2,3,7))
hood=hood-ring
dia=Manifold.extrude(CrossSection([[(0,-4),(3,0),(0,4),(-3,0)]]),1).rotate([-90,0,0]).translate([13,-0.2,34])
hood=hood-dia
feet=box(-7,0,0,7,24,2)+box(26,0,0,7,24,2)
hood=hood+feet
parts['1a_開始封印柱_罩殼']=hood

# ---------- 1b clock frame (TM1637, wired, pins on right) ----------
base=rbox(0,0,0,66,30,3,4)
clock=rbox(4,6,0,58,16,36,3)
clock=clock-box(11,8,5,44,20,26)            # module pocket from back 44x26
clock=clock-box(17,5,10,32,4,16)            # display window
bez=box(14,5.5,7,38,1.3,22)-box(15.2,5,8.2,35.6,2,19.6)
clock=clock-bez
clock=clock-box(54,8,8,10,20,20)            # right side wire slot
parts['1b_魔法時鐘_TM1637框']=base+clock

# ---------- 2 dark shrine (top sliding lid) ----------
W=50; H=44; t=2.4
body=box(0,0,0,W,W,H)-box(t,t,-1,W-2*t,W-2*t,H+2)
flange=rbox(-4,-4,0,W+8,W+8,1.6,4)-box(t,t,-1,W-2*t,W-2*t,5)
body=body+flange
# grooves in front/back walls for lid, z 40.2-42.0, depth 1.0
body=body-box(t,t-1.0,40.2,W,W-2*t+2.0,1.8)
# open right end above 40.2 so lid slides out to +x
body=body-box(W-t-0.5,t-1.0,40.2,t+2,W-2*t+2.0,H)
# engraved crescent on front
moon=(Manifold.cylinder(1,9,9,SEG)-Manifold.cylinder(2,7.5,7.5,SEG).translate([3.5,0,-0.5]))
moon=moon.rotate([-90,0,0]).translate([25,-0.2,24])
body=body-moon
body=body-box(21,W-t-1,-1,8,t+6,6)   # back wire notch 8x5 (cover with tape if light leaks)
body=body-box(21,W-1,-1,8,8,3)
stars=[cyly(14,-0.2,32,1,1.2),cyly(36,-0.2,14,1,1.2),cyly(37,-0.2,33,1,0.9)]
for s in stars: body=body-s
parts['2a_暗室神龕_本體']=body
# lid (printed flat): length to right outer edge + grip
L=W-t+0.0-0.4+t   # from x=t+0.2 to W
lid=rbox(0,0,0,W-t-0.3+6,W-2*t+1.2,1.4,0.8)
lid=lid+box(W-t-0.3+1,0,1.4,3,W-2*t+1.2,4)      # grip ridge outside box
lm=(Manifold.cylinder(1,8,8,SEG)-Manifold.cylinder(2,6.5,6.5,SEG).translate([3,0,-0.5])).translate([22,(W-2*t+1.2)/2,0.8])
lid=lid-lm
parts['2b_暗室神龕_上滑蓋']=lid

# ---------- 3 servo progress gate ----------
base=rbox(0,0,0,110,45,3,4)
zc=22; R=55
disc=Manifold.cylinder(4,R,R,128).rotate([-90,0,0]).translate([55,10,zc])
disc=disc^box(0,10,zc,110,4,R+1)
plate=disc+box(0,10,0,110,4,zc)
# SG90 cutout (shaft at x=55)
plate=plate-box(48.4,9,zc-6.7,24.0,6,13.4)
for hx in (46.5,74.3): plate=plate-cyly(hx,9,zc,6,1.0,24)
# raised ticks + ring on front
deco=Manifold()
for i in range(7):
    a=math.radians(180-30*i)
    tk=box(-1.2,0,-5,2.4,1,10).rotate([0,0,0])
    tk=Manifold.cube([2.4,1,10]).translate([-1.2,0,-5]).rotate([0,-(90-math.degrees(a)),0])
    cx=55+47*math.cos(a); cz=zc+47*math.sin(a)
    deco=deco+tk.translate([cx,9,cz])
arc=(Manifold.cylinder(1,R-1,R-1,128)-Manifold.cylinder(3,R-3,R-3,128).translate([0,0,-1])).rotate([-90,0,0]).translate([55,9,zc])
arc=arc^box(0,8,zc,110,3,R)
deco=deco+arc
# progress dots between ticks
for i in range(6):
    a=math.radians(180-30*i-15)
    deco=deco+cyly(55+38*math.cos(a),9,zc+38*math.sin(a),1,1.5,24)
shelf=box(48.4,14,3,24.0,20,zc-6.7-3-0.3)
ribs=Manifold()
for rx in (6,100):
    tri=Manifold.extrude(CrossSection([[(14,3),(38,3),(14,40)]]),4).rotate([90,0,90]).translate([rx,0,0])
    ribs=ribs+tri
p3=base+plate+deco+shelf+ribs
parts['3_進度星門_SG90座']=p3

# ---------- 4 keypad rune tablet ----------
PW,PH,PT=81,92,4
cs=CrossSection.square([PW-12,PH-12]).offset(6,JoinType.Round,circular_segments=32).translate([6,6])
plate=Manifold.extrude(cs,PT)          # in x-y, thickness z ; y = up along plate
rx0=(PW-71)/2; ry0=7.5
plate=plate-box(rx0,ry0,PT-1.5,71,79,2)          # keypad recess
plate=plate-box((PW-28)/2,ry0-6.5,-1,28,5,PT+2)      # ribbon through-slot to back
plate=plate-(box(2.5,2.5,PT-0.6,PW-5,PH-5,1)-box(3.7,3.7,PT-1,PW-7.4,PH-7.4,2))  # engraved border
# orient: front face (z=PT) faces -y, lean back 20 deg
plate=plate.rotate([90,0,0]).translate([0,PT,0])   # now thickness along y (0..PT), height along z, front at y=0
plate=plate.rotate([-20,0,0]).translate([4.5,10,3])
base=rbox(0,0,0,90,60,3,4)
ribs=Manifold()
for rx in (6,80):
    tri=Manifold.extrude(CrossSection([[(13,2),(56,2),(36,64)]]),4).rotate([90,0,90]).translate([rx,0,0])
    ribs=ribs+tri
p4=base+plate+ribs
p4=p4^box(-1,-5,0,100,80,200)
parts['4_符文石板_鍵盤架']=p4

# ---------- 5 observatory ----------
base=rbox(0,0,0,100,158,3,5)
base=base-box(17,7,2,66,66,2)                         # card recess 64x64x1
for (cx,cy) in [(14,4),(86,4),(14,76),(86,76)]:
    base=base-Manifold.extrude(CrossSection([[(0,0),(3,5),(-3,5)]]),1).translate([cx,cy-2,2.4])
boss=rbox(40,76,0,20,20,15,3)-box(43.7,79.7,3,12.6,12.6,20)
pi=Manifold()
for hx in (11,69):
    for hy in (101.5,150.5):
        pi=pi+cylz(hx,hy,3,5,3.2)+cylz(hx,hy,8,3,1.15)   # standoff + locating peg (Pi hole 2.7)
p5=base+pi
parts['5a_觀星台_底座']=p5
meshes={k:save(v,k) for k,v in parts.items()}
import pickle; pickle.dump({k:(m.vertices,m.faces) for k,m in meshes.items()},open('meshes.pkl','wb'))
