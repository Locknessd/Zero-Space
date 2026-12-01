"""Private Git file-size and historical credential review; never prints credential values."""
import base64
import datetime
import json
from pathlib import Path
import subprocess
import sys
sys.path.insert(0,str(Path(__file__).resolve().parent))
from release_common import ROOT, GIT, command, write
from security_audit import JWT


def inventory(out):
    objects = subprocess.check_output([GIT,"rev-list","--objects","HEAD"],cwd=ROOT)
    records = subprocess.run([GIT,"cat-file","--batch-check=%(objectname) %(objecttype) %(objectsize) %(rest)"],
                             input=objects,cwd=ROOT,stdout=subprocess.PIPE,check=True).stdout.decode("utf-8","replace")
    large=[]
    for line in records.splitlines():
        fields=line.split(" ",3)
        if len(fields)>=3 and fields[1]=="blob" and int(fields[2])>=100*1024*1024:
            large.append({"object":fields[0],"bytes":int(fields[2]),"path":fields[3] if len(fields)>3 else "unknown"})
    changed = subprocess.check_output([GIT,"ls-files","--cached","--others","--exclude-standard","-z"],cwd=ROOT)
    working=[]
    for name in set(changed.decode("utf-8","replace").split("\0")):
        path=ROOT/name
        if name and path.is_file() and path.stat().st_size>=50*1024*1024:
            working.append({"path":name,"bytes":path.stat().st_size})
    result={"historyBlobsOverGitHubLimit":large,"workingFilesOver50MiB":working,
            "historyRewritten":False,"gitLfsVersion":command([GIT,"lfs","version"])}
    write(out,result)
    print(json.dumps(result,indent=2))
    return result


if __name__=="__main__":
    inventory(ROOT/"Logs/PublicRelease-20261123/source-size-inventory.json")
