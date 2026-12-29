"""Writes bin/shaders.html: a made-up city drawn in the browser, with the real lines from shaders/Core.cginc on top."""
import json, pathlib
root = pathlib.Path(__file__).resolve().parents[2]
core = (root / "shaders/Core.cginc").read_text(encoding="utf8")
page = (pathlib.Path(__file__).parent / "page.html").read_text(encoding="utf8")
(root / "bin").mkdir(exist_ok=True)
(root / "bin/shaders.html").write_text(page.replace("/*CORE*/", json.dumps(core)), encoding="utf8")
