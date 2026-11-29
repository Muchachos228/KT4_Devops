# КТ 4 · Docker Compose: API + PostgreSQL

Тема КТ 1 — сервис онлайн-записи к врачу. API даёт регистратуре список записей, позволяет создать запись на приём, подтвердить её или отменить. Сущность `appointment` содержит `id` (целое число), `slot` (врач и время приёма одной строкой) и `confirmed` (признак подтверждения). Стек проекта — ASP.NET Core .NET 8, Npgsql, PostgreSQL 16 и Docker Compose.

## Запуск

Нужны Docker Engine с контейнерами Linux, Docker Compose v2 и `curl`. На Windows команды ниже можно выполнить в Ubuntu под WSL 2. Все команды выполняются в корне этого репозитория.

```bash
docker --version
docker compose version
docker run --rm hello-world
docker compose config --quiet && echo "YAML OK"
docker compose up -d --build
docker compose ps
docker compose logs api
docker compose logs db
curl -fsS http://localhost:8080/health
```

Оба сервиса должны быть в статусе `Up`, у `db` должна появиться отметка `healthy`. В логе API появится строка `Now listening on`, а `/health` вернёт `{"status":"ok"}`. Если API ещё запускается, повторите запрос после появления строки в логе.

## Маршруты

| Метод | Маршрут | Результат |
| --- | --- | --- |
| GET | `/health` | `200 OK`, состояние API |
| POST | `/appointments` | `201 Created`, запись и заголовок `Location` |
| GET | `/appointments` | `200 OK`, все записи по возрастанию ID |
| GET | `/appointments/{id}` | `200 OK`, одна запись |
| PUT | `/appointments/{id}` | `200 OK`, обновлённая запись |
| DELETE | `/appointments/{id}` | `204 No Content`, запись отменена и удалена |

Для GET, PUT и DELETE по отсутствующему ID API возвращает `404 Not Found`. POST и PUT требуют непустого `slot`. Если `confirmed` опущено, его значение — `false`.

## Проверка CRUD

Создайте две записи на приём. Возьмите их ID из ответов и подставьте в команды ниже. Значения `first=1` и `second=2` соответствуют первому запуску со свежим томом.

```bash
base=http://localhost:8080
curl -fsS -i -X POST "$base/appointments" -H 'Content-Type: application/json' -d '{"slot":"Терапевт, 1 декабря 10:30","confirmed":false}'
curl -fsS -i -X POST "$base/appointments" -H 'Content-Type: application/json' -d '{"slot":"Педиатр, 1 декабря 12:00","confirmed":false}'

first=1
second=2
curl -fsS "$base/appointments"; echo
curl -fsS "$base/appointments/$first"; echo
curl -fsS -X PUT "$base/appointments/$first" -H 'Content-Type: application/json' -d '{"slot":"Терапевт, 1 декабря 10:30","confirmed":true}'; echo
curl -fsS -i -X DELETE "$base/appointments/$second"
curl -fsS "$base/appointments"; echo
```

Первый GET списка включает обе новые записи. PUT подтверждает первую запись, устанавливая `confirmed: true`. DELETE отвечает `204 No Content`, и из двух новых записей в списке остаётся только первая.

## Проверка сохранения данных

```bash
docker compose down
docker compose ps
docker volume ls --filter label=com.docker.compose.volume=db_data
docker compose up -d
curl -fsS --retry 10 --retry-connrefused http://localhost:8080/appointments; echo
docker compose exec -T db psql -U postgres -d app -c 'SELECT id, slot, confirmed FROM appointments ORDER BY id;'
```

После `down` список контейнеров пуст, а том `db_data` остаётся. После `up -d` проверьте, что та же запись есть в JSON с `confirmed: true` и в PostgreSQL со значением `t`. Команда `docker compose down -v` удаляет том и хранящиеся в нём данные.

## Как устроен проект

- `api` собирается в два этапа. Образ SDK восстанавливает зависимости и публикует приложение, а образ ASP.NET Core запускает сборку от непривилегированного пользователя.
- `db` запускает PostgreSQL 16. Том `db_data` хранит файлы базы в `/var/lib/postgresql/data`. Доступ к порту 5432 есть внутри сети Compose.
- Оба сервиса подключены к сети `backend`. Имя `db` разрешается внутри этой сети, а `localhost` в контейнере API указывает на сам контейнер API. Строку подключения передаёт переменная `CONNECTION_STRING`.
- `depends_on` задаёт порядок запуска. Условие `service_healthy` дополнительно ждёт успешного ответа `pg_isready` по TCP. При старте API создаёт таблицу, а в CRUD-запросах передаёт входные значения через параметры SQL.
- В Compose используется учебный пароль `1234` из задания.

## Скриншоты проверки

Скриншоты показывают фактический вывод команд из тестового запуска в Ubuntu под WSL 2.

1. [Статусы сервисов и порт API](screenshots/01-ps.png)
2. [Health и операции CRUD](screenshots/02-crud.png)
3. [Перезапуск, сохранённый том и запрос SELECT](screenshots/03-restart.png)
4. [Логи API и PostgreSQL](screenshots/04-logs.png)
