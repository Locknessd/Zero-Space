"""Curate a private Windows Player + verified ABI2 DLL + native launchers, without credentials or Linux tools."""
import argparse
import json
from pathlib import Path
import shutil
import sys
import zipfile
sys.path.insert(0,str(Path(__file__).resolve().parent))
from release_common import ROOT,read,sha,write
from security_audit import scan_file
from prepare_release import credentials
from windows_native import verify

ROOT_FILES = {'BomRenderer.exe','UnityPlayer.dll','UnityCrashHandler64.exe',
              'dstorage.dll','dstoragecore.dll','WinPixEventRuntime.dll','DirectML.dll'}
TOOLS = ['Renderer.Common.ps1','Renderer.Native.ps1','Start-Renderer.ps1','Start-Renderer.cmd',
         'Stop-Renderer.ps1','Check-Status.ps1','renderer.env.example']

def package(build,output,plugin):
    build=Path(build).resolve(strict=True)
    output=Path(output).resolve()
    if output.exists() or output==ROOT or any((ROOT/p)==output or (ROOT/p) in output.parents
            for p in ['Assets','Packages','ProjectSettings','Library']):
        raise ValueError('Choose a NEW output folder outside Unity source/cache.')
    for name in ['BomRenderer.exe','UnityPlayer.dll','BomRenderer_Data/Managed/Assembly-CSharp.dll']:
        if not (build/name).is_file():
            raise ValueError('Windows Player build incomplete: '+name)
    proof=verify(plugin)
    output.mkdir(parents=True)
    selected=[]
    for source in sorted(build.rglob('*')):
        name=source.relative_to(build).as_posix()
        if not source.is_file() or not (name in ROOT_FILES or name.startswith(
                ('BomRenderer_Data/','MonoBleedingEdge/','D3D12/'))):
            continue
        if source.is_symlink():
            raise ValueError('Runtime symlink refused: '+name)
        if source.suffix.lower() in {'.cs','.rs','.cpp','.h','.pdb','.mdb','.debug','.meta','.env'} or any(
                'DoNotShip' in part or 'BackUpThisFolder' in part for part in source.parts):
            continue
        destination=output/name
        destination.parent.mkdir(parents=True,exist_ok=True)
        shutil.copyfile(source,destination)
        selected.append(name)
    native=list((output/'BomRenderer_Data/Plugins').rglob('livekit_ffi.dll'))
    if len(native)!=1:
        raise ValueError('Expected exactly one Windows x64 LiveKit plugin, found '+str(len(native)))
    shutil.copyfile(plugin,native[0])
    for name in TOOLS:
        shutil.copyfile(ROOT/'Tools/BomRenderer/Windows'/name,output/name)
        selected.append(name)
    shutil.copyfile(ROOT/'BomRenderer.example.json',output/'BomRenderer.example.json')
    shutil.copyfile(ROOT/'Docs/BOM_WINDOWS_DEPLOY.md',output/'README-WINDOWS.md')
    selected+=['BomRenderer.example.json','README-WINDOWS.md']
    # The compiled Player must contain the isolated Windows policy, not an old Linux-only assembly.
    if b'BomStreamingPlatformPolicy' not in (output/'BomRenderer_Data/Managed/Assembly-CSharp.dll').read_bytes():
        raise ValueError('Windows Player was not rebuilt with the current platform encoder policy.')
    known=credentials()
    files=[]
    for name in sorted(set(selected)):
        path=output/name
        scan_file(path,known)
        files.append({'path':name,'size':path.stat().st_size,'sha256':sha(path)})
    profile={'codec':'H264','encoderPolicy':'SOFTWARE','fpsTarget':60,'bitrateTargetsKbps':[6500,2500,1000],
             'layers':[[1920,1080],[1280,720],[854,480]],'audioTrack':'battle-audio','videoTrack':'battle-camera'}
    manifest={'schema':1,'target':'Windows x86_64 graphical Player','runtimeVariant':'WINDOWS',
        'unityVersion':'6000.4.0f1','productionVideoProfile':profile,
        'nativeFfi':dict(proof,path=native[0].relative_to(output).as_posix()),
        'runtimeValidation':'PENDING_WINDOWS_RUNTIME_VALIDATION','files':files}
    write(output/'build-manifest.json',manifest)
    archive=Path(str(output)+'.zip')
    if archive.exists():
        raise ValueError('Archive already exists; no overwrite performed.')
    with zipfile.ZipFile(archive,'x',zipfile.ZIP_DEFLATED,compresslevel=6) as zipped:
        for path in sorted(output.rglob('*')):
            if path.is_file():
                zipped.write(path,path.relative_to(output).as_posix())
    with zipfile.ZipFile(archive) as zipped:
        if zipped.testzip():
            raise ValueError('Windows archive CRC failed.')
    checksum=sha(archive)
    Path(str(archive)+'.sha256').write_text(checksum+'  '+archive.name+'\n')
    result={'archive':str(archive),'bytes':archive.stat().st_size,'sha256':checksum,
            'nativeSha256':proof['sha256'],'files':len(files),'status':'PENDING_WINDOWS_RUNTIME_VALIDATION'}
    write(output.parent/(output.name+'-validation.json'),result)
    print(json.dumps(result,indent=2))
    return result

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--build',required=True,type=Path)
    parser.add_argument('--out',required=True,type=Path)
    parser.add_argument('--native',required=True,type=Path)
    args=parser.parse_args()
    package(args.build,args.out,args.native)
