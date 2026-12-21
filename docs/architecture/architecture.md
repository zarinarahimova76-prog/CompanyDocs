# Архитектура CompanyDocs

## Слои и зависимости

```
        ┌──────────────────────────────────────────────┐
        │ Api            контроллеры, middleware, DI    │
        └───────┬───────────────────────┬──────────────┘
                │                       │
        ┌───────▼────────┐      ┌───────▼───────────────┐
        │ Infrastructure │─────▶│ Application            │
        │ EF Core, Identity,    │ сервисы, DTO, валидаторы│
        │ JWT, хранилище │      │ интерфейсы             │
        └────────────────┘      └───────┬───────────────┘
                                        │
                                ┌───────▼───────┐
                                │ Domain        │
                                │ сущности,     │
                                │ правила доступа│
                                └───────────────┘
```

| Слой | Содержит | Не знает о |
|---|---|---|
| **Domain** | Сущности, enum-ы, `SystemRoles`, `DistributionPolicy`, `OrganizationPolicy`, поведение `DocumentRecipient` | EF Core (кроме базового класса `IdentityUser`), HTTP, БД |
| **Application** | Сервисы-сценарии (`DocumentService`, `AuthService`, ...), DTO, FluentValidation, интерфейсы `IAppDbContext`, `IFileStorageService`, `IIdentityService`, `ITokenService`, `ICurrentUser`, исключения | Конкретной БД, ASP.NET, JWT-библиотек |
| **Infrastructure** | `AppDbContext`, конфигурации и миграции, `IdentityService`, `JwtTokenService`, `LocalFileStorageService`, инициализация БД | Контроллеров |
| **Api** | Контроллеры, `GlobalExceptionHandler`, корреляция запросов, JWT-аутентификация, Swagger, rate limiting, health checks, Serilog | Бизнес-правил (только вызывает сервисы) |

Репозитории не вводились: `DbContext` уже реализует Unit of Work и репозитории, а `IAppDbContext` позволяет не зависеть от
конкретной БД в Application.

## Модель данных

```
Company 1─* Department 1─* Team
Company 1─* ApplicationUser (DepartmentId?, TeamId?)      Department.HeadUserId?, Team.LeadUserId?
ApplicationUser ─ UserRoles ─ Roles (ровно одна роль)
Company 1─* Invitation          (приглашение: роль, отдел, команда, хэш токена, срок)
ApplicationUser 1─* RefreshToken (хэш, срок, отзыв, замена)

Document ─ SenderId → ApplicationUser, CompanyId → Company
Document 1─* DocumentRecipient   (уникально: DocumentId + RecipientUserId; статус, ViewedAt, DownloadedAt, AcknowledgedAt, RevokedAt)
Document 1─* DocumentPermission  (правило распространения: тип + цель; уникально)
Document 1─* DocumentAuditLog    (только добавление)
Document 1─* DocumentComment
```

| Таблица | Зачем |
|---|---|
| `DocumentRecipient` | Единственный источник истины о том, кто имеет доступ, и в каком статусе |
| `DocumentPermission` | Как отправитель выбрал аудиторию (роль, отдел, команда...). Нужна для истории и показа отправителю, на доступ не влияет |
| `DocumentAuditLog` | Журнал: загрузка, отправка, просмотр, скачивание, подтверждение, отзыв, изменение прав, удаление, комментарии |
| `Invitation` | Регистрация по приглашению без пароля, заданного администратором |
| `RefreshToken` | Безопасное хранение refresh-токенов (только SHA-256), ротация и обнаружение кражи |
| `DocumentComment` | Комментарии к документу (политика компании `AllowDocumentComments`) |

Прочее: все даты UTC (`timestamptz`); `CreatedAt`/`UpdatedAt` проставляет `DbContext`; `Document` и `DocumentRecipient` защищены
токеном конкурентности `Version` (оптимистичная блокировка); `Document` удаляется мягко (`IsDeleted`); `DeleteBehavior.Restrict`
для связей с пользователями и компанией, `Cascade` для дочерних строк документа, `SetNull` для отдела/команды сотрудника.
Категория документа это enum, а не таблица: набор фиксирован, отдельная таблица была бы лишней.

## Аутентификация и авторизация

1. **Вход.** `POST /api/auth/login` проверяет пароль через Identity (PBKDF2, блокировка после 5 неудач на 15 минут) и
   выдаёт access-JWT (15 минут) и refresh-токен (14 дней). В БД хранится только SHA-256 refresh-токена.
2. **Refresh с ротацией.** Каждое обновление выдаёт новый refresh-токен, старый отзывается. Повторное использование отозванного
   токена считается кражей и закрывает все сессии пользователя.
3. **Проверка токена на каждом запросе.** Помимо подписи и срока проверяется, что пользователь существует, не заблокирован и
   его `SecurityStamp` совпадает с токеном. Смена роли и блокировка поэтому действуют немедленно.
4. **Три уровня авторизации:**
   - все эндпойнты закрыты по умолчанию (fallback policy), открыты только помеченные `[AllowAnonymous]`;
   - грубый фильтр `[Authorize(Roles=...)]` на административных методах;
   - **решение принимают сервисы** по данным из БД (`OrganizationPolicy`, `DistributionPolicy`, проверка доступа к
     документу). Роль из токена используется только как первичный фильтр и подделка в ней ничего не даёт.

## Сценарии

### Отправка документа (`POST /api/documents`)

```
Controller → UploadDocumentForm.ToCommand
 DocumentService.CreateAsync
  1. ActorProvider: пользователь, роль, отдел, команда, компания (из БД)           → 401 если заблокирован
  2. SuperAdmin не работает с документами                                          → 403
  3. FluentValidation (название, enum-ы, формат выбора получателей)                → 400
  4. FileUploadRules: расширение, MIME, сигнатура, размер                          → 400
  5. PlanAsync: DistributionPolicy.CanDistribute (способ × роль × конфиденциальность) → 403
       раскрытие получателей ТОЛЬКО внутри компании отправителя, без заблокированных/себя/SuperAdmin
       CanSendToUser / CanTargetRoles / CanTargetDepartment / CanTargetTeam          → 403
       нет такого/чужой пользователь, отдел, команда                                 → 400 (одинаковый текст)
  6. IFileStorageService.SaveAsync: случайный ключ, SHA-256
  7. Document + DocumentRecipient[] + DocumentPermission[] + AuditLog[] одним SaveChanges
     при ошибке сохранённый файл удаляется
```

### Доступ к документу

`LoadAccessibleAsync(actor, id)`: документ в компании пользователя и не удалён; отправитель либо получатель с неотозванным
доступом; иначе `NotFound`. Её используют `GetAsync`, `DownloadAsync`, `AcknowledgeAsync`, `AddRecipientsAsync`,
`RevokeRecipientAsync`, `GetHistoryAsync`, комментарии и удаление. Дальше уже проверяются права на действие: отозвать,
добавить получателей, удалить и смотреть историю может только отправитель (для получателя ответ 403: он и так знает о документе).

### Скачивание

Доступ проверяется при **каждом** запросе (отозванный получатель с прежним токеном получает 404). Файл открывается через
хранилище, в аудит и статус получателя записываются `DocumentDownloaded`/`Viewed`, ответ идёт как `attachment` с `nosniff`
и `Cache-Control: no-store`.

### Отзыв доступа

Отправитель вызывает `DELETE /api/documents/{id}/recipients/{userId}`: статус `Revoked`, `RevokedAt`, запись в аудит. Получатель
исчезает из «Полученных», его запросы на карточку, файл, подтверждение и комментарии получают 404. Повторная выдача доступа
(`POST .../recipients`) возвращает статус `Sent` и сбрасывает историю просмотров.

### Приглашение сотрудника

Менеджер (`Director`, `DeputyDirector`, `HRManager`, `SuperAdmin`) вызывает `POST /api/employees/invite` для роли строго ниже
своей. API возвращает одноразовый токен (в БД только его хэш, срок 7 дней). Сотрудник вызывает
`POST /api/auth/accept-invitation`, задаёт ФИО и пароль и получает учётную запись с заранее выбранной ролью, отделом и командой.
Клиент не может выбрать себе роль.

## Сквозные механизмы

- **Ошибки**: `GlobalExceptionHandler` превращает исключения приложения в ProblemDetails (400/401/403/404/409/413/500), внутренние
  детали наружу не попадают, в ответ добавляется `correlationId`.
- **Логи**: Serilog, структурированные, `CorrelationId` в каждой записи, `UseSerilogRequestLogging` с `UserId` и IP. Пароли, токены и
  содержимое файлов не логируются; аудит хранит только короткие технические детали (`Financial/Confidential`).
- **Лимиты**: тело запроса 1 МБ по умолчанию, 27 МБ на загрузку (файл до 25 МБ); `/api/auth/*` ограничен по частоте запросов.
- **Здоровье**: `/health/live` (процесс) и `/health/ready` (проверка подключения к БД).


## Сводный журнал действий

`GET /api/audit` (`AuditController`, `DocumentService.ListAuditAsync`) возвращает записи аудита по документам, где вызывающий является
**отправителем**: то же правило, что у `GET /api/documents/{id}/history`, но по всем документам сразу. Фильтры: действие, документ, даты,
поиск по названию документа и имени сотрудника; пагинация, новые записи сверху. SuperAdmin получает 403 (с документами не работает).
Получатель, не отправлявший документов, видит пустой журнал: чужие действия по чужим документам через аудит недоступны.

## Frontend

Одностраничное приложение (React + TypeScript, Vite). Отдаётся nginx, который проксирует `/api` на бэкенд: браузер видит один origin.

```
main.tsx          QueryClientProvider → AuthProvider → App (RouterProvider) + Toaster
api/              client.ts (Axios, interceptor 401 → refresh → повтор), errors.ts (ProblemDetails → ApiError), types.ts (DTO), функции запросов
auth/             session.ts (токены), AuthContext, ProtectedRoute/RequireAccess, permissions.ts (подсказки по ролям)
hooks/            queries.ts (ключи и хуки TanStack Query, инвалидация после изменений), useUrlState (фильтры в URL), useDebounce
lib/              queryClient.ts (общая обработка ошибок и уведомления), format.ts, constants.ts (подписи enum-ов)
components/       ui (shadcn), layout, common (состояния Empty/Error/Loading, бейджи, диалог подтверждения), documents, organization
pages/            Login, AcceptInvitation, Dashboard, DocumentsList (входящие/отправленные), Compose, Document, Employees, Employee,
                  Structure, Audit, Profile, NotFound (загружаются лениво)
```

Принципы:

- **Решает сервер.** Права в `permissions.ts` лишь прячут заведомо недоступные кнопки. Доступ к документу интерфейс не вычисляет:
  он запрашивает документ, и ответ 404/403 показывается как есть. Файл всегда скачивается через API с токеном (blob), прямых ссылок нет.
- **Сессия.** Access-токен в памяти, refresh-токен в `sessionStorage`; обновление токена единое на все параллельные запросы
  (ротация на сервере одноразовая). При провале обновления сессия очищается, пользователь попадает на `/login`.
- **Ошибки.** Один обработчик (`notifyError`): 401 обрабатывает сессия, 403 «Недостаточно прав», 404 показывает страница, 429 «подождите»,
  5xx показывает код корреляции. Ошибки полей формы сервер возвращает в `errors` и они подставляются в форму отправки.
- **Состояние списков в адресной строке** (поиск, фильтры, сортировка, страница): ссылкой можно поделиться, «назад» работает.
- **Данные только с сервера**, без моков; после изменений инвалидируются связанные запросы (списки, карточка, журнал, счётчик непрочитанных).

## Развёртывание в Docker

```
браузер ──▶ web (nginx :8080, хост 5090) ──/api──▶ api (:8080, хост 5080) ──▶ db (PostgreSQL, хост 5434)
```

Сеть `backend` имеет фиксированную подсеть `172.29.77.0/24`, nginx получает адрес `172.29.77.10`. API доверяет заголовку
`X-Forwarded-For` **только** от этого адреса (`ForwardedHeaders:KnownProxies`), поэтому лимит запросов на вход считается по реальному
IP клиента, а не по адресу nginx, и заголовок нельзя подделать при прямом обращении к порту API. nginx перезаписывает
`X-Forwarded-For` значением `$remote_addr`.
