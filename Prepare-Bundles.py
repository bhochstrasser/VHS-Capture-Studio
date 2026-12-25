"""Build host only. Stage private Windows x64 tools under a fresh publish tree."""
import hashlib, json, os, shutil, subprocess, sys, tempfile, urllib.request, zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent
CACHE = ROOT.parent / "Dependencies" / "VCS-cache"
PY = "python-3.14.6-embed-amd64.zip"
PINS = {
    PY: "df901e84a896ff1ee720ad03377e0c8d8c2244fda79808aeeaff6316df1cb75c",
    "numpy-2.4.6-cp314-cp314-win_amd64.whl": "b507f5c4c1d508876d1819b6bf9a49d365b96320b5d4993426b33a23ca4b8261",
    "scipy-1.17.1-cp314-cp314-win_amd64.whl": "3877ac408e14da24a6196de0ddcace62092bfc12a83823e92e49e40747e52c19",
}

def digest(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1048576), b""):
            h.update(chunk)
    return h.hexdigest()

def fetch(name):
    CACHE.mkdir(parents=True, exist_ok=True)
    path = CACHE / name
    if path.exists():
        if digest(path) != PINS[name]:
            raise ValueError(f"Bad cache checksum. Move this file aside and retry: {path}")
        return path
    print("Downloading", name, flush=True)
    url = "https://www.python.org/ftp/python/3.14.6/" + name
    if name != PY:
        pkg, version = name.split("-")[:2]
        with urllib.request.urlopen(f"https://pypi.org/pypi/{pkg}/{version}/json",timeout=60) as r:
            url = next(x["url"] for x in json.load(r)["urls"] if x["filename"] == name)
        if not url.startswith("https://files.pythonhosted.org/"):
            raise ValueError("Unexpected wheel host")
    with tempfile.TemporaryDirectory(dir=CACHE) as tmp:
        part = Path(tmp)/name
        with urllib.request.urlopen(url,timeout=120) as r, part.open("wb") as out:
            shutil.copyfileobj(r,out)
        if digest(part) != PINS[name]:
            raise ValueError("Unexpected SHA-256 for "+name)
        part.replace(path)
    return path

def build(stage):
    if not (stage/"VHS Capture Studio.dll").is_file():
        raise ValueError("Run Build-Installer.cmd on the Windows build PC.")
    # Only Python ships in Setup. Never read user profiles or discover media tools.
    shutil.copyfile(ROOT/"THIRD-PARTY-NOTICES.md",stage/"THIRD-PARTY-NOTICES.md")
    for f in stage.rglob("*"):
        if f.name.lower() in {"ffmpeg.exe","ffprobe.exe","ffplay.exe","mpv.exe"}:
            raise ValueError("Unexpected media executable in publish output: "+str(f))
    tools=stage/"Tools"
    tools.mkdir()
    runtime=tools/"Python"
    for name in PINS:
        with zipfile.ZipFile(fetch(name)) as z:
            z.extractall(runtime if name==PY else runtime/"Lib"/"site-packages")
    (runtime/"python314._pth").write_text("python314.zip\n.\nLib\\site-packages\n",encoding="ascii")
    env=dict(os.environ, PATH=str(Path(os.environ["SystemRoot"])/"System32"))
    def run(exe,*args):
        p=subprocess.run([str(exe),*args],env=env,cwd=stage,stdout=subprocess.PIPE,
                         stderr=subprocess.STDOUT,timeout=90,encoding="utf8",errors="replace")
        if p.returncode or not p.stdout.strip():
            raise RuntimeError(f"{exe.name} failed in isolation ({p.returncode}). {p.stdout}")
        print(p.stdout.splitlines()[0])
        return p.stdout.strip()
    versions={}
    site=runtime/"Lib"/"site-packages"
    for folder in [runtime, site/"numpy-2.4.6.dist-info", site/"scipy-1.17.1.dist-info"]:
        if not any(f.is_file() and f.name.lower().startswith("license")
                   for f in folder.rglob("*") if folder!=runtime or f.parent==runtime):
            raise ValueError("Missing license in "+str(folder))
    # Retain the notices from each matching NuGet runtime pack when available.
    cache=Path(os.environ.get("NUGET_PACKAGES") or Path.home()/".nuget"/"packages")
    deps=json.loads((stage/"VHS Capture Studio.deps.json").read_text(encoding="utf-8-sig"))
    for key in deps["libraries"]:
        name,_,version=key.partition("/")
        name=name.lower().removeprefix("runtimepack.")
        if name not in ("microsoft.netcore.app.runtime.win-x64","microsoft.windowsdesktop.app.runtime.win-x64"):
            continue
        pack=cache/name/version
        for item in pack.glob("*"):
            if item.is_file() and item.name.lower().startswith(("license","thirdpartynotices")):
                dest=stage/"Licenses"/name/item.name
                dest.parent.mkdir(parents=True,exist_ok=True)
                shutil.copyfile(item,dest)
    for worker in ["AudioWorker.py","StaticWorker.py"]:
        if not (stage/worker).is_file():
            raise ValueError("Missing "+worker)
    versions["Python"]=run(runtime/"python.exe","-I","-B","-c",
        "import sys,numpy,scipy.signal,scipy.ndimage,scipy.io.wavfile; print(sys.version.split()[0],numpy.__version__,scipy.__version__)")
    if versions["Python"]!="3.14.6 2.4.6 1.17.1":
        raise ValueError("Unexpected Python package versions")
    files={f.relative_to(tools).as_posix():digest(f) for f in sorted(tools.rglob("*")) if f.is_file()}
    (tools/"manifest.json").write_text(json.dumps(dict(packages=PINS,versions=versions,files=files),indent=2),encoding="utf8")
    print("Bundle validated:",len(files),"files")

if __name__=="__main__":
    if os.name!="nt": raise SystemExit("Windows build host required.")
    build(Path(sys.argv[1]).resolve())
