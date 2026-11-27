"""Development HTTP contract smoke. Requires requests and the existing development OTP provider."""
import os
import uuid
import requests

BASE = os.environ.get("COZY_API_URL", "http://127.0.0.1:5186").rstrip("/")
checks = []


def request(method, path, actor=None, expected=200, **kwargs):
    headers = dict(actor or {})
    headers.update(kwargs.pop("headers", {}))
    response = requests.request(method, BASE + path, headers=headers, timeout=30, **kwargs)
    assert response.status_code == expected, (method, path, response.status_code, response.text[:1000])
    checks.append((method, path, expected))
    return response.json().get("data") if response.content else None


def login(phone):
    challenge = request("POST", "/api/v1/auth/otp/request", json={
        "phoneNumber": phone, "purpose": "signup"})
    assert challenge["developmentCode"], "An explicit Development mock provider is required"
    result = request("POST", "/api/v1/auth/otp/verify", json={
        "challengeId": challenge["challengeId"], "otpCode": challenge["developmentCode"]})
    return {"Authorization": "Bearer " + result["accessToken"]}


def create(actor, payload, path="/api/v2/feed/posts", expected=201, key=None):
    return request("POST", path, actor, expected, headers={"Idempotency-Key": key or str(uuid.uuid4())}, json=payload)


author = login("+668" + str(uuid.uuid4().int % 100000000).zfill(8))
reader = login("+668" + str(uuid.uuid4().int % 100000000).zfill(8))
me = request("GET", "/api/v2/feed/people/me", author)
person = request("GET", "/api/v2/feed/people/me", reader)
request("GET", "/api/v2/feed", expected=401)
request("GET", "/api/v1/moderation/posts", reader, 403)
request("GET", "/api/v1/moderation/media/jobs", reader, 403)
request("GET", "/api/v2/feed?limit=0", author, 400)
request("GET", "/api/v2/feed?mode=nearby", author, 400)
request("GET", "/api/v2/feed/people?q=HTTP", author)
request("GET", "/api/v2/feed/venues?q=", author)
key = str(uuid.uuid4())
text = "@" + person["handle"] + " hello"
payload = {"text": text, "mediaIds": [], "mentions": [{"userId": person["id"], "start": 0, "length": len(person["handle"]) + 1}]}
post = create(author, payload, key=key)
assert create(author, payload, key=key)["postId"] == post["postId"]
create(author, {**payload, "text": "different"}, expected=409, key=key)
pid = post["postId"]
request("GET", f"/api/v2/feed/posts/{pid}", reader)
request("GET", f"/api/v2/feed/people/{me['id']}/posts", reader)
request("PUT", f"/api/v2/feed/people/{me['id']}/followers/me", reader)
request("GET", "/api/v2/feed?mode=following", reader)
request("GET", "/api/v2/feed?q=hello", reader)
request("GET", "/api/v2/feed?mode=nearby&latitude=13.74&longitude=100.58&radiusKm=5", reader)
for _ in range(2):
    assert request("PUT", f"/api/v2/feed/posts/{pid}/likes/me", reader)["likeCount"] == 1
assert len(request("GET", f"/api/v2/feed/posts/{pid}/likes", author)["items"]) == 1
request("DELETE", f"/api/v2/feed/posts/{pid}/likes/me", reader)
comment_key = str(uuid.uuid4())
comment_body = {"text": "hello comment", "rootId": None, "mentions": []}
comment = create(reader, comment_body, f"/api/v2/feed/posts/{pid}/comments", key=comment_key)
assert create(reader, comment_body, f"/api/v2/feed/posts/{pid}/comments", key=comment_key)["id"] == comment["id"]
create(author, {"text": "reply", "rootId": comment["id"], "mentions": []}, f"/api/v2/feed/posts/{pid}/comments")
request("GET", f"/api/v2/feed/posts/{pid}/comments", author)
assert len(request("GET", f"/api/v2/feed/comments/{comment['id']}/replies", reader)["items"]) == 1
request("PUT", f"/api/v2/feed/comments/{comment['id']}/likes/me", author)
request("DELETE", f"/api/v2/feed/comments/{comment['id']}/likes/me", author)
request("PUT", f"/api/v2/feed/posts/{pid}/saved/me", reader, 204)
assert any(x["id"] == pid for x in request("GET", "/api/v2/me/feed/saved", reader)["items"])
request("DELETE", f"/api/v2/feed/posts/{pid}/saved/me", reader, 204)
notices = request("GET", "/api/v2/me/feed/notifications", reader)
assert any(x["postId"] == pid and x["kind"] == "mention" for x in notices["items"])
notice_id = notices["items"][0]["id"]
request("PUT", f"/api/v2/me/feed/notifications/{notice_id}/read", author, 404)
request("PUT", f"/api/v2/me/feed/notifications/{notice_id}/read", reader)
request("POST", "/api/v2/me/feed/notifications/read-all", reader, json={"through": notices["cutoff"]})
create(reader, {"reason": "spam"}, f"/api/v2/feed/posts/{pid}/reports")
request("GET", f"/api/v2/feed/posts/{pid}", reader, 404)
request("GET", f"/api/v2/feed/posts/{pid}", author)
another = create(author, {"text": "hide separately", "mediaIds": [], "mentions": []})
request("PUT", f"/api/v2/feed/posts/{another['postId']}/hidden/me", reader, 204)
request("DELETE", f"/api/v2/feed/people/{me['id']}/followers/me", reader)
request("PUT", f"/api/v2/feed/people/{me['id']}/muted/me", reader, 204)
for item in [post, another]:
    state = request("GET", f"/api/v2/feed/posts/{item['postId']}/status", author)
    request("DELETE", f"/api/v2/feed/posts/{item['postId']}?expectedVersion={state['version']}", author, 204)
print(f"PASS {len(checks)} HTTP contract assertions across authentication, publication, mentions, profiles, modes, comments, reactions, saved, notifications, reports, hide/mute and deletion")
