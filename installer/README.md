# Graphical setup source

The Go launcher embeds `payload.zip` and extracts it into a per-user cache, then launches the PowerShell WinForms interface. The installer uses the supplied prebuilt mod DLLs, not game files.

To reproduce the packaging process, install Python 3 and Go (built with 1.23.2), then run from this directory:

```sh
python build_payload.py /path/to/HalfGripVR_1.0.0_Windows_x64.zip
GOOS=windows GOARCH=amd64 CGO_ENABLED=0 go build -trimpath -ldflags="-s -w -H windowsgui" -o HalfGripVR-Setup.exe main.go
```

On Windows PowerShell set `$env:GOOS='windows'; $env:GOARCH='amd64'; $env:CGO_ENABLED='0'` before the same `go build` command. The payload is intentionally not tracked; build from the verified binary ZIP. The GUI and its installation script are kept here separately from the original command-line developer tools. Exact EXE hashes may vary by Go version or ZIP metadata. No tools are required on the end user's computer beyond built-in Windows PowerShell 5.1.
