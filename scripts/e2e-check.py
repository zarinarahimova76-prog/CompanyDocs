#!/usr/bin/env python3
"""Сквозная проверка на запущенном стеке через адрес фронтенда (nginx -> API), на демо-пользователях.

Создаёт тестовый документ и в конце удаляет его (мягкое удаление). Пароли берутся из .demo-credentials и не печатаются.
Запуск: python3 scripts/e2e-check.py [http://localhost:5090]
"""
import json, os, sys, time, urllib.error, urllib.request, uuid

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BASE = (sys.argv[1] if len(sys.argv) > 1 else "http://localhost:5090").rstrip("/") + "/api"
DOMAIN = "companydocs.local"
results = []


def creds():
    out = {}
    with open(os.path.join(ROOT, ".demo-credentials"), encoding="utf-8") as f:
        for line in f:
            if "=" in line and not line.startswith("#"):
                k, v = line.strip().split("=", 1)
                out[k] = v
    return out


def req(method, path, body=None, token=None, raw=None, headers=None):
    data = raw if raw is not None else (json.dumps(body).encode() if body is not None else None)
    r = urllib.request.Request(BASE + path, data=data, method=method)
    if body is not None:
        r.add_header("Content-Type", "application/json")
    if token:
        r.add_header("Authorization", "Bearer " + token)
    for k, v in (headers or {}).items():
        r.add_header(k, v)
    try:
        with urllib.request.urlopen(r, timeout=60) as resp:
            b = resp.read()
            return resp.status, b, resp.headers
    except urllib.error.HTTPError as e:
        return e.code, e.read(), e.headers


def jreq(*a, **k):
    code, b, h = req(*a, **k)
    try:
        return code, json.loads(b) if b else None
    except Exception:
        return code, None


def check(name, ok, detail=""):
    results.append(ok)
    print(f"  {'OK    ' if ok else 'ОШИБКА'} {name}{(' — ' + detail) if detail and not ok else ''}")


def login(email, pw):
    code, body = jreq("POST", "/auth/login", {"email": email, "password": pw})
    return (body["accessToken"], body) if code == 200 else (None, body)


def multipart(fields, file_name, file_bytes, mime):
    boundary = "----cd" + uuid.uuid4().hex
    parts = []
    for k, vals in fields.items():
        for v in (vals if isinstance(vals, list) else [vals]):
            parts.append(f'--{boundary}\r\nContent-Disposition: form-data; name="{k}"\r\n\r\n{v}\r\n'.encode())
    parts.append(f'--{boundary}\r\nContent-Disposition: form-data; name="File"; filename="{file_name}"\r\nContent-Type: {mime}\r\n\r\n'.encode() + file_bytes + b"\r\n")
    parts.append(f"--{boundary}--\r\n".encode())
    return b"".join(parts), {"Content-Type": f"multipart/form-data; boundary={boundary}"}


def main():
    c = creds()
    print("Вход и роли:")
    tokens, users = {}, {}
    for key, role in [("director", "Director"), ("deputy", "DeputyDirector"), ("accountant", "Accountant"),
                      ("teamlead", "TeamLead"), ("employee", "Employee"), ("employee2", "Employee")]:
        t, body = login(f"{key}@{DOMAIN}", c[key])
        ok = bool(t) and body["user"]["role"] == role
        check(f"{key}: вход, роль {role}", ok)
        if t:
            tokens[key], users[key] = t, body["user"]

    print("Авторизация:")
    check("без токена -> 401", req("GET", "/documents/received")[0] == 401)
    check("неверный пароль -> 401", jreq("POST", "/auth/login", {"email": f"director@{DOMAIN}", "password": "wrong-Password-1"})[0] == 401)
    check("мусорный токен -> 401", req("GET", "/auth/me", token="abc.def.ghi")[0] == 401)
    code, me = jreq("GET", "/auth/me", token=tokens["accountant"])
    check("/auth/me возвращает пользователя", code == 200 and me["email"] == f"accountant@{DOMAIN}")
    code, body = jreq("POST", "/auth/refresh", {"refreshToken": "invalid-refresh-token"})
    check("неверный refresh -> 401", code == 401)

    print("Отправка и доступ (отчёт бухгалтера директору):")
    content = b"%PDF-1.7\n% e2e check " + uuid.uuid4().hex.encode() + b"\n"
    body, hdr = multipart({"Title": "E2E проверка", "Description": "Автотест", "Category": "Financial", "Confidentiality": "Confidential",
                           "Distribution": "SelectedUsers", "UserIds": [str(users["director"]["id"]), str(users["employee2"]["id"])]},
                          "e2e-report.pdf", content, "application/pdf")
    code, doc = jreq("POST", "/documents", token=tokens["accountant"], raw=body, headers=hdr)
    check("загрузка и отправка -> 201", code == 201 and doc and len(doc["recipients"]) == 2, str(code))
    did = doc["id"]

    check("директор видит во входящих", any(d["id"] == did for d in jreq("GET", "/documents/received?pageSize=50", token=tokens["director"])[1]["items"]))
    check("получатель (employee2, тот же отдел) видит документ", jreq("GET", f"/documents/{did}", token=tokens["employee2"])[0] == 200)
    check("посторонний (employee, другой отдел) по id -> 404", jreq("GET", f"/documents/{did}", token=tokens["employee"])[0] == 404)
    check("посторонний: скачивание -> 404", req("GET", f"/documents/{did}/download", token=tokens["employee"])[0] == 404)
    check("посторонний: история -> 404", req("GET", f"/documents/{did}/history", token=tokens["employee"])[0] == 404)
    check("получатель: история -> 403", req("GET", f"/documents/{did}/history", token=tokens["director"])[0] == 403)

    body, hdr = multipart({"Title": "Всем", "Distribution": "EntireCompany"}, "x.pdf", content, "application/pdf")
    check("сотрудник рассылает на всю компанию -> 403", req("POST", "/documents", token=tokens["employee"], raw=body, headers=hdr)[0] == 403)
    body, hdr = multipart({"Title": "Вирус", "Distribution": "SelectedUsers", "UserIds": [str(users["director"]["id"])]}, "evil.pdf", b"MZ\x90\x00 not a pdf", "application/pdf")
    check("файл с неверной сигнатурой -> 400", req("POST", "/documents", token=tokens["accountant"], raw=body, headers=hdr)[0] == 400)

    code, data, h = req("GET", f"/documents/{did}/download", token=tokens["director"])
    check("директор скачивает файл, байты совпадают", code == 200 and data == content)
    check("Content-Disposition: attachment", "attachment" in (h.get("Content-Disposition") or ""))
    check("получатель подтверждает получение", req("POST", f"/documents/{did}/acknowledge", token=tokens["director"])[0] == 204)

    code, det = jreq("GET", f"/documents/{did}", token=tokens["accountant"])
    st = {r["fullName"]: r["status"] for r in det["recipients"]}
    check("отправитель видит статусы получателей", "Acknowledged" in st.values() and code == 200)

    print("Журнал:")
    code, audit = jreq("GET", f"/audit?documentId={did}&pageSize=50", token=tokens["accountant"])
    actions = {e["action"] for e in audit["items"]} if code == 200 else set()
    check("журнал содержит загрузку, отправку, скачивание, подтверждение", {"DocumentUploaded", "DocumentSent", "DocumentDownloaded", "DocumentAcknowledged"} <= actions, str(actions))
    check("получатель не видит чужой журнал", jreq("GET", f"/audit?documentId={did}", token=tokens["director"])[1]["totalCount"] == 0)

    print("Отзыв доступа:")
    check("отправитель отзывает доступ директора -> 204", req("DELETE", f"/documents/{did}/recipients/{users['director']['id']}", token=tokens["accountant"])[0] == 204)
    check("после отзыва скачивание -> 404", req("GET", f"/documents/{did}/download", token=tokens["director"])[0] == 404)
    check("после отзыва карточка -> 404", req("GET", f"/documents/{did}", token=tokens["director"])[0] == 404)
    check("другой получатель сохраняет доступ", req("GET", f"/documents/{did}/download", token=tokens["employee2"])[0] == 200)
    check("получатель не может управлять доступом -> 403", req("DELETE", f"/documents/{did}/recipients/{users['employee2']['id']}", token=tokens["employee2"])[0] == 403)

    print("Организация и роли:")
    check("employee не создаёт отдел -> 403", jreq("POST", "/departments", {"name": "Хакеры"}, token=tokens["employee"])[0] == 403)
    check("employee не приглашает -> 403", jreq("POST", "/employees/invite", {"email": "x@y.zz", "role": "Employee"}, token=tokens["employee"])[0] == 403)
    code, lst = jreq("GET", "/employees?pageSize=100", token=tokens["employee"])
    check("список сотрудников доступен, только своя компания", code == 200 and all(u["companyId"] == users["employee"]["companyId"] for u in lst["items"]))
    check("справочник отделов", len(jreq("GET", "/departments", token=tokens["employee"])[1]) >= 2)

    print("Очистка:")
    check("отправитель удаляет тестовый документ -> 204", req("DELETE", f"/documents/{did}", token=tokens["accountant"])[0] == 204)
    check("удалённый документ -> 404", req("GET", f"/documents/{did}", token=tokens["employee2"])[0] == 404)

    print("Лимит запросов (429):")
    got429 = False
    for _ in range(30):
        if jreq("POST", "/auth/login", {"email": "nobody@" + DOMAIN, "password": "wrong-Password-1"})[0] == 429:
            got429 = True
            break
    check("после серии попыток входа -> 429", got429)
    print("  (жду 65 с, пока окно лимита сбросится)")
    time.sleep(65)
    check("после паузы вход снова работает", login(f"director@{DOMAIN}", c["director"])[0] is not None)

    bad = results.count(False)
    print(f"\nИтого: {len(results) - bad} из {len(results)} проверок пройдено")
    sys.exit(1 if bad else 0)


main()
