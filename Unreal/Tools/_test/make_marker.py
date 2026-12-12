import sys, os
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
import obj as objw
os.makedirs(r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\_test", exist_ok=True)
parts = [{"name": "tri", "positions": [(0,0,0), (10,0,0), (0,10,0)],
          "normals": [(0,0,1)]*3, "indices": [0,1,2], "material": 0}]
mats = [{"name": "M", "base_color": [1,0,0,1], "roughness": 0.5}]
print(objw.write_obj(r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools\_test\marker.obj", parts, mats))
