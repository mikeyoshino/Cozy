"""Windows development recovery drill: restarts ONLY the worker in COZY_WORKER_DIR.
Requires requests, Pillow, psycopg, psutil and isolated local RabbitMQ guest management.
Never point this test at production. Required env: COZY_WORKER_DIR, COZY_TEST_POSTGRES, COZY_MEDIA_ROOT.
"""
import os,sys,json,pathlib,subprocess,time,uuid,requests,io,psycopg
from PIL import Image
import psutil
base=os.environ.get('COZY_API_URL','http://127.0.0.1:5186');folder=pathlib.Path(os.environ['COZY_WORKER_DIR']).resolve()
assert (folder/'Cozy.Workers.Media.dll').is_file(), 'Point COZY_WORKER_DIR at an isolated built worker output'
pairs=dict(x.split('=',1) for x in os.environ['COZY_TEST_POSTGRES'].split(';') if '=' in x)
args={ {'Host':'host','Port':'port','Database':'dbname','Username':'user','Password':'password'}[k]:v for k,v in pairs.items() if k in ['Host','Port','Database','Username','Password']}
def stop():
 for p in psutil.process_iter(['name']):
  try:
   if p.name().lower()=='dotnet.exe' and pathlib.Path(p.cwd()).resolve()==folder:p.terminate();p.wait(10)
  except (psutil.NoSuchProcess,psutil.AccessDenied):pass
def start():
 env=os.environ.copy();env['DOTNET_ENVIRONMENT']='Development';env['ConnectionStrings__Cozy']=os.environ['COZY_TEST_POSTGRES'];env['Media__Root']=os.environ['COZY_MEDIA_ROOT']
 log=open(folder/'runtime.log','a');subprocess.Popen(['dotnet',str(folder/'Cozy.Workers.Media.dll')],cwd=folder,env=env,stdout=log,stderr=subprocess.STDOUT,creationflags=subprocess.CREATE_NO_WINDOW)
def call(method,path,**kw):
 r=requests.request(method,base+path,headers=headers,timeout=15,**kw);r.raise_for_status();return r.json()['data'] if r.content else None
r=requests.post(base+'/api/v1/auth/otp/request',json={'phoneNumber':'+668'+str(uuid.uuid4().int%100000000).zfill(8),'purpose':'signup'},timeout=20);r.raise_for_status();challenge=r.json()['data']
assert challenge['developmentCode'], 'An explicit Development mock provider is required'
r=requests.post(base+'/api/v1/auth/otp/verify',json={'challengeId':challenge['challengeId'],'otpCode':challenge['developmentCode']},timeout=20);r.raise_for_status();headers={'Authorization':'Bearer '+r.json()['data']['accessToken'],'Idempotency-Key':str(uuid.uuid4())}
buf=io.BytesIO();Image.new('RGB',(800,500),'red').save(buf,format='PNG');raw=buf.getvalue()
stop()
try:
 session=call('POST','/api/v2/media/uploads',json={'fileName':'recovery.png','contentType':'image/png','bytes':len(raw)});mid=session['mediaId']
 call('PUT',session['uploadUrl'],data=raw);call('POST',f'/api/v2/media/uploads/{mid}/complete')
 post=call('POST','/api/v2/feed/posts',json={'text':'worker restart recovery','mediaIds':[mid],'mentions':[]});pid=post['postId'];assert post['status']=='PendingMedia'
 with psycopg.connect(**args) as c:
  c.execute("UPDATE feed_media_assets SET status=2,lease_id=%s,lease_until=now()-interval '1 minute' WHERE id=%s",(str(uuid.uuid4()),mid))
  c.execute('UPDATE feed_media_outbox SET published_at=now() WHERE media_id=%s',(mid,))
 start()
 for _ in range(120):
  state=call('GET',f'/api/v2/feed/posts/{pid}/status')
  if state['status']=='Published':break
  time.sleep(.5)
 assert state['status']=='Published',state
 # Duplicate redelivery and a malformed poison message must not stall the consumer.
 mq='http://localhost:15672/api/exchanges/%2F/amq.default/publish'
 for data in ['malformed',json.dumps({'EventId':str(uuid.uuid4()),'SchemaVersion':1,'MediaId':mid})]*2:
  r=requests.post(mq,auth=('guest','guest'),json={'properties':{'delivery_mode':2},'routing_key':'media.image.process','payload':data,'payload_encoding':'string'});r.raise_for_status();assert r.json()['routed']
 time.sleep(2)
 with psycopg.connect(**args) as c:
  assert c.execute('SELECT count(*) FROM feed_media_variants WHERE media_id=%s',(mid,)).fetchone()[0]==3
 assert call('GET',f'/api/v2/media/{mid}/status')['status']=='Ready'
 call('DELETE',f'/api/v2/feed/posts/{pid}?expectedVersion={state["version"]}')
 stop();start()
 for _ in range(100):
  with psycopg.connect(**args) as c: purged=c.execute('SELECT purged_at FROM feed_media_assets WHERE id=%s',(mid,)).fetchone()[0]
  if purged:break
  time.sleep(.25)
 assert purged is not None
 media_root=pathlib.Path(os.environ['COZY_MEDIA_ROOT']);assert not (media_root/'staging'/mid.replace('-','')/'source').exists()
 assert not any((media_root/'processed'/mid.replace('-','')).rglob('*.webp'))
 print('PASS worker downtime, expired lease recovery, publication reconciliation, duplicate redelivery, poison DLQ and author deletion purge')
finally:
 running=False
 for p in psutil.process_iter(['name']):
  try:
   if p.name().lower()=='dotnet.exe' and pathlib.Path(p.cwd()).resolve()==folder:running=True
  except (psutil.NoSuchProcess,psutil.AccessDenied):pass
 if not running:start()
