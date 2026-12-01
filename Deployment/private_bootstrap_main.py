"""Embedded installer entry: only downloaded runtime/tools execute after credentials are discarded."""
def bootstrap_main():
    import argparse
    import getpass
    import os
    import stat
    import sys
    import tempfile
    import zipfile
    parser=argparse.ArgumentParser()
    parser.add_argument("--repository",default=REPOSITORY,choices=[REPOSITORY])
    parser.add_argument("--version",required=True)
    parser.add_argument("--archive-sha256",required=True)
    parser.add_argument("--root",default="/workspace/bom-renderer")
    parser.add_argument("--token-fd",type=int)
    parser.add_argument("--takeover-existing",action="store_true")
    parser.add_argument("--renderer-id")
    args=parser.parse_args()
    if not re.fullmatch(r"/(?:workspace|opt|srv)/[A-Za-z0-9_-]+",args.root):
        raise DownloadError("Use a dedicated safe renderer installation root.")
    if args.renderer_id is not None and args.renderer_id and not re.fullmatch(r"[A-Za-z0-9_-]{1,32}",args.renderer_id):
        raise DownloadError("Invalid renderer ID.")
    if args.token_fd is not None:
        if not 3<=args.token_fd<=1024:
            raise DownloadError("Invalid credential pipe descriptor.")
        with os.fdopen(args.token_fd,"r") as credential:
            token=credential.read(513)
    else:
        token=getpass.getpass("Fine-grained GitHub token (deploy repo only, Contents read): ")
    client=None
    try:
        client=PrivateDownloads(token)
        del token
        print("[01] Authenticating private deployment repository.",flush=True)
        client.verify_repository()
        asset=client.release_asset(args.version,"BomRenderer-Linux-x86_64.zip")
        for suffix in [".downloads",".releases",".shared"]:
            directory=Path(args.root+suffix)
            if directory.is_symlink():
                raise DownloadError("Managed sibling directory must not be a symlink.")
            directory.mkdir(parents=True,exist_ok=True,mode=0o700)
        cache=Path(args.root+".downloads")/(args.version+"-"+args.archive_sha256+".zip")
        print("[03] Downloading exact private release via authenticated REST API.",flush=True)
        client.download(asset,cache,args.archive_sha256)
    finally:
        if client:
            client.close()
        token=None
        for key in ["GH_TOKEN","GITHUB_TOKEN","BOM_GITHUB_TOKEN"]:
            os.environ.pop(key,None)
    print("[04] Archive SHA256 verified; GitHub credentials discarded before setup.",flush=True)
    stage=Path(tempfile.mkdtemp(prefix=args.version+".",dir=args.root+".releases")).resolve()
    with zipfile.ZipFile(cache) as archive:
        if sum(item.file_size for item in archive.infolist())>32*1024**3:
            raise DownloadError("Oversized archive refused.")
        seen=set()
        for item in archive.infolist():
            path=Path(item.filename)
            canonical=item.filename.casefold()
            if path.is_absolute() or ".." in path.parts or "\\" in item.filename or ":" in item.filename or \
                    canonical in seen or stat.S_ISLNK(item.external_attr>>16):
                raise DownloadError("Unsafe or duplicate archive entry.")
            seen.add(canonical)
        archive.extractall(stage)
    manifest=json.loads((stage/"build-manifest.json").read_text())
    expected={"build-manifest.json"}
    for item in manifest["files"]:
        file=stage/item["path"]
        if not file.is_file() or file.is_symlink() or stage not in file.resolve().parents or digest(file)!=item["sha256"]:
            raise DownloadError("Runtime file integrity failed.")
        expected.add(item["path"])
        file.chmod(0o755 if item.get("executable") else 0o644)
    if {p.relative_to(stage).as_posix() for p in stage.rglob("*") if p.is_file()}!=expected:
        raise DownloadError("Unexpected runtime files.")
    if manifest["distribution"]["nativeStatus"]!="NATIVE_ARTIFACT_ATTESTED":
        raise DownloadError("Unattested native FFI refused; Unity not started.")
    command=[sys.executable,str(stage/"Tools/BomRenderer/Deployment/deploy_download.py"),
             "--stage",str(stage),"--stable",args.root,"--version",args.version,"--boot"]
    if args.renderer_id is not None:
        command.extend(["--renderer-id",args.renderer_id])
    if args.takeover_existing:
        command.append("--takeover-existing")
    print("[07] Starting persistent setup/start/health transaction; no GitHub credentials inherited.",flush=True)
    # Python source arrived on stdin via heredoc; restore the PuTTY terminal for the existing
    # publisher-handover/backend-token prompts before replacing this credential-free process.
    terminal=os.open("/dev/tty",os.O_RDONLY)
    try:
        os.dup2(terminal,0)
    finally:
        os.close(terminal)
    os.execv(sys.executable,command)


if __name__=="__main__":
    try:
        bootstrap_main()
    except KeyboardInterrupt:
        raise SystemExit("Private deployment interrupted; credentials were not saved.")
    except Exception:
        raise SystemExit("Private deployment failed. Check token read access, integrity, OS and setup logs; no secret/redirect URL logged.")
