import sys, os
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
import obj as objw

parts, materials = objw.cube(10.0) if hasattr(objw, "cube") else (None, None)
if parts is None:
    h = 5.0
    faces = [((0,0,h),(1,0,0),(0,1,0)), ((0,0,-h),(-1,0,0),(0,-1,0)),
             ((h,0,0),(0,0,-1),(0,1,0)), ((-h,0,0),(0,0,1),(0,1,0)),
             ((0,h,0),(1,0,0),(0,0,-1)), ((0,-h,0),(1,0,0),(0,0,1))]
    positions, normals, indices = [], [], []
    for origin, u, v in faces:
        n = (u[0]+v[0], u[1]+v[1], u[2]+v[2])
        base = len(positions)
        for su, sv in ((-1,-1),(1,-1),(1,1),(-1,1)):
            positions.append((origin[0]+u[0]*su*h+v[0]*sv*h, origin[1]+u[1]*su*h+v[1]*sv*h, origin[2]+u[2]*su*h+v[2]*sv*h))
            normals.append(n)
        indices += [base, base+1, base+2, base, base+2, base+3]
    parts = [{"name":"cubeA","positions":positions[:24],"normals":normals[:24],"indices":indices[:24],"material":0},
             {"name":"cubeB","positions":positions[24:],"normals":normals[24:],"indices":[i-24 for i in indices[24:]],"material":1}]
materials = [{"name":"MatA","base_color":[0.9,0.4,0.3,1.0],"roughness":0.6},
             {"name":"MatB","base_color":[0.3,0.5,0.9,1.0],"roughness":0.4}]
out = r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\_test\cube.obj"
os.makedirs(os.path.dirname(out), exist_ok=True)
print(objw.write_obj(out, parts, materials))
