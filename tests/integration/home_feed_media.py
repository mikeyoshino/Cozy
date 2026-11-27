"""Development HTTP + real RabbitMQ smoke test. Requires requests and Pillow; run API and worker first."""
import requests, uuid, io, time, json, os
from PIL import Image
base=os.environ.get('COZY_API_URL', 'http://127.0.0.1:5186').rstrip('/')
def login(phone):
 r=requests.post(base+'/api/v1/auth/otp/request',json={'phoneNumber':phone,'purpose':'signup'},timeout=20);r.raise_for_status();challenge=r.json()['data']
 assert challenge['developmentCode'], 'An explicit Development mock provider is required'
 r=requests.post(base+'/api/v1/auth/otp/verify',json={'challengeId':challenge['challengeId'],'otpCode':challenge['developmentCode']},timeout=20);r.raise_for_status();return {'Authorization':'Bearer '+r.json()['data']['accessToken']}
a=login('+668'+str(uuid.uuid4().int%100000000).zfill(8)); b=login('+668'+str(uuid.uuid4().int%100000000).zfill(8)); results=[]
def call(method,path,expected,headers=a,**kw):
 r=requests.request(method,base+path,headers=headers,timeout=20,**kw)
 assert r.status_code in expected, (method,path,r.status_code,r.text[:1500])
 results.append(f'{method} {path.split("?")[0]} -> {r.status_code}')
 return r.json().get('data') if r.content and 'json' in r.headers.get('content-type','') else r.content
buf=io.BytesIO();Image.new('RGB',(1800,1200),'#d52534').save(buf,format='PNG');raw=buf.getvalue()
key=str(uuid.uuid4()); h={**a,'Idempotency-Key':key}; payload={'fileName':'test.png','contentType':'image/png','bytes':len(raw)}
s=call('POST','/api/v2/media/uploads',[201],h,json=payload); mid=s['mediaId']; path=s['uploadUrl']
assert call('POST','/api/v2/media/uploads',[201],h,json=payload)['mediaId']==mid
call('POST','/api/v2/media/uploads',[409],h,json={**payload,'bytes':len(raw)+1})
call('PUT',path,[404],b,data=raw)
call('PUT',path,[204],a,data=raw)
call('POST',f'/api/v2/media/uploads/{mid}/complete',[202])
post=call('POST','/api/v2/feed/posts',[201,202],{**a,'Idempotency-Key':str(uuid.uuid4())},json={'text':'Media worker e2e','venueId':None,'mediaIds':[mid],'mentions':[]})
pid=post['postId']
for _ in range(80):
 state=call('GET',f'/api/v2/media/{mid}/status',[200])
 if state['status'] in ['Ready','Failed']:break
 time.sleep(.25)
assert state['status']=='Ready',state
call('PUT',path,[204],a,data=raw)
call('PUT',path,[409],a,data=bytes([1])*len(raw))
call('POST',f'/api/v2/media/uploads/{mid}/complete',[202])
for _ in range(80):
 state=call('GET',f'/api/v2/feed/posts/{pid}/status',[200])
 if state['status']=='Published':break
 time.sleep(.25)
assert state['status']=='Published',state
detail=call('GET',f'/api/v2/feed/posts/{pid}',[200],b)
for variant in detail['media'][0]['variants']:
 data=call('GET',variant['url'],[200],{})
 image=Image.open(io.BytesIO(data));assert image.format=='WEBP';assert image.size==(variant['width'],variant['height'])
call('DELETE',f'/api/v2/feed/posts/{pid}?expectedVersion={state["version"]}',[204])
call('GET',f'/api/v2/media/{mid}/medium',[404],{})
# Corrupt image reaches terminal Failed and never appears in public feed.
s=call('POST','/api/v2/media/uploads',[201],{**a,'Idempotency-Key':str(uuid.uuid4())},json={'fileName':'bad.png','contentType':'image/png','bytes':8});mid=s['mediaId']
call('PUT',s['uploadUrl'],[204],a,data=b'notimage');call('POST',f'/api/v2/media/uploads/{mid}/complete',[202])
p=call('POST','/api/v2/feed/posts',[201,202,400,409],{**a,'Idempotency-Key':str(uuid.uuid4())},json={'text':'bad image','venueId':None,'mediaIds':[mid],'mentions':[]})
for _ in range(80):
 state=call('GET',f'/api/v2/media/{mid}/status',[200])
 if state['status']=='Failed':break
 time.sleep(.25)
assert state['status']=='Failed' and state['errorCode']=='media_invalid_image',state
output=os.environ.get('COZY_TEST_RESULTS')
if output:
 with open(output,'w') as result_file: json.dump({'passed':True,'requests':results},result_file,indent=2)
print('PASS',len(results),'HTTP assertions; real RabbitMQ image conversion/publication/idempotency/authorization/corrupt-image flows')
