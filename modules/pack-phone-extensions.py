import json,zipfile,hashlib,sys
from pathlib import Path
out=Path(sys.argv[1]).resolve()
entries=[]
for id,cn,desc,files in [
 ('mi-notify','手机通知（实验）','接收所选手机的局域网通知。仅识别已支持的 JSON 消息，不连接云端。',['mi-notify.exe']),
 ('mi-camera','手机相机（实验）','Windows 相机按需请求手机预览。自动补齐虚拟摄像头和 FFmpeg，手机端协议仍在适配。',['mi-camera.exe','RSCamera.exe','CameraSetup.exe'])]:
 d=out/id
 def digest(p):return hashlib.sha256(p.read_bytes()).hexdigest()
 metadata=dict(schema_version=1,id=id,name=cn,version='0.2.1' if id=='mi-camera' else '0.2.0',api_version=id+'-ipc-v1',min_host_version='2.7.0',max_host_version='2.7.99',platform='windows-x86_64',entry=files[0],files=[dict(name=n,sha256=digest(d/n),size_bytes=(d/n).stat().st_size) for n in files])
 manifest=json.dumps(metadata,ensure_ascii=False,indent=2).encode()
 (d/'module-manifest.json').write_bytes(manifest)
 name=id+'-win64.zip'
 z=out/name
 with zipfile.ZipFile(z,'w') as archive:
  for f in files+['module-manifest.json']:
   archive.writestr(zipfile.ZipInfo(f),(d/f).read_bytes(),compress_type=zipfile.ZIP_DEFLATED)
 (out/(id+'-SHA256SUMS.txt')).write_text(digest(z)+'  '+name+'\n',encoding='ascii')
 entries.append((metadata,desc,name,digest(z),z.stat().st_size,digest(d/'module-manifest.json')))
(out/'metadata.json').write_text(json.dumps(entries,ensure_ascii=False),encoding='utf8')
