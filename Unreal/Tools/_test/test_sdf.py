import sys, math, time
from collections import Counter
sys.path.insert(0, r"D:\gem\LinePuppyDuo.Windows\Unreal\Tools")
import sdf

f = sdf.Field(sdf.sphere((0, 0, 0), 10.0))
t0 = time.time()
pos, nrm, idx = sdf.marching_tets(f, (-14, -14, -14, 14, 14, 14), 0.6)
dt = time.time() - t0

edges = Counter()
for i in range(0, len(idx), 3):
    a, b, c = idx[i], idx[i+1], idx[i+2]
    edges[(a, b)] += 1
    edges[(b, c)] += 1
    edges[(c, a)] += 1
dup = [e for e, n in edges.items() if n != 1]
nonmanifold = [(a, b) for (a, b) in edges if edges.get((b, a), 0) != 1]
radii = [math.sqrt(p[0]**2 + p[1]**2 + p[2]**2) for p in pos]
outward = sum(1 for p, n in zip(pos, nrm) if (p[0]*n[0] + p[1]*n[1] + p[2]*n[2]) > 0)

agree = 0
total = 0
for i in range(0, len(idx), 3):
    a, b, c = idx[i], idx[i+1], idx[i+2]
    pa, pb, pc = pos[a], pos[b], pos[c]
    ux = (pb[0]-pa[0], pb[1]-pa[1], pb[2]-pa[2])
    vx = (pc[0]-pa[0], pc[1]-pa[1], pc[2]-pa[2])
    nx = (ux[1]*vx[2]-ux[2]*vx[1], ux[2]*vx[0]-ux[0]*vx[2], ux[0]*vx[1]-ux[1]*vx[0])
    ln = math.sqrt(nx[0]**2+nx[1]**2+nx[2]**2)
    if ln < 1e-9:
        continue
    nx = (nx[0]/ln, nx[1]/ln, nx[2]/ln)
    g = nrm[a]
    total += 1
    if nx[0]*g[0] + nx[1]*g[1] + nx[2]*g[2] > 0:
        agree += 1

print("time %.2fs" % dt)
print("vertices", len(pos), "triangles", len(idx)//3)
print("radius min %.3f max %.3f" % (min(radii), max(radii)))
print("dup directed edges:", len(dup), " non-manifold:", len(nonmanifold))
print("outward normals: %d / %d" % (outward, len(pos)))
print("winding agrees with gradient: %d / %d" % (agree, total))
