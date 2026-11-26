"""Historical browser comparison for the pre-migration mobile UI.
Native device checks are moving to tests/visual/native_mobile.py.

Live Android feed smoke/recovery test (mutates a local test account).
Preconditions: embedded debug APK is installed, running and signed in against a local API;
feed contains a visible test post. Requires adb, requests and websocket-client.
Run: python tests/visual/home_feed_device.py
The test restores Wi-Fi/data in finally. Browser runner covers complete sheet flows;
manual document-picker proof is documented in UI.md and captured native screenshots.
"""
import sys,os,time,json,requests,websocket,subprocess,pathlib
from xml.etree import ElementTree as ET
import re
sys.stdout.reconfigure(encoding="utf-8")
adb=[r"C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe"]
out=pathlib.Path(os.environ['TEMP'])/'cozy-feed-on-device'
out.mkdir(exist_ok=True)
def adbtext(*cmd): return subprocess.check_output(adb+list(cmd), encoding='utf8').strip()
def wait(fn,description, seconds=36):
    limit=time.monotonic()+seconds
    while time.monotonic()<limit:
        try:
            value=fn()
            if value: return value
        except (OSError,ValueError,KeyError,IndexError,websocket.WebSocketException,requests.RequestException): pass
        time.sleep(.45)
    raise RuntimeError('Timeout: '+description)
def page(kind):
    entries=requests.get('http://127.0.0.1:19326/json/list',timeout=3).json()
    return next((e['webSocketDebuggerUrl'] for e in entries if '/'+kind+'/index.html' in e['url']),None)
def js(kind,expr):
    url=page(kind)
    if not url: return
    from contextlib import closing
    with closing(websocket.create_connection(url,timeout=4,suppress_origin=True)) as ws:
        ws.send(json.dumps({'id':1,'method':'Runtime.evaluate','params':{'expression':expr,'returnByValue':True}}))
        while True:
            j=json.loads(ws.recv())
            if j.get('id')==1:
                if j['result'].get('exceptionDetails'):raise ValueError(j['result']['exceptionDetails']['text'])
                return j['result']['result'].get('value')
def screenshot(name):
    (out/(name+'.png')).write_bytes(subprocess.check_output(adb+['exec-out','screencap','-p']))

pid=adbtext('shell','pidof','com.cozy.user')
adbtext('forward','tcp:19326','localabstract:webview_devtools_remote_'+pid)
wait(lambda:js('feed','!!document.querySelector(".post")'),'signed-in feed')
def click(action): js('feed',f'document.querySelector("[data-action={action}]").click()')
if js('feed','!!document.querySelector(".modal")'):click('close')
if not js('feed','document.querySelector(".heart").getAttribute("aria-pressed")=="true"'):click('like')
wait(lambda:js('feed','document.querySelector(".heart").getAttribute("aria-pressed")==="true"'),'native like')
if not js('feed','document.querySelector(".post-actions .saved").getAttribute("aria-pressed")=="true"'):click('save')
wait(lambda:js('feed','document.querySelector(".post-actions .saved").getAttribute("aria-pressed")==="true"'),'native save')
click('comments')
wait(lambda:js('feed','!!document.querySelector("#replyText")'),'native comments')
js('feed','document.querySelector("#replyText").value="Native comment verification";document.querySelector("#replyText").dispatchEvent(new Event("input"))')
click('send-reply')
wait(lambda:js('feed','document.querySelector("#thread").textContent.includes("Native comment verification")'),'native comment sent')
screenshot('native-comments')
click('close');click('compose')
js('feed','document.querySelector("#composeText").value="Offline restart draft verification";document.querySelector("#composeText").dispatchEvent(new Event("input"))')
time.sleep(.5)
try:
    adbtext('shell','svc','wifi','disable');adbtext('shell','svc','data','disable')
    click('publish')
    wait(lambda:js('feed','document.querySelector("#sheetError")?.textContent.length>0'),'offline publish failure',55)
    assert js('feed','document.querySelector("#composeText").value')=='Offline restart draft verification'
    screenshot('native-offline-draft')
    adbtext('shell','am','force-stop','com.cozy.user')
    adbtext('shell','monkey','-p','com.cozy.user','1')
    time.sleep(2)
    pid=adbtext('shell','pidof','com.cozy.user')
    adbtext('forward','tcp:19326','localabstract:webview_devtools_remote_'+pid)
    wait(lambda:js('feed','!!document.querySelector("[data-action=compose]")'),'restarted feed',55)
    click('compose')
    assert js('feed','document.querySelector("#composeText").value')=='Offline restart draft verification'
    screenshot('native-recovered-draft')
finally:
    adbtext('shell','svc','wifi','enable');adbtext('shell','svc','data','enable')
(out/'results.json').write_text(json.dumps({'passed':True,'flows':['live feed','like','save','comment','offline failure','process restart','draft restoration']},indent=2))
print(out)
