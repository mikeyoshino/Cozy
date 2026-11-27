"""Historical browser comparison for the pre-migration mobile UI.
Native device checks are moving to tests/visual/native_mobile.py.

Exercise the archived feed with the original native-bridge protocol and controlled API responses.
Run: python tests/visual/home_feed_mobile.py --out <artifact-directory>
Test fixtures are confined to this runner; production assets contain no demo identities.
"""
import argparse,json,tempfile,base64,re,xml.etree.ElementTree as ET
from pathlib import Path
from urllib.parse import urlparse,parse_qs,unquote
from playwright.sync_api import sync_playwright
ROOT=Path(__file__).resolve().parents[2]
APP=ROOT/'src/mobile/Cozy.User.App'
LEGACY=ROOT/'docs/features/mobile-native-migration/legacy-ui-reference/feed'
ME={'id':'me','displayName':'ผู้ใช้งาน','handle':'me','avatarUrl':None,'bio':'','following':False,'followerCount':0}
FRIEND={**ME,'id':'friend','displayName':'เพื่อน','handle':'friend'}
def run(out,mock=None):
 labels={x.attrib['name']:x.findtext('value') for x in ET.parse(APP/'Features/Feed/FeedStrings.resx').findall('data')}
 post={'id':'p1','version':1,'author':FRIEND,'text':'คืนนี้เจอกัน','mentions':[],'venue':{'id':'v1','name':'สถานที่'},'media':[],'publishedAt':'2026-11-25T10:00:00Z','likeCount':2,'commentCount':1,'liked':False,'saved':False,'allowedActions':['like','save','report'],'status':'Published'}
 own={**post,'id':'own','author':ME,'text':'โพสต์ของฉัน','allowedActions':['delete']}
 comment={'id':'c1','postId':'p1','rootId':None,'author':FRIEND,'text':'แล้วเจอกัน','mentions':[],'createdAt':'2026-11-25T10:00:00Z','likeCount':0,'replyCount':1,'liked':False}
 requests=[];journal={};created=[];errors=[];fail={'like':False,'comment':False};notifications=[{'id':'n1','actor':FRIEND,'kind':'Like','postId':'p1','commentId':None,'createdAt':'2026-11-25T10:00:00Z','readAt':None,'available':True}]
 def pageof(items):return {'items':items,'nextCursor':None,'hasMore':False}
 with sync_playwright() as pw:
  browser=pw.chromium.launch()
  reference_geometry=None
  if mock:
   reference=browser.new_page(viewport={'width':390,'height':844},device_scale_factor=1)
   reference.goto(mock.as_uri())
   reference.add_style_tag(content='.status{display:none}')
   reference.locator('.post-media').first.wait_for()
   reference.screenshot(path=str(out/'reference-feed.png'))
   photo=reference.locator('.post-media').first.screenshot()
   uri='data:image/png;base64,'+base64.b64encode(photo).decode()
   post['media']=[{'id':'im1','sortOrder':0,'variants':[{'type':'feed','url':uri,'width':390,'height':488}]},{'id':'im2','sortOrder':1,'variants':[{'type':'feed','url':uri,'width':390,'height':488}]}]
   reference_geometry=reference.locator('.post-media').first.bounding_box()
  page=browser.new_page(viewport={'width':390,'height':844},device_scale_factor=1)
  page.on('pageerror',lambda e:errors.append(str(e)))
  def bridge(source,request):
   requests.append(request)
   action=request['action'];b=request['body'];data=None;error=None
   if action=='journal':journal[b['name']]=b['value']
   elif action=='location':data={'status':1,'point':None}
   elif action=='pick':data=[{'id':'local1','preview':'','status':'Pending'}]
   elif action=='upload':data={'id':b['id'],'mediaId':'media1','status':'Ready'}
   elif action=='api':
    path=urlparse(b['path']).path;method=b['method'];body=b.get('data') or {}
    if path=='/api/v2/feed/people/me':data=ME
    elif path=='/api/v2/me/feed/notifications':data={**pageof(notifications),'unreadCount':sum(not n['readAt'] for n in notifications),'cutoff':'2026-11-25T11:00:00Z'}
    elif path.endswith('/read-all'):
     for n in notifications:n['readAt']='2026-11-25T11:00:00Z'
    elif path.endswith('/read'):
     notifications[0]['readAt']='2026-11-25T11:00:00Z';data={'readAt':notifications[0]['readAt'],'unreadCount':0}
    elif path=='/api/v2/feed' or path=='/api/v2/me/feed/saved':data=pageof([p for p in [post,own] if path.endswith('/feed') or p['saved']])
    elif path=='/api/v2/feed/posts' and method=='POST':created.append(b);data={'postId':'new','status':'Published','version':1}
    elif path.endswith('/failed-p/status'):data={'postId':'failed-p','status':'Failed','version':3,'failedMediaIds':['bad-image'],'retryable':False}
    elif path.endswith('/status'):data={'postId':'new','status':'Published','version':1,'failedMediaIds':[],'retryable':False}
    elif path=='/api/v2/feed/venues':data=pageof([{'id':'v1','name':'สถานที่','area':'กรุงเทพ'}])
    elif path=='/api/v2/feed/people':data=pageof([FRIEND])
    elif path.endswith('/followers/me'):
     FRIEND['following']=method=='PUT';FRIEND['followerCount']=int(method=='PUT');data={'following':FRIEND['following'],'followerCount':FRIEND['followerCount']}
    elif path.startswith('/api/v2/feed/people/') and path.endswith('/posts'):data=pageof([post])
    elif path.startswith('/api/v2/feed/people/') and not path.endswith('/muted/me'):data=FRIEND if path.endswith('/friend') else ME
    elif path.endswith('/likes/me'):
     if fail['like']:fail['like']=False;error='NetworkError'
     else:
      target=comment if '/comments/' in path else post
      target['liked']=method=='PUT';target['likeCount']=3 if target['liked'] else 2;data={'liked':target['liked'],'likeCount':target['likeCount']}
    elif path.endswith('/likes'):data=pageof([FRIEND])
    elif path.endswith('/saved/me'):post['saved']=method=='PUT'
    elif path.endswith('/comments') and method=='GET':data=pageof([comment])
    elif path.endswith('/comments') and method=='POST':
     if fail['comment']:fail['comment']=False;error='NetworkError'
     else:data={**comment,'id':'newcomment','text':body['text'],'author':ME,'rootId':body.get('rootId'),'replyCount':0}
    elif path.endswith('/replies'):data=pageof([{**comment,'id':'r1','rootId':'c1','text':'ตอบกลับ','replyCount':0}])
    elif path=='/api/v2/feed/posts/p1' and method=='GET':data=post
   return {'id':request['id'],'data':data,'error':error}
  page.expose_binding('testBridge',bridge)
  script=re.sub(r'location\.href\s*=[^;]+;', 'window.testBridge(message).then(m=>window.cozyFeed.receive(m));', (LEGACY/'feed.js').read_text(encoding='utf-8-sig'), count=1)
  page.route('**/feed.js',lambda route:route.fulfill(body=script,content_type='application/javascript'))
  page.goto((LEGACY/'index.html').as_uri())
  page.evaluate('(d)=>{window.cozyFeed.start(d)}',{'labels':labels,'locale':'th-TH','draft':None,'pending':None,'photos':[]})
  page.locator('#post-p1').wait_for()
  def click(action,scope=None):
   (scope or page).locator(f'[data-action="{action}"]').first.click()
   page.wait_for_timeout(100)
  def close():click('close')
  # Main feed and navigation: real cards, no fabricated identities.
  page.screenshot(path=str(out/'feed.png'))
  if reference_geometry:
   actual=page.locator('.post-media').first.bounding_box()
   assert abs(actual['width']-reference_geometry['width'])<1,(actual,reference_geometry)
   assert abs(actual['height']-reference_geometry['height'])<1,(actual,reference_geometry)
   page.locator('[data-gallery]').first.evaluate('(e)=>e.scrollLeft=e.clientWidth')
   page.wait_for_timeout(150)
   assert page.locator('.gallery-dots i').nth(1).get_attribute('class')=='active'
   (out/'geometry.json').write_text(json.dumps({'reference':reference_geometry,'actual':actual},indent=2))
  if reference_geometry:page.evaluate('window.originalFeedImage=document.querySelector(".post-media img")')
  click('like');assert page.locator('#post-p1 .heart').get_attribute('aria-pressed')=='true'
  if reference_geometry:
   assert page.locator('.gallery-dots i').nth(1).get_attribute('class')=='active'
   assert page.evaluate('window.originalFeedImage===document.querySelector(".post-media img")')
  fail['like']=True;click('like');assert page.locator('#post-p1 .heart').get_attribute('aria-pressed')=='true'
  click('likers');page.locator('#peopleList [data-action=person]').wait_for();close()
  click('save');click('saved');assert page.locator('.post').count()==1
  click('home');page.locator('#post-own').wait_for()
  click('comments');page.locator('[data-action=comment-like]').wait_for();click('comment-like');click('replies');assert page.locator('.comment-item.nested').count()==1
  click('reply-to');page.locator('#replyText').fill('คำตอบใหม่');fail['comment']=True;click('send-reply');assert page.locator('#replyText').input_value()=='คำตอบใหม่';first_key=[r['body']['key'] for r in requests if r['action']=='api' and r['body']['method']=='POST' and r['body']['path'].endswith('/comments')][-1]
  click('send-reply');assert first_key==[r['body']['key'] for r in requests if r['action']=='api' and r['body']['method']=='POST' and r['body']['path'].endswith('/comments')][-1]
  page.screenshot(path=str(out/'comments.png'));close()
  click('compose');assert page.locator('#publish').is_disabled();page.locator('#composeText').fill('คืนดี ๆ');click('checkin');page.locator('[data-venue]').wait_for();page.locator('[data-venue]').click();assert page.locator('#composeText').input_value()=='คืนดี ๆ';click('emoji');page.locator('[data-emoji]').first.click();click('mention');page.locator('[data-mention]').wait_for();page.locator('[data-mention]').first.click();assert '@friend' in page.locator('#composeText').input_value();click('photos');page.wait_for_function('!document.querySelector("#publish").disabled');page.screenshot(path=str(out/'composer.png'));close();click('compose');assert '@friend' in page.locator('#composeText').input_value();click('publish');page.wait_for_timeout(300);assert created[-1]['data']['venueId']=='v1';assert created[-1]['data']['mediaIds']==['media1'];assert len(created[-1]['data']['mentions'])==1;assert journal['draft']['text']=='';assert page.locator('.pending-card').count()==0
  click('person');page.locator('#follow').wait_for();click('follow');assert page.locator('#follow').inner_text()==labels['Following'];click('profile-more') if page.locator('[data-action=profile-more]').count() else None;close()
  click('notifications');page.locator('[data-action=notification]').wait_for();page.screenshot(path=str(out/'notifications.png'));click('read-all');assert notifications[0]['readAt'];click('notification');assert page.locator('.modal').count()==0
  click('search');page.locator('#feedSearch').fill('คืนนี้');click('mode');page.locator('[data-mode=nearby]').click();page.wait_for_timeout(100);assert page.locator('#feedSearch').count();click('apply-search');assert any('q=' in r['body'].get('path','') for r in requests if r['action']=='api')
  click('menu');click('report');page.locator('input[value=spam]').check();page.locator('#reportForm button[type=submit]').click();page.wait_for_timeout(200);assert page.locator('#post-p1').count()==0
  click('refresh') if page.locator('[data-action=refresh]').count() else click('home')
  click('menu',page.locator('#post-own'));click('delete-confirm');click('delete');assert page.locator('#post-own').count()==0
  click('menu');click('mute');assert page.locator('#post-p1').count()==0
  click('home');click('venue');click('radar');click('tickets');assert {'venue','radar','tickets'}.issubset({r['body'].get('route') for r in requests if r['action']=='navigate'})
  # Account initialization abandons old callbacks, clears sheets/drafts and reaction locks.
  post['liked']=False
  payload={'labels':labels,'locale':'th-TH','draft':None,'pending':None,'photos':[],'session':'account-a'}
  page.evaluate('(d)=>{window.cozyFeed.start(d)}',payload)
  page.locator('#post-p1').wait_for()
  page.evaluate("""() => { const original = window.testBridge; window.testBridge = message => {
    if (message.action === 'api' && message.body.path.endsWith('/likes/me')) {
      window.testBridge = original;
      return new Promise(resolve => { window.finishOld = () => resolve({id:message.id,data:{liked:false,likeCount:0},error:null}) });
    }
    return original(message);
  }}""")
  click('like');click('compose');page.locator('#composeText').fill('Private old-account draft')
  payload['session']='account-b'
  page.evaluate('(d)=>{window.cozyFeed.start(d)}',payload)
  page.locator('#post-p1').wait_for()
  assert page.locator('.modal').count()==0
  click('compose');assert page.locator('#composeText').input_value()=='';close()
  click('like');page.wait_for_timeout(200)
  assert page.locator('#post-p1 .heart').get_attribute('aria-pressed')=='true'
  page.evaluate('window.finishOld()');page.wait_for_timeout(100)
  assert page.locator('#post-p1 .heart').get_attribute('aria-pressed')=='true'
  # A permanently failed pending publication has removal, never an endless retry.
  payload['session']='account-c'
  payload['pending']=json.dumps([{'postId':'failed-p','status':'Failed','version':3,'retryable':False,'text':'failed image'}])
  page.evaluate('(d)=>{window.cozyFeed.start(d)}',payload)
  page.locator('[data-action=discard-pending]').wait_for()
  assert page.locator('[data-action=retry-post]').count()==0
  click('discard-pending');click('remove-pending')
  assert page.locator('.pending-card').count()==0
  assert any(r['action']=='api' and r['body']['method']=='DELETE' and 'failed-p?expectedVersion=3' in r['body']['path'] for r in requests)
  assert not errors,errors
  (out/'results.json').write_text(json.dumps({'passed':True,'requests':len(requests),'createdPosts':len(created),'consoleErrors':errors,'flows':['feed','like','reaction rollback','likers','saved','comments','comment likes','thread replies','failed comment retry idempotency','composer draft restoration','check-in','mentions','emoji','photo upload','publish','profile','follow','notifications','read-all','notification target','search','location denial','report and hide','owner delete','mute','venue','radar','tickets','handle mention contract','gallery state preservation','account reset discards stale callbacks and drafts','permanent pending failure removal']},ensure_ascii=False,indent=2),encoding='utf-8')
  browser.close()
if __name__=='__main__':
 parser=argparse.ArgumentParser();parser.add_argument('--mock',type=Path);parser.add_argument('--out',type=Path,default=Path(tempfile.gettempdir())/'cozy-feed-visual');args=parser.parse_args();args.out.mkdir(exist_ok=True,parents=True);run(args.out,args.mock);print(args.out)
