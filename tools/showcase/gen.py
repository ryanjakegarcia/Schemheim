"""Generates the showcase sample blueprints (Longhouse, Watchtower) in .blueprint format.

    python3 tools/showcase/gen.py            # rewrite tools/showcase/blueprints/
    python3 tools/showcase/gen.py --check    # fail if the committed files are out of date

tests/Schemheim.Tests/ShowcaseBlueprintTests.cs checks the output against Valheim's piece
conventions (roof slabs rise toward the ridge, centre-pivot pieces stand on the ground).
"""
import math, os, sys, tempfile, filecmp
def q(yaw):
    a = math.radians(yaw) / 2
    return (0.0, math.sin(a), 0.0, math.cos(a))
def f(v): return ("%.4f" % v).rstrip('0').rstrip('.') if abs(v) > 1e-9 else "0"
# Measured from the game's own meshes (2026-12-16): these pieces pivot at their
# centre, not their base, so add half their height to stand them on y. Roof slabs at identity rotation
# are high at their -z edge; the 26 degree gable triangle (wood_wall_roof) is high at its +x end.
LIFT = {"woodwall": 1, "wood_door": 1, "wood_pole_log_4": 2, "wood_pole2": 1, "wood_wall_half": 0.5, "stone_floor_2x2": 0.5}
class BP:
    def __init__(s, name, creator, desc, cat, snaps=()): s.snaps = snaps; s.name, s.h, s.rows = name, [f"#Name:{name}", f"#Creator:{creator}", f"#Description:\"{desc}\"", f"#Category:{cat}"], []
    def add(s, piece, x, y, z, yaw=0, info=""):
        y += LIFT.get(piece, 0)
        r = q(yaw); s.rows.append(";".join([piece, "Building", f(x), f(y), f(z), f(r[0]), f(r[1]), f(r[2]), f(r[3]), info, "1", "1", "1"]))
    def write(s, d):
        with open(os.path.join(d, s.name + ".blueprint"), "w") as o:
            o.write("\n".join(s.h + (["#SnapPoints"] + [";".join(map(str, p)) for p in s.snaps] if s.snaps else []) + ["#Pieces"] + s.rows) + "\n")

HERE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "blueprints")
CHECK = "--check" in sys.argv
OUT = tempfile.mkdtemp() if CHECK else HERE
os.makedirs(OUT, exist_ok=True)

# Longhouse: 16 m by 8 m, two wall courses, 26 degree roof with overhang.
L, W = 16, 8
b = BP("Longhouse", "Schemheim showcase", "A 16 by 8 m longhouse with a hearth, generated for the showcase page.", "Houses", [(0,0,0),(16,0,0),(0,0,8),(16,0,8)])
for i in range(L // 2):
    for k in range(W // 2): b.add("wood_floor", 1 + 2 * i, 0, 1 + 2 * k)
for x in range(0, L + 1, 4):
    for z in (0, W):
        b.add("wood_pole_log_4", x, 0, z)
for x in (0, L):
    for z in (4,): b.add("wood_pole_log_4", x, 0, z)
for level in (0, 2):
    for i in range(L // 2):
        for z in (0, W):
            cx = 1 + 2 * i
            if level == 0 and z == 0 and cx == 9: b.add("wood_door", cx, 0, z); continue
            b.add("woodwall", cx, level, z)
    for k in range(W // 2):
        for x in (0, L): b.add("woodwall", x, level, 1 + 2 * k, 90)
for i in range(L // 2):
    for z in (0, W): b.add("wood_beam", 1 + 2 * i, 4, z)
for k in range(W // 2):
    for x in (0, L): b.add("wood_beam", x, 4, 1 + 2 * k, 90)
for x in (0, L):
    # Gable: a triangle on the wall top at each eave course, then a half wall with a triangle above it
    # next to the ridge. Yaw -90 turns the triangle's high end to +z (toward the ridge at z=4), 90 to -z.
    for k in range(4):
        b.add("wood_wall_roof", x, 4 if k in (0, 3) else 5, 1 + 2 * k, -90 if k < 2 else 90)
    b.add("wood_wall_half", x, 4, 3, 90); b.add("wood_wall_half", x, 4, 5, 90)
for x in (4, 8, 12):
    b.add("wood_pole_log_4", x, 0, 4); b.add("wood_pole2", x, 4, 4)
for i in range(L // 2): b.add("wood_beam", 1 + 2 * i, 6, 4)
for i in range(-1, L // 2 + 1):
    cx = 1 + 2 * i
    for row in range(3):
        run = 2 * row + 1              # horizontal distance of the slab centre from the ridge
        y = 5.7 - run * 0.5            # slab pivot sits 0.5 m under its top surface; surface = 6.2 at the ridge
        b.add("wood_roof", cx, y, 4 - run, 180)   # high edge toward +z, up to the ridge
        b.add("wood_roof", cx, y, 4 + run, 0)     # high edge toward -z, up to the ridge
    b.add("wood_roof_top", cx, 5.7, 4)
b.add("fire_pit", 8, 0, 4)
b.add("piece_workbench", 3, 0, 6.5)
b.add("piece_chest_wood", 13, 0, 7.2); b.add("piece_chest_wood", 14.4, 0, 7.2)
b.add("sign", 9, 2.6, -0.15, 0, "Mead hall")
b.write(OUT)

# Watchtower: 4 by 4 m, three 4 m tiers on a stone base, 45 degree pyramid roof.
t = BP("Watchtower", "Schemheim showcase", "A three-tier lookout on a stone base, generated for the showcase page.", "Defense", [(-2,0,-2),(2,0,-2),(-2,0,2),(2,0,2)])
for i in range(3):
    for k in range(3): t.add("stone_floor_2x2", -1 + 2 * i, 0, -1 + 2 * k)
for tier in range(3):
    y0 = 1 + 4 * tier
    for x in (-2, 2):
        for z in (-2, 2): t.add("wood_pole_log_4", x, y0, z)
    for i in range(2):
        for k in range(2):
            if tier > 0 and i == 0 and k == 0: continue   # stair hole
            t.add("wood_floor", -1 + 2 * i, y0 + 0.0 if tier == 0 else y0, -1 + 2 * k)
    for c in (-1, 1):
        for side in (-2, 2):
            t.add("wood_beam", c, y0 + 4, side); t.add("wood_beam", side, y0 + 4, c, 90)
            if tier == 2: t.add("wood_wall_half", c, y0, side); t.add("wood_wall_half", side, y0, c, 90)
    if tier < 2: t.add("wood_stair", -1, y0, 0, 180)
for c in (-1, 1):
    # Each slab's high edge must face the tower's centre: yaw 180 = toward +z, 0 = -z, -90 = +x, 90 = -x.
    t.add("wood_roof_45", c, 14, -1, 180); t.add("wood_roof_45", c, 14, 1, 0)
    t.add("wood_roof_45", -1, 14, c, -90); t.add("wood_roof_45", 1, 14, c, 90)
t.add("wood_floor", -1, 13, -1)
t.add("piece_chest_wood", 1, 13, 1)
t.write(OUT)
# Storehouse: 8 by 8 m, one wall course, steep 45 degree roof over a ridge beam (PROPOSED design).
s8 = BP("Storehouse", "Schemheim showcase", "An 8 by 8 m storehouse under a steep roof, generated for the showcase page.", "Storage",
        [(0,0,0),(8,0,0),(0,0,8),(8,0,8)])
for i in range(4):
    for k in range(4): s8.add("wood_floor", 1 + 2 * i, 0, 1 + 2 * k)
for x in (0, 4, 8):
    for z in (0, 8): s8.add("wood_pole2", x, 0, z)
for x in (0, 8): s8.add("wood_pole2", x, 0, 4)
for i in range(4):
    cx = 1 + 2 * i
    for z in (0, 8):
        if z == 0 and cx == 3: s8.add("wood_door", cx, 0, z)
        else: s8.add("woodwall", cx, 0, z)
        s8.add("wood_beam", cx, 2, z)
    for x in (0, 8):
        s8.add("woodwall", x, 0, cx, 90); s8.add("wood_beam", x, 2, cx, 90)
for x in (0, 8):
    # Gable: 45 degree triangles at the eaves, a full wall course plus a triangle beside the ridge.
    s8.add("wood_wall_roof_45", x, 2, 1, -90); s8.add("wood_wall_roof_45", x, 2, 7, 90)
    s8.add("woodwall", x, 2, 3, 90); s8.add("woodwall", x, 2, 5, 90)
    s8.add("wood_wall_roof_45", x, 4, 3, -90); s8.add("wood_wall_roof_45", x, 4, 5, 90)
s8.add("wood_pole_log_4", 4, 0, 4); s8.add("wood_pole2", 4, 4, 4)
for i in range(4): s8.add("wood_beam", 1 + 2 * i, 6, 4)
for i in range(-1, 5):
    cx = 1 + 2 * i
    for run in (1, 3):
        s8.add("wood_roof_45", cx, 6.2 - run, 4 - run, 180)   # wood_roof_45 pivots on its surface's centre
        s8.add("wood_roof_45", cx, 6.2 - run, 4 + run, 0)
    s8.add("wood_roof_top_45", cx, 5.4, 4)
for x in (1.5, 3.1, 4.9, 6.5): s8.add("piece_chest_wood", x, 0, 7.3)
s8.add("piece_chest_wood", 7.3, 0, 2, 90); s8.add("piece_chest_wood", 7.3, 0, 3.6, 90)
s8.write(OUT)

if CHECK:
    stale = [n for n in ("Longhouse.blueprint", "Watchtower.blueprint", "Storehouse.blueprint")
             if not os.path.exists(os.path.join(HERE, n)) or not filecmp.cmp(os.path.join(OUT, n), os.path.join(HERE, n), shallow=False)]
    if stale:
        sys.exit("out of date, run python3 tools/showcase/gen.py: " + ", ".join(stale))
print(len(b.rows), len(t.rows), len(s8.rows))
