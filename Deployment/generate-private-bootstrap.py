"""Embed the tested private transport and installer; no credential inputs or runtime rebuild."""
from pathlib import Path
root=Path(__file__).resolve().parent
parts=["private-bootstrap-header.sh","private_transport.py","private_bootstrap_main.py"]
content="\n".join((root/name).read_text(encoding="utf-8").replace("\r\n","\n").rstrip() for name in parts)
(root/"bootstrap.sh").write_text(content+"\nBOM_PRIVATE_PYTHON\n",encoding="utf-8",newline="\n")
print("Generated private bootstrap from tested components; no token or build bytes used.")
