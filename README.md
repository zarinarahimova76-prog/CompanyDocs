# CompanyDocs

Внутренняя система документооборота компании: сотрудники безопасно передают друг другу документы, а получают их только те,
кого выбрал отправитель и кому это разрешает политика доступа. Состоит из REST API (ASP.NET Core) и веб-интерфейса (React).

**Это не мессенджер.** Нет чатов, переписки и ленты. Есть загрузка, отправка, получение, просмотр, подтверждение получения,
отзыв доступа, журнал действий и (по политике компании) комментарии к документу.

## Возможности

- Вход по JWT с обновлением токенов, роли, приглашение сотрудников по одноразовой ссылке.
- Структура компании: отделы, команды, руководители, сотрудники (редактирование, смена роли, блокировка, увольнение).
- Отправка документа: файл (drag & drop, индикатор загрузки), категория, уровень конфиденциальности, получатели: сотрудники,
  роли, отдел, команда или вся компания (в рамках прав роли).
- Входящие и отправленные: поиск, фильтры, сортировка, пагинация, статусы (Новый, Просмотрен, Подтверждён, Доступ отозван).
- Карточка документа: просмотр PDF и изображений, скачивание, подтверждение получения, получатели и их статусы, отзыв и возврат
  доступа, добавление получателей, история действий, комментарии.
- Журнал действий по всем вашим документам (кто открыл, скачал, подтвердил, отозвал доступ).
- Доступ к документу проверяет только сервер, на каждый запрос.

## Технологии

**Backend:** .NET 10 · ASP.NET Core Web API · EF Core 10 (Code First) · PostgreSQL 17 · ASP.NET Core Identity (int-ключи) ·
JWT + refresh-токены · FluentValidation · Serilog · Swagger/OpenAPI · xUnit.

**Frontend:** React 19 · TypeScript · Vite · Tailwind CSS 4 · shadcn/ui (Base UI) · React Router · TanStack Query ·
React Hook Form + Zod · Axios.

**Запуск:** Docker Compose (PostgreSQL, API, nginx с интерфейсом).

## Архитектура

Backend: Clean Architecture, зависимости направлены внутрь: `Api → Infrastructure → Application → Domain`.

```
src/
  Domain/          сущности, enum-ы, правила доступа (DistributionPolicy, OrganizationPolicy, SystemRoles)
  Application/     сервисы (use cases), DTO, валидаторы, интерфейсы (IAppDbContext, IFileStorageService, ...)
  Infrastructure/  EF Core + миграции, Identity, JWT, локальное файловое хранилище
  Api/             контроллеры, middleware, аутентификация, Swagger, health checks, Serilog
frontend/
  src/api/         Axios-клиент (обновление токена, обработка ошибок), типы DTO, функции запросов
  src/auth/        контекст авторизации, хранение сессии, защита маршрутов, подсказки по ролям
  src/hooks/       запросы TanStack Query, состояние фильтров в адресной строке
  src/components/  ui (shadcn), layout (Sidebar, Header), common (состояния, бейджи), documents, organization
  src/pages/       страницы приложения
  nginx.conf       раздача статики и прокси /api на бэкенд
tests/
  UnitTests/        60 тестов: правила доступа, валидация, правила файлов, статусы получателей
  IntegrationTests/ 75 тестов: весь HTTP-конвейер, права, изоляция компаний, файлы, аудит
scripts/
  seed-demo.py      идемпотентное создание демо-компании через API
  e2e-check.py      сквозная проверка работающего стека
docs/architecture/  architecture.md (слои и сценарии), decisions.md (принятые решения)
docs/api/           requests.http (готовые запросы для VS Code)
```

Подробнее: [architecture.md](docs/architecture/architecture.md) и [decisions.md](docs/architecture/decisions.md).

## Быстрый старт через Docker

Нужен Docker Desktop.

```bash
cp .env.example .env
```

Откройте `.env` и замените все значения `CHANGE_ME...` (пароль БД, ключ JWT не короче 32 символов, пароль первого
администратора). Сгенерировать ключ: `openssl rand -base64 48`. Файл `.env` в Git не попадает.

```bash
docker compose up -d --build
```

Поднимутся три сервиса: PostgreSQL (volume `pgdata`), API (volume `filestore` для файлов, миграции применяются при старте,
создаётся первый `SuperAdmin` из `.env`) и nginx с интерфейсом. API подключается к базе по имени сервиса `db`.

| Что | Адрес |
|---|---|
| **Интерфейс** | http://localhost:5090 |
| Swagger | http://localhost:5080/swagger |
| Проверка состояния | http://localhost:5080/health/ready |
| PostgreSQL (pgAdmin) | `localhost:5434`, данные из `.env` (только 127.0.0.1) |

Интерфейс и API работают на одном адресе (nginx проксирует `/api` на бэкенд), поэтому CORS не нужен. Порты задаются в `.env`
(`WEB_HOST_PORT`, `API_HOST_PORT`, `DB_HOST_PORT`).

```bash
docker compose logs -f api       # логи API
docker compose stop              # остановить (данные сохранятся)
docker compose up -d             # запустить снова
docker compose down              # удалить контейнеры (данные сохранятся)
docker compose down -v           # ВНИМАНИЕ: удалить и данные БД, и файлы
```

После первого запуска создайте демо-компанию: `python3 scripts/seed-demo.py` (см. «Демо-данные»).



## Локальный запуск для разработки

```bash
docker compose up -d db          # только PostgreSQL

cd src/Api
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5434;Database=companydocs;Username=companydocs;Password=ВАШ_ПАРОЛЬ_ИЗ_.env"
dotnet user-secrets set "Jwt:SigningKey" "$(openssl rand -base64 48)"
dotnet user-secrets set "Bootstrap:SuperAdmin:Email" "admin@example.com"
dotnet user-secrets set "Bootstrap:SuperAdmin:Password" "Admin-Passw0rd-1"
dotnet run
```

В режиме Development миграции применяются автоматически, Swagger открыт: http://localhost:5078/swagger.
Секреты хранятся в User Secrets (вне репозитория). Без `Jwt:SigningKey` приложение не стартует, это намеренно.

Интерфейс в режиме разработки (горячая перезагрузка, `/api` проксируется на бэкенд):

```bash
cd frontend
npm install
npm run dev        # http://localhost:5173
```

Адрес бэкенда для прокси задаётся переменной `API_PROXY_TARGET` (по умолчанию `http://localhost:5080`, для локально запущенного
API укажите `http://localhost:5078`). Сборка: `npm run build`, проверка типов: `npx tsc -b`, линтер: `npm run lint`.

## Миграции

Установите инструмент один раз: `dotnet tool install --global dotnet-ef`.

```bash
# создать миграцию после изменения моделей
dotnet ef migrations add ИмяМиграции -p src/Infrastructure -s src/Api -o Persistence/Migrations

# применить к базе (строка подключения берётся из User Secrets или переменных окружения)
dotnet ef database update -p src/Infrastructure -s src/Api
```

В Docker миграции применяются при старте (`Database__MigrateOnStartup=true`). Для боевой среды надёжнее отключить это
и применять миграции отдельным шагом деплоя.

## Тесты

```bash
dotnet build CompanyDocs.slnx
dotnet test CompanyDocs.slnx          # юнит (60) + интеграционные (75)
cd frontend && npx tsc -b && npm run build
python3 scripts/e2e-check.py          # сквозная проверка работающего стека (нужны демо-пользователи)
```

Интеграционные тесты поднимают приложение в памяти (`WebApplicationFactory`) и используют SQLite вместо PostgreSQL, поэтому
для них ничего устанавливать не нужно. Особенности PostgreSQL (регистронезависимый поиск по кириллице, миграции) проверены
отдельно на реальной базе в Docker.

`e2e-check.py` идёт через адрес интерфейса (nginx → API) на демо-пользователях, создаёт тестовый документ и удаляет его, а в конце
намеренно упирается в лимит входов (429) и ждёт минуту.

## Проверка API через Swagger

1. Откройте `/swagger`, выполните `POST /api/auth/login` с email и паролем из `.env` (SuperAdmin).
2. Скопируйте `accessToken`, нажмите **Authorize** и вставьте токен (слово `Bearer` не нужно).
3. `POST /api/companies` создаст компанию и приглашение для директора. В ответе будет `directorInvitation.token`.
4. `POST /api/auth/accept-invitation` с этим токеном завершает регистрацию директора, дальше входите под ним.
5. Директор создаёт отделы (`/api/departments`), приглашает сотрудников (`/api/employees/invite`), они принимают приглашения.
6. Сотрудники загружают документы через `POST /api/documents` (форма `multipart/form-data`).

Готовые запросы для VS Code (расширение REST Client): [docs/api/requests.http](docs/api/requests.http).

Письма не отправляются: токен приглашения возвращается в ответе, и администратор передаёт его сотруднику сам.

## Демо-данные

```bash
python3 scripts/seed-demo.py
```

Скрипт идемпотентен и создаёт демо-компанию только через API (приглашение и `accept-invitation`, то есть через Identity): отделы
«Финансы» и «IT», команды «Разработка» и «Отчётность», 6 пользователей. Пароли генерируются случайно и записываются в файл
`.demo-credentials` в корне проекта (он в `.gitignore`, права 600). Пароль SuperAdmin берётся из `.env`
(`BOOTSTRAP_ADMIN_PASSWORD`). Если скрипт упёрся в лимит входов (20 в минуту), он сам подождёт.

| Email | Роль | Отдел / команда | Пароль |
|---|---|---|---|
| admin@companydocs.local | SuperAdmin | нет | `BOOTSTRAP_ADMIN_PASSWORD` из `.env` |
| director@companydocs.local | Director | нет | `director=` в `.demo-credentials` |
| deputy@companydocs.local | DeputyDirector | нет | `deputy=` |
| accountant@companydocs.local | Accountant | Финансы | `accountant=` |
| teamlead@companydocs.local | TeamLead | IT / Разработка | `teamlead=` |
| employee@companydocs.local | Employee | IT / Разработка | `employee=` |
| employee2@companydocs.local | Employee | Финансы / Отчётность | `employee2=` |

Файл с паролями открывайте командой `cat .demo-credentials`. Для SuperAdmin интерфейс показывает только структуру и людей: с
документами эта роль не работает по замыслу.

## Как работает авторизация

1. `POST /api/auth/login` возвращает access-JWT (15 минут) и refresh-токен (14 дней, хранится на сервере только в виде SHA-256).
2. Интерфейс держит access-токен **только в памяти**, refresh-токен в `sessionStorage` вкладки. Перезагрузка страницы
   восстанавливает сессию через `/api/auth/refresh`; закрытие вкладки завершает её.
3. Любой ответ 401 (кроме запросов входа) запускает **одно** обновление токена, после чего запрос повторяется. Параллельные запросы
   ждут общего обновления: сервер ротирует refresh-токены и повторное использование старого считает кражей.
4. Если обновить не удалось, сессия закрывается, кэш очищается, пользователь попадает на страницу входа с пояснением.
5. Выход (`/api/auth/logout`) отзывает refresh-токен на сервере.
6. Роль, отдел и компания пользователя читаются сервером из БД на каждый запрос, поэтому смена роли или блокировка действуют сразу.

Интерфейс использует роль только для того, чтобы не показывать заведомо недоступные кнопки. Любое действие всё равно проверяет сервер:
403/404 показываются пользователю как есть (уведомление или страница «Не найдено»), 429 как просьба подождать.

## Основные сценарии

1. **Отправить документ.** «Отправить документ» → перетащить файл → название, категория, конфиденциальность → выбрать получателей →
   «Отправить». Идёт индикатор загрузки, затем открывается карточка документа.
2. **Получить документ.** «Входящие» (непрочитанные отмечены точкой и счётчиком) → открыть → «Скачать» или «Просмотр» →
   «Подтвердить получение».
3. **Управлять доступом.** «Отправленные» → документ → вкладка «Получатели»: «Отозвать» (после этого у получателя пропадает и
   документ, и файл), «Вернуть», «Добавить получателей». Вкладка «История» показывает действия по документу.
4. **Пригласить сотрудника.** «Сотрудники» → «Пригласить» → роль, отдел, команда → ссылка-приглашение передаётся сотруднику
   (письма не отправляются) → он задаёт имя и пароль на странице `/accept-invitation`.
5. **Настроить структуру.** «Отделы и команды» → создать отдел или команду, назначить руководителя.
6. **Посмотреть журнал.** «Журнал действий» → фильтр по действию, датам, поиск по документу или сотруднику.

Просмотр файла запрашивается у API так же, как скачивание, поэтому фиксируется в журнале как скачивание.

## Роли

| Роль | Что может |
|---|---|
| `SuperAdmin` | Создаёт компании, управляет структурой и людьми. **С документами не работает вообще.** Назначить эту роль через API нельзя |
| `Director` | Редактирует компанию, отделы, команды, сотрудников. Рассылает документы кому угодно |
| `DeputyDirector` | То же, кроме редактирования данных компании |
| `DepartmentHead` | Управляет командами своего отдела. Рассылает на свой отдел, свои команды, всей компании (только `Internal`) |
| `HRManager` | Приглашает и ведёт сотрудников ниже по рангу. Рассылает на любой отдел и всю компанию (только `Internal`) |
| `TeamLead` | Отправляет своей команде |
| `Accountant`, `Employee` | Отправляют конкретным людям своего отдела и руководству; по ролям только `Director`/`DeputyDirector` |

Ранги: SuperAdmin 100 > Director 90 > DeputyDirector 80 > DepartmentHead 60 > HRManager 50 > TeamLead 40 > Accountant 30 > Employee 10.
Назначить можно только роль **строго ниже своей**, управлять можно только тем, кто **ниже по рангу**, и не собой. Поэтому
никто не может повысить себя или создать второго `Director` без `SuperAdmin`. После смены роли или блокировки выданные
access-токены перестают действовать (меняется `SecurityStamp`).

**Роль не даёт доступа к документам.** Директор не видит отчёт бухгалтера для заместителя, если его не выбрали получателем.

## Как работает доступ к документам

Документ доступен пользователю только если одновременно выполнено:

1. документ из **его компании** и не удалён;
2. пользователь его **отправитель** либо **получатель** (`DocumentRecipient`) со статусом не `Revoked`.

Проверка в одном методе (`DocumentService.LoadAccessibleAsync`), и **каждая** операция с документом (просмотр, скачивание,
комментарии, отзыв, история, удаление) проходит через него. Если доступа нет, возвращается **404**, а не 403, чтобы нельзя
было узнать, существует ли документ с таким id (защита от IDOR). Роль, отдел и компания пользователя читаются из БД на
каждый запрос, а не берутся из токена.

**Кто какой способ распространения может использовать** (`DistributionPolicy`, проверяется при отправке):

| Способ | Кто может |
|---|---|
| `SelectedUsers` | все (кроме SuperAdmin); рядовые сотрудники: свой отдел и руководство; TeamLead: своя команда и руководство |
| `SelectedRoles` | Director, DeputyDirector, HRManager: любые роли; остальные: только `Director`/`DeputyDirector` |
| `Department` | Director, DeputyDirector, HRManager (любой отдел); DepartmentHead (свой) |
| `Team` | Director, DeputyDirector, DepartmentHead (своего отдела), TeamLead (своя) |
| `EntireCompany` | Director, DeputyDirector; DepartmentHead и HRManager только для `Internal` |

`HighlyConfidential` нельзя рассылать на отдел, команду или компанию (кроме Director/DeputyDirector): только конкретным
людям или ролям. Получатели раскрываются **в момент отправки** (отправитель, заблокированные и SuperAdmin исключаются),
поэтому сотрудник, пришедший позже, старые рассылки не увидит. Правила хранятся в `DocumentPermission` для истории.

Статусы получателя: `Sent` → `Viewed` (открыл карточку или скачал) → `Acknowledged` (`POST .../acknowledge`); `Revoked`
ставит отправитель. Повторная выдача доступа отозванному получателю возвращает статус `Sent`.

## Файлы

Расширение из белого списка (`pdf, docx, xlsx, pptx, doc, xls, ppt, odt, ods, txt, csv, png, jpg, jpeg`), совпадение MIME type
и **сигнатуры содержимого** (exe под видом pdf отклоняется), размер до 25 МБ (`Documents:MaxFileSizeBytes`).
На диск файл попадает под случайным ключом `{companyId}/{год}/{месяц}/{guid}.bin` с правами `0600`. Исходное имя хранится
только в БД, очищается от путей и спецсимволов. Файлы лежат вне `wwwroot`, публичных ссылок нет, скачивание только через API с
проверкой доступа, заголовки `Content-Disposition: attachment` и `nosniff`. Реализован интерфейс `IFileStorageService`,
поэтому позже его можно заменить на S3. Удаление документа мягкое: метаданные и аудит остаются, файл стирается.

## Примеры запросов

Вход:

```http
POST /api/auth/login
{ "email": "accountant@romashka.test", "password": "Passw0rd!Demo1" }
```
```json
{
  "accessToken": "eyJhbGciOi...", "accessTokenExpiresAt": "2026-12-21T16:45:00Z",
  "refreshToken": "kF3...", "refreshTokenExpiresAt": "2027-01-04T16:30:00Z",
  "user": { "id": 5, "email": "accountant@romashka.test", "fullName": "Бухгалтер Тестов", "role": "Accountant",
            "companyId": 2, "departmentId": 1, "teamId": null, "isBlocked": false }
}
```

Бухгалтер отправляет отчёт директору и заместителю:

```bash
curl -X POST http://localhost:5080/api/documents \
  -H "Authorization: Bearer $TOKEN" \
  -F "File=@report.pdf;type=application/pdf" \
  -F "Title=Отчёт за квартал" -F "Category=Financial" -F "Confidentiality=Confidential" \
  -F "Distribution=SelectedUsers" -F "UserIds=3" -F "UserIds=4"
```
```json
{ "id": 1, "title": "Отчёт за квартал", "category": "Financial", "confidentiality": "Confidential",
  "distribution": "SelectedUsers", "fileName": "report.pdf", "sizeBytes": 20481, "isSender": true,
  "sender": { "id": 5, "fullName": "Бухгалтер Тестов", "position": null },
  "recipients": [ { "userId": 3, "fullName": "Иванов Пётр", "status": "Sent", "viewedAt": null, "downloadedAt": null } ] }
```

Остальное:

```bash
curl "http://localhost:5080/api/documents/received?category=Financial&sortBy=title&desc=false&page=1&pageSize=20" -H "Authorization: Bearer $TOKEN"
curl -OJ http://localhost:5080/api/documents/1/download -H "Authorization: Bearer $TOKEN"
curl -X DELETE http://localhost:5080/api/documents/1/recipients/3 -H "Authorization: Bearer $TOKEN"   # отозвать доступ
curl http://localhost:5080/api/audit?pageSize=20 -H "Authorization: Bearer $TOKEN"                         # сводный журнал
curl http://localhost:5080/api/documents/1/history -H "Authorization: Bearer $TOKEN"                   # только отправитель
```

Ошибки приходят в формате ProblemDetails с `correlationId` (он же в заголовке `X-Correlation-ID`):

```json
{ "title": "Не найдено", "status": 404, "detail": "Документ не найден.", "correlationId": "f5db871a2d4347fca32e646429934c00" }
```

## Что проверено

- `dotnet build CompanyDocs.slnx`: 0 ошибок, 0 предупреждений.
- `dotnet test CompanyDocs.slnx`: юнит-тесты (60) и интеграционные (75) проходят.
- `npx tsc -b` и `npm run build` во `frontend`: без ошибок.
- Docker: `docker compose up -d --build` поднимает PostgreSQL, API и интерфейс, все три `healthy`, миграции применены.
- `scripts/e2e-check.py` на реальном PostgreSQL через nginx: вход всех ролей, 401/403/404/429, отправка, 404 постороннему, скачивание
  байт-в-байт, подтверждение, журнал, отзыв доступа и 404 после него, изоляция компаний, очистка.
- Интерфейс проверен в браузере на живом стеке: вход, дашборд, отправка с реальным 403 и успешной отправкой, карточка, история,
  отзыв доступа, страница 404, журнал, сотрудники, структура, мобильная версия, поведение при испорченной сессии.

## Ограничения

- Письма не отправляются: токен приглашения возвращается в ответе API, а интерфейс показывает готовую ссылку.
- Смена пароля и восстановление пароля не реализованы.
- Журнал действий показывает действия по документам, которые отправил сам пользователь (так же, как история документа).
  Общего журнала по всей компании нет: это сознательное решение, чтобы руководитель не видел чужие документы через аудит.
- Просмотр файла поддержан для PDF и изображений; остальные форматы скачиваются.
- Refresh-токен лежит в `sessionStorage` (сервер не выдаёт HttpOnly-cookie): при XSS его можно украсть. В интерфейсе нет сторонних
  скриптов, действует строгая политика CSP, но это остаётся компромиссом.
- Интеграционные тесты идут на SQLite, а не на PostgreSQL; PostgreSQL проверен сквозным сценарием.
- Неизменяемость журнала гарантирована на уровне приложения (`DbContext`), но не триггером БД.
- Нет антивирусной проверки файлов, квот и срока хранения.
- Автотестов интерфейса (Vitest/Playwright) нет: он проверен сборкой, сквозным скриптом API и ручным прогоном в браузере.
- При первом запуске на пустой базе EF пишет в лог одну ошибку про отсутствующую таблицу `__EFMigrationsHistory`: это штатное
  поведение перед созданием таблицы.

