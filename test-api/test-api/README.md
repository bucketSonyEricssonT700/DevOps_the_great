# API системы заявок в поддержку

Учебный MVP на ASP.NET Core 9 и PostgreSQL через Npgsql. Логика оставлена в стиле примера: HTTP endpoints находятся в `Program.cs`, а классы `User`, `Message` и `Ticket` содержат SQL-методы работы с данными.

Redis удалён: для текущей системы заявок он не нужен, PostgreSQL является единственным источником данных.

## Запуск в Docker

Из папки `test-api/test-api`:

```bash
docker compose --env-file env up -d --build
```

API доступен на `http://localhost:8080`.

```text
GET  /api/health
GET  /api/users
POST /api/users
GET  /api/tickets
GET  /api/tickets/{id}
POST /api/tickets
PUT  /api/tickets/{id}/status
GET  /api/tickets/{id}/messages
POST /api/tickets/{id}/messages
```

Пример создания пользователя:

```json
{
  "name": "Иван",
  "role": "user",
  "login": "ivan",
  "password": "demo-password"
}
```

Пример создания тикета:

```json
{
  "text": "Не могу войти в личный кабинет",
  "userLogin": "ivan"
}
```

Пример изменения статуса:

```json
{
  "status": "in_progress"
}
```

При старте создаются таблицы `users`, `tickets` и `messages`. Если в старой базе была таблица `requests`, она переименовывается в `tickets`.
