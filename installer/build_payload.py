"""Package the already built, manifest-verified Windows release; no game files."""
from pathlib import Path
import sys, zipfile, hashlib, json
root=Path(__file__).resolve().parent
with zipfile.ZipFile(sys.argv[1]) as source:
    files={n.replace("\\", "/"):source.read(n) for n in source.namelist() if not n.endswith(("/", "\\"))}
manifest=json.loads(files["bin/manifest.json"].decode("utf-8-sig"))
assert manifest["version"]=="1.0.0"
for n in ("HalfGripVR.dll","HalfGripXR.dll"):
    assert hashlib.sha256(files["bin/"+n]).hexdigest().upper()==manifest["files"][n].upper()
with zipfile.ZipFile(root/"payload.zip","w",zipfile.ZIP_DEFLATED,compresslevel=9) as out:
    for n in ("SetupGUI.ps1","Install.ps1"):
        out.write(root/n,n)
    for n in ("README_RU.md","README_EN.md","CHANGELOG.md","COMPATIBILITY.md","TEST_REPORT.md","THIRD_PARTY.md"):
        out.write(root.parent/n,n)
    for n in ("Go-LICENSE.txt","Go-PATENTS.txt"):
        out.write(root/"licenses"/n,n)
    for n in ("bin/manifest.json","bin/HalfGripVR.dll","bin/HalfGripXR.dll"):
        out.writestr(n,files[n])
