#!/usr/bin/env python3
"""Cut the in-game capture (RUN/raw.mp4, one video frame per game frame) into a short captioned clip.
Usage: encode.py RUN OUT.mp4"""
import re, subprocess, sys, os, glob
run, out = sys.argv[1], sys.argv[2]
D = os.path.join(os.environ.get("CAP_OUT", os.path.expanduser("~/Projects/Schemheim-testbuild/capture")), run)
RAW = f"{D}/raw.mp4"
log = open(f"{D}/status.log").read()
shots = {int(m.group(2)): int(m.group(1)) for m in re.finditer(r"f=(\d+) shots: shot (\d+)", log)}
nframes = int(subprocess.check_output(["ffprobe", "-v", "error", "-count_packets", "-select_streams", "v:0",
                                      "-show_entries", "stream=nb_read_packets", "-of", "csv=p=0", RAW]))
BP = os.environ.get("BP", "Longhouse")
built = re.findall(r"built (\d+/\d+)", log)
final = built[-1] if built else "?"
s1, s3, s4 = shots.get(1, 150), shots.get(3, 390), shots.get(4, 570)
s5 = int(os.environ.get("S5", shots.get(5, nframes)))
FONT = "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"
segs = []  # (start, end, speed, caption)
segs.append((s1 + 10, s3, 1, f"Real Valheim + Schemheim (main {os.environ.get('REV', '?')}). The planner's Blueprints tab, loading {BP}"))
segs.append((s3, s4, 1, "The blueprint as a hologram, fitted to the ground by the planner"))
speed = max(4, round((s5 - s4) / 30 / 30))  # squeeze the build into ~30 s
segs.append((s4, s5, speed, f"Automatic mode places real pieces with real materials  ({speed}x speed)"))
if os.environ.get("STALL"):
    a, b = map(int, os.environ["STALL"].split(","))
    segs.append((a, b, 1, os.environ["STALL_CAP"]))
parts = []
for i, (a, b, sp, cap) in enumerate(segs):
    p = f"{D}/seg{i}.mp4"
    cap = cap.replace(":", r"\:").replace("'", "")
    vf = (f"select='between(n\\,{a}\\,{b-1})*not(mod(n-{a}\\,{sp}))',setpts=N/30/TB,"
          f"drawbox=x=0:y=ih-64:w=iw:h=64:color=black@0.55:t=fill,"
          f"drawtext=fontfile={FONT}:text='{cap}':x=(w-tw)/2:y=h-44:fontsize=24:fontcolor=white")
    subprocess.run(["ffmpeg", "-loglevel", "error", "-y", "-i", RAW,
                    "-vf", vf, "-c:v", "libx264", "-pix_fmt", "yuv420p", "-crf", "21", "-preset", "veryfast", "-r", "30", p], check=True)
    parts.append(p)
lst = f"{D}/segs.txt"
open(lst, "w").write("".join(f"file '{p}'\n" for p in parts))
silent = f"{D}/silent.mp4"
subprocess.run(["ffmpeg", "-loglevel", "error", "-y", "-f", "concat", "-safe", "0", "-i", lst, "-c", "copy", silent], check=True)
dur = float(subprocess.check_output(["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", silent]))
music = os.environ.get("MUSIC", os.path.expanduser("~/Projects/Schemheim-testbuild/showcase2/music.wav"))
subprocess.run(["ffmpeg", "-loglevel", "error", "-y", "-i", silent, "-stream_loop", "-1", "-i", music,
                "-filter_complex", f"[1:a]volume=0.6,afade=t=in:d=1.5,afade=t=out:st={dur-2.5}:d=2.5[a]",
                "-map", "0:v", "-map", "[a]", "-t", f"{dur}", "-c:v", "copy", "-c:a", "aac", "-b:a", "128k", "-movflags", "+faststart", out], check=True)
print(out, f"{dur:.1f}s", "speed", speed, "built", final, "segments", segs)
