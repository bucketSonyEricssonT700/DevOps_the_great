# DevOps the Great

Учебный pet-проект системы заявок в поддержку. Проект состоит из двух отдельных ASP.NET Core API и запускается через Docker Compose.

## Архитектура

```mermaid
flowchart LR
    Client[Клиент] --> Auth[AccountService\n.NET 10]
    Client --> Support[SupportApi\n.NET 9]
    Auth --> AuthDb[(account-db\nPostgreSQL)]
    Support --> SupportDb[(support-db\nPostgreSQL)]
    Auth -. JWT .-> Support
```

### AccountService

Сервис аккаунтов отвечает за регистрацию, проверку логина и пароля, хеширование паролей и выдачу JWT-токенов.

```text
POST /auth/register
POST /auth/login
```

### SupportApi

Основное API отвечает за заявки, статусы заявок и сообщения внутри заявок.

```text
GET  /api/health
GET  /api/tickets
GET  /api/tickets/{id}
POST /api/tickets
PUT  /api/tickets/{id}/status
GET  /api/tickets/{id}/messages
POST /api/tickets/{id}/messages
```

## Поток авторизации

1. Пользователь регистрируется через `AccountService`.
2. Пользователь отправляет логин и пароль на `/auth/login`.
3. `AccountService` проверяет пароль и возвращает JWT.
4. Клиент отправляет JWT в `SupportApi`:

```http
Authorization: Bearer <token>
```

5. `SupportApi` проверяет подпись токена и получает из него логин и роль пользователя.

`AccountService` владеет пользователями, а `SupportApi` — заявками и сообщениями. У каждого сервиса своя база PostgreSQL.

## Структура проекта

```text
devopsKT/
├── docker-compose.yml
├── README.md
├── loginmicrosrvc/
│   └── loginmicrosrvc/
│       ├── Program.cs
│       ├── Dockerfile
│       └── loginmicrosrvc.csproj
└── test-api/
    └── test-api/
        ├── Program.cs
        ├── DatabaseInitializer.cs
        ├── WeatherForecast.cs
        ├── Dockerfile
        └── test-api.csproj
```

## Запуск через Docker Compose

Нужен установленный и запущенный Docker Desktop.

```powershell
cd "C:\Users\netum\OneDrive\Рабочий стол\devopsKT"
docker compose up --build
```

Сервисы будут доступны по адресам:

```text
SupportApi:     http://localhost:8080
AccountService: http://localhost:8081
```

Полезные команды:

```powershell
docker compose ps
docker compose logs -f account-service
docker compose logs -f support-api
docker compose down
```

## Примеры запросов

### Регистрация

```http
POST http://localhost:8081/auth/register
Content-Type: application/json

{
  "login": "ivan",
  "name": "Иван",
  "password": "1234"
}
```

### Вход

```http
POST http://localhost:8081/auth/login
Content-Type: application/json

{
  "login": "ivan",
  "password": "1234"
}
```

Ответ содержит JWT-токен:

```json
{
  "token": "<jwt>",
  "login": "ivan",
  "name": "Иван",
  "role": "user"
}
```

### Создание заявки

```http
POST http://localhost:8080/api/tickets
Content-Type: application/json

{
  "text": "Не могу войти в личный кабинет",
  "userLogin": "ivan"
}
```

## Базы данных

| Сервис | База | Назначение |
|---|---|---|
| `account-db` | `accounts` | пользователи и хеши паролей |
| `support-db` | `support` | заявки и сообщения |

Данные сохраняются в Docker volumes `account_db_data` и `support_db_data`.

## Технологии

- C#;
- ASP.NET Core Minimal API;
- .NET 9 для `SupportApi`;
- .NET 10 для `AccountService`;
- PostgreSQL 16;
- Npgsql;
- JWT Bearer authentication;
- Docker Compose.

## Текущий статус

- `AccountService` умеет регистрировать пользователей и выдавать JWT.
- `SupportApi` содержит операции с заявками и сообщениями.
- Сервисы запускаются в отдельных контейнерах.
- Следующий этап — завершить применение JWT ко всем маршрутам заявок и убрать передачу логина из тела запроса.

Ключи и пароли из текущего Compose предназначены для локальной учебной среды. Для реального развёртывания их нужно вынести в переменные окружения или секреты Docker.
