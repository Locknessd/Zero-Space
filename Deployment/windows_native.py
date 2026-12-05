"""PE64/export validation and an actual Windows DLL load probe. No room/token/network activity."""
import argparse
import ctypes
import hashlib
import json
import os
from pathlib import Path
import struct
import sys

REQUIRED = ['livekit_ffi_initialize','livekit_ffi_request','livekit_ffi_drop_handle',
            'livekit_bom_encoder_policy_v1','livekit_bom_simulcast_v2','livekit_bom_simulcast_480_contract_v1',
            'livekit_bom_software_simulcast_v1','livekit_bom_pipeline_metrics_v1','livekit_bom_pipeline_counter_v1',
            'livekit_bom_nvenc_v1','livekit_bom_nvenc_failures_v1']

def exports(path):
    data = Path(path).read_bytes()
    if data[:2] != b'MZ':
        raise ValueError('Windows native plugin must be a PE x86_64 DLL.')
    pe = struct.unpack_from('<I',data,0x3c)[0]
    if data[pe:pe+4] != b'PE\0\0' or struct.unpack_from('<H',data,pe+4)[0] != 0x8664:
        raise ValueError('Windows native plugin architecture is not x86_64.')
    optional = pe+24
    if struct.unpack_from('<H',data,optional)[0] != 0x20b:
        raise ValueError('Windows plugin must be PE32+.')
    count = struct.unpack_from('<H',data,pe+6)[0]
    sections_at = optional+struct.unpack_from('<H',data,pe+20)[0]
    sections = [struct.unpack_from('<IIII',data,sections_at+i*40+8) for i in range(count)]
    def offset(rva):
        for virtual_size,address,raw_size,raw in sections:
            if address <= rva < address+max(virtual_size,raw_size):
                return raw+rva-address
        raise ValueError('Invalid PE export RVA.')
    table = offset(struct.unpack_from('<I',data,optional+112)[0])
    names_at = offset(struct.unpack_from('<I',data,table+32)[0])
    names = set()
    for i in range(struct.unpack_from('<I',data,table+24)[0]):
        at = offset(struct.unpack_from('<I',data,names_at+i*4)[0])
        names.add(data[at:data.index(0,at)].decode('ascii'))
    return names

def verify(path):
    path = Path(path).resolve(strict=True)
    missing = set(REQUIRED)-exports(path)
    if missing:
        raise ValueError('Windows BOM exports missing: '+','.join(sorted(missing)))
    if sys.platform != 'win32':
        raise ValueError('Actual Windows loader verification is required.')
    os.environ['LIVEKIT_BOM_NVENC_REQUIRED'] = '0'
    library = ctypes.CDLL(str(path))
    report = {'platform':'Windows x86_64','sha256':hashlib.sha256(path.read_bytes()).hexdigest(),
              'eagerLoadVerified':True,'encoderPolicy':'SOFTWARE','hardwareEncodingVerified':False,
              'runtimeFramesVerified':False,'runtimeLayersVerified':False}
    for name,key,expected in [
        ('livekit_bom_encoder_policy_v1','policyAbi',1),('livekit_bom_pipeline_metrics_v1','pipelineMetricsAbi',1),
        ('livekit_bom_simulcast_480_contract_v1','exact480Contract',1),
        ('livekit_bom_software_simulcast_v1','softwareSimulcastAbi',1)]:
        function = getattr(library,name)
        function.argtypes = []
        function.restype = ctypes.c_uint32
        report[key] = function()
        if report[key] != expected:
            raise ValueError('Windows native capability failed: '+key)
    library.livekit_bom_simulcast_v2.argtypes = [ctypes.c_uint32]*5
    library.livekit_bom_simulcast_v2.restype = ctypes.c_uint32
    report['simulcastAbi'] = library.livekit_bom_simulcast_v2(60,854,480,1000,2500)
    if report['simulcastAbi'] != 2:
        raise ValueError('Windows simulcast ABI2 configuration failed.')
    library.livekit_bom_nvenc_v1.restype = ctypes.c_uint32
    report['nvencCompiled'] = bool(library.livekit_bom_nvenc_v1() & 1)
    if report['nvencCompiled']:
        raise ValueError('This Windows candidate explicitly requires the verified SOFTWARE build.')
    return report

if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--plugin',type=Path,required=True)
    parser.add_argument('--out',type=Path,required=True)
    args = parser.parse_args()
    report = verify(args.plugin)
    args.out.write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    print(json.dumps(report,indent=2))
