#!/usr/bin/env python3
"""Идемпотентное создание демо-компании через публичный API CompanyDocs.

Пользователи создаются только штатным путём: приглашение -> accept-invitation (ASP.NET Core Identity).
Пароли генерируются случайно и сохраняются в .demo-credentials (в .gitignore, права 600), в исходниках их нет.
Повторный запуск ничего не дублирует. Требуется работающий стек и .env с данными SuperAdmin.
Запуск: python3 scripts/seed-demo.py [http://localhost:5080]
"""
import json, os, re, secrets, stat, sys, time, urllib.error, urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BASE = (sys.argv[1] if len(sys.argv) > 1 else "http://localhost:5080").rstrip("/")
CRED_FILE = os.path.join(ROOT, ".demo-credentials")
DOMAIN = "companydocs.local"

# (ключ, роль, ФИО, отдел, команда)
USERS = [
    ("director",   "Director",       "Иванов Сергей Петрович",   None,      None),
    ("deputy",     "DeputyDirector", "Петрова Анна Викторовна",  None,      None),
    ("accountant", "Accountant",     "Сидорова Мария Игоревна",  "Финансы", None),
    ("teamlead",   "TeamLead",       "Кузнецов Андрей Олегович", "IT",      "Разработка"),
    ("employee",   "Employee",       "Смирнов Дмитрий Алексеевич", "IT",    "Разработка"),
    ("employee2",  "Employee",       "Орлова Елена Сергеевна",   "Финансы", "Отчётность"),
]
DEPARTMENTS = {"Финансы": "Финансовый отдел", "IT": "IT-отдел"}
TEAMS = {"Разработка": "IT", "Отчётность": "Финансы"}


def call(method, path, body=None, token=None):
    # Лимит /api/auth/* (по умолчанию 20 запросов в минуту) не обходим, а пережидаем.
    for attempt in range(6):
        code, body_ = _call(method, path, body, token)
        if code != 429:
            return code, body_
        print("  (лимит запросов, жду 15 с...)")
        time.sleep(15)
    return 429, None


def _call(method, path, body=None, token=None):
    data = json.dumps(body).encode() if body is not None else None
    req = urllib.request.Request(BASE + path, data=data, method=method)
    req.add_header("Content-Type", "application/json")
    if token:
        req.add_header("Authorization", "Bearer " + token)
    try:
        with urllib.request.urlopen(req, timeout=30) as r:
            raw = r.read()
            return r.status, (json.loads(raw) if raw else None)
    except urllib.error.HTTPError as e:
        raw = e.read()
        try:
            return e.code, json.loads(raw)
        except Exception:
            return e.code, None


def load_env():
    env = {}
    with open(os.path.join(ROOT, ".env"), encoding="utf-8") as f:
        for line in f:
            m = re.match(r"^([A-Z0-9_]+)=(.*)$", line.strip())
            if m:
                env[m.group(1)] = m.group(2)
    return env


def load_creds():
    creds = {}
    if os.path.exists(CRED_FILE):
        with open(CRED_FILE, encoding="utf-8") as f:
            for line in f:
                if "=" in line and not line.startswith("#"):
                    k, v = line.strip().split("=", 1)
                    creds[k] = v
    return creds


def save_creds(creds):
    with open(CRED_FILE, "w", encoding="utf-8") as f:
        f.write("# Демо-пароли CompanyDocs. Файл в .gitignore, не коммитьте его.\n")
        for k, v in creds.items():
            f.write(f"{k}={v}\n")
    os.chmod(CRED_FILE, stat.S_IRUSR | stat.S_IWUSR)


def new_password():
    return "Demo-" + secrets.token_urlsafe(9) + "9aZ"  # >=10 символов, цифра, строчная, заглавная


def login(email, password):
    code, body = call("POST", "/api/auth/login", {"email": email, "password": password})
    return (body["accessToken"], body["user"]) if code == 200 else (None, None)


def fail(msg):
    print("ОШИБКА:", msg)
    sys.exit(1)


def accept(token, name, password):
    code, body = call("POST", "/api/auth/accept-invitation", {"token": token, "fullName": name, "password": password})
    if code not in (200, 201):
        fail(f"accept-invitation: {code} {body}")


def main():
    env = load_env()
    admin_email, admin_pw = env.get("BOOTSTRAP_ADMIN_EMAIL"), env.get("BOOTSTRAP_ADMIN_PASSWORD")
    creds = load_creds()
    for key, *_ in USERS:
        creds.setdefault(key, new_password())
    save_creds(creds)

    sa, _ = login(admin_email, admin_pw)
    if not sa:
        fail("не удалось войти SuperAdmin (проверьте .env и что стек запущен)")

    # 1. Компания + директор
    director_email = f"director@{DOMAIN}"
    dtoken, _ = login(director_email, creds["director"])
    if dtoken:
        print("= компания и директор уже есть")
    else:
        code, body = call("POST", "/api/companies",
                          {"name": "ООО «Демо Компания»", "description": "Демонстрационная компания", "directorEmail": director_email}, sa)
        if code != 201:
            fail(f"создание компании: {code} {body}. Если директор уже создан с другим паролем, удалите его вручную в БД или используйте его пароль в .demo-credentials")
        accept(body["directorInvitation"]["token"], dict((u[0], u[2]) for u in USERS)["director"], creds["director"])
        dtoken, _ = login(director_email, creds["director"])
        print("+ создана компания и директор")
    if not dtoken:
        fail("директор не может войти")

    # 2. Отделы
    code, depts = call("GET", "/api/departments", token=dtoken)
    dept_ids = {d["name"]: d["id"] for d in depts}
    for name, desc in DEPARTMENTS.items():
        if name not in dept_ids:
            code, d = call("POST", "/api/departments", {"name": name, "description": desc, "headUserId": None}, dtoken)
            if code != 201:
                fail(f"отдел {name}: {code} {d}")
            dept_ids[name] = d["id"]
            print(f"+ отдел {name}")

    # 3. Команды
    team_ids = {}
    for dname, did in dept_ids.items():
        code, ts = call("GET", f"/api/teams?departmentId={did}", token=dtoken)
        for t in ts:
            team_ids[t["name"]] = t["id"]
    for tname, dname in TEAMS.items():
        if tname not in team_ids:
            code, t = call("POST", "/api/teams", {"departmentId": dept_ids[dname], "name": tname, "leadUserId": None}, dtoken)
            if code != 201:
                fail(f"команда {tname}: {code} {t}")
            team_ids[tname] = t["id"]
            print(f"+ команда {tname}")

    # 4. Сотрудники через приглашения
    user_ids = {}
    for key, role, full, dept, team in USERS:
        email = f"{key}@{DOMAIN}"
        tok, me = login(email, creds[key])
        if tok:
            user_ids[key] = me["id"]
            print(f"= {email} уже есть")
            continue
        code, inv = call("POST", "/api/employees/invite",
                         {"email": email, "role": role, "departmentId": dept_ids.get(dept), "teamId": team_ids.get(team)}, dtoken)
        if code not in (200, 201):
            fail(f"приглашение {email}: {code} {inv}")
        accept(inv["token"], full, creds[key])
        tok, me = login(email, creds[key])
        if not tok:
            fail(f"{email} не может войти после регистрации")
        user_ids[key] = me["id"]
        print(f"+ {email} ({role})")

    # 5. Руководитель команды «Разработка»
    code, ts = call("GET", f"/api/teams?departmentId={dept_ids['IT']}", token=dtoken)
    dev = next(t for t in ts if t["name"] == "Разработка")
    if dev.get("leadUserId") != user_ids["teamlead"]:
        code, r = call("PUT", f"/api/teams/{dev['id']}", {"departmentId": dept_ids["IT"], "name": "Разработка", "leadUserId": user_ids["teamlead"]}, dtoken)
        print("+ назначен руководитель команды" if code == 200 else f"! руководитель команды: {code} {r}")

    # 6. Проверка входа и ролей
    print("\nПроверка входа:")
    rows = [("SuperAdmin", admin_email, admin_pw)] + [(u[1], f"{u[0]}@{DOMAIN}", creds[u[0]]) for u in USERS]
    bad = 0
    for role, email, pw in rows:
        tok, me = login(email, pw)
        code, who = call("GET", "/api/auth/me", token=tok) if tok else (0, None)
        ok = bool(tok) and who and who["role"] == role
        bad += 0 if ok else 1
        print(f"  {'OK ' if ok else 'ОШИБКА'} {email:34} роль={who['role'] if who else '-':15} отдел={who.get('departmentId') if who else '-'} команда={who.get('teamId') if who else '-'}")
    sys.exit(1 if bad else 0)


main()
