import csv
import json
import subprocess
import sys
import tempfile
from pathlib import Path


def export(folder, destination, window=None):
    with (folder/"frames.csv").open(newline="", encoding="utf-8-sig") as src:
        rows=list(csv.DictReader(src))
    if window:
        from datetime import datetime
        rows=[r for r in rows if window[0]<=datetime.fromisoformat(r["utc"].replace("Z","+00:00")).timestamp()<=window[1]]
    if len(rows)<2 or len({r["unityFrame"] for r in rows})!=len(rows):
        raise ValueError("Insufficient independent observer frames")
    times=[float(r["elapsedSeconds"]) for r in rows]
    with tempfile.TemporaryDirectory() as tmp:
        playlist=Path(tmp)/"frames.ffconcat"
        lines=["ffconcat version 1.0"]
        for i,r in enumerate(rows):
            image=folder/f'{int(r["frame"]):05}.jpg'
            if not image.is_file():
                raise ValueError("Missing Unity capture")
            lines.extend(["file '"+image.resolve().as_posix().replace("'","'\\''")+"'","option framerate 1000"])
            if i+1<len(rows):
                dt=times[i+1]-times[i]
                if dt<=0:
                    raise ValueError("Non-monotonic frame times")
                lines.append(f"duration {dt:.6f}")
        playlist.write_text("\n".join(lines)+"\n",encoding="utf-8")
        subprocess.run(["ffmpeg","-hide_banner","-loglevel","error","-y","-safe","0","-f","concat","-i",str(playlist),
                        "-an","-vf","eq=gamma=1.65:brightness=0.01","-c:v","libx264","-preset","veryfast","-crf","20","-pix_fmt","yuv420p",
                        "-fps_mode","vfr","-movflags","+faststart",str(destination)],check=True)
    stats=json.loads(subprocess.check_output(["ffprobe","-v","error","-count_frames","-select_streams","v:0",
                        "-show_entries","stream=width,height,duration,nb_read_frames","-of","json",str(destination)]))["streams"][0]
    if int(stats["nb_read_frames"])!=len(rows) or abs(float(stats["duration"])-(times[-1]-times[0]))>.12:
        raise ValueError(f"MP4 timing differs from Unity captures: {stats}")
    return dict(frames=len(rows),seconds=round(times[-1]-times[0],3),start=rows[0]["utc"],video=stats)


if __name__=="__main__":
    print(json.dumps(export(Path(sys.argv[1]),Path(sys.argv[2]))))
